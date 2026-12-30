package io.github.icodepoet.wakedog.engine

import ai.onnxruntime.OnnxJavaType
import ai.onnxruntime.OnnxTensor
import ai.onnxruntime.OrtEnvironment
import ai.onnxruntime.OrtSession
import ai.onnxruntime.TensorInfo
import io.github.icodepoet.wakedog.InternalWakeDogApi
import io.github.icodepoet.wakedog.InvalidModelException
import java.io.Closeable
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.nio.FloatBuffer

/**
 * Streaming wake word detection with openWakeWord models.
 *
 * Audio goes in as 80 ms chunks and one 0..1 score per word comes out. The sessions are created
 * once and reused, and the two expensive steps (melspectrogram and embedding) run once per chunk
 * however many words are active.
 *
 * Not thread-safe: use one instance from one thread.
 */
@InternalWakeDogApi
class WakeWordEngine private constructor(words: Collection<Pair<String, () -> OrtSession>>) : Closeable {
    private val resources = ArrayDeque<AutoCloseable>()
    private val melspectrogram: OrtSession
    private val embedding: OrtSession
    private val wordModels: Map<String, WordModel>

    private val rawInput = directFloats(CHUNK_SAMPLES + RAW_CONTEXT)
    private val raw = FloatArray(CHUNK_SAMPLES + RAW_CONTEXT)
    private var rawCount = 0

    private val melInput = directFloats(MEL_FRAMES * MEL_BINS)
    private val mel = FloatArray(MEL_FRAMES * MEL_BINS)

    private val historyFrames: Int
    private val history: FloatArray
    private var historyCount = 0

    init {
        try {
            melspectrogram = openBuiltIn("melspectrogram.onnx").also(resources::add)
            embedding = openBuiltIn("embedding_model.onnx").also(resources::add)
            wordModels = words.associate { (id, open) -> id to WordModel(open).also(resources::add) }
        } catch (e: Throwable) {
            close()
            throw e
        }
        historyFrames = wordModels.values.maxOfOrNull { it.frames } ?: 1
        history = FloatArray(historyFrames * EMBEDDING_SIZE)
        reset()
    }

    /** [words] maps a word id to the path of its .onnx file. The two models that every word needs are built in. */
    constructor(words: Map<String, String>) : this(words.map { (id, path) -> id to { openSession(path) } })

    /** Forgets all audio heard so far. */
    fun reset() {
        rawCount = 0
        mel.fill(1f)
        historyCount = 0
    }

    /**
     * Feeds [CHUNK_SAMPLES] samples of 16 kHz mono audio and returns the score of each word.
     * A word scores 0 until enough audio has been heard to fill its input.
     */
    fun process(chunk: ShortArray): Map<String, Float> {
        require(chunk.size == CHUNK_SAMPLES) { "Expected $CHUNK_SAMPLES samples, got ${chunk.size}" }
        appendRaw(chunk)
        updateMelspectrogram()
        updateEmbedding()
        return wordModels.mapValues { (_, model) ->
            if (historyCount < model.frames) 0f
            else model.score(history, (historyFrames - model.frames) * EMBEDDING_SIZE)
        }
    }

    private fun appendRaw(chunk: ShortArray) {
        // Keep the last 30 ms of the previous chunk, since each melspectrogram frame looks back.
        val keep = minOf(rawCount, RAW_CONTEXT)
        raw.copyInto(raw, 0, rawCount - keep, rawCount)
        // The model expects 16-bit sample values as floats, not values scaled to -1..1.
        for (i in chunk.indices) raw[keep + i] = chunk[i].toFloat()
        rawCount = keep + chunk.size
    }

    private fun updateMelspectrogram() {
        rawInput.clear()
        rawInput.put(raw, 0, rawCount).flip()
        run(melspectrogram, rawInput, longArrayOf(1, rawCount.toLong())) { output ->
            val size = output.remaining()
            check(size % MEL_BINS == 0 && size <= mel.size) { "Unexpected melspectrogram size: $size" }
            mel.copyInto(mel, 0, size, mel.size)
            for (i in mel.size - size until mel.size) mel[i] = output.get() / 10f + 2f
        }
    }

    private fun updateEmbedding() {
        melInput.clear()
        melInput.put(mel).flip()
        run(embedding, melInput, longArrayOf(1, MEL_FRAMES.toLong(), MEL_BINS.toLong(), 1)) { output ->
            check(output.remaining() == EMBEDDING_SIZE) { "Unexpected embedding size: ${output.remaining()}" }
            history.copyInto(history, 0, EMBEDDING_SIZE, history.size)
            output.get(history, history.size - EMBEDDING_SIZE, EMBEDDING_SIZE)
        }
        if (historyCount < historyFrames) historyCount++
    }

    override fun close() {
        while (resources.isNotEmpty()) resources.removeLast().close()
    }

    companion object {
        const val SAMPLE_RATE = 16_000
        const val CHUNK_SAMPLES = 1_280
        const val CHUNK_MS = 80
        internal const val EMBEDDING_SIZE = 96
        private const val RAW_CONTEXT = 480
        private const val MEL_FRAMES = 76
        private const val MEL_BINS = 32

        /** Like the constructor, but with the contents of the .onnx files. */
        fun ofModels(words: Map<String, ByteArray>) =
            WakeWordEngine(words.map { (id, model) -> id to { openSession(model) } })

        /**
         * Opens [path], checks that it is a word model this engine can run, and runs it once.
         * @throws InvalidModelException with a readable reason when it is not.
         */
        fun validateWordModel(path: String) {
            WordModel { openSession(path) }.use { model ->
                val score = try {
                    model.score(FloatArray(model.frames * EMBEDDING_SIZE), 0)
                } catch (e: Exception) {
                    throw InvalidModelException("The model could not be run: ${e.message}", e)
                }
                if (score.isNaN() || score < 0f || score > 1f) {
                    throw InvalidModelException("The model's output is $score, not a score from 0 to 1")
                }
            }
        }
    }
}

/** A per-word model: the latest [frames] embeddings in, one score out. */
private class WordModel(open: () -> OrtSession) : AutoCloseable {
    private val session = try {
        open()
    } catch (e: Exception) {
        throw InvalidModelException("Not a readable ONNX model: ${e.message}", e)
    }
    val frames: Int
    private val input: FloatBuffer
    private val shape: LongArray

    init {
        try {
            frames = readFrames()
        } catch (e: Exception) {
            session.close()
            throw e
        }
        input = directFloats(frames * WakeWordEngine.EMBEDDING_SIZE)
        shape = longArrayOf(1, frames.toLong(), WakeWordEngine.EMBEDDING_SIZE.toLong())
    }

    private fun readFrames(): Int {
        val inputs = session.inputInfo.values.map { it.info }
        val info = inputs.singleOrNull() as? TensorInfo
            ?: throw InvalidModelException("Expected one tensor input, found ${inputs.size} inputs")
        val dims = info.shape
        val ok = info.type == OnnxJavaType.FLOAT && dims.size == 3 && dims[0] in setOf(-1L, 1L) &&
            dims[1] in 1..MAX_FRAMES && dims[2] == WakeWordEngine.EMBEDDING_SIZE.toLong()
        if (!ok) {
            throw InvalidModelException(
                "Expected float input [1, frames, ${WakeWordEngine.EMBEDDING_SIZE}], " +
                    "found ${info.type} ${dims.contentToString()}",
            )
        }
        return dims[1].toInt()
    }

    fun score(history: FloatArray, offset: Int): Float {
        input.clear()
        input.put(history, offset, frames * WakeWordEngine.EMBEDDING_SIZE).flip()
        var score = 0f
        run(session, input, shape) { output ->
            if (output.remaining() != 1) {
                throw InvalidModelException("Expected one output score, found ${output.remaining()}")
            }
            score = output.get()
        }
        return score
    }

    override fun close() = session.close()

    private companion object {
        /** About 20 seconds. A larger value means the file is not a wake word model. */
        const val MAX_FRAMES = 256L
    }
}

private fun openSession(path: String) = openSession { options -> createSession(path, options) }

private fun openSession(model: ByteArray) = openSession { options -> createSession(model, options) }

/** Opens one of the files in spec/models/. The full path keeps working when an app's build renames classes. */
private fun openBuiltIn(name: String): OrtSession =
    openSession(WakeWordEngine::class.java.getResourceAsStream("/io/github/icodepoet/wakedog/engine/$name")!!.use { it.readBytes() })

private fun openSession(create: OrtEnvironment.(OrtSession.SessionOptions) -> OrtSession): OrtSession =
    OrtSession.SessionOptions().use { options ->
        // The models are small, so one thread is fast enough and saves battery.
        options.setIntraOpNumThreads(1)
        options.setInterOpNumThreads(1)
        OrtEnvironment.getEnvironment().create(options)
    }

private inline fun run(session: OrtSession, input: FloatBuffer, shape: LongArray, read: (FloatBuffer) -> Unit) {
    OnnxTensor.createTensor(OrtEnvironment.getEnvironment(), input, shape).use { tensor ->
        session.run(mapOf(session.inputNames.first() to tensor)).use { result ->
            val output = result[0] as? OnnxTensor
                ?: throw InvalidModelException("Expected a tensor output")
            read(output.floatBuffer ?: throw InvalidModelException("Expected a float output"))
        }
    }
}

private fun directFloats(size: Int): FloatBuffer =
    ByteBuffer.allocateDirect(size * Float.SIZE_BYTES).order(ByteOrder.nativeOrder()).asFloatBuffer()
