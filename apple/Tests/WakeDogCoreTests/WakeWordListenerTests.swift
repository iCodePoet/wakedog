import XCTest
@testable import WakeDog
@testable import WakeDogMicrophone

/// Runs the real models. A recording takes the place of the microphone.
@MainActor
final class WakeWordListenerTests: XCTestCase {
    private var heard: [WakeWordDetection] = []
    private var states: [WakeWordListener.State] = []
    private var observation: Any?
    private let microphones = FakeMicrophones()

    private func listener(isAllowed: Bool = true, onDetection: @escaping () -> Void = {}) throws -> WakeWordListener {
        try TestFiles.requireModels()
        microphones.samples = try TestFiles.samples("hey_jarvis_synth.wav")
        let word = WakeWord(try TestFiles.word("hey_jarvis"), name: "hey jarvis")
        let listener = try WakeWordListener([word], system: microphones.system, askForPermission: { isAllowed }) { [self] in
            XCTAssertTrue(Thread.isMainThread)
            heard.append($0)
            onDetection()
        }
        observation = listener.$state.dropFirst().sink { [self] in states.append($0) }
        return listener
    }

    private func wait(for what: String, _ condition: () -> Bool) async throws {
        for _ in 0 ..< 1500 where !condition() { try await Task.sleep(for: .milliseconds(20)) }
        XCTAssertTrue(condition(), "\(what). States: \(states)")
    }

    func testHearsAWordUntilItIsStopped() async throws {
        let listener = try listener()
        listener.start()
        listener.start()
        try await wait(for: "a detection") { !heard.isEmpty }
        XCTAssertEqual(heard.first?.word, "hey jarvis")
        XCTAssertEqual(states, [.starting, .listening])
        XCTAssertEqual(Array(listener.scores.keys), ["hey jarvis"])

        listener.stop()
        XCTAssertEqual(microphones.open, 0, "The microphone is free")
        XCTAssertEqual(microphones.opened, 1)
        XCTAssertEqual(listener.scores, [:])
        let count = heard.count
        try await Task.sleep(for: .seconds(2))
        XCTAssertEqual(heard.count, count)
        XCTAssertEqual(states, [.starting, .listening, .stopped])
    }

    func testCanStopAndStartInsideTheCallback() async throws {
        var openAfterStop: [Int] = []
        var again: () -> Void = {}
        let listener = try listener { again() }
        again = { [microphones] in
            listener.stop()
            openAfterStop.append(microphones.open)
            listener.start()
        }
        listener.start()
        try await wait(for: "two rounds") { openAfterStop.count >= 2 }
        listener.stop()
        again = {}
        XCTAssertTrue(openAfterStop.allSatisfy { $0 == 0 })
    }

    func testWaitsForAMicrophoneThatIsInUse() async throws {
        microphones.isFree = false
        let listener = try listener()
        listener.start()
        try await wait(for: "it waits") { states.last == .waitingForMicrophone }
        microphones.isFree = true
        try await wait(for: "it listens") { states.last == .listening }
        listener.stop()
    }

    func testNeedsThePermission() async throws {
        let listener = try listener(isAllowed: false)
        listener.start()
        try await wait(for: "the answer") { states.last == .microphoneDenied }
        XCTAssertEqual(microphones.opened, 0)
    }

    func testStopBeforeTheAnswerAboutThePermission() async throws {
        let listener = try listener()
        listener.start()
        listener.stop()
        try await Task.sleep(for: .seconds(1))
        XCTAssertEqual(microphones.opened, 0)
        XCTAssertEqual(states, [.starting, .stopped])
    }

    func testLetsGoOfTheMicrophoneWhenNobodyKeepsIt() async throws {
        var listener: WakeWordListener? = try listener()
        listener?.start()
        try await wait(for: "it listens") { states.last == .listening }
        listener = nil
        try await wait(for: "the microphone is free") { microphones.open == 0 }
    }
}

/// Microphones that play a recording again and again, at four times the normal speed.
private final class FakeMicrophones: @unchecked Sendable {
    private struct InUse: Error {}

    private final class Fake: Microphone {
        let deviceName = "Recording"
        let needsReopening = false
        private let timer: DispatchSourceTimer
        private let onClose: () -> Void

        init(queue: DispatchQueue, samples: [Int16], onSamples: @escaping @Sendable ([Int16]) -> Void, onClose: @escaping () -> Void) {
            self.onClose = onClose
            timer = DispatchSource.makeTimerSource(queue: queue)
            timer.schedule(deadline: .now(), repeating: 0.02)
            var position = 0
            timer.setEventHandler {
                let end = min(position + 1280, samples.count)
                onSamples(Array(samples[position ..< end]))
                position = end == samples.count ? 0 : end
            }
            timer.resume()
        }

        func close() {
            timer.cancel()
            onClose()
        }
    }

    private let lock = NSLock()
    private var counts = (open: 0, opened: 0)
    private var free = true
    var samples: [Int16] = []

    var open: Int { lock.withLock { counts.open } }
    var opened: Int { lock.withLock { counts.opened } }
    var isFree: Bool {
        get { lock.withLock { free } }
        set { lock.withLock { free = newValue } }
    }

    var system: MicrophoneSystem {
        MicrophoneSystem { [self] queue, onSamples in
            guard isFree else { throw InUse() }
            lock.withLock {
                counts.open += 1
                counts.opened += 1
            }
            return Fake(queue: queue, samples: samples, onSamples: onSamples) { [self] in lock.withLock { counts.open -= 1 } }
        }
    }
}
