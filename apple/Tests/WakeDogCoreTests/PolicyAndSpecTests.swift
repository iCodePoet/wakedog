import Foundation
import XCTest
@testable import WakeDogCore
@testable import WakeDogUI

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

    func testSharedListLeavesOutWhatItCannotUse() throws {
        let good = #"{"grade":"good","quiet":0.93,"noisy":0.85,"falseAlarms":1,"speechHours":3.1,"realVoices":null}"#
        let tried = #"{"grade":"unmeasured","quiet":null,"noisy":null,"falseAlarms":0,"speechHours":1.8,"realVoices":{"people":2,"said":40,"heard":35}}"#
        func entry(_ id: String, version: Int = 1, size: Int = 5, quality: String? = nil, more: String = "") -> String {
            """
            {"schemaVersion":\(version),"id":"\(id)","displayName":"헤이 클로드","pipeline":"openwakeword-v1",
             "file":{"name":"a.onnx","sha256":"00","sizeBytes":\(size),"url":"https://example.com/a.onnx"},
             "license":{"id":"MIT","name":"MIT License"},"attribution":"Someone","quality":\(quality ?? good)\(more)}
            """
        }
        let entries = [
            entry("good_one", more: #","later":1"#), entry("good_one"), entry("../bad"), entry("newer", version: 2),
            entry("huge", size: 999_999_999_999), entry("untested", quality: "null"),
            entry("bad_name", more: #","contributor":"not a name""#), "7", "null",
            entry("named", more: #","contributor":"octo-cat""#), entry("tried", quality: tried),
        ]
        let words = try Spec.parseSharedList(Data(#"{"schemaVersion":1,"later":true,"words":[\#(entries.joined(separator: ","))]}"#.utf8))
        XCTAssertEqual(words.map(\.id), ["good_one", "named", "tried"])
        XCTAssertEqual(words[0].quality, Quality(grade: "good", quiet: 0.93, noisy: 0.85, falseAlarms: 1, speechHours: 3.1))
        XCTAssertEqual(words[1].contributor, "octo-cat")
        XCTAssertEqual(words[2].quality?.realVoices, Quality.RealVoices(people: 2, said: 40, heard: 35))
        XCTAssertEqual(try Spec.parseManifest(Spec.encode(words[0])), words[0])
        XCTAssertThrowsError(try Spec.parseSharedList(Data(#"{"schemaVersion":2,"words":[]}"#.utf8)))
        XCTAssertThrowsError(try Spec.parseSharedList(Data("<html>".utf8)))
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

    func testRemovesTheSharedModelsThatOldVersionsDownloaded() throws {
        let old = directory.appendingPathComponent("models/common")
        try FileManager.default.createDirectory(at: old, withIntermediateDirectories: true)
        try Data("old".utf8).write(to: old.appendingPathComponent("melspectrogram.onnx"))
        _ = try ModelStore(directory: directory, catalog: TestFiles.catalog())
        XCTAssertFalse(FileManager.default.fileExists(atPath: old.path))
    }

    func testAFailedImportLeavesNothingBehind() throws {
        let source = directory.appendingPathComponent("notes.onnx")
        try Data("hello".utf8).write(to: source)
        XCTAssertThrowsError(try store.importWord(from: source))
        let left = try FileManager.default.contentsOfDirectory(atPath: directory.appendingPathComponent("models/words").path)
        XCTAssertEqual(left, [])
    }

    func testDownloadsASharedWord() async throws {
        try TestFiles.requireModels()
        let words = try await retryNetwork { try await self.store.sharedWords() }
        let word = try XCTUnwrap(words.first)
        XCTAssertFalse(words.contains { $0.id == "hey_jarvis" })
        try await retryNetwork { try await self.store.download(word) }
        XCTAssertEqual(store.words(), [word])
    }

    /// GitHub limits how often one address may download, and CI computers share theirs with many others.
    private func retryNetwork<T>(_ action: () async throws -> T) async throws -> T {
        for _ in 0 ..< 4 {
            do { return try await action() } catch { try await Task.sleep(for: .seconds(20)) }
        }
        return try await action()
    }

    func testADownloadThatIsNotAWakeWordIsNotInstalled() async throws {
        try TestFiles.requireModels()
        // A real download with the right SHA-256, but it is another kind of model.
        var word = try XCTUnwrap(TestFiles.catalog().words.first)
        word.id = "not_a_word"
        word.file = ModelFile(
            name: "embedding_model.onnx",
            sha256: "70d164290c1d095d1d4ee149bc5e00543250a7316b59f31d056cff7bd3075c1f",
            sizeBytes: 1_326_578,
            url: "https://github.com/dscripka/openWakeWord/releases/download/v0.5.1/embedding_model.onnx"
        )
        do {
            try await store.download(word)
            XCTFail("It was installed")
        } catch is InvalidModelError {}
        XCTAssertEqual(store.words(), [])
    }

    func testSettingsFile() throws {
        XCTAssertEqual(store.loadSettings(), WakeSettings())
        var settings = WakeSettings()
        settings.set(WordSetting(modelId: "hey_jarvis", threshold: 0.4))
        try store.save(settings)
        XCTAssertEqual(store.loadSettings(), settings)
    }
}
