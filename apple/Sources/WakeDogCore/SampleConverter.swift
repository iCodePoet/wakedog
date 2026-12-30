#if canImport(AVFAudio)
import AVFAudio

/// Converts a stream of audio buffers to the 16 kHz mono 16-bit samples that the engine needs.
/// Not thread-safe.
package final class SampleConverter {
    private static let output = AVAudioFormat(
        commonFormat: .pcmFormatInt16, sampleRate: Double(WakeWordEngine.sampleRate), channels: 1, interleaved: true
    )!

    private var converter: AVAudioConverter?

    package init() {}

    /// Returns the samples that are ready. A few arrive with the next buffer.
    package func convert(_ buffer: AVAudioPCMBuffer) -> [Int16] {
        if converter?.inputFormat != buffer.format {
            converter = AVAudioConverter(from: buffer.format, to: Self.output)
        }
        let frames = Double(buffer.frameLength) * Self.output.sampleRate / buffer.format.sampleRate
        guard let converter,
              let converted = AVAudioPCMBuffer(pcmFormat: Self.output, frameCapacity: AVAudioFrameCount(frames) + 256)
        else { return [] }

        var samples: [Int16] = []
        var next: AVAudioPCMBuffer? = buffer
        while true {
            let status = converter.convert(to: converted, error: nil) { _, inputStatus in
                // Not .endOfStream, because more audio follows with the next call.
                inputStatus.pointee = next == nil ? .noDataNow : .haveData
                defer { next = nil }
                return next
            }
            samples.append(contentsOf: UnsafeBufferPointer(start: converted.int16ChannelData![0], count: Int(converted.frameLength)))
            guard status == .haveData, converted.frameLength > 0 else { return samples }
        }
    }
}
#endif
