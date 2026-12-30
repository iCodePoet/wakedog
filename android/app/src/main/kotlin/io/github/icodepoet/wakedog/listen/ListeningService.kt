package io.github.icodepoet.wakedog.listen

import android.Manifest
import android.app.NotificationManager
import android.app.Service
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.content.pm.ServiceInfo
import android.content.res.Configuration
import android.os.Build
import android.os.Handler
import android.os.IBinder
import android.os.Looper
import android.os.PowerManager
import android.os.Process
import android.util.Log
import androidx.core.app.ServiceCompat
import androidx.core.content.ContextCompat
import io.github.icodepoet.wakedog.engine.DetectionPolicy
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import io.github.icodepoet.wakedog.spec.ModelManifest
import io.github.icodepoet.wakedog.spec.WakeSettings
import io.github.icodepoet.wakedog.wakeDog
import kotlin.math.log10
import kotlin.math.sqrt

/**
 * Listens for the enabled words, also while the screen is off.
 *
 * Android only gives the microphone to a service that was started while the app was visible, so the
 * screen starts this, and it is not restarted by itself after a reboot or after the system stops it.
 */
class ListeningService : Service() {
    private lateinit var notifications: Notifications
    private lateinit var wakeLock: PowerManager.WakeLock
    private val main = Handler(Looper.getMainLooper())
    private var worker: Worker? = null

    /** The words in the notification, or null while it starts. */
    private var shownWords: String? = null

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onCreate() {
        super.onCreate()
        notifications = Notifications(this)
        // Without this the CPU may sleep between chunks of audio while the screen is off.
        wakeLock = getSystemService(PowerManager::class.java)
            .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "wakedog:listening")
            .apply { setReferenceCounted(false) }
    }

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        if (intent?.action == ACTION_STOP) {
            stopSelf()
            return START_NOT_STICKY
        }
        if (intent?.action == ACTION_LANGUAGE) {
            if (worker != null) showLanguage() else stopSelf()
            return START_NOT_STICKY
        }
        if (worker != null) return START_NOT_STICKY
        try {
            val type = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE
            } else {
                0
            }
            ServiceCompat.startForeground(
                this, Notifications.LISTENING_ID, notifications.listening(shownWords), type,
            )
        } catch (e: Exception) {
            // Android refuses when the app is not visible or has no microphone permission.
            Log.e(TAG, "Cannot start listening", e)
            fail(e)
            return START_NOT_STICKY
        }
        @Suppress("WakelockTimeout") // It is held for as long as the user keeps listening on.
        wakeLock.acquire()
        wakeDog.monitor.set(ListeningState(ListeningPhase.STARTING))
        worker = Worker().also { it.start() }
        return START_NOT_STICKY
    }

    override fun onDestroy() {
        worker?.let {
            it.stopped = true
            it.join(2000)
        }
        worker = null
        wakeLock.release()
        wakeDog.monitor.update { ListeningState(error = it.error) }
        super.onDestroy()
    }

    /** The device's settings changed, which can be the language of the device or of this app. */
    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        if (worker != null) showLanguage()
    }

    private fun showLanguage() {
        notifications.createChannels()
        updateNotification()
    }

    private fun updateNotification() = getSystemService(NotificationManager::class.java)
        .notify(Notifications.LISTENING_ID, notifications.listening(shownWords))

    private fun fail(error: Throwable) {
        wakeDog.monitor.set(ListeningState(error = error.message ?: error.javaClass.simpleName))
        stopSelf()
    }

    /** One selected word, with what is needed to decide on its score. */
    private class Word(val manifest: ModelManifest, settings: WakeSettings) {
        val policy = DetectionPolicy(settings.triggerFrames, settings.cooldownMs)
        private val recent = FloatArray(1000 / WakeWordEngine.CHUNK_MS)
        private var index = 0

        fun score(now: Float): WordScore {
            recent[index] = now
            index = (index + 1) % recent.size
            return WordScore(now, recent.max())
        }
    }

    private inner class Worker : Thread("wakedog-listening") {
        @Volatile
        var stopped = false
        private val models = wakeDog.models
        private val settings = wakeDog.settings.settings
        private val monitor = wakeDog.monitor

        override fun run() {
            Process.setThreadPriority(Process.THREAD_PRIORITY_AUDIO)
            try {
                wakeDog.audioSource(this@ListeningService).use { source ->
                    while (!stopped) listenWithCurrentWords(source)
                }
            } catch (e: Exception) {
                if (stopped) return
                Log.e(TAG, "Listening stopped", e)
                main.post { fail(e) }
            }
        }

        private fun enabledWords(): List<ModelManifest> {
            val current = settings.value
            return models.words.value.filter { current.word(it.id)?.enabled == true }
        }

        /** Returns when the user changes which words are enabled, so the engine is rebuilt. */
        private fun listenWithCurrentWords(source: AudioSource) {
            val manifests = enabledWords()
            if (manifests.isEmpty()) {
                stopped = true
                main.post { stopSelf() }
                return
            }
            val words = manifests.map { Word(it, settings.value) }
            main.post {
                if (!stopped) {
                    shownWords = manifests.joinToString { it.displayName }
                    updateNotification()
                }
            }
            WakeWordEngine(
                models.melspectrogramPath,
                models.embeddingPath,
                manifests.associate { it.id to models.wordPath(it.id) },
            ).use { engine ->
                val chunk = ShortArray(WakeWordEngine.CHUNK_SAMPLES)
                var chunks = 0L
                while (!stopped && enabledWords() == manifests) {
                    source.read(chunk)
                    val started = System.nanoTime()
                    val raw = engine.process(chunk)
                    val elapsedMs = (System.nanoTime() - started) / 1e6f
                    chunks++

                    val scores = words.associate { it.manifest.id to it.score(raw.getValue(it.manifest.id)) }
                    if (stopped) return
                    monitor.set(
                        ListeningState(
                            phase = ListeningPhase.LISTENING,
                            scores = scores,
                            level = loudness(chunk),
                            silenced = source.isSilenced,
                            processingMs = elapsedMs,
                            chunks = chunks,
                        ),
                    )
                    val nowMs = chunks * WakeWordEngine.CHUNK_MS
                    for (word in words) {
                        val id = word.manifest.id
                        val threshold = settings.value.word(id)?.threshold ?: word.manifest.recommendedThreshold
                        val score = raw.getValue(id)
                        if (word.policy.accept(score, threshold, nowMs)) {
                            notifications.showDetection(monitor.add(id, word.manifest.displayName, score))
                        }
                    }
                }
            }
        }
    }

    companion object {
        const val ACTION_STOP = "io.github.icodepoet.wakedog.STOP"
        private const val ACTION_LANGUAGE = "io.github.icodepoet.wakedog.LANGUAGE"
        private const val TAG = "ListeningService"

        /** Call while the app is visible and has the microphone permission. */
        fun start(context: Context) =
            ContextCompat.startForegroundService(context, Intent(context, ListeningService::class.java))

        fun stop(context: Context) {
            context.stopService(Intent(context, ListeningService::class.java))
        }

        /** Call while the app is visible, after the app itself changed the language. */
        fun showLanguage(context: Context) {
            if (context.wakeDog.monitor.state.value.phase == ListeningPhase.STOPPED) return
            context.startService(Intent(context, ListeningService::class.java).setAction(ACTION_LANGUAGE))
        }

        fun hasMicrophonePermission(context: Context): Boolean =
            ContextCompat.checkSelfPermission(context, Manifest.permission.RECORD_AUDIO) ==
                PackageManager.PERMISSION_GRANTED

        /** Maps -60..0 dB, roughly a quiet room to very loud, onto 0..1. */
        private fun loudness(chunk: ShortArray): Float {
            var sum = 0.0
            for (sample in chunk) sum += sample.toDouble() * sample
            val rms = sqrt(sum / chunk.size) / Short.MAX_VALUE
            if (rms <= 0.0) return 0f
            return ((20 * log10(rms) + 60) / 60).toFloat().coerceIn(0f, 1f)
        }
    }
}
