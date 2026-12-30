import Foundation
import WakeDogCore

public struct WordScore: Equatable, Sendable {
    public var now: Float
    /// Highest score of about the last second, because one word only peaks for a moment.
    public var recentPeak: Float
}

/// What was heard in one 80 ms chunk of audio.
public struct ChunkResult: Sendable {
    public var scores: [String: WordScore]
    /// Ids of the words that were detected in this chunk, with their scores.
    public var detected: [(id: String, score: Float)]
    /// Loudness from 0 to 1.
    public var level: Float
    public var processingMs: Double
}

/// Cuts incoming audio into chunks, scores them and decides which words were detected.
/// Not thread-safe: use one instance from one queue.
public final class WordListener {
    private struct Word {
        var policy: DetectionPolicy
        var recommendedThreshold: Double
        var recent = [Float](repeating: 0, count: 1000 / WakeWordEngine.chunkMilliseconds)
    }

    /// Changes to thresholds apply from the next chunk. The set of words is fixed.
    public var settings: WakeSettings

    private let engine: WakeWordEngine
    private var words: [String: Word]
    private var pending: [Int16] = []
    private var chunks = 0

    public init(engine: WakeWordEngine, words: [ModelManifest], settings: WakeSettings) {
        self.engine = engine
        self.settings = settings
        self.words = Dictionary(uniqueKeysWithValues: words.map {
            ($0.id, Word(
                policy: DetectionPolicy(triggerFrames: settings.triggerFrames, cooldownMs: settings.cooldownMs),
                recommendedThreshold: $0.recommendedThreshold
            ))
        })
    }

    /// Call after a gap in the audio, so that sound from before and after it is not joined.
    public func resetAudio() {
        pending.removeAll()
        engine.reset()
    }

    /// Takes any number of 16 kHz mono samples and calls `onChunk` for every full chunk.
    public func feed(_ samples: [Int16], onChunk: (ChunkResult) -> Void) throws {
        pending.append(contentsOf: samples)
        var start = 0
        while pending.count - start >= WakeWordEngine.chunkSamples {
            let chunk = pending[start ..< start + WakeWordEngine.chunkSamples]
            start += WakeWordEngine.chunkSamples
            onChunk(try process(chunk))
        }
        pending.removeFirst(start)
    }

    private func process(_ chunk: ArraySlice<Int16>) throws -> ChunkResult {
        let started = DispatchTime.now().uptimeNanoseconds
        let raw = try engine.process(chunk)
        let elapsed = Double(DispatchTime.now().uptimeNanoseconds - started) / 1e6

        let nowMs = chunks * WakeWordEngine.chunkMilliseconds
        var result = ChunkResult(scores: [:], detected: [], level: loudness(chunk), processingMs: elapsed)
        for (id, score) in raw {
            guard var word = words[id] else { continue }
            word.recent[chunks % word.recent.count] = score
            let threshold = settings.word(id)?.threshold ?? word.recommendedThreshold
            if word.policy.accept(score: score, threshold: threshold, nowMs: nowMs) {
                result.detected.append((id, score))
            }
            result.scores[id] = WordScore(now: score, recentPeak: word.recent.max() ?? score)
            words[id] = word
        }
        chunks += 1
        return result
    }
}

/// Maps -60..0 dB, roughly a quiet room to very loud, onto 0..1.
func loudness(_ chunk: ArraySlice<Int16>) -> Float {
    guard !chunk.isEmpty else { return 0 }
    let power = chunk.reduce(0.0) { $0 + Double($1) * Double($1) } / Double(chunk.count)
    let rms = power.squareRoot() / Double(Int16.max)
    guard rms > 0 else { return 0 }
    return Float(min(1, max(0, (20 * log10(rms) + 60) / 60)))
}
