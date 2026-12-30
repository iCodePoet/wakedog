#if os(macOS)
import AVFoundation

extension MicrophoneSystem {
    /// A Mac app is not interrupted and has nothing to give back.
    package static let device = MicrophoneSystem { try MacMicrophone(queue: $0, onSamples: $1) }
}

/// Reads the current default microphone as 16 kHz mono 16-bit audio.
final class MacMicrophone: NSObject, Microphone, AVCaptureAudioDataOutputSampleBufferDelegate {
    enum OpenError: Error { case noDevice, notUsable }

    let deviceName: String
    private let deviceID: String
    private let session = AVCaptureSession()
    private let onSamples: ([Int16]) -> Void

    /// Starts right away. `onSamples` is called on `queue`.
    init(queue: DispatchQueue, onSamples: @escaping @Sendable ([Int16]) -> Void) throws {
        guard let device = AVCaptureDevice.default(for: .audio) else { throw OpenError.noDevice }
        deviceID = device.uniqueID
        deviceName = device.localizedName
        self.onSamples = onSamples
        super.init()

        let input = try AVCaptureDeviceInput(device: device)
        let output = AVCaptureAudioDataOutput()
        // macOS converts whatever the microphone delivers to this format.
        output.audioSettings = [
            AVFormatIDKey: kAudioFormatLinearPCM,
            AVSampleRateKey: 16_000,
            AVNumberOfChannelsKey: 1,
            AVLinearPCMBitDepthKey: 16,
            AVLinearPCMIsFloatKey: false,
            AVLinearPCMIsBigEndianKey: false,
            AVLinearPCMIsNonInterleaved: false,
        ]
        output.setSampleBufferDelegate(self, queue: queue)
        guard session.canAddInput(input), session.canAddOutput(output) else { throw OpenError.notUsable }
        session.addInput(input)
        session.addOutput(output)
        session.startRunning()
        guard session.isRunning else { throw OpenError.notUsable }
    }

    /// Whether macOS uses another microphone by default now, or none.
    var needsReopening: Bool { deviceID != AVCaptureDevice.default(for: .audio)?.uniqueID }

    func close() { session.stopRunning() }

    func captureOutput(_: AVCaptureOutput, didOutput buffer: CMSampleBuffer, from _: AVCaptureConnection) {
        guard let block = CMSampleBufferGetDataBuffer(buffer) else { return }
        let bytes = CMBlockBufferGetDataLength(block)
        var samples = [Int16](repeating: 0, count: bytes / MemoryLayout<Int16>.size)
        let status = samples.withUnsafeMutableBytes {
            CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: $0.count, destination: $0.baseAddress!)
        }
        if status == kCMBlockBufferNoErr { onSamples(samples) }
    }
}
#endif
