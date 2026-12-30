import Foundation

/// An open microphone.
package protocol Microphone: AnyObject {
    var deviceName: String { get }
    /// Whether the system uses another microphone now, or stopped this one.
    var needsReopening: Bool { get }
    func close()
}

/// What iOS says about the microphone while the app is listening.
package enum MicrophoneChange: Sendable {
    /// Another app, such as Phone, has it now.
    case taken
    /// It is worth trying to open it again.
    case mayBeBack
}

/// How to get at the microphone. Tests use a recording instead.
package struct MicrophoneSystem: Sendable {
    /// Starts right away. Gives 16 kHz mono samples on the queue.
    package var open: @Sendable (DispatchQueue, @escaping @Sendable ([Int16]) -> Void) throws -> Microphone
    /// Called after the last microphone is closed.
    package var release: @Sendable () -> Void = {}
    package var observeChanges: @Sendable (@escaping @Sendable (MicrophoneChange) -> Void) -> [NSObjectProtocol] = { _ in [] }

    package init(open: @escaping @Sendable (DispatchQueue, @escaping @Sendable ([Int16]) -> Void) throws -> Microphone) {
        self.open = open
    }
}

/// Keeps the microphone open from `start()` until `stop()`.
///
/// When the microphone changes or audio stops arriving, for example after the Mac slept, the microphone is opened
/// again. When iOS gives the microphone to a phone call, it is opened again after the call.
///
/// Call everything on `queue`, where the callbacks arrive too.
package final class MicrophoneLoop: @unchecked Sendable {
    package enum Event: Sendable {
        /// Audio that follows does not continue the audio before.
        case opened(name: String)
        case waiting
        case heard([Int16])
    }

    private static let checkInterval = 2.0
    private static let longestSilence: UInt64 = 3_000_000_000

    /// All loops share the queue, so that an old one has let go of the microphone before a new one opens it.
    package static let queue = DispatchQueue(label: "wakedog.listening", qos: .userInitiated)

    private let system: MicrophoneSystem
    private let onEvent: (Event) -> Void
    private var microphone: Microphone?
    private var timer: DispatchSourceTimer?
    private var observers: [NSObjectProtocol] = []
    /// Another app has the microphone and has not given it back yet.
    private var isTaken = false
    private var lastAudio: UInt64 = 0
    /// Which microphone it is, because audio from the one before can still be on its way.
    private var number = 0

    package init(system: MicrophoneSystem = .device, onEvent: @escaping (Event) -> Void) {
        self.system = system
        self.onEvent = onEvent
    }

    package func start() {
        observers = system.observeChanges { [weak self] change in
            Self.queue.async { self?.handle(change) }
        }
        let timer = DispatchSource.makeTimerSource(queue: Self.queue)
        timer.schedule(deadline: .now() + Self.checkInterval, repeating: Self.checkInterval)
        timer.setEventHandler { [weak self] in self?.check() }
        timer.resume()
        self.timer = timer
        open()
    }

    package func stop() {
        guard let timer else { return }
        timer.cancel()
        self.timer = nil
        observers.forEach { NotificationCenter.default.removeObserver($0) }
        observers = []
        close()
        system.release()
    }

    private func close() {
        number += 1
        microphone?.close()
        microphone = nil
    }

    private func open() {
        close()
        lastAudio = DispatchTime.now().uptimeNanoseconds
        let number = number
        do {
            let opened = try system.open(Self.queue) { [weak self] samples in
                guard let self, self.number == number else { return }
                lastAudio = DispatchTime.now().uptimeNanoseconds
                onEvent(.heard(samples))
            }
            microphone = opened
            onEvent(.opened(name: opened.deviceName))
        } catch {
            // check() tries again.
            onEvent(.waiting)
        }
    }

    private func handle(_ change: MicrophoneChange) {
        guard timer != nil else { return }
        switch change {
        case .taken:
            isTaken = true
            close()
            onEvent(.waiting)
        case .mayBeBack:
            isTaken = false
            check()
        }
    }

    private func check() {
        guard timer != nil, !isTaken else { return }
        let silentFor = DispatchTime.now().uptimeNanoseconds - lastAudio
        if microphone?.needsReopening ?? true || silentFor > Self.longestSilence { open() }
    }
}
