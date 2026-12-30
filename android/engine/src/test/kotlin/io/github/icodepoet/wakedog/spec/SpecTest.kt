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
    fun sharedListLeavesOutWhatItCannotUse() {
        fun entry(id: String, more: String = "", version: Int = 1, size: Long = 5, quality: String = GOOD) =
            """{"schemaVersion":$version,"id":"$id","displayName":"헤이 클로드",
                "file":{"name":"a.onnx","sha256":"00","sizeBytes":$size,"url":"https://example.com/a.onnx"},
                "license":{"id":"MIT","name":"MIT License"},"attribution":"Someone","quality":$quality$more}"""
        val words = Spec.parseSharedList(
            """{"schemaVersion":1,"later":true,"words":[
                ${entry("good_one", ""","later":1""")}, ${entry("good_one")}, ${entry("../bad")},
                ${entry("newer", version = 2)}, ${entry("huge", size = 999_999_999_999)}, ${entry("untested", quality = "null")},
                ${entry("bad_name", ""","contributor":"not a name" """)}, 7, null,
                ${entry("named", ""","contributor":"octo-cat" """)},
                ${entry("tried", quality = TRIED)}]}""",
        )
        assertEquals(listOf("good_one", "named", "tried"), words.map { it.id })
        assertEquals(Quality("good", 0.93f, 0.85f, 1, 3.1f), words[0].quality)
        assertEquals("octo-cat", words[1].contributor)
        assertEquals(RealVoices(2, 40, 35), words[2].quality?.realVoices)
        assertThrows(IllegalArgumentException::class.java) { Spec.parseSharedList("""{"schemaVersion":2,"words":[]}""") }
        assertThrows(IllegalArgumentException::class.java) { Spec.parseSharedList("<html>") }
    }

    private companion object {
        const val GOOD =
            """{"grade":"good","quiet":0.93,"noisy":0.85,"falseAlarms":1,"speechHours":3.1,"realVoices":null}"""
        const val TRIED = """{"grade":"unmeasured","quiet":null,"noisy":null,"falseAlarms":0,"speechHours":1.8,
            "realVoices":{"people":2,"said":40,"heard":35}}"""
    }

    @Test
    fun idsComeFromFileNames() {
        assertEquals("hey_claude_v2", Spec.idFromFileName("Hey-Claude v2.onnx", emptySet()))
        assertEquals("model", Spec.idFromFileName("헤이클로드.onnx", emptySet()))
        assertEquals("model_3", Spec.idFromFileName("헤이.onnx", setOf("model", "model_2")))
    }
}
