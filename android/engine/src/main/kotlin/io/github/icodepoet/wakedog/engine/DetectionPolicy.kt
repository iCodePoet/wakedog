package io.github.icodepoet.wakedog.engine

import io.github.icodepoet.wakedog.InternalWakeDogApi

/**
 * Turns a stream of scores for one word into separate detections. One spoken word stays above the
 * threshold for several chunks, so after a detection the word is ignored for [cooldownMs].
 */
@InternalWakeDogApi
class DetectionPolicy(private val triggerFrames: Int, private val cooldownMs: Long) {
    private var above = 0
    private var quietUntilMs = Long.MIN_VALUE

    init {
        require(triggerFrames >= 1) { "triggerFrames must be at least 1" }
        require(cooldownMs >= 0) { "cooldownMs must not be negative" }
    }

    /** [nowMs] is the position in the audio stream or any other clock that never goes back. */
    fun accept(score: Float, threshold: Float, nowMs: Long): Boolean {
        above = if (score >= threshold) above + 1 else 0
        if (above < triggerFrames || nowMs < quietUntilMs) return false
        above = 0
        quietUntilMs = nowMs + cooldownMs
        return true
    }
}
