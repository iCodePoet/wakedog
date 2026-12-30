#if os(macOS)
import AVFoundation
import WakeDogCore

/// What the Mac app does in a terminal, for scripts. The words are those from the window.
@MainActor
public enum Terminal {
    private static let done: Int32 = 0, failed: Int32 = 1, wrongUsage: Int32 = 2
    private static var session: ListeningSession?
    private static var isWaiting = false

    /// Only returns if there is no command, so that the window can open.
    public static func run(_ arguments: [String]) {
        switch arguments {
        case ["listen"]: listen(showScores: false)
        case ["listen", "--scores"]: listen(showScores: true)
        case ["--version"]: end(done, "WakeDog \(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "")")
        case ["--help"], ["-h"], ["help"]: end(done, L("cli_usage"))
        default:
            // The system and Xcode can start an app with options of their own.
            if let first = arguments.first, !first.hasPrefix("-") { end(wrongUsage, L("cli_usage")) }
        }
    }

    private static func say(_ text: String, terminator: String = "\n") {
        FileHandle.standardError.write(Data((text + terminator).utf8))
    }

    private static func end(_ code: Int32, _ text: String) -> Never {
        if code == done { print(text) } else { say(text) }
        exit(code)
    }

    /// Runs until it is interrupted. Detections go to the output and everything else to the error output.
    private static func listen(showScores: Bool) -> Never {
        let store: ModelStore
        do { store = try AppModel.openStore() } catch { end(failed, error.localizedDescription) }
        let settings = store.loadSettings()
        let words = store.words().filter { settings.word($0.id)?.enabled == true }
        guard !words.isEmpty else { end(wrongUsage, L("cli_no_words")) }

        // The same in every language, and as on the other systems.
        let time = DateFormatter()
        time.locale = Locale(identifier: "en_US_POSIX")
        time.dateFormat = "yyyy-MM-dd'T'HH:mm:ssxxx"
        let session = ListeningSession(store: store, words: words, settings: settings) { event in
            switch event {
            case let .listening(microphone):
                isWaiting = false
                say(L("cli_listening", microphone, words.map(\.id).joined(separator: ", ")))
            case .waitingForMicrophone:
                // It tries again every few seconds. Say it once.
                if !isWaiting { say(L("phase_waiting")) }
                isWaiting = true
            case let .heard(result):
                if showScores { show(result) }
                for (id, score) in result.detected {
                    if showScores { say("") }
                    // When the program that reads this has ended, this ends too.
                    FileHandle.standardOutput.write(Data("\(time.string(from: .now)) \(id) \(String(format: "%.2f", score))\n".utf8))
                }
            case let .failed(reason):
                end(failed, L("listening_error", reason))
            }
        }
        self.session = session
        Task {
            guard await AVCaptureDevice.requestAccess(for: .audio) else { end(failed, L("cli_microphone_needed")) }
            session.start()
        }
        dispatchMain()
    }

    /// One line that is written over again and again.
    private static func show(_ result: ChunkResult) {
        let scores = result.scores.sorted { $0.key < $1.key }.map {
            "\($0.key) \(String(format: "%.2f (%.2f)", $0.value.now, $0.value.recentPeak))"
        }
        let level = String(repeating: "#", count: Int(result.level * 20)).padding(toLength: 20, withPad: " ", startingAt: 0)
        say("\r\(scores.joined(separator: "  "))  mic \(level)", terminator: "")
    }
}
#endif
