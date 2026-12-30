package io.github.icodepoet.wakedog

import java.io.File

/**
 * A word to listen for: an openWakeWord word model, and how sure WakeDog has to be that it was said.
 *
 * On Android, `WakeWord.fromAsset(context, "my_word.onnx")` reads the model from your app's assets.
 */
class WakeWord @JvmOverloads constructor(
    /** What [WakeWordDetection.word] says. */
    val name: String,
    internal val model: ByteArray,
    /** The score from 0 to 1 that counts as heard. Lower is more sensitive. */
    val threshold: Float = DEFAULT_THRESHOLD,
) {
    /** Reads the .onnx [file] right away. */
    @JvmOverloads
    constructor(file: File, threshold: Float = DEFAULT_THRESHOLD, name: String = file.nameWithoutExtension) :
        this(name, file.readBytes(), threshold)

    init {
        require(name.isNotEmpty()) { "The word needs a name" }
        require(threshold > 0 && threshold <= 1) { "The threshold has to be above 0 and at most 1, not $threshold" }
    }

    companion object {
        const val DEFAULT_THRESHOLD = 0.5f
    }
}

/** A word was heard. [word] is its [WakeWord.name], and [score] says how sure WakeDog is, from 0 to 1. */
class WakeWordDetection(val word: String, val score: Float) {
    override fun toString() = "WakeWordDetection(word=$word, score=$score)"
}

/** The file is not a wake word model that WakeDog can run. The message says why. */
class InvalidModelException(message: String, cause: Throwable? = null) : Exception(message, cause)
