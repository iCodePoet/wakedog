import Foundation
import WakeDogCore
import WakeDogMicrophone

/// Listens for a fixed set of words from `start()` until `stop()`.
final class ListeningSession: @unchecked Sendable {
    enum Event: Sendable {
        case listening(microphone: String)
        case waitingForMicrophone
        case heard(ChunkResult)
        case failed(String)
    }

    private var queue: DispatchQueue { MicrophoneLoop.queue }

    private let store: ModelStore
    private let words: [ModelManifest]
    private let onEvent: @MainActor @Sendable (Event) -> Void

    // Only used on `queue`.
    private var settings: WakeSettings
    private var listener: WordListener?
    private var microphone: MicrophoneLoop?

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
                    words: Dictionary(uniqueKeysWithValues: words.map { ($0.id, store.wordModel($0.id)) })
                )
                listener = WordListener(engine: engine, words: words, settings: settings)
            } catch {
                send(.failed(error.localizedDescription))
                return
            }
            microphone = MicrophoneLoop { [weak self] in self?.handle($0) }
            microphone?.start()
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
        microphone?.stop()
        microphone = nil
        listener = nil
    }

    private func handle(_ event: MicrophoneLoop.Event) {
        guard let listener else { return }
        switch event {
        case .opened(let name):
            listener.resetAudio()
            send(.listening(microphone: name))
        case .waiting:
            send(.waitingForMicrophone)
        case .heard(let samples):
            do {
                try listener.feed(samples) { send(.heard($0)) }
            } catch {
                close()
                send(.failed(error.localizedDescription))
            }
        }
    }

    private func send(_ event: Event) {
        DispatchQueue.main.async { [onEvent] in MainActor.assumeIsolated { onEvent(event) } }
    }
}
