package io.github.icodepoet.wakedog.engine

import io.github.icodepoet.wakedog.spec.CommonModels
import io.github.icodepoet.wakedog.spec.Spec
import kotlinx.serialization.Serializable
import kotlinx.serialization.json.Json
import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Before
import org.junit.Test
import java.io.File
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** Runs the real models. Get them with scripts/fetch-models.sh; without them these are skipped. */
class WakeWordEngineTest {
    private val specDir = File(System.getProperty("wakedog.spec"))
    private val modelsDir = File(System.getProperty("wakedog.models"))
    private val catalog = Spec.parseCatalog(specDir.resolve("catalog.json").readText())
    private val golden = Json.decodeFromString<Golden>(specDir.resolve("testdata/golden_scores.json").readText())

    @Serializable
    private data class Golden(val model: String, val chunkSamples: Int, val scores: Map<String, List<Float>>)

    @Before
    fun requireModels() {
        val present = modelsDir.resolve(golden.model).exists()
        if (System.getenv("CI") != null) assertTrue("Models are missing in $modelsDir", present)
        assumeTrue("Run scripts/fetch-models.sh first", present)
    }

    private fun path(name: String) = modelsDir.resolve(name).path

    private fun engine(vararg ids: String) = WakeWordEngine(
        path(catalog.common.file(CommonModels.MELSPECTROGRAM).name),
        path(catalog.common.file(CommonModels.EMBEDDING).name),
        ids.associateWith { id -> path(catalog.words.first { it.id == id }.file.name) },
    )

    private fun chunks(wav: String): List<ShortArray> {
        val bytes = specDir.resolve("testdata/$wav").readBytes()
        val samples = ByteBuffer.wrap(bytes, 44, bytes.size - 44).order(ByteOrder.LITTLE_ENDIAN).asShortBuffer()
        return List(samples.remaining() / golden.chunkSamples) {
            ShortArray(golden.chunkSamples).also(samples::get)
        }
    }

    @Test
    fun scoresMatchThePythonReference() = engine("hey_jarvis").use { engine ->
        for ((wav, expected) in golden.scores) {
            engine.reset()
            val actual = chunks(wav).map { engine.process(it).getValue("hey_jarvis") }
            assertEquals(expected.size, actual.size)
            expected.zip(actual).forEachIndexed { i, (e, a) -> assertEquals("$wav chunk $i", e, a, 0.001f) }
        }
    }

    @Test
    fun wordsShareOneEngineWithoutChangingEachOther() {
        val audio = chunks("hey_jarvis_synth.wav")
        val alone = engine("hey_jarvis").use { e -> audio.map { e.process(it).getValue("hey_jarvis") } }
        engine("alexa", "hey_jarvis", "hey_mycroft", "hey_rhasspy").use { e ->
            val together = audio.map(e::process)
            assertEquals(alone, together.map { it.getValue("hey_jarvis") })
            assertTrue(together.maxOf { it.getValue("alexa") } < 0.5f)
        }
    }

    @Test
    fun catalogWordModelsAreValid() =
        catalog.words.forEach { WakeWordEngine.validateWordModel(path(it.file.name)) }

    @Test
    fun otherFilesAreRejected() {
        val text = File.createTempFile("not-a-model", ".onnx").apply { writeText("hello"); deleteOnExit() }
        assertThrows(InvalidModelException::class.java) { WakeWordEngine.validateWordModel(text.path) }
        assertThrows(InvalidModelException::class.java) {
            WakeWordEngine.validateWordModel(path("embedding_model.onnx"))
        }
    }
}
