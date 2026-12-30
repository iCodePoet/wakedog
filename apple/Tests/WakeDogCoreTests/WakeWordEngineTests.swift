import Foundation
import XCTest
@testable import WakeDogCore
@testable import WakeDogUI

/// Runs the real models. Get them with scripts/fetch-models.sh; without them these are skipped.
final class WakeWordEngineTests: XCTestCase {
    private struct Golden: Decodable {
        let chunkSamples: Int
        let scores: [String: [Float]]
    }

    override func setUpWithError() throws { try TestFiles.requireModels() }

    private func scores(_ engine: WakeWordEngine, _ samples: [Int16]) throws -> [[String: Float]] {
        try stride(from: 0, through: samples.count - WakeWordEngine.chunkSamples, by: WakeWordEngine.chunkSamples).map {
            try engine.process(samples[$0 ..< $0 + WakeWordEngine.chunkSamples])
        }
    }

    func testScoresMatchThePythonReference() throws {
        let file = TestFiles.spec.appendingPathComponent("testdata/golden_scores.json")
        let golden = try JSONDecoder().decode(Golden.self, from: Data(contentsOf: file))
        XCTAssertEqual(golden.chunkSamples, WakeWordEngine.chunkSamples)
        XCTAssertFalse(golden.scores.isEmpty)
        let engine = try TestFiles.engine("hey_jarvis")
        for (wav, expected) in golden.scores {
            engine.reset()
            let actual = try scores(engine, TestFiles.samples(wav)).map { try XCTUnwrap($0["hey_jarvis"]) }
            XCTAssertEqual(actual.count, expected.count)
            for (i, (a, e)) in zip(actual, expected).enumerated() {
                XCTAssertEqual(a, e, accuracy: 0.001, "\(wav) chunk \(i)")
            }
        }
    }

    func testWordsShareOneEngineWithoutChangingEachOther() throws {
        let samples = try TestFiles.samples("hey_jarvis_synth.wav")
        let alone = try scores(TestFiles.engine("hey_jarvis"), samples).map { $0["hey_jarvis"] }
        let together = try scores(TestFiles.engine("alexa", "hey_jarvis", "hey_mycroft", "hey_rhasspy"), samples)
        XCTAssertEqual(together.map { $0["hey_jarvis"] }, alone)
        XCTAssertLessThan(try XCTUnwrap(together.compactMap { $0["alexa"] }.max()), 0.5)
    }

    func testBuiltInModelsAreTheSharedOnes() throws {
        for name in ["melspectrogram", "embedding_model"] {
            let shared = TestFiles.spec.appendingPathComponent("models/\(name).onnx")
            XCTAssertEqual(try Data(contentsOf: WakeWordEngine.builtIn(name)), try Data(contentsOf: shared), name)
        }
    }

    func testCatalogWordModelsAreValid() throws {
        for word in try TestFiles.catalog().words {
            XCTAssertNoThrow(try WakeWordEngine.validateWordModel(at: TestFiles.word(word.id)), word.id)
        }
    }

    func testOtherFilesAreRejected() throws {
        let text = FileManager.default.temporaryDirectory.appendingPathComponent("\(UUID().uuidString).onnx")
        try Data("hello".utf8).write(to: text)
        defer { try? FileManager.default.removeItem(at: text) }
        for file in [text, try WakeWordEngine.builtIn("embedding_model")] {
            XCTAssertThrowsError(try WakeWordEngine.validateWordModel(at: file)) { XCTAssertTrue($0 is InvalidModelError) }
        }
    }

    func testListenerDetectsTheWordOnceWhateverTheBufferSize() throws {
        let word = try XCTUnwrap(TestFiles.catalog().words.first { $0.id == "hey_jarvis" })
        for (wav, expected) in [("hey_jarvis_synth.wav", 1), ("weather_synth.wav", 0)] {
            let samples = try TestFiles.samples(wav)
            for size in [160, 1280, 5000] {
                let listener = WordListener(engine: try TestFiles.engine("hey_jarvis"), words: [word], settings: WakeSettings())
                var chunks = 0
                var detections = 0
                for start in stride(from: 0, to: samples.count, by: size) {
                    try listener.feed(Array(samples[start ..< min(start + size, samples.count)])) {
                        chunks += 1
                        detections += $0.detected.count
                    }
                }
                XCTAssertEqual(chunks, samples.count / WakeWordEngine.chunkSamples)
                XCTAssertEqual(detections, expected, "\(wav) in buffers of \(size)")
            }
        }
    }

    func testThresholdChangesApplyWhileListening() throws {
        let word = try XCTUnwrap(TestFiles.catalog().words.first { $0.id == "hey_jarvis" })
        let listener = WordListener(engine: try TestFiles.engine("hey_jarvis"), words: [word], settings: WakeSettings())
        listener.settings.set(WordSetting(modelId: word.id, threshold: 0.999))
        try listener.feed(TestFiles.samples("hey_jarvis_synth.wav")) { XCTAssertTrue($0.detected.isEmpty) }
    }
}
