import COnnxRuntime
import Foundation

public struct InvalidModelError: LocalizedError, Equatable {
    public let reason: String
    public init(_ reason: String) { self.reason = reason }
    public var errorDescription: String? { reason }
}

/// One loaded ONNX model with one float input. Not thread-safe.
final class OnnxSession {
    private let handle: OpaquePointer
    let input: WDInputInfo

    init(_ url: URL) throws {
        var opened: OpaquePointer?
        try check(wd_session_open(url.path, &opened))
        guard let opened else { throw InvalidModelError("The model could not be opened") }
        handle = opened
        input = wd_session_input_info(opened)
    }

    deinit { wd_session_close(handle) }

    /// Writes the first output to `output` and returns how many values it has.
    func run(_ values: UnsafeBufferPointer<Float>, shape: [Int64], output: UnsafeMutableBufferPointer<Float>) throws -> Int {
        var written = 0
        try check(wd_session_run(
            handle, values.baseAddress!, values.count, shape, shape.count,
            output.baseAddress!, output.count, &written
        ))
        return written
    }
}

private func check(_ message: UnsafeMutablePointer<CChar>?) throws {
    guard let message else { return }
    defer { free(message) }
    throw InvalidModelError(String(cString: message))
}
