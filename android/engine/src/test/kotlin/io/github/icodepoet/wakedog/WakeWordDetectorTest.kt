package io.github.icodepoet.wakedog

import org.junit.Assert.assertEquals
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Assume.assumeTrue
import org.junit.Before
import org.junit.Test
import java.io.File
import java.io.FileNotFoundException
import java.nio.ByteBuffer
import java.nio.ByteOrder

class WakeWordDetectorTest {
    private val modelsDir = File(System.getProperty("wakedog.models"))

    @Before
    fun requireModels() {
        val present = modelsDir.resolve("hey_jarvis_v0.1.onnx").exists()
        if (System.getenv("CI") != null) assertTrue("Models are missing in $modelsDir", present)
        assumeTrue("Run scripts/fetch-models.sh first", present)
    }

    private fun jarvis(threshold: Float = 0.5f) =
        WakeWord(modelsDir.resolve("hey_jarvis_v0.1.onnx"), threshold, "hey jarvis")

    private fun samples(wav: String): ShortArray {
        val bytes = File(System.getProperty("wakedog.spec"), "testdata/$wav").readBytes()
        val samples = ByteBuffer.wrap(bytes, 44, bytes.size - 44).order(ByteOrder.LITTLE_ENDIAN).asShortBuffer()
        return ShortArray(samples.remaining()).also(samples::get)
    }

    @Test
    fun hearsTheWordOnceHoweverTheAudioIsCut() {
        val audio = samples("hey_jarvis_synth.wav")
        for (packet in listOf(1, 480, 5000, audio.size)) {
            WakeWordDetector(jarvis()).use { detector ->
                assertTrue(detector.scores.isEmpty())
                val heard = audio.indices.step(packet)
                    .flatMap { detector.process(audio, it, minOf(packet, audio.size - it)) }
                assertEquals("cut into $packet", listOf("hey jarvis"), heard.map { it.word })
                assertTrue(heard.single().score in 0.5f..1f)
                assertEquals(setOf("hey jarvis"), detector.scores.keys)
            }
        }
    }

    @Test
    fun hearsNothingInOtherSpeechOrWithAStricterThreshold() {
        WakeWordDetector(jarvis()).use { assertTrue(it.process(samples("weather_synth.wav")).isEmpty()) }
        WakeWordDetector(jarvis(0.9999f)).use { assertTrue(it.process(samples("hey_jarvis_synth.wav")).isEmpty()) }
    }

    @Test
    fun resetStartsOver() = WakeWordDetector(jarvis()).use { detector ->
        val first = detector.process(samples("hey_jarvis_synth.wav")).single().score
        detector.reset()
        assertEquals(first, detector.process(samples("hey_jarvis_synth.wav")).single().score, 0f)
    }

    @Test
    fun saysWhatIsWrong() {
        assertThrows(IllegalArgumentException::class.java) { WakeWordDetector() }
        assertThrows(IllegalArgumentException::class.java) { WakeWordDetector(jarvis(), jarvis()) }
        assertThrows(IllegalArgumentException::class.java) { jarvis(threshold = 0f) }
        assertThrows(FileNotFoundException::class.java) { WakeWord(File("missing.onnx")) }
        assertThrows(InvalidModelException::class.java) { WakeWordDetector(WakeWord("broken", byteArrayOf(1, 2, 3))) }
        WakeWordDetector(jarvis()).use { detector ->
            assertThrows(IndexOutOfBoundsException::class.java) { detector.process(ShortArray(10), 5, 6) }
        }
    }
}
