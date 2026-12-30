package io.github.icodepoet.wakedog.spec

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.File

class SpecTest {
    private val specDir = File(System.getProperty("wakedog.spec"))

    @Test
    fun catalogIsValidAndEveryFileCanBeVerified() {
        val catalog = Spec.parseCatalog(specDir.resolve("catalog.json").readText())
        assertEquals("hey_jarvis", catalog.words.first().id)
        val files = catalog.words.map { it.file } + catalog.common.files.map { it.file }
        files.forEach {
            assertTrue(it.name, it.sha256.matches(Regex("[0-9a-f]{64}")))
            assertTrue(it.name, it.url!!.startsWith("https://"))
        }
    }

    @Test
    fun settingsSurviveARoundTrip() {
        val settings = WakeSettings().with(WordSetting("a", threshold = 0.7f)).with(WordSetting("b", enabled = false))
        assertEquals(settings, Spec.parseSettings(Spec.json.encodeToString(WakeSettings.serializer(), settings)))
        assertNull(settings.without("a").word("a"))
    }

    @Test
    fun unsafeIdsAndNewerVersionsAreRejected() {
        fun manifest(id: String, version: Int) =
            """{"schemaVersion":$version,"id":"$id","displayName":"x","file":{"name":"x","sha256":"","sizeBytes":1}}"""
        assertEquals("ok_1", Spec.parseManifest(manifest("ok_1", 1)).id)
        assertThrows(IllegalArgumentException::class.java) { Spec.parseManifest(manifest("../x", 1)) }
        assertThrows(IllegalArgumentException::class.java) { Spec.parseManifest(manifest("x", 2)) }
    }

    @Test
    fun idsComeFromFileNames() {
        assertEquals("hey_claude_v2", Spec.idFromFileName("Hey-Claude v2.onnx", emptySet()))
        assertEquals("model", Spec.idFromFileName("헤이클로드.onnx", emptySet()))
        assertEquals("model_3", Spec.idFromFileName("헤이.onnx", setOf("model", "model_2")))
    }
}
