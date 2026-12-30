#if canImport(AVFAudio)
import AVFAudio
#endif

/// Finds wake words in audio that you already have, such as a recording or a call.
/// To listen to the microphone, use `WakeWordListener` from `WakeDog`.
///
/// Loading the models takes a moment. Not thread-safe: use one instance from one thread at a time.
public final class WakeWordDetector {
    /// The audio has to have this many samples per second.
    public static let sampleRate = WakeWordEngine.sampleRate

    /// A word that was just heard is ignored for this long, because one spoken word scores high several times.
    private static let cooldownMs = 2000

    /// The latest score of every word, from 0 to 1, by name. It changes every 80 ms of audio and is empty before the first.
    /// Show it while you look for a good threshold.
    public private(set) var scores: [String: Float] = [:]

    private let words: [WakeWord]
    private let engine: WakeWordEngine
    private var policies: [DetectionPolicy]
    private var pending: [Int16] = []
    private var chunks = 0
    #if canImport(AVFAudio)
    private var converter = SampleConverter()
    #endif

    /// Throws `InvalidModelError` when a model cannot be used. Every word needs a different name.
    public init(_ words: [WakeWord]) throws {
        precondition(!words.isEmpty, "There has to be at least one word")
        precondition(Set(words.map(\.name)).count == words.count, "Every word needs a different name")
        self.words = words
        engine = try WakeWordEngine(words: Dictionary(uniqueKeysWithValues: words.map { ($0.name, $0.model) }))
        policies = Self.newPolicies(words.count)
    }

    /// Throws `InvalidModelError` when a model cannot be used. Every word needs a different name.
    public convenience init(_ words: WakeWord...) throws { try self.init(words) }

    private static func newPolicies(_ count: Int) -> [DetectionPolicy] {
        Array(repeating: DetectionPolicy(triggerFrames: 1, cooldownMs: cooldownMs), count: count)
    }

    /// Continues with the next samples of 16 kHz mono audio and returns the words that were heard in them, which usually
    /// are none. Any number of samples is fine.
    public func process(_ samples: [Int16]) throws -> [WakeWordDetection] {
        var heard: [WakeWordDetection] = []
        var used = 0
        defer { pending.removeFirst(used) }
        pending.append(contentsOf: samples)
        while pending.count - used >= WakeWordEngine.chunkSamples {
            let chunk = pending[used ..< used + WakeWordEngine.chunkSamples]
            used += WakeWordEngine.chunkSamples
            scores = try engine.process(chunk)
            let nowMs = chunks * WakeWordEngine.chunkMilliseconds
            chunks += 1
            for (index, word) in words.enumerated() {
                let score = scores[word.name] ?? 0
                if policies[index].accept(score: score, threshold: word.threshold, nowMs: nowMs) {
                    heard.append(WakeWordDetection(word: word.name, score: score))
                }
            }
        }
        return heard
    }

    #if canImport(AVFAudio)
    /// Continues with the next audio in any format, for example from a tap on an `AVAudioEngine` or from an `AVAudioFile`.
    public func process(_ buffer: AVAudioPCMBuffer) throws -> [WakeWordDetection] {
        try process(converter.convert(buffer))
    }
    #endif

    /// Forgets the audio so far. Call it before audio that does not follow it, such as another recording.
    public func reset() {
        pending.removeAll()
        chunks = 0
        scores = [:]
        policies = Self.newPolicies(words.count)
        engine.reset()
        #if canImport(AVFAudio)
        converter = SampleConverter()
        #endif
    }
}
