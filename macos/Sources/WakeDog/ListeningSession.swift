import Foundation
import WakeDogCore

/// Listens for a fixed set of words from `start()` until `stop()`.
///
/// Everything runs on one queue. When the microphone is unplugged, the default microphone changes
/// or audio stops arriving, for example after the Mac slept, the microphone is opened again.
final class ListeningSession: @unchecked Sendable {
    enum Event: Sendable {
        case listening(microphone: String)
        case waitingForMicrophone
        case heard(ChunkResult)
        case failed(String)
    }

    private static let checkInterval = 2.0
    private static let longestSilence: UInt64 = 3_000_000_000

    private let queue = DispatchQueue(label: "wakedog.listening", qos: .userInitiated)
    private let store: ModelStore
    private let words: [ModelManifest]
    private let onEvent: @MainActor @Sendable (Event) -> Void

    // Only used on `queue`.
    private var settings: WakeSettings
    private var listener: WordListener?
    private var microphone: Microphone?
    private var timer: DispatchSourceTimer?
    private var lastAudio: UInt64 = 0

    init(
        store: ModelStore, words: [ModelManifest], settings: WakeSettings,
        onEvent: @escaping @MainActor @Sendable (Event) -> Void
    ) {
        self.store = store
        self.words = words
        self.settings = settings
        self.onEvent = onEvent
    }

    func start() {
        queue.async { [self] in
            do {
                let engine = try WakeWordEngine(
                    melspectrogram: store.commonModel(.melspectrogram),
                    embedding: store.commonModel(.embedding),
                    words: Dictionary(uniqueKeysWithValues: words.map { ($0.id, store.wordModel($0.id)) })
                )
                listener = WordListener(engine: engine, words: words, settings: settings)
            } catch {
                send(.failed(error.localizedDescription))
                return
            }
            openMicrophone()
            let timer = DispatchSource.makeTimerSource(queue: queue)
            timer.schedule(deadline: .now() + Self.checkInterval, repeating: Self.checkInterval)
            timer.setEventHandler { [weak self] in self?.checkMicrophone() }
            timer.resume()
            self.timer = timer
        }
    }

    func stop() {
        queue.async { [self] in close() }
    }

    func update(_ settings: WakeSettings) {
        queue.async { [self] in
            self.settings = settings
            listener?.settings = settings
        }
    }

    private func close() {
        timer?.cancel()
        timer = nil
        microphone?.close()
        microphone = nil
        listener = nil
    }

    private func openMicrophone() {
        microphone?.close()
        microphone = nil
        listener?.resetAudio()
        lastAudio = DispatchTime.now().uptimeNanoseconds
        do {
            let opened = try Microphone(queue: queue) { [weak self] in self?.hear($0) }
            microphone = opened
            send(.listening(microphone: opened.deviceName))
        } catch {
            // checkMicrophone() tries again.
            send(.waitingForMicrophone)
        }
    }

    private func checkMicrophone() {
        let silentFor = DispatchTime.now().uptimeNanoseconds - lastAudio
        if microphone == nil || microphone?.deviceID != Microphone.defaultDeviceID || silentFor > Self.longestSilence {
            openMicrophone()
        }
    }

    private func hear(_ samples: [Int16]) {
        guard let listener else { return }
        lastAudio = DispatchTime.now().uptimeNanoseconds
        do {
            try listener.feed(samples) { send(.heard($0)) }
        } catch {
            close()
            send(.failed(error.localizedDescription))
        }
    }

    private func send(_ event: Event) {
        DispatchQueue.main.async { [onEvent] in MainActor.assumeIsolated { onEvent(event) } }
    }
}
