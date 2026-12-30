import Foundation

/// Streaming wake word detection with openWakeWord models.
///
/// Audio goes in as 80 ms chunks and one 0..1 score per word comes out. The sessions are created
/// once and reused, and the two expensive steps (melspectrogram and embedding) run once per chunk
/// however many words are active. The steps are described in spec/README.md.
///
/// Not thread-safe: use one instance from one queue.
package final class WakeWordEngine {
    package static let sampleRate = 16_000
    package static let chunkSamples = 1_280
    package static let chunkMilliseconds = 80

    static let embeddingSize = 96
    private static let rawContext = 480
    private static let melFrames = 76
    private static let melBins = 32

    private let melspectrogram: OnnxSession
    private let embedding: OnnxSession
    private let words: [String: WordModel]

    private var raw: [Float] = []
    private var mel: [Float]
    private var melOutput: [Float]
    /// The latest embeddings, oldest first, `historyFrames` at most.
    private var history: [Float]
    private var embeddingOutput = [Float](repeating: 0, count: embeddingSize)
    private let historyFrames: Int
    private var historyCount = 0

    /// `words` maps a word id to its .onnx file. The two models that every word needs are built in.
    package init(words: [String: URL]) throws {
        melspectrogram = try OnnxSession(Self.builtIn("melspectrogram"))
        embedding = try OnnxSession(Self.builtIn("embedding_model"))
        self.words = try words.mapValues(WordModel.init)
        historyFrames = self.words.values.map(\.frames).max() ?? 1
        history = [Float](repeating: 0, count: historyFrames * Self.embeddingSize)
        mel = [Float](repeating: 1, count: Self.melFrames * Self.melBins)
        melOutput = mel
        raw.reserveCapacity(Self.rawContext + Self.chunkSamples)
    }

    static func builtIn(_ name: String) throws -> URL {
        // Bundle.module does not look in the resources of an app that Xcode did not build, such as the Mac app.
        let bundle = Bundle.main.url(forResource: "WakeDogKit_WakeDogCore", withExtension: "bundle").flatMap(Bundle.init(url:)) ?? .module
        guard let file = bundle.url(forResource: name, withExtension: "onnx", subdirectory: "Models") else {
            throw InvalidModelError("\(name).onnx is missing")
        }
        return file
    }

    /// Forgets all audio heard so far.
    package func reset() {
        raw.removeAll(keepingCapacity: true)
        for i in mel.indices { mel[i] = 1 }
        historyCount = 0
    }

    /// Feeds `chunkSamples` samples of 16 kHz mono audio and returns the score of each word.
    /// A word scores 0 until enough audio has been heard to fill its input.
    package func process(_ chunk: ArraySlice<Int16>) throws -> [String: Float] {
        precondition(chunk.count == Self.chunkSamples, "Expected \(Self.chunkSamples) samples, got \(chunk.count)")
        // Keep the last 30 ms of the previous chunk, since each melspectrogram frame looks back.
        raw.removeFirst(max(0, raw.count - Self.rawContext))
        // The model expects 16-bit sample values as floats, not values scaled to -1..1.
        raw.append(contentsOf: chunk.lazy.map(Float.init))
        try updateMelspectrogram()
        try updateEmbedding()
        return try words.mapValues { model in
            historyCount < model.frames ? 0 : try model.score(history.suffix(model.frames * Self.embeddingSize))
        }
    }

    private func updateMelspectrogram() throws {
        let count = try raw.withUnsafeBufferPointer { input in
            try melOutput.withUnsafeMutableBufferPointer {
                try melspectrogram.run(input, shape: [1, Int64(input.count)], output: $0)
            }
        }
        guard count % Self.melBins == 0 else { throw InvalidModelError("Unexpected melspectrogram size: \(count)") }
        mel.removeFirst(count)
        mel.append(contentsOf: melOutput[..<count].lazy.map { $0 / 10 + 2 })
    }

    private func updateEmbedding() throws {
        let count = try mel.withUnsafeBufferPointer { input in
            try embeddingOutput.withUnsafeMutableBufferPointer {
                try embedding.run(input, shape: [1, Int64(Self.melFrames), Int64(Self.melBins), 1], output: $0)
            }
        }
        guard count == Self.embeddingSize else { throw InvalidModelError("Unexpected embedding size: \(count)") }
        history.removeFirst(count)
        history.append(contentsOf: embeddingOutput)
        historyCount = min(historyCount + 1, historyFrames)
    }

    /// Opens `url`, checks that it is a word model this engine can run, and runs it once.
    /// Throws `InvalidModelError` with a readable reason when it is not.
    package static func validateWordModel(at url: URL) throws {
        let model = try WordModel(url)
        let score = try model.score([Float](repeating: 0, count: model.frames * embeddingSize)[...])
        guard (0...1).contains(score) else {
            throw InvalidModelError("The model's output is \(score), not a score from 0 to 1")
        }
    }
}

/// A per-word model: the latest `frames` embeddings in, one score out.
private final class WordModel {
    /// About 20 seconds. A larger value means the file is not a wake word model.
    private static let maxFrames: ClosedRange<Int64> = 1...256

    let frames: Int
    private let session: OnnxSession

    init(_ url: URL) throws {
        session = try OnnxSession(url)
        let input = session.input
        guard input.input_count == 1 else {
            throw InvalidModelError("Expected one input, found \(input.input_count)")
        }
        let dims = withUnsafeBytes(of: input.dims) { Array($0.bindMemory(to: Int64.self).prefix(input.rank)) }
        guard input.is_float_tensor, dims.count == 3, dims[0] == 1 || dims[0] == -1,
              Self.maxFrames.contains(dims[1]), dims[2] == Int64(WakeWordEngine.embeddingSize)
        else {
            throw InvalidModelError(
                "Expected float input [1, frames, \(WakeWordEngine.embeddingSize)], found \(dims)"
            )
        }
        frames = Int(dims[1])
    }

    func score(_ embeddings: ArraySlice<Float>) throws -> Float {
        var score = [Float.nan]
        let count = try embeddings.withUnsafeBufferPointer { input in
            try score.withUnsafeMutableBufferPointer {
                try session.run(input, shape: [1, Int64(frames), Int64(WakeWordEngine.embeddingSize)], output: $0)
            }
        }
        guard count == 1 else { throw InvalidModelError("Expected one output score, found \(count)") }
        return score[0]
    }
}
