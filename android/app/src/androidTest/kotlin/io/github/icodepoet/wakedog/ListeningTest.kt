package io.github.icodepoet.wakedog

import android.Manifest
import android.app.NotificationManager
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.os.ParcelFileDescriptor
import android.os.PowerManager
import android.os.SystemClock
import android.system.Os
import androidx.test.core.app.ActivityScenario
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import androidx.test.rule.GrantPermissionRule
import io.github.icodepoet.wakedog.engine.InvalidModelException
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import io.github.icodepoet.wakedog.listen.AudioSource
import io.github.icodepoet.wakedog.listen.ListeningPhase
import io.github.icodepoet.wakedog.listen.ListeningService
import io.github.icodepoet.wakedog.listen.MicrophoneSource
import io.github.icodepoet.wakedog.spec.WordSetting
import io.github.icodepoet.wakedog.ui.MainActivity
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import java.nio.ByteBuffer
import java.nio.ByteOrder

/**
 * Runs the whole app with the real models, downloaded the way a user would. A recording takes the
 * place of a person speaking, so this does not say how well a real voice is recognized.
 */
@RunWith(AndroidJUnit4::class)
class ListeningTest {
    @get:Rule
    val permissions: GrantPermissionRule = GrantPermissionRule.grant(
        *listOfNotNull(
            Manifest.permission.RECORD_AUDIO,
            Manifest.permission.POST_NOTIFICATIONS.takeIf { Build.VERSION.SDK_INT >= 33 },
        ).toTypedArray(),
    )

    private val instrumentation = InstrumentationRegistry.getInstrumentation()
    private val app = instrumentation.targetContext.wakeDog
    private val power = app.getSystemService(PowerManager::class.java)

    @Before
    fun downloadHeyJarvis() {
        shell("input keyevent KEYCODE_WAKEUP")
        shell("wm dismiss-keyguard")
        shell("cmd locale set-app-locales ${app.packageName} --locales en-US")
        val word = app.models.catalog.words.first { it.id == "hey_jarvis" }
        if (app.models.words.value.none { it.id == word.id }) runBlocking { app.models.download(word) {} }
        app.settings.update { it.with(WordSetting(word.id)) }
        assertTrue(app.models.commonReady.value)
    }

    @After
    fun stop() {
        ListeningService.stop(app)
        waitUntil("the service stopped") { app.monitor.state.value.phase == ListeningPhase.STOPPED }
        shell("input keyevent KEYCODE_WAKEUP")
        app.audioSource = ::MicrophoneSource
    }

    @Test
    fun detectsWithTheScreenOnAndOff() {
        app.audioSource = { Recording("hey_jarvis_synth.wav") }
        ActivityScenario.launch(MainActivity::class.java).use { scenario ->
            SystemClock.sleep(2000)
            screenshot("1-stopped")
            scenario.onActivity { ListeningService.start(it) }
            waitUntil("a detection with the screen on") { app.monitor.detections.value.isNotEmpty() }
            screenshot("2-detected")
            val notifications = app.getSystemService(NotificationManager::class.java).activeNotifications
            assertEquals("listening and detected notifications", 2, notifications.size)

            turnScreenOff()
            val before = app.monitor.detections.value.first().number
            val chunksBefore = app.monitor.state.value.chunks
            SystemClock.sleep(20_000)
            assertFalse("The screen came back on", power.isInteractive)
            val heardMs = (app.monitor.state.value.chunks - chunksBefore) * WakeWordEngine.CHUNK_MS
            assertTrue("Only heard $heardMs ms of 20 s", heardMs > 17_000)
            assertTrue("No detection with the screen off", app.monitor.detections.value.first().number > before)
        }
    }

    @Test
    fun doesNotDetectAnotherSentence() {
        app.audioSource = { Recording("weather_synth.wav") }
        val before = app.monitor.detections.value.size
        ActivityScenario.launch(MainActivity::class.java).use { scenario ->
            scenario.onActivity { ListeningService.start(it) }
            waitUntil("10 s of audio") { app.monitor.state.value.chunks > 125 }
            assertEquals(before, app.monitor.detections.value.size)
        }
    }

    @Test
    fun theMicrophoneKeepsRunningWithTheScreenOff() {
        ActivityScenario.launch(MainActivity::class.java).use { scenario ->
            scenario.onActivity { ListeningService.start(it) }
            waitUntil("the microphone started") { app.monitor.state.value.chunks > 5 }
            turnScreenOff()
            val before = app.monitor.state.value.chunks
            SystemClock.sleep(10_000)
            val state = app.monitor.state.value
            assertEquals(ListeningPhase.LISTENING, state.phase)
            assertTrue("Only ${state.chunks - before} chunks in 10 s", state.chunks - before > 100)
        }
    }

    @Test
    fun importsAnotherModelAndRejectsOtherFiles() = runBlocking {
        val file = app.cacheDir.resolve("My Word.onnx")
        java.io.File(app.models.wordPath("hey_jarvis")).copyTo(file, overwrite = true)
        val imported = app.models.import(Uri.fromFile(file))
        assertEquals("my_word", imported.id)
        assertTrue(app.models.words.value.any { it.id == "my_word" })
        app.models.delete("my_word")
        assertFalse(app.models.words.value.any { it.id == "my_word" })

        file.writeText("not a model")
        assertThrows(InvalidModelException::class.java) {
            runBlocking { app.models.import(Uri.fromFile(file)) }
        }
        Unit
    }

    @Test
    fun onnxRuntimeUsageDataIsOff() {
        assertEquals("1", Os.getenv("ORT_DISABLE_TELEMETRY"))
        val info = app.packageManager.getPackageInfo(
            app.packageName, PackageManager.GET_PROVIDERS or PackageManager.GET_PERMISSIONS,
        )
        assertTrue(info.providers.orEmpty().none { it.name.startsWith("ai.onnxruntime") })
        assertFalse(Manifest.permission.ACCESS_NETWORK_STATE in info.requestedPermissions.orEmpty())
    }

    private fun turnScreenOff() {
        shell("input keyevent KEYCODE_SLEEP")
        waitUntil("the screen is off") { !power.isInteractive }
    }

    private fun waitUntil(what: String, timeoutMs: Long = 30_000, condition: () -> Boolean) {
        val end = SystemClock.elapsedRealtime() + timeoutMs
        while (!condition()) {
            assertTrue("Timed out waiting until $what: ${app.monitor.state.value}", SystemClock.elapsedRealtime() < end)
            SystemClock.sleep(50)
        }
    }

    /** Saved outside the app, so that CI can still collect it after the app is uninstalled. */
    private fun screenshot(name: String) = shell("screencap -p /sdcard/Download/wakedog-$name.png")

    private fun shell(command: String) {
        val output = instrumentation.uiAutomation.executeShellCommand(command)
        ParcelFileDescriptor.AutoCloseInputStream(output).use { it.readBytes() }
    }

    /** Plays a test recording again and again at normal speed. */
    private inner class Recording(name: String) : AudioSource {
        private val samples: ShortArray
        private var position = 0
        private var due = SystemClock.elapsedRealtime()
        override val isSilenced = false

        init {
            val bytes = instrumentation.context.assets.open(name).use { it.readBytes() }
            val buffer = ByteBuffer.wrap(bytes, 44, bytes.size - 44).order(ByteOrder.LITTLE_ENDIAN).asShortBuffer()
            samples = ShortArray(buffer.remaining()).also(buffer::get)
        }

        override fun read(buffer: ShortArray) {
            for (i in buffer.indices) {
                buffer[i] = samples[position]
                position = (position + 1) % samples.size
            }
            due += WakeWordEngine.CHUNK_MS
            SystemClock.sleep((due - SystemClock.elapsedRealtime()).coerceAtLeast(0))
        }

        override fun close() = Unit
    }
}
