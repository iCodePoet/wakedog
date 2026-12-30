import Foundation
import XCTest
@testable import WakeDogCore

/// The shared reference files in spec/ and the models from scripts/fetch-models.sh.
enum TestFiles {
    static let repository = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
    static let spec = repository.appendingPathComponent("spec")
    static let models = ProcessInfo.processInfo.environment["WAKEDOG_MODELS_DIR"].map { URL(fileURLWithPath: $0) }
        ?? repository.appendingPathComponent(".models")

    static func catalog() throws -> Catalog {
        try Spec.parseCatalog(Data(contentsOf: spec.appendingPathComponent("catalog.json")))
    }

    static func samples(_ wav: String) throws -> [Int16] {
        let data = try Data(contentsOf: spec.appendingPathComponent("testdata/\(wav)")).dropFirst(44)
        return stride(from: data.startIndex, to: data.endIndex - 1, by: 2).map {
            Int16(bitPattern: UInt16(data[$0]) | UInt16(data[$0 + 1]) << 8)
        }
    }

    /// Skips the test when the models are missing, except in CI, where that is an error.
    static func requireModels() throws {
        let present = FileManager.default.fileExists(atPath: models.appendingPathComponent("melspectrogram.onnx").path)
        if ProcessInfo.processInfo.environment["CI"] != nil { XCTAssertTrue(present, "Models are missing in \(models.path)") }
        try XCTSkipUnless(present, "Run scripts/fetch-models.sh first")
    }

    static func word(_ id: String) throws -> URL {
        models.appendingPathComponent(try XCTUnwrap(catalog().words.first { $0.id == id }).file.name)
    }

    static func engine(_ ids: String...) throws -> WakeWordEngine {
        try WakeWordEngine(
            melspectrogram: models.appendingPathComponent("melspectrogram.onnx"),
            embedding: models.appendingPathComponent("embedding_model.onnx"),
            words: Dictionary(uniqueKeysWithValues: ids.map { ($0, try word($0)) })
        )
    }
}
