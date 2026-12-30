package io.github.icodepoet.wakedog

import android.Manifest
import android.os.Looper
import android.os.SystemClock
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import androidx.test.rule.GrantPermissionRule
import io.github.icodepoet.wakedog.WakeWordListener.State
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import io.github.icodepoet.wakedog.listen.AudioSource
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import java.io.IOException
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.atomic.AtomicInteger

/** Runs the real models. A recording takes the place of the microphone, except in the last test. */
@RunWith(AndroidJUnit4::class)
class WakeWordListenerTest {
    @get:Rule
    val permission: GrantPermissionRule = GrantPermissionRule.grant(Manifest.permission.RECORD_AUDIO)

    private val instrumentation = InstrumentationRegistry.getInstrumentation()
    private val word = WakeWord.fromAsset(instrumentation.context, "hey_jarvis_v0.1.onnx", name = "hey jarvis")
    private val heard = CopyOnWriteArrayList<WakeWordDetection>()
    private val states = CopyOnWriteArrayList<State>()
    private val openMicrophones = AtomicInteger()
    private var listener: WakeWordListener? = null

    @After
    fun close() {
        onMain { listener?.close() }
    }

    private fun <T> onMain(action: () -> T): T {
        var result: Result<T>? = null
        instrumentation.runOnMainSync { result = runCatching(action) }
        return result!!.getOrThrow()
    }

    private fun listener(
        openMicrophone: () -> AudioSource = { Recording("hey_jarvis_synth.wav") },
        hasPermission: Boolean = true,
        onDetection: (WakeWordDetection) -> Unit = {},
    ) = onMain {
        WakeWordListener(openMicrophone, { hasPermission }, listOf(word)) {
            assertEquals(Looper.getMainLooper(), Looper.myLooper())
            heard += it
            onDetection(it)
        }.also {
            it.onStateChange = states::add
            listener = it
        }
    }

    private fun waitUntil(what: String, condition: () -> Boolean) {
        val end = SystemClock.elapsedRealtime() + 30_000
        while (!condition()) {
            assertTrue("Waited too long for $what. States: $states", SystemClock.elapsedRealtime() < end)
            SystemClock.sleep(20)
        }
    }

    @Test
    fun hearsAWordUntilItIsStopped() {
        val listener = listener()
        onMain {
            listener.start()
            listener.start()
        }
        waitUntil("a detection") { heard.isNotEmpty() }
        assertEquals("hey jarvis", heard.first().word)
        assertEquals(listOf(State.STARTING, State.LISTENING), states)
        assertEquals(setOf("hey jarvis"), onMain { listener.scores.keys })

        val count = onMain {
            listener.stop()
            assertEquals("The microphone is free", 0, openMicrophones.get())
            heard.size
        }
        SystemClock.sleep(3000)
        assertEquals(count, heard.size)
        assertEquals(listOf(State.STARTING, State.LISTENING, State.STOPPED), states)
    }

    @Test
    fun canStopAndStartInsideTheCallback() {
        lateinit var listener: WakeWordListener
        val openAfterStop = CopyOnWriteArrayList<Int>()
        listener = listener {
            listener.stop()
            openAfterStop += openMicrophones.get()
            listener.start()
        }
        onMain { listener.start() }
        waitUntil("two rounds") { openAfterStop.size >= 2 }
        assertTrue(openAfterStop.all { it == 0 })
    }

    @Test
    fun waitsForAMicrophoneThatIsInUse() {
        var isFree = false
        var silenced = false
        val listener = listener({
            if (!isFree) throw IOException("In use")
            Recording("weather_synth.wav") { silenced }
        })
        onMain { listener.start() }
        waitUntil("it waits") { states.lastOrNull() == State.WAITING_FOR_MICROPHONE }
        isFree = true
        waitUntil("it listens") { states.last() == State.LISTENING }
        silenced = true
        waitUntil("it waits again") { states.last() == State.WAITING_FOR_MICROPHONE }
        silenced = false
        waitUntil("it listens again") { states.last() == State.LISTENING }
        assertTrue(heard.isEmpty())
    }

    @Test
    fun needsThePermission() {
        val listener = listener(hasPermission = false)
        assertThrows(SecurityException::class.java) { onMain { listener.start() } }
        assertEquals(State.STOPPED, onMain { listener.state })
    }

    @Test
    fun saysWhyItStopped() {
        val listener = listener({ error("Broken") })
        onMain { listener.start() }
        waitUntil("the failure") { states.lastOrNull() == State.FAILED }
        assertEquals("Broken", onMain { listener.error?.message })
    }

    @Test
    fun opensTheRealMicrophone() {
        val listener = onMain { WakeWordListener(instrumentation.targetContext, word) { heard += it } }
        this.listener = listener
        onMain {
            listener.onStateChange = states::add
            listener.start()
        }
        waitUntil("the microphone") { states.lastOrNull() == State.LISTENING }
        waitUntil("scores") { onMain { listener.scores.isNotEmpty() } }
    }

    /** Plays a recording again and again, at four times the normal speed. */
    private inner class Recording(wav: String, private val silenced: () -> Boolean = { false }) : AudioSource {
        private val samples = instrumentation.context.assets.open(wav).use { it.readBytes() }.let { bytes ->
            val shorts = ByteBuffer.wrap(bytes, 44, bytes.size - 44).order(ByteOrder.LITTLE_ENDIAN).asShortBuffer()
            ShortArray(shorts.remaining()).also(shorts::get)
        }
        private var position = 0

        init {
            openMicrophones.incrementAndGet()
        }

        override val isSilenced get() = silenced()

        override fun read(buffer: ShortArray) {
            SystemClock.sleep(WakeWordEngine.CHUNK_MS / 4L)
            for (i in buffer.indices) {
                buffer[i] = samples[position]
                position = (position + 1) % samples.size
            }
        }

        override fun close() {
            openMicrophones.decrementAndGet()
        }
    }
}
