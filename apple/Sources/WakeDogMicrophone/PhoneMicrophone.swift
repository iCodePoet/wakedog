#if os(iOS)
import AVFoundation
import UIKit
import WakeDogCore

extension MicrophoneSystem {
    package static let device = {
        var system = MicrophoneSystem { try PhoneMicrophone(queue: $0, onSamples: $1) }
        system.release = { PhoneMicrophone.release() }
        system.observeChanges = { PhoneMicrophone.observeChanges($0) }
        return system
    }()
}

/// Reads the iPhone's current microphone as 16 kHz mono 16-bit audio.
///
/// iOS lets an app record in the background for as long as its audio session stays active, but the
/// session can only be activated while the app is on screen. So it stays active when the
/// microphone is reopened, and only `release()` ends it.
final class PhoneMicrophone: Microphone {
    enum OpenError: Error { case notUsable }

    let deviceName: String
    private let engine = AVAudioEngine()

    /// Starts right away. `onSamples` is called on `queue`.
    init(queue: DispatchQueue, onSamples: @escaping @Sendable ([Int16]) -> Void) throws {
        let session = AVAudioSession.sharedInstance()
        // Without these options, music from other apps would stop, or move to the earpiece or to
        // the low quality that Bluetooth headphones use for calls.
        try session.setCategory(
            .playAndRecord, mode: .default, options: [.mixWithOthers, .defaultToSpeaker, .allowBluetoothA2DP]
        )
        // Otherwise iOS mutes the vibration for a detected word.
        try session.setAllowHapticsAndSystemSoundsDuringRecording(true)
        // A ringing phone then does not interrupt listening until the call is answered.
        try? session.setPrefersNoInterruptionsFromSystemAlerts(true)
        try session.setActive(true)
        deviceName = session.currentRoute.inputs.first?.portName ?? ""

        let input = engine.inputNode
        // Installing a tap without a usable microphone would crash.
        let format = input.outputFormat(forBus: 0)
        guard format.sampleRate > 0, format.channelCount > 0 else { throw OpenError.notUsable }
        let converter = SampleConverter()
        input.installTap(onBus: 0, bufferSize: AVAudioFrameCount(format.sampleRate / 10), format: nil) { buffer, _ in
            let samples = converter.convert(buffer)
            queue.async { onSamples(samples) }
        }
        engine.prepare()
        do {
            try engine.start()
        } catch {
            input.removeTap(onBus: 0)
            throw error
        }
    }

    /// iOS stops the engine when the microphone changes, for example when headphones are connected.
    var needsReopening: Bool { !engine.isRunning }

    func close() {
        engine.inputNode.removeTap(onBus: 0)
        engine.stop()
    }

    /// Ends the audio session.
    static func release() {
        try? AVAudioSession.sharedInstance().setActive(false, options: .notifyOthersOnDeactivation)
    }

    static func observeChanges(_ onChange: @escaping @Sendable (MicrophoneChange) -> Void) -> [NSObjectProtocol] {
        func observe(_ name: Notification.Name, _ change: @escaping @Sendable (Notification) -> MicrophoneChange) -> NSObjectProtocol {
            NotificationCenter.default.addObserver(forName: name, object: nil, queue: nil) { onChange(change($0)) }
        }
        return [
            observe(AVAudioSession.interruptionNotification) { notification in
                let type = notification.userInfo?[AVAudioSessionInterruptionTypeKey] as? UInt
                return type == AVAudioSession.InterruptionType.began.rawValue ? .taken : .mayBeBack
            },
            observe(AVAudioSession.mediaServicesWereResetNotification) { _ in .mayBeBack },
            // iOS does not always say when an interruption is over, and may refuse to continue in the background.
            observe(UIApplication.didBecomeActiveNotification) { _ in .mayBeBack },
        ]
    }
}
#endif
