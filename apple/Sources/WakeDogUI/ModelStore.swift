import CryptoKit
import Foundation
import WakeDogCore

/// The models and settings on this device. Calls that change something must not overlap.
public final class ModelStore: Sendable {
    public struct StoreError: LocalizedError {
        let reason: String
        public var errorDescription: String? { reason }
    }

    /// The words that people shared. See spec/README.md.
    private static let sharedList = URL(string: "https://raw.githubusercontent.com/iCodePoet/wakedog-models/main/index.json")!

    public let catalog: Catalog
    private let wordsDirectory: URL
    private let settingsFile: URL

    public init(directory: URL, catalog: Catalog) throws {
        self.catalog = catalog
        wordsDirectory = directory.appendingPathComponent("models/words", isDirectory: true)
        settingsFile = directory.appendingPathComponent("settings.json")
        try FileManager.default.createDirectory(at: wordsDirectory, withIntermediateDirectories: true)
        // Up to version 0.1.1, the models that every word needs were downloaded. Now they are built in.
        try? FileManager.default.removeItem(at: directory.appendingPathComponent("models/common"))
    }

    // MARK: Models

    public func wordModel(_ id: String) -> URL { wordsDirectory.appendingPathComponent("\(id).onnx") }

    private func manifestFile(_ id: String) -> URL { wordsDirectory.appendingPathComponent("\(id).json") }

    /// The installed words. Files that cannot be read are skipped.
    public func words() -> [ModelManifest] {
        let files = (try? FileManager.default.contentsOfDirectory(at: wordsDirectory, includingPropertiesForKeys: nil)) ?? []
        return files.filter { $0.pathExtension == "json" }
            .compactMap { try? Spec.parseManifest(Data(contentsOf: $0)) }
            .filter { exists(wordModel($0.id)) }
            .sorted { $0.displayName < $1.displayName }
    }

    /// Gets the list of words that people shared, without those that the catalog already has.
    public func sharedWords() async throws -> [ModelManifest] {
        let (data, response) = try await URLSession.shared.data(from: Self.sharedList)
        if let status = (response as? HTTPURLResponse)?.statusCode, status != 200 { throw StoreError(reason: "HTTP \(status)") }
        return try Spec.parseSharedList(data).filter { word in !catalog.words.contains { $0.id == word.id } }
    }

    /// Downloads `word`.
    public func download(_ word: ModelManifest) async throws {
        try await fetch(word.file, to: wordModel(word.id))
        try save(word)
    }

    private func fetch(_ file: ModelFile, to target: URL) async throws {
        guard let url = file.url.flatMap(URL.init(string:)), url.scheme == "https" else {
            throw StoreError(reason: "\(file.name) has no download address")
        }
        let (temporary, response) = try await URLSession.shared.download(from: url)
        defer { try? FileManager.default.removeItem(at: temporary) }
        if let status = (response as? HTTPURLResponse)?.statusCode, status != 200 {
            throw StoreError(reason: "\(file.name): HTTP \(status)")
        }
        guard try sha256(of: temporary) == file.sha256 else {
            throw StoreError(reason: "\(file.name): the downloaded file is damaged")
        }
        // Anyone can share a word, so it gets the same check as an imported file.
        try WakeWordEngine.validateWordModel(at: temporary)
        try replace(target, with: temporary)
    }

    /// Copies the .onnx file at `url` into the app after checking that it is a wake word model.
    public func importWord(from url: URL) throws -> ModelManifest {
        let size = try url.resourceValues(forKeys: [.fileSizeKey]).fileSize ?? 0
        guard size <= Spec.maxModelBytes else { throw StoreError(reason: "The file is larger than expected") }

        // Check the copy rather than the original, which could change in between.
        let copy = wordsDirectory.appendingPathComponent("import-\(UUID().uuidString).tmp")
        defer { try? FileManager.default.removeItem(at: copy) }
        try FileManager.default.copyItem(at: url, to: copy)
        try WakeWordEngine.validateWordModel(at: copy)

        let fileName = url.lastPathComponent
        let taken = Set(words().map(\.id) + catalog.words.map(\.id))
        let manifest = ModelManifest(
            id: Spec.idFromFileName(fileName, taken: taken),
            displayName: Spec.nameWithoutExtension(fileName).replacingOccurrences(of: "_", with: " "),
            file: ModelFile(name: fileName, sha256: try sha256(of: copy), sizeBytes: size)
        )
        try replace(wordModel(manifest.id), with: copy)
        try save(manifest)
        return manifest
    }

    public func delete(_ id: String) throws {
        for file in [manifestFile(id), wordModel(id)] where exists(file) {
            try FileManager.default.removeItem(at: file)
        }
    }

    private func save(_ manifest: ModelManifest) throws {
        try Spec.encode(manifest).write(to: manifestFile(manifest.id), options: .atomic)
    }

    private func exists(_ url: URL) -> Bool { FileManager.default.fileExists(atPath: url.path) }

    private func replace(_ target: URL, with file: URL) throws {
        if exists(target) { try FileManager.default.removeItem(at: target) }
        try FileManager.default.moveItem(at: file, to: target)
    }

    private func sha256(of url: URL) throws -> String {
        SHA256.hash(data: try Data(contentsOf: url)).map { String(format: "%02x", $0) }.joined()
    }

    // MARK: Settings

    /// The settings document from spec/README.md, or the defaults when there is none that can be read.
    public func loadSettings() -> WakeSettings {
        (try? Spec.parseSettings(Data(contentsOf: settingsFile))) ?? WakeSettings()
    }

    public func save(_ settings: WakeSettings) throws {
        try Spec.encode(settings).write(to: settingsFile, options: .atomic)
    }
}
