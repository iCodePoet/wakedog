package io.github.icodepoet.wakedog.engine

import org.junit.Assert.assertEquals
import org.junit.Test

class DetectionPolicyTest {
    private fun detections(policy: DetectionPolicy, vararg scores: Float) =
        scores.indices.filter { policy.accept(scores[it], threshold = 0.5f, nowMs = it * 80L) }

    @Test
    fun oneSpokenWordIsOneDetection() =
        assertEquals(listOf(1), detections(DetectionPolicy(1, 2000), 0.1f, 0.6f, 0.9f, 0.9f, 0.2f))

    @Test
    fun detectsAgainAfterTheCooldown() =
        assertEquals(listOf(0, 2), detections(DetectionPolicy(1, 160), 0.9f, 0.9f, 0.9f, 0.9f))

    @Test
    fun aSingleSpikeIsIgnoredWhenMoreFramesAreRequired() =
        assertEquals(listOf(3), detections(DetectionPolicy(2, 2000), 0.9f, 0.1f, 0.9f, 0.9f))
}
