package io.github.icodepoet.wakedog

import android.Manifest
import android.content.Context
import android.content.pm.PackageManager
import android.os.Handler
import android.os.Looper
import android.os.Process
import androidx.annotation.MainThread
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import io.github.icodepoet.wakedog.listen.AudioSource
import io.github.icodepoet.wakedog.listen.MicrophoneSource
import java.io.Closeable
import java.io.IOException

/** Reads a word model from your app's assets, for example `src/main/assets/my_word.onnx`. */
@JvmOverloads
fun WakeWord.Companion.fromAsset(
    context: Context,
    path: String,
    threshold: Float = DEFAULT_THRESHOLD,
    name: String = path.substringAfterLast('/').removeSuffix(".onnx"),
): WakeWord = WakeWord(name, context.assets.open(path).use { it.readBytes() }, threshold)

/**
 * Listens to the microphone and tells you when it hears one of your words.
 *
 * Use it on the main thread, where [onDetection] and [onStateChange] arrive too. The first use loads
 * the models, which takes a moment.
 *
 * It listens while your app is on screen. To keep listening after that, run it in a foreground service
 * of the type `microphone`, as Android requires.
 *
 * @throws InvalidModelException when a model cannot be used. The message says why.
 */
class WakeWordListener internal constructor(
    private val openMicrophone: () -> AudioSource,
    private val hasPermission: () -> Boolean,
    words: Collection<WakeWord>,
    private val onDetection: (WakeWordDetection) -> Unit,
) : Closeable {
    constructor(context: Context, words: Collection<WakeWord>, onDetection: (WakeWordDetection) -> Unit) : this(
        openMicrophone = context.applicationContext.let { { MicrophoneSource(it) } },
        hasPermission = {
            context.applicationContext.checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED
        },
        words,
        onDetection,
    )

    constructor(context: Context, vararg words: WakeWord, onDetection: (WakeWordDetection) -> Unit) :
        this(context, words.asList(), onDetection)

    enum class State {
        STOPPED,

        /** It opens the microphone. */
        STARTING,
        LISTENING,

        /** Another app uses the microphone, or it cannot be opened. It continues by itself once that is over. */
        WAITING_FOR_MICROPHONE,

        /** It stopped because of [error]. */
        FAILED,
    }

    private val main = Handler(Looper.getMainLooper())
    private val detector = WakeWordDetector(words)
    private var worker: Worker? = null

    var state: State = State.STOPPED
        private set(value) {
            if (field == value) return
            field = value
            onStateChange?.invoke(value)
        }

    var onStateChange: ((State) -> Unit)? = null

    /** Why [state] is [State.FAILED], and otherwise null. */
    var error: Exception? = null
        private set

    /**
     * The latest score of every word, from 0 to 1, by name. It is empty until audio arrives.
     * Show it while you look for a good threshold.
     */
    val scores: Map<String, Float> get() = if (worker == null) emptyMap() else detector.scores

    /**
     * Opens the microphone and returns right away. Does nothing when it is already listening.
     *
     * @throws SecurityException when the user has not given your app the RECORD_AUDIO permission.
     */
    @MainThread
    fun start() {
        if (worker != null) return
        if (!hasPermission()) throw SecurityException("WakeWordListener needs the RECORD_AUDIO permission")
        error = null
        worker = Worker().also(Worker::start)
        state = State.STARTING
    }

    /**
     * Lets go of the microphone, so that when this returns, you can record with it, for example to hear what the user
     * says after the word. Nothing is reported any more until [start].
     */
    @MainThread
    fun stop() {
        end()
        state = State.STOPPED
    }

    private fun end() {
        worker?.let {
            worker = null
            it.stopped = true
            it.interrupt()
            it.join()
        }
    }

    /** Stops listening and frees the models. */
    @MainThread
    override fun close() {
        stop()
        detector.close()
    }

    /** `State` and `state` alone would be those of [Thread]. */
    private inner class Worker : Thread("WakeDog listening") {
        @Volatile
        var stopped = false

        /** The last one that was reported, to not do it for every piece of audio. */
        private var reported = WakeWordListener.State.STARTING

        override fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO)
            while (!stopped) {
                try {
                    openMicrophone().use(::listen)
                } catch (e: IOException) {
                    report(WakeWordListener.State.WAITING_FOR_MICROPHONE)
                    try {
                        sleep(RETRY_MS)
                    } catch (e: InterruptedException) {
                        return
                    }
                } catch (e: Exception) {
                    send {
                        end()
                        error = e
                        this@WakeWordListener.state = WakeWordListener.State.FAILED
                    }
                    return
                }
            }
        }

        private fun listen(microphone: AudioSource) {
            detector.reset()
            val chunk = ShortArray(WakeWordEngine.CHUNK_SAMPLES)
            while (!stopped) {
                microphone.read(chunk)
                if (stopped) return
                report(if (microphone.isSilenced) WakeWordListener.State.WAITING_FOR_MICROPHONE else WakeWordListener.State.LISTENING)
                for (detection in detector.process(chunk)) send { onDetection(detection) }
            }
        }

        private fun report(now: WakeWordListener.State) {
            if (now == reported) return
            reported = now
            send { this@WakeWordListener.state = now }
        }

        /** Runs something on the main thread, unless [stop] was called before. */
        private fun send(action: () -> Unit) {
            main.post { if (worker === this) action() }
        }
    }

    private companion object {
        const val RETRY_MS = 2000L
    }
}
