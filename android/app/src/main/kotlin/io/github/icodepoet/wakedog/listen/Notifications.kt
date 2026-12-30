package io.github.icodepoet.wakedog.listen

import android.Manifest
import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.media.AudioAttributes
import android.os.Build
import android.os.VibrationAttributes
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import androidx.core.app.NotificationCompat
import androidx.core.app.NotificationManagerCompat
import androidx.core.content.ContextCompat
import io.github.icodepoet.wakedog.AppLanguage
import io.github.icodepoet.wakedog.R
import io.github.icodepoet.wakedog.ui.MainActivity

class Notifications(private val context: Context) {
    private val texts: Context get() = AppLanguage.wrap(context)

    init {
        createChannels()
    }

    /** Android shows the names of the channels in its settings. Doing this again only changes the names. */
    fun createChannels() {
        val texts = texts
        val manager = context.getSystemService(NotificationManager::class.java)
        manager.createNotificationChannel(
            NotificationChannel(LISTENING, texts.getString(R.string.channel_listening), NotificationManager.IMPORTANCE_LOW),
        )
        manager.createNotificationChannel(
            NotificationChannel(DETECTED, texts.getString(R.string.channel_detected), NotificationManager.IMPORTANCE_HIGH)
                // vibrate() below does it, so that it also works without the notification permission.
                .apply {
                    enableVibration(false)
                    setSound(null, null)
                },
        )
    }

    /** @param words What it listens for, or null while it starts. */
    fun listening(words: String?): Notification = NotificationCompat.Builder(context, LISTENING)
        .setSmallIcon(R.drawable.ic_notification)
        .setContentTitle(texts.getString(R.string.notification_listening))
        .setContentText(words ?: texts.getString(R.string.phase_starting))
        .setOngoing(true)
        .setSilent(true)
        .setForegroundServiceBehavior(NotificationCompat.FOREGROUND_SERVICE_IMMEDIATE)
        .setContentIntent(openApp())
        .addAction(0, texts.getString(R.string.stop), stopService())
        .build()

    fun showDetection(detection: Detection) {
        vibrate()
        val allowed = Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
            ContextCompat.checkSelfPermission(context, Manifest.permission.POST_NOTIFICATIONS) ==
            PackageManager.PERMISSION_GRANTED
        if (!allowed) return
        val texts = texts
        val notification = NotificationCompat.Builder(context, DETECTED)
            .setSmallIcon(R.drawable.ic_notification)
            .setContentTitle(texts.getString(R.string.notification_detected, detection.displayName))
            .setContentText(texts.getString(R.string.notification_score, detection.score))
            .setWhen(detection.timeMillis)
            .setShowWhen(true)
            .setPriority(NotificationCompat.PRIORITY_HIGH)
            .setAutoCancel(true)
            .setContentIntent(openApp())
            .build()
        NotificationManagerCompat.from(context).notify(DETECTED_ID, notification)
    }

    private fun vibrate() {
        val vibrator = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            context.getSystemService(VibratorManager::class.java).defaultVibrator
        } else {
            @Suppress("DEPRECATION")
            context.getSystemService(Context.VIBRATOR_SERVICE) as Vibrator
        }
        val effect = VibrationEffect.createWaveform(longArrayOf(0, 120, 80, 120), -1)
        // Background vibration is only allowed when it is marked as a notification or similar.
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            vibrator.vibrate(effect, VibrationAttributes.createForUsage(VibrationAttributes.USAGE_NOTIFICATION))
        } else {
            @Suppress("DEPRECATION")
            vibrator.vibrate(
                effect,
                AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_NOTIFICATION).build(),
            )
        }
    }

    private fun openApp(): PendingIntent = PendingIntent.getActivity(
        context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE,
    )

    private fun stopService(): PendingIntent = PendingIntent.getService(
        context, 0,
        Intent(context, ListeningService::class.java).setAction(ListeningService.ACTION_STOP),
        PendingIntent.FLAG_IMMUTABLE,
    )

    companion object {
        const val LISTENING_ID = 1
        const val DETECTED_ID = 2
        private const val LISTENING = "listening"
        private const val DETECTED = "detected"
    }
}
