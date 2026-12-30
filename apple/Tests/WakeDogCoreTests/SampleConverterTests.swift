#if canImport(AVFAudio)
import AVFAudio
import XCTest
@testable import WakeDogCore
@testable import WakeDogUI

final class SampleConverterTests: XCTestCase {
    /// Microphones usually deliver 48 kHz floats in buffers that don't line up with the engine's chunks.
    private func microphoneBuffers(_ samples: [Int16], channels: AVAudioChannelCount) throws -> [AVAudioPCMBuffer] {
        let format = try XCTUnwrap(AVAudioFormat(standardFormatWithSampleRate: 48_000, channels: channels))
        let upsampled = samples.indices.flatMap { i -> [Float] in
            let a = Float(samples[i]) / 32_768
            let b = Float(samples[min(i + 1, samples.count - 1)]) / 32_768
            return [a, a + (b - a) / 3, a + (b - a) * 2 / 3]
        }
        return try stride(from: 0, to: upsampled.count, by: 4_800).map { start in
            let part = upsampled[start ..< min(start + 4_800, upsampled.count)]
            let buffer = try XCTUnwrap(AVAudioPCMBuffer(pcmFormat: format, frameCapacity: 4_800))
            buffer.frameLength = AVAudioFrameCount(part.count)
            for channel in 0 ..< Int(channels) {
                for (i, value) in part.enumerated() { buffer.floatChannelData![channel][i] = value }
            }
            return buffer
        }
    }

    func testKeepsTheLengthOfTheAudio() throws {
        let samples = try TestFiles.samples("hey_jarvis_synth.wav")
        for channels: AVAudioChannelCount in [1, 2] {
            let converter = SampleConverter()
            let converted = try microphoneBuffers(samples, channels: channels).flatMap(converter.convert)
            XCTAssertEqual(Double(converted.count), Double(samples.count), accuracy: 200, "\(channels) channels")
        }
    }

    func testTheWordIsDetectedAfterConversion() throws {
        try TestFiles.requireModels()
        let word = try XCTUnwrap(TestFiles.catalog().words.first { $0.id == "hey_jarvis" })
        for (wav, expected) in [("hey_jarvis_synth.wav", 1), ("weather_synth.wav", 0)] {
            let converter = SampleConverter()
            let listener = WordListener(engine: try TestFiles.engine("hey_jarvis"), words: [word], settings: WakeSettings())
            var detections = 0
            for buffer in try microphoneBuffers(TestFiles.samples(wav), channels: 1) {
                try listener.feed(converter.convert(buffer)) { detections += $0.detected.count }
            }
            XCTAssertEqual(detections, expected, wav)
        }
    }
}
#endif
