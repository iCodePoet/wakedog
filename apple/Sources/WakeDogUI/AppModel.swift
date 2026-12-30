import AVFoundation
import Observation
import WakeDogCore
#if os(iOS)
import UIKit
#endif

struct Detection: Identifiable, Equatable {
    let id: Int
    let displayName: String
    let score: Float
    let date: Date
}

@MainActor @Observable
public final class AppModel {
    public enum Phase { case stopped, starting, listening, waitingForMicrophone }

    /// A download or an import that is running. An import has no word yet.
    struct ModelTask: Equatable {
        var wordId: String?
        var progress = 0.0
    }

    private static let maxDetections = 50

    let catalog: Catalog
    private(set) var words: [ModelManifest]
    private(set) var isCommonReady: Bool
    private(set) var settings: WakeSettings
    private(set) var task: ModelTask?
    /// The words that people shared, or nil until the user asks for them.
    private(set) var shared: [ModelManifest]?
    private(set) var isLoadingShared = false
    /// The result of the last download, import or deletion, when there is something to say.
    var message: String?

    public private(set) var phase = Phase.stopped
    private(set) var microphoneName = ""
    private(set) var microphoneDenied = false
    private(set) var listeningError: String?
    private(set) var scores: [String: WordScore] = [:]
    private(set) var level: Float = 0
    private(set) var processingMs = 0.0
    /// Newest first.
    private(set) var detections: [Detection] = []
    /// The latest detection for a few seconds after it happened.
    private(set) var highlighted: Detection?

    @ObservationIgnored private let store: ModelStore
    @ObservationIgnored private let notifier = Notifier()
    @ObservationIgnored private var session: ListeningSession?
    #if os(macOS)
    /// Keeps macOS from slowing the app down in the background. The Mac may still go to sleep.
    @ObservationIgnored private var activity: NSObjectProtocol?
    #endif

    public init() throws {
        guard let file = Bundle.main.url(forResource: "catalog", withExtension: "json") else {
            throw CocoaError(.fileNoSuchFile, userInfo: [NSFilePathErrorKey: "catalog.json"])
        }
        let support = try FileManager.default.url(
            for: .applicationSupportDirectory, in: .userDomainMask, appropriateFor: nil, create: true
        )
        catalog = try Spec.parseCatalog(Data(contentsOf: file))
        store = try ModelStore(directory: support.appendingPathComponent("WakeDog", isDirectory: true), catalog: catalog)
        words = store.words()
        isCommonReady = store.isCommonReady
        settings = store.loadSettings()
    }

    // MARK: Listening

    private var enabledWords: [ModelManifest] { words.filter { settings.word($0.id)?.enabled == true } }

    public var canStart: Bool { isCommonReady && !enabledWords.isEmpty }

    public func start() {
        guard phase == .stopped, canStart else { return }
        phase = .starting
        listeningError = nil
        Task {
            microphoneDenied = !(await AVCaptureDevice.requestAccess(for: .audio))
            // The user may have pressed stop while macOS was asking.
            guard phase == .starting else { return }
            guard !microphoneDenied else {
                phase = .stopped
                return
            }
            notifier.requestPermission()
            #if os(macOS)
            activity = ProcessInfo.processInfo.beginActivity(
                options: .userInitiatedAllowingIdleSystemSleep, reason: "Listening for wake words"
            )
            #endif
            openSession()
        }
    }

    public func stop() {
        session?.stop()
        session = nil
        #if os(macOS)
        if let activity { ProcessInfo.processInfo.endActivity(activity) }
        activity = nil
        #endif
        notifier.clearPaused()
        phase = .stopped
        scores = [:]
        level = 0
    }

    private func openSession() {
        session?.stop()
        scores = [:]
        let words = enabledWords
        guard isCommonReady, !words.isEmpty else {
            stop()
            return
        }
        // Events of an older session can still be on their way, so each one says where it is from.
        let id = UUID()
        sessionID = id
        let session = ListeningSession(store: store, words: words, settings: settings) { [weak self] event in
            guard let self, self.session != nil, self.sessionID == id else { return }
            self.handle(event)
        }
        self.session = session
        session.start()
    }

    @ObservationIgnored private var sessionID = UUID()

    private func handle(_ event: ListeningSession.Event) {
        switch event {
        case let .listening(microphone):
            phase = .listening
            notifier.clearPaused()
            microphoneName = microphone
        case .waitingForMicrophone:
            #if os(iOS)
            let isNew = phase != .waitingForMicrophone
            defer { if isNew, UIApplication.shared.applicationState == .background { notifyIfPaused() } }
            #endif
            phase = .waitingForMicrophone
            scores = [:]
            level = 0
        case let .heard(result):
            scores = result.scores
            level = result.level
            processingMs = result.processingMs
            for (id, score) in result.detected { detected(id, score) }
        case let .failed(reason):
            stop()
            listeningError = reason
        }
    }

    #if os(iOS)
    /// Call when the app leaves the screen. In the background, iOS may not let it continue by itself.
    public func notifyIfPaused() {
        if phase == .waitingForMicrophone { notifier.showPaused() }
    }
    #endif

    private func detected(_ wordId: String, _ score: Float) {
        let detection = Detection(
            id: (detections.first?.id ?? 0) + 1,
            displayName: words.first { $0.id == wordId }?.displayName ?? wordId,
            score: score,
            date: .now
        )
        detections = Array(([detection] + detections).prefix(Self.maxDetections))
        highlighted = detection
        notifier.show(detection)
        Task {
            try? await Task.sleep(for: .seconds(3))
            if highlighted == detection { highlighted = nil }
        }
    }

    // MARK: Words

    func threshold(_ word: ModelManifest) -> Double { settings.word(word.id)?.threshold ?? word.recommendedThreshold }

    func isEnabled(_ word: ModelManifest) -> Bool { settings.word(word.id)?.enabled == true }

    func setThreshold(_ word: ModelManifest, _ threshold: Double) {
        update { $0.set(WordSetting(modelId: word.id, enabled: isEnabled(word), threshold: threshold)) }
    }

    func setEnabled(_ word: ModelManifest, _ enabled: Bool) {
        update { $0.set(WordSetting(modelId: word.id, enabled: enabled, threshold: threshold(word))) }
    }

    /// Changes and saves the settings, and restarts listening when other words are enabled now.
    private func update(_ change: (inout WakeSettings) -> Void) {
        let before = enabledWords
        change(&settings)
        do { try store.save(settings) } catch { message = error.localizedDescription }
        guard session != nil else { return }
        if enabledWords == before { session?.update(settings) } else { openSession() }
    }

    /// The words that can be downloaded, from the catalog or shared by someone.
    var available: [ModelManifest] {
        (catalog.words + (shared ?? [])).filter { word in !isCommonReady || !words.contains { $0.id == word.id } }
    }

    func loadShared() {
        guard shared == nil, !isLoadingShared else { return }
        isLoadingShared = true
        Task {
            defer { isLoadingShared = false }
            do {
                let before = available.count
                shared = try await store.sharedWords()
                if available.count == before { message = L("shared_none") }
            } catch {
                message = L("shared_failed", error.localizedDescription)
            }
        }
    }

    func download(_ word: ModelManifest) {
        guard task == nil else { return }
        task = ModelTask(wordId: word.id)
        Task {
            defer { task = nil }
            do {
                try await store.download(word) { progress in
                    Task { @MainActor in if self.task != nil { self.task?.progress = progress } }
                }
                add(word)
            } catch let error as InvalidModelError {
                message = L("download_failed", L("not_a_word_model", error.reason))
            } catch {
                message = L("download_failed", error.localizedDescription)
            }
        }
    }

    func importWord(from url: URL) {
        guard task == nil else { return }
        guard isCommonReady else {
            message = L("import_needs_download")
            return
        }
        task = ModelTask()
        Task {
            defer { task = nil }
            do {
                let word = try await Task.detached { [store] in try store.importWord(from: url) }.value
                add(word)
                message = L("import_done", word.displayName)
            } catch let error as InvalidModelError {
                message = L("import_failed", L("not_a_word_model", error.reason))
            } catch {
                message = L("import_failed", error.localizedDescription)
            }
        }
    }

    private func add(_ word: ModelManifest) {
        isCommonReady = store.isCommonReady
        words = store.words()
        update { $0.set(WordSetting(modelId: word.id, threshold: word.recommendedThreshold)) }
    }

    func delete(_ word: ModelManifest) {
        // Stop using the file before removing it.
        update { $0.remove(word.id) }
        do { try store.delete(word.id) } catch { message = error.localizedDescription }
        words = store.words()
    }
}

extension AppModel.Phase {
    public var title: String {
        switch self {
        case .stopped: L("phase_stopped")
        case .starting: L("phase_starting")
        case .listening: L("phase_listening")
        case .waitingForMicrophone: L("phase_waiting")
        }
    }
}

/// A translated text from the app's Localizable.strings, which is in apple/Resources.
public func L(_ key: String, _ values: CVarArg...) -> String {
    String(format: NSLocalizedString(key, comment: ""), locale: .current, arguments: values)
}
