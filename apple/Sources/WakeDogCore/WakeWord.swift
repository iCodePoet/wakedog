import Foundation

/// A word to listen for: an openWakeWord word model, and how sure WakeDog has to be that it was said.
public struct WakeWord: Sendable {
    /// What `WakeWordDetection.word` says.
    public var name: String
    /// The .onnx file.
    public var model: URL
    /// The score from 0 to 1 that counts as heard. Lower is more sensitive.
    public var threshold: Double

    /// The name is the file name without ".onnx", unless you choose one.
    public init(_ model: URL, threshold: Double = 0.5, name: String? = nil) {
        self.model = model
        self.threshold = threshold
        self.name = name ?? model.deletingPathExtension().lastPathComponent
    }
}

/// A word was heard.
public struct WakeWordDetection: Hashable, Sendable {
    /// The `WakeWord.name` of the word.
    public var word: String
    /// How sure WakeDog is, from 0 to 1.
    public var score: Float

    public init(word: String, score: Float) {
        self.word = word
        self.score = score
    }
}

/// The file is not a wake word model that WakeDog can run. The description says why.
public struct InvalidModelError: LocalizedError, Equatable {
    package let reason: String
    package init(_ reason: String) { self.reason = reason }
    public var errorDescription: String? { reason }
}
