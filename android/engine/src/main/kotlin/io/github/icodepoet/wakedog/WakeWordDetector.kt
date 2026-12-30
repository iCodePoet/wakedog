package io.github.icodepoet.wakedog

import io.github.icodepoet.wakedog.engine.DetectionPolicy
import io.github.icodepoet.wakedog.engine.WakeWordEngine
import java.io.Closeable

/**
 * Finds wake words in audio that you already have, such as a recording or a call.
 * To listen to the microphone on Android, use `WakeWordListener` from the `wakedog` library.
 *
 * Loading the models takes a moment. Not thread-safe: use one instance from one thread at a time.
 *
 * @throws InvalidModelException when a model cannot be used. The message says why.
 */
class WakeWordDetector(words: Collection<WakeWord>) : Closeable {
    constructor(vararg words: WakeWord) : this(words.asList())

    init {
        require(words.isNotEmpty()) { "There has to be at least one word" }
        require(words.distinctBy(WakeWord::name).size == words.size) { "Every word needs a different name" }
    }

    private val thresholds = words.associate { it.name to it.threshold }
    private val engine = WakeWordEngine.ofModels(words.associate { it.name to it.model })
    private var policies = newPolicies()
    private val pending = ShortArray(WakeWordEngine.CHUNK_SAMPLES)
    private var pendingCount = 0
    private var chunks = 0L

    /**
     * The latest score of every word, from 0 to 1, by name. It changes every 80 ms of audio and is empty before the first.
     * Show it while you look for a good threshold.
     */
    @Volatile
    var scores: Map<String, Float> = emptyMap()
        private set

    private fun newPolicies() = thresholds.mapValues { DetectionPolicy(triggerFrames = 1, COOLDOWN_MS) }

    /**
     * Continues with the next [count] samples of 16 kHz mono audio, starting at [offset]. Any number is fine.
     * Returns the words that were heard in them, which usually are none.
     */
    @JvmOverloads
    fun process(samples: ShortArray, offset: Int = 0, count: Int = samples.size - offset): List<WakeWordDetection> {
        if (offset < 0 || count < 0 || count > samples.size - offset) {
            throw IndexOutOfBoundsException("offset $offset, count $count, size ${samples.size}")
        }
        val heard = mutableListOf<WakeWordDetection>()
        var position = offset
        while (position < offset + count) {
            val length = minOf(offset + count - position, pending.size - pendingCount)
            samples.copyInto(pending, pendingCount, position, position + length)
            position += length
            pendingCount += length
            if (pendingCount < pending.size) break
            pendingCount = 0

            val latest = engine.process(pending)
            val nowMs = chunks++ * WakeWordEngine.CHUNK_MS
            for ((name, score) in latest) {
                if (policies.getValue(name).accept(score, thresholds.getValue(name), nowMs)) {
                    heard += WakeWordDetection(name, score)
                }
            }
            scores = latest
        }
        return heard
    }

    /** Forgets the audio so far. Call it before audio that does not follow it, such as another recording. */
    fun reset() {
        pendingCount = 0
        chunks = 0
        policies = newPolicies()
        engine.reset()
    }

    override fun close() = engine.close()

    companion object {
        /** The audio has to have this many samples per second. */
        const val SAMPLE_RATE = 16_000

        /** A word that was just heard is ignored for this long, because one spoken word scores high several times. */
        private const val COOLDOWN_MS = 2000L
    }
}
