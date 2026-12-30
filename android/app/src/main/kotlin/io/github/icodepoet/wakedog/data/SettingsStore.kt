package io.github.icodepoet.wakedog.data

import android.content.Context
import android.util.Log
import androidx.core.content.edit
import io.github.icodepoet.wakedog.spec.Spec
import io.github.icodepoet.wakedog.spec.WakeSettings
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** Keeps the settings as the JSON document from spec/README.md, so other platforms can read it. */
class SettingsStore(context: Context) {
    private val prefs = context.getSharedPreferences("settings", Context.MODE_PRIVATE)
    private val _settings = MutableStateFlow(load())
    val settings: StateFlow<WakeSettings> = _settings.asStateFlow()

    private fun load(): WakeSettings {
        val text = prefs.getString(KEY, null) ?: return WakeSettings()
        return try {
            Spec.parseSettings(text)
        } catch (e: IllegalArgumentException) {
            Log.w("SettingsStore", "Ignoring unreadable settings", e)
            WakeSettings()
        }
    }

    @Synchronized
    fun update(change: (WakeSettings) -> WakeSettings) {
        val new = change(_settings.value)
        if (new == _settings.value) return
        _settings.value = new
        prefs.edit { putString(KEY, Spec.json.encodeToString(WakeSettings.serializer(), new)) }
    }

    private companion object {
        const val KEY = "wake_settings"
    }
}
