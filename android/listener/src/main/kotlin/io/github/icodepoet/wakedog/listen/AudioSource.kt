package io.github.icodepoet.wakedog.listen

import android.annotation.SuppressLint
import android.content.Context
import android.media.AudioFormat
import android.media.AudioManager
import android.media.AudioRecord
import android.media.AudioRecordingConfiguration
import android.media.MediaRecorder
import android.os.Build
import io.github.icodepoet.wakedog.InternalWakeDogApi
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import java.io.Closeable
import java.io.IOException

/** 16 kHz mono 16-bit audio. */
@InternalWakeDogApi
interface AudioSource : Closeable {
    /** Whether the system is giving us silence because something else is using the microphone. */
    val isSilenced: Boolean

    /** Blocks until [buffer] is full. */
    @Throws(IOException::class)
    fun read(buffer: ShortArray)
}

/** Check RECORD_AUDIO before you create this. */
@SuppressLint("MissingPermission")
@InternalWakeDogApi
class MicrophoneSource(context: Context) : AudioSource {
    private val record: AudioRecord
    private val audioManager = context.getSystemService(AudioManager::class.java)
    private var callback: AudioManager.AudioRecordingCallback? = null

    @Volatile
    override var isSilenced = false
        private set

    init {
        val channel = AudioFormat.CHANNEL_IN_MONO
        val encoding = AudioFormat.ENCODING_PCM_16BIT
        val minimum = AudioRecord.getMinBufferSize(WakeWordEngine.SAMPLE_RATE, channel, encoding)
        // About 640 ms of room, so that a short stall does not lose audio.
        val size = maxOf(minimum, WakeWordEngine.CHUNK_SAMPLES * Short.SIZE_BYTES * 8)
        record = AudioRecord(
            MediaRecorder.AudioSource.VOICE_RECOGNITION, WakeWordEngine.SAMPLE_RATE, channel, encoding, size,
        )
        try {
            if (record.state != AudioRecord.STATE_INITIALIZED) throw IOException("The microphone is not available")
            record.startRecording()
            if (record.recordingState != AudioRecord.RECORDSTATE_RECORDING) {
                throw IOException("The microphone did not start")
            }
        } catch (e: Exception) {
            record.release()
            throw e
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q) watchForSilencing()
    }

    @androidx.annotation.RequiresApi(Build.VERSION_CODES.Q)
    private fun watchForSilencing() {
        val session = record.audioSessionId
        val watcher = object : AudioManager.AudioRecordingCallback() {
            override fun onRecordingConfigChanged(configs: List<AudioRecordingConfiguration>) {
                isSilenced = configs.any { it.clientAudioSessionId == session && it.isClientSilenced }
            }
        }
        audioManager.registerAudioRecordingCallback(watcher, android.os.Handler(android.os.Looper.getMainLooper()))
        callback = watcher
    }

    override fun read(buffer: ShortArray) {
        var filled = 0
        while (filled < buffer.size) {
            val count = record.read(buffer, filled, buffer.size - filled)
            if (count <= 0) throw IOException("Reading the microphone failed ($count)")
            filled += count
        }
    }

    override fun close() {
        callback?.let(audioManager::unregisterAudioRecordingCallback)
        record.release()
    }
}
