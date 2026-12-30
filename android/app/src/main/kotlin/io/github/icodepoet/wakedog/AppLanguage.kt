package io.github.icodepoet.wakedog

import android.app.Activity
import android.app.LocaleManager
import android.content.Context
import android.content.res.Configuration
import android.os.Build
import android.os.LocaleList
import androidx.core.content.edit
import io.github.icodepoet.wakedog.listen.ListeningService
import org.xmlpull.v1.XmlPullParser
import java.util.Locale

/**
 * The language of the app's texts: the device's, or the one that the user chose.
 *
 * Android 13 and later keep the choice, apply it, and offer it in the system settings too. On older
 * versions the app has to do that itself, so everything that reads a text without a screen uses [wrap].
 */
object AppLanguage {
    private const val KEY = "language"

    private fun prefs(context: Context) = context.getSharedPreferences("app", Context.MODE_PRIVATE)

    /** The languages in res/xml/locales_config.xml, such as "ko". */
    fun all(context: Context): List<String> = buildList {
        context.resources.getXml(R.xml.locales_config).use { xml ->
            while (xml.next() != XmlPullParser.END_DOCUMENT) {
                if (xml.eventType == XmlPullParser.START_TAG && xml.name == "locale") {
                    add(xml.getAttributeValue("http://schemas.android.com/apk/res/android", "name"))
                }
            }
        }
    }

    /** One of [all], or null for the device's language. */
    fun choice(context: Context): String? {
        val tag = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            val locales = context.getSystemService(LocaleManager::class.java).applicationLocales
            if (locales.isEmpty) null else locales[0].toLanguageTag()
        } else {
            prefs(context).getString(KEY, null)
        } ?: return null
        val all = all(context)
        // The system settings can add a region, as in "en-US".
        return all.find { it == tag } ?: all.find { it == Locale.forLanguageTag(tag).language }
    }

    /** Changes every text at once. The [activity] starts again to show them, and listening goes on. */
    fun choose(activity: Activity, language: String?) {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
            activity.getSystemService(LocaleManager::class.java).applicationLocales =
                if (language == null) LocaleList.getEmptyLocaleList() else LocaleList.forLanguageTags(language)
        } else {
            prefs(activity).edit { if (language == null) remove(KEY) else putString(KEY, language) }
            ListeningService.showLanguage(activity)
            activity.recreate()
        }
    }

    /** What the app has to change in a context by itself, or null when there is nothing. */
    fun configuration(context: Context): Configuration? {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) return null
        val language = choice(context) ?: return null
        return Configuration().apply { setLocales(LocaleList.forLanguageTags(language)) }
    }

    /** A context whose texts are in the right language. Get a new one each time, because the language can change. */
    fun wrap(context: Context): Context = configuration(context)?.let(context::createConfigurationContext) ?: context

    /** What a language calls itself. */
    fun name(language: String): String = Locale.forLanguageTag(language).let { it.getDisplayName(it) }
}
