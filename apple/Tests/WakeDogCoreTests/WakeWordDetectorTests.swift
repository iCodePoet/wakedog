import AVFAudio
import WakeDogCore
import XCTest

/// Uses the library like another app would, without anything internal.
final class WakeWordDetectorTests: XCTestCase {
    private var word: WakeWord!

    override func setUpWithError() throws {
        try TestFiles.requireModels()
        word = WakeWord(try TestFiles.word("hey_jarvis"), name: "hey jarvis")
    }

    func testHearsTheWordOnceHoweverTheAudioIsCut() throws {
        let samples = try TestFiles.samples("hey_jarvis_synth.wav")
        for size in [160, 1280, 5000, samples.count] {
            let detector = try WakeWordDetector(word)
            XCTAssertEqual(detector.scores, [:])
            var heard: [WakeWordDetection] = []
            for start in stride(from: 0, to: samples.count, by: size) {
                heard += try detector.process(Array(samples[start ..< min(start + size, samples.count)]))
            }
            XCTAssertEqual(heard.map(\.word), ["hey jarvis"], "in pieces of \(size)")
            XCTAssertGreaterThan(try XCTUnwrap(heard.first).score, 0.5)
            XCTAssertEqual(Array(detector.scores.keys), ["hey jarvis"])
        }
    }

    func testHearsNothingInOtherSpeechOrWithAStricterThreshold() throws {
        XCTAssertEqual(try WakeWordDetector(word).process(TestFiles.samples("weather_synth.wav")), [])
        word.threshold = 0.999
        XCTAssertEqual(try WakeWordDetector(word).process(TestFiles.samples("hey_jarvis_synth.wav")), [])
    }

    func testReadsAudioFiles() throws {
        let file = try AVAudioFile(forReading: TestFiles.spec.appendingPathComponent("testdata/hey_jarvis_synth.wav"))
        let buffer = try XCTUnwrap(AVAudioPCMBuffer(pcmFormat: file.processingFormat, frameCapacity: AVAudioFrameCount(file.length)))
        try file.read(into: buffer)
        XCTAssertEqual(try WakeWordDetector(word).process(buffer).map(\.word), ["hey jarvis"])
    }

    func testResetStartsOver() throws {
        let samples = try TestFiles.samples("hey_jarvis_synth.wav")
        let detector = try WakeWordDetector(word)
        let first = try detector.process(samples)
        detector.reset()
        XCTAssertEqual(detector.scores, [:])
        XCTAssertEqual(try detector.process(samples), first)
    }

    func testSaysWhatIsWrong() throws {
        let missing = WakeWord(URL(fileURLWithPath: "/nowhere/my_word.onnx"))
        XCTAssertEqual(missing.name, "my_word")
        XCTAssertThrowsError(try WakeWordDetector(missing)) {
            XCTAssertTrue($0 is InvalidModelError)
            XCTAssertFalse($0.localizedDescription.isEmpty)
        }
    }
}
