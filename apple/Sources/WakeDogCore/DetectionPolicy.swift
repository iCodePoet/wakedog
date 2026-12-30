/// Turns a stream of scores for one word into separate detections. One spoken word stays above the
/// threshold for several chunks, so after a detection the word is ignored for `cooldownMs`.
package struct DetectionPolicy {
    private let triggerFrames: Int
    private let cooldownMs: Int
    private var above = 0
    private var quietUntilMs = Int.min

    package init(triggerFrames: Int, cooldownMs: Int) {
        self.triggerFrames = max(1, triggerFrames)
        self.cooldownMs = max(0, cooldownMs)
    }

    /// `nowMs` is the position in the audio stream or any other clock that never goes back.
    package mutating func accept(score: Float, threshold: Double, nowMs: Int) -> Bool {
        above = Double(score) >= threshold ? above + 1 : 0
        guard above >= triggerFrames, nowMs >= quietUntilMs else { return false }
        above = 0
        quietUntilMs = nowMs + cooldownMs
        return true
    }
}
