package io.github.icodepoet.wakedog

import android.Manifest
import android.app.Notification
import android.app.NotificationManager
import android.content.pm.PackageManager
import android.content.res.Configuration
import android.graphics.Rect
import android.net.Uri
import android.os.Build
import android.os.ParcelFileDescriptor
import android.os.PowerManager
import android.os.SystemClock
import android.system.Os
import android.util.Log
import android.view.accessibility.AccessibilityNodeInfo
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
import io.github.icodepoet.wakedog.listen.Notifications
import io.github.icodepoet.wakedog.spec.WordSetting
import io.github.icodepoet.wakedog.ui.MainActivity
import kotlinx.coroutines.runBlocking
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Rule
import org.junit.Test
import org.junit.runner.RunWith
import java.io.IOException
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.Locale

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
        if (app.models.words.value.none { it.id == word.id }) retryNetwork { app.models.download(word) {} }
        app.settings.update { it.with(WordSetting(word.id)) }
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
    fun showsAndDownloadsSharedWords() {
        ActivityScenario.launch(MainActivity::class.java).use {
            SystemClock.sleep(2000)
            showSharedWords()
            scrollTo("Shared by")
            screenshot("3-shared")
        }
        val word = retryNetwork { app.models.sharedWords() }.first()
        retryNetwork { app.models.download(word) {} }
        assertTrue(app.models.words.value.any { it == word })
        runBlocking { app.models.delete(word.id) }
    }

    @Test
    fun changesTheLanguageWhileListening() {
        app.audioSource = { Recording("weather_synth.wav") }
        ActivityScenario.launch(MainActivity::class.java).use { scenario ->
            scenario.onActivity { ListeningService.start(it) }
            waitUntil("listening") { app.monitor.state.value.phase == ListeningPhase.LISTENING }

            // On Android 13 and later, downloadHeyJarvis() already chose English.
            val before = AppLanguage.choice(app)
            tap(before?.let(AppLanguage::name) ?: app.getString(R.string.language_device))
            waitUntil("the languages are listed") { find("한국어") != null }
            screenshot("4-languages")
            tap("한국어")
            waitUntil("the screen is in Korean") { find("언어 (Language)") != null }
            screenshot("5-korean")
            assertEquals("ko", AppLanguage.choice(app))
            waitUntil("the notification is in Korean") { listeningNotification() == "웨이크워드를 듣는 중" }
            assertEquals(ListeningPhase.LISTENING, app.monitor.state.value.phase)

            scenario.onActivity { AppLanguage.choose(it, null) }
            waitUntil("the screen is in the device's language") { find("언어 (Language)") == null && find("Language") != null }
            assertEquals(null, AppLanguage.choice(app))
            waitUntil("the notification is too") { listeningNotification() == "Listening for wake words" }
        }
    }

    private fun listeningNotification(): String? = app.getSystemService(NotificationManager::class.java)
        .activeNotifications.find { it.id == Notifications.LISTENING_ID }
        ?.notification?.extras?.getString(Notification.EXTRA_TITLE)

    private fun tap(text: String) {
        val bounds = scrollTo(text)
        shell("input tap ${bounds.centerX()} ${bounds.centerY()}")
    }

    @Test
    fun listsEveryTranslation() {
        fun start(language: Locale) =
            app.createConfigurationContext(Configuration().apply { setLocale(language) }).getString(R.string.start)
        val listed = AppLanguage.all(app).map { Locale.forLanguageTag(it).language }
        // Libraries bring many languages that the app itself is not translated to.
        for (tag in app.assets.locales) {
            val language = Locale.forLanguageTag(tag)
            if (start(language) != start(Locale.ENGLISH)) {
                assertTrue("$tag is missing in locales_config.xml", language.language in listed)
            }
        }
        for (tag in listed - "en") assertNotEquals(tag, start(Locale.ENGLISH), start(Locale.forLanguageTag(tag)))
    }

    private fun showSharedWords() {
        val button = app.getString(R.string.shared_show)
        repeat(NETWORK_TRIES) {
            val bounds = scrollTo(button)
            shell("input tap ${bounds.centerX()} ${bounds.centerY()}")
            SystemClock.sleep(1000)
            waitUntil("the list arrived") { find(app.getString(R.string.shared_loading)) == null }
            // If it failed, the button comes back, but not at the very same moment.
            SystemClock.sleep(1000)
            if (find(button) == null) return
            screenshot("no-list")
            SystemClock.sleep(NETWORK_PAUSE_MS)
        }
        throw AssertionError("The list of shared words did not arrive")
    }

    /** GitHub limits how often one address may download, and CI computers share theirs with many others. */
    private fun <T> retryNetwork(action: suspend () -> T): T {
        repeat(NETWORK_TRIES - 1) {
            try {
                return runBlocking { action() }
            } catch (e: IOException) {
                Log.w("ListeningTest", "Trying again", e)
                SystemClock.sleep(NETWORK_PAUSE_MS)
            }
        }
        return runBlocking { action() }
    }

    /** Scrolls down to this text and returns its place on the screen. */
    private fun scrollTo(text: String): Rect {
        val screen = app.resources.displayMetrics
        val middle = screen.widthPixels / 2
        var last = Rect()
        repeat(24) { turn ->
            closeErrorDialog()
            val bounds = Rect()
            find(text)?.getBoundsInScreen(bounds)
            // Not at the very bottom, where the system's navigation bar is, unless the page ends there.
            if (!bounds.isEmpty && (bounds.bottom < screen.heightPixels * 0.85 || bounds == last)) return bounds
            last = bounds
            // A swipe can carry the text past the screen, so look for it again on the way back up.
            val (from, to) = if (turn < 12) 7 to 4 else 4 to 7
            shell("input swipe $middle ${screen.heightPixels * from / 10} $middle ${screen.heightPixels * to / 10} 600")
            SystemClock.sleep(1000)
        }
        screenshot("not-found")
        val front = instrumentation.uiAutomation.rootInActiveWindow?.packageName
        throw AssertionError("There is no \"$text\" on the screen, which shows $front")
    }

    /** On a slow emulator, Android can say on top of the app that its home screen is not responding. */
    private fun closeErrorDialog() {
        if (find("responding") == null) return
        val bounds = Rect()
        find("Close app")?.getBoundsInScreen(bounds) ?: return
        shell("input tap ${bounds.centerX()} ${bounds.centerY()}")
        SystemClock.sleep(1000)
    }

    /** Compose does not support the system's own search by text, so this looks at every item on the screen. */
    private fun find(
        text: String, node: AccessibilityNodeInfo? = instrumentation.uiAutomation.rootInActiveWindow,
    ): AccessibilityNodeInfo? = when {
        node == null -> null
        node.text?.contains(text) == true -> node
        else -> (0 until node.childCount).firstNotNullOfOrNull { index -> node.getChild(index)?.let { find(text, it) } }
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

    private companion object {
        const val NETWORK_TRIES = 5
        const val NETWORK_PAUSE_MS = 20_000L
    }
}
