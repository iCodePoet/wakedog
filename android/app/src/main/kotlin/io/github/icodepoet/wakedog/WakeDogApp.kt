package io.github.icodepoet.wakedog

import android.app.Application
import android.content.Context
import android.system.Os
import io.github.icodepoet.wakedog.data.ModelStore
import io.github.icodepoet.wakedog.data.SettingsStore
import io.github.icodepoet.wakedog.listen.AudioSource
import io.github.icodepoet.wakedog.listen.ListeningMonitor
import io.github.icodepoet.wakedog.listen.MicrophoneSource

class WakeDogApp : Application() {
    override fun attachBaseContext(base: Context) {
        super.attachBaseContext(base)
        // ONNX Runtime sends usage data to Microsoft by default. It reads this when it first loads.
        // https://github.com/microsoft/onnxruntime/blob/main/docs/Privacy.md
        Os.setenv("ORT_DISABLE_TELEMETRY", "1", true)
    }

    val models by lazy { ModelStore(this) }
    val settings by lazy { SettingsStore(this) }
    val monitor = ListeningMonitor()

    /** Tests replace this to play a recording instead of using the microphone. */
    var audioSource: (Context) -> AudioSource = ::MicrophoneSource
}

val Context.wakeDog: WakeDogApp get() = applicationContext as WakeDogApp
