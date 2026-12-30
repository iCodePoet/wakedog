import AVFoundation
import Combine
@_exported import WakeDogCore
import WakeDogMicrophone

/// Listens to the microphone and tells you when it hears one of your words.
///
/// Your app needs a text for `NSMicrophoneUsageDescription` in its Info.plist. The first `start()` asks the user for
/// the permission. A sandboxed Mac app also needs the audio input entitlement.
///
/// On iPhone and iPad, start it while your app is on screen. It continues in the background only if your app has the
/// background mode "Audio". It uses the shared audio session with the category `playAndRecord`, mixed with other apps.
@MainActor
public final class WakeWordListener: ObservableObject {
    public enum State: Sendable {
        case stopped
        /// It asks for the permission or opens the microphone.
        case starting
        case listening
        /// There is no microphone, or something else uses it. It continues by itself once that is over.
        case waitingForMicrophone
        /// It stopped because the user does not allow your app to use the microphone.
        case microphoneDenied
        /// It stopped because of `error`.
        case failed
    }

    @Published public private(set) var state = State.stopped

    /// Why `state` is `failed`, and otherwise nil.
    public private(set) var error: Error?

    /// The latest score of every word, from 0 to 1, by name. It changes every 80 ms and is empty while it does not listen.
    /// Show it while you look for a good threshold.
    public private(set) var scores: [String: Float] = [:]

    private let detector: WakeWordDetector
    private let system: MicrophoneSystem
    private let askForPermission: @Sendable () async -> Bool
    private let onDetection: (WakeWordDetection) -> Void
    private var worker: Worker?
    /// Counts the calls of `start()` and `stop()`, to ignore what still arrives from before them.
    private var round = 0

    /// Loads the models, which takes a moment. Every word needs a different name.
    /// Throws `InvalidModelError` when a model cannot be used.
    public convenience init(_ words: [WakeWord], onDetection: @escaping (WakeWordDetection) -> Void) throws {
        try self.init(
            words, system: .device, askForPermission: { await AVCaptureDevice.requestAccess(for: .audio) },
            onDetection: onDetection
        )
    }

    /// Loads the models, which takes a moment. Every word needs a different name.
    /// Throws `InvalidModelError` when a model cannot be used.
    public convenience init(_ words: WakeWord..., onDetection: @escaping (WakeWordDetection) -> Void) throws {
        try self.init(words, onDetection: onDetection)
    }

    init(
        _ words: [WakeWord], system: MicrophoneSystem, askForPermission: @escaping @Sendable () async -> Bool,
        onDetection: @escaping (WakeWordDetection) -> Void
    ) throws {
        detector = try WakeWordDetector(words)
        self.system = system
        self.askForPermission = askForPermission
        self.onDetection = onDetection
    }

    deinit { worker?.stop() }

    /// Opens the microphone and returns right away. Does nothing when it is already listening.
    public func start() {
        guard worker == nil else { return }
        round += 1
        let round = round
        let worker = Worker(detector: detector, system: system) { [weak self] message in
            guard let self, self.round == round else { return }
            handle(message)
        }
        self.worker = worker
        error = nil
        state = .starting
        Task { [weak self, askForPermission] in
            // Answers right away if the user decided before.
            let isAllowed = await askForPermission()
            guard let self, self.round == round else { return }
            if isAllowed { worker.start() } else { end(.microphoneDenied) }
        }
    }

    /// Lets go of the microphone, so that when this returns, you can record with it, for example to hear what the user
    /// says after the word. Nothing is reported any more until `start()`.
    public func stop() { end(.stopped) }

    private func end(_ newState: State) {
        round += 1
        worker?.stop()
        worker = nil
        scores = [:]
        if state != newState { state = newState }
    }

    private func handle(_ message: Worker.Message) {
        switch message {
        case .state(let new):
            if state != new { state = new }
        case .scores(let new):
            scores = new
        case .heard(let detection):
            onDetection(detection)
        case .failed(let error):
            self.error = error
            end(.failed)
        }
    }
}

/// What happens away from the main thread between `start()` and `stop()`.
private final class Worker: @unchecked Sendable {
    enum Message: Sendable {
        case state(WakeWordListener.State)
        case scores([String: Float])
        case heard(WakeWordDetection)
        case failed(Error)
    }

    private let detector: WakeWordDetector
    private let onMessage: @MainActor (Message) -> Void
    private let system: MicrophoneSystem
    /// Only used on its queue, like the detector.
    private var microphone: MicrophoneLoop?

    init(detector: WakeWordDetector, system: MicrophoneSystem, onMessage: @escaping @MainActor (Message) -> Void) {
        self.detector = detector
        self.system = system
        self.onMessage = onMessage
    }

    func start() {
        MicrophoneLoop.queue.async { [self] in
            microphone = MicrophoneLoop(system: system) { [weak self] in self?.handle($0) }
            microphone?.start()
        }
    }

    /// Waits until the microphone is closed.
    func stop() {
        MicrophoneLoop.queue.sync {
            microphone?.stop()
            microphone = nil
        }
    }

    private func handle(_ event: MicrophoneLoop.Event) {
        switch event {
        case .opened:
            detector.reset()
            send(.state(.listening))
        case .waiting:
            send(.state(.waitingForMicrophone))
        case .heard(let samples):
            do {
                let heard = try detector.process(samples)
                send(.scores(detector.scores))
                heard.forEach { send(.heard($0)) }
            } catch {
                send(.failed(error))
            }
        }
    }

    private func send(_ message: Message) {
        DispatchQueue.main.async { [self] in MainActor.assumeIsolated { onMessage(message) } }
    }
}
