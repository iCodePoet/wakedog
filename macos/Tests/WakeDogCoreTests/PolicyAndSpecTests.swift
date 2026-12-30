import Foundation
import XCTest
@testable import WakeDogCore

final class DetectionPolicyTests: XCTestCase {
    private func detections(_ policy: DetectionPolicy, _ scores: Float...) -> [Int] {
        var policy = policy
        return scores.indices.filter { policy.accept(score: scores[$0], threshold: 0.5, nowMs: $0 * 80) }
    }

    func testOneSpokenWordIsOneDetection() {
        XCTAssertEqual(detections(DetectionPolicy(triggerFrames: 1, cooldownMs: 2000), 0.1, 0.6, 0.9, 0.9, 0.2), [1])
    }

    func testDetectsAgainAfterTheCooldown() {
        XCTAssertEqual(detections(DetectionPolicy(triggerFrames: 1, cooldownMs: 160), 0.9, 0.9, 0.9, 0.9), [0, 2])
    }

    func testASingleSpikeIsIgnoredWhenMoreFramesAreRequired() {
        XCTAssertEqual(detections(DetectionPolicy(triggerFrames: 2, cooldownMs: 2000), 0.9, 0.1, 0.9, 0.9), [3])
    }
}

final class SpecTests: XCTestCase {
    func testReadsTheSharedCatalog() throws {
        let catalog = try TestFiles.catalog()
        XCTAssertEqual(Set(catalog.common.files.map(\.role)), [.melspectrogram, .embedding])
        XCTAssertTrue(catalog.words.contains { $0.id == "hey_jarvis" })
        XCTAssertTrue(catalog.words.allSatisfy { $0.license?.nonCommercial == true })
    }

    func testFillsInMissingFieldsAndIgnoresUnknownOnes() throws {
        let settings = try Spec.parseSettings(Data(#"{"schemaVersion":1,"words":[{"modelId":"a"}],"later":true}"#.utf8))
        XCTAssertEqual(settings.words, [WordSetting(modelId: "a", enabled: true, threshold: 0.5)])
        XCTAssertEqual(settings.triggerFrames, 1)
        XCTAssertEqual(settings.cooldownMs, 2000)
    }

    func testSettingsSurviveSaving() throws {
        var settings = WakeSettings()
        settings.set(WordSetting(modelId: "a", enabled: false, threshold: 0.35))
        XCTAssertEqual(try Spec.parseSettings(Spec.encode(settings)), settings)
    }

    func testRejectsUnknownVersionsAndUnsafeIds() {
        XCTAssertThrowsError(try Spec.parseSettings(Data(#"{"schemaVersion":2}"#.utf8)))
        for (version, id) in [(1, "../evil"), (2, "fine"), (1, "Upper"), (1, "")] {
            let json = """
            {"schemaVersion":\(version),"id":"\(id)","displayName":"x","pipeline":"openwakeword-v1",
             "file":{"name":"x.onnx","sha256":"","sizeBytes":1}}
            """
            XCTAssertThrowsError(try Spec.parseManifest(Data(json.utf8)), id)
        }
    }

    func testIdsFromFileNames() {
        XCTAssertEqual(Spec.idFromFileName("Hey-Claude v2.onnx", taken: []), "hey_claude_v2")
        XCTAssertEqual(Spec.idFromFileName("헤이 클로드.onnx", taken: []), "model")
        XCTAssertEqual(Spec.idFromFileName("alexa.ONNX", taken: ["alexa", "alexa_2"]), "alexa_3")
    }

    func testLoudness() {
        XCTAssertEqual(loudness([0, 0, 0]), 0)
        XCTAssertEqual(loudness([Int16.max, -Int16.max]), 1, accuracy: 0.001)
        XCTAssertEqual(loudness([33, -33]), 0, accuracy: 0.01)
    }
}

final class ModelStoreTests: XCTestCase {
    private var directory: URL!
    private var store: ModelStore!

    override func setUpWithError() throws {
        directory = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        store = try ModelStore(directory: directory, catalog: TestFiles.catalog())
    }

    override func tearDownWithError() throws { try FileManager.default.removeItem(at: directory) }

    func testImportsListsAndDeletesAWord() throws {
        try TestFiles.requireModels()
        let source = directory.appendingPathComponent("Hey_Jarvis.onnx")
        try FileManager.default.copyItem(at: TestFiles.word("hey_jarvis"), to: source)

        let word = try store.importWord(from: source)
        XCTAssertEqual(word.id, "hey_jarvis_2", "The catalog's id stays free for the download")
        XCTAssertEqual(word.displayName, "Hey Jarvis")
        XCTAssertEqual(word.file.sha256, try TestFiles.catalog().words.first { $0.id == "hey_jarvis" }?.file.sha256)
        XCTAssertEqual(store.words(), [word])
        XCTAssertNoThrow(try WakeWordEngine.validateWordModel(at: store.wordModel(word.id)))

        try store.delete(word.id)
        XCTAssertEqual(store.words(), [])
    }

    func testAFailedImportLeavesNothingBehind() throws {
        let source = directory.appendingPathComponent("notes.onnx")
        try Data("hello".utf8).write(to: source)
        XCTAssertThrowsError(try store.importWord(from: source))
        let left = try FileManager.default.contentsOfDirectory(atPath: directory.appendingPathComponent("models/words").path)
        XCTAssertEqual(left, [])
    }

    func testSettingsFile() throws {
        XCTAssertEqual(store.loadSettings(), WakeSettings())
        var settings = WakeSettings()
        settings.set(WordSetting(modelId: "hey_jarvis", threshold: 0.4))
        try store.save(settings)
        XCTAssertEqual(store.loadSettings(), settings)
    }
}
