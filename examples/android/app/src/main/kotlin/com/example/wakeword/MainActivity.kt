package com.example.wakeword

import android.Manifest.permission.RECORD_AUDIO
import android.app.Activity
import android.content.pm.PackageManager.PERMISSION_GRANTED
import android.os.Bundle
import android.widget.TextView
import io.github.icodepoet.wakedog.WakeWord
import io.github.icodepoet.wakedog.WakeWordListener
import io.github.icodepoet.wakedog.fromAsset

/** Listens while it is on screen. */
class MainActivity : Activity() {
    private lateinit var listener: WakeWordListener

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val text = TextView(this)
        text.fitsSystemWindows = true
        setContentView(text)

        // Put your word model in app/src/main/assets.
        listener = WakeWordListener(this, WakeWord.fromAsset(this, "my_word.onnx")) { detection ->
            // Your code goes here.
            text.append("Heard ${detection.word} (${detection.score})\n")
        }
        listener.onStateChange = { text.append("$it\n") }
    }

    override fun onStart() {
        super.onStart()
        if (checkSelfPermission(RECORD_AUDIO) == PERMISSION_GRANTED) {
            listener.start()
        } else {
            requestPermissions(arrayOf(RECORD_AUDIO), 0)
        }
    }

    override fun onRequestPermissionsResult(requestCode: Int, permissions: Array<out String>, grantResults: IntArray) {
        super.onRequestPermissionsResult(requestCode, permissions, grantResults)
        if (grantResults.firstOrNull() == PERMISSION_GRANTED) listener.start()
    }

    override fun onStop() {
        super.onStop()
        listener.stop()
    }

    override fun onDestroy() {
        super.onDestroy()
        listener.close()
    }
}
