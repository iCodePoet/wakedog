import Foundation

/// Swift side of the files described in spec/README.md.
public enum Spec {
    public static let schemaVersion = 1
    public static let pipeline = "openwakeword-v1"

    public struct UnsupportedError: LocalizedError {
        let reason: String
        public var errorDescription: String? { reason }
    }

    public static func parseCatalog(_ data: Data) throws -> Catalog {
        let catalog = try JSONDecoder().decode(Catalog.self, from: data)
        try requireVersion(catalog.schemaVersion)
        try requirePipeline(catalog.common.pipeline)
        try catalog.words.forEach(check)
        return catalog
    }

    public static func parseManifest(_ data: Data) throws -> ModelManifest {
        let manifest = try JSONDecoder().decode(ModelManifest.self, from: data)
        try check(manifest)
        return manifest
    }

    public static func parseSettings(_ data: Data) throws -> WakeSettings {
        let settings = try JSONDecoder().decode(WakeSettings.self, from: data)
        try requireVersion(settings.schemaVersion)
        return settings
    }

    public static func encode(_ value: some Encodable) throws -> Data {
        let encoder = JSONEncoder()
        encoder.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
        return try encoder.encode(value)
    }

    private static func check(_ manifest: ModelManifest) throws {
        try requireVersion(manifest.schemaVersion)
        try requirePipeline(manifest.pipeline)
        guard isValidId(manifest.id) else { throw UnsupportedError(reason: "Invalid model id: \(manifest.id)") }
    }

    private static func requireVersion(_ version: Int) throws {
        guard version == schemaVersion else { throw UnsupportedError(reason: "Unsupported schemaVersion: \(version)") }
    }

    private static func requirePipeline(_ name: String) throws {
        guard name == pipeline else { throw UnsupportedError(reason: "Unsupported pipeline: \(name)") }
    }

    /// Ids become file names, so they are limited to characters that are safe on every platform.
    public static func isValidId(_ id: String) -> Bool {
        (1...64).contains(id.utf8.count) && id.utf8.allSatisfy(isIdCharacter)
    }

    /// Turns a file name such as "Hey-Claude v2.onnx" into an id that is not in `taken`.
    public static func idFromFileName(_ fileName: String, taken: Set<String>) -> String {
        let parts = nameWithoutExtension(fileName).lowercased().utf8.split { !isIdCharacter($0) || $0 == UInt8(ascii: "_") }
        let joined = parts.map { String(decoding: $0, as: UTF8.self) }.joined(separator: "_").prefix(48)
        let base = joined.isEmpty ? "model" : String(joined)
        guard taken.contains(base) else { return base }
        return (2...).lazy.map { "\(base)_\($0)" }.first { !taken.contains($0) }!
    }

    static func nameWithoutExtension(_ fileName: String) -> String {
        fileName.lowercased().hasSuffix(".onnx") ? String(fileName.dropLast(5)) : fileName
    }

    private static func isIdCharacter(_ c: UInt8) -> Bool {
        switch c {
        case UInt8(ascii: "a")...UInt8(ascii: "z"), UInt8(ascii: "0")...UInt8(ascii: "9"), UInt8(ascii: "_"): true
        default: false
        }
    }
}

public struct License: Codable, Hashable, Sendable {
    public var id: String
    public var name: String
    public var url: String?
    public var nonCommercial = false

    public init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        id = try values.decode(String.self, forKey: .id)
        name = try values.decode(String.self, forKey: .name)
        url = try values.decodeIfPresent(String.self, forKey: .url)
        nonCommercial = try values.decodeIfPresent(Bool.self, forKey: .nonCommercial) ?? false
    }
}

public struct ModelFile: Codable, Hashable, Sendable {
    public var name: String
    public var sha256: String
    public var sizeBytes: Int
    public var url: String?
}

public struct ModelManifest: Codable, Hashable, Identifiable, Sendable {
    public var schemaVersion = Spec.schemaVersion
    public var id: String
    public var displayName: String
    public var language: String?
    public var pipeline = Spec.pipeline
    public var file: ModelFile
    public var recommendedThreshold = 0.5
    public var license: License?
    public var attribution: String?
    public var source: String?

    init(id: String, displayName: String, file: ModelFile) {
        self.id = id
        self.displayName = displayName
        self.file = file
    }

    public init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        schemaVersion = try values.decode(Int.self, forKey: .schemaVersion)
        id = try values.decode(String.self, forKey: .id)
        displayName = try values.decode(String.self, forKey: .displayName)
        language = try values.decodeIfPresent(String.self, forKey: .language)
        pipeline = try values.decode(String.self, forKey: .pipeline)
        file = try values.decode(ModelFile.self, forKey: .file)
        recommendedThreshold = try values.decodeIfPresent(Double.self, forKey: .recommendedThreshold) ?? 0.5
        license = try values.decodeIfPresent(License.self, forKey: .license)
        attribution = try values.decodeIfPresent(String.self, forKey: .attribution)
        source = try values.decodeIfPresent(String.self, forKey: .source)
    }
}

public struct CommonModels: Codable, Hashable, Sendable {
    public enum Role: String, Codable, Sendable { case melspectrogram, embedding }

    public struct Entry: Codable, Hashable, Sendable {
        public var role: Role
        public var file: ModelFile
    }

    public var pipeline: String
    public var files: [Entry]
    public var license: License
    public var attribution: String
    public var source: String
}

public struct Catalog: Codable, Hashable, Sendable {
    public var schemaVersion: Int
    public var common: CommonModels
    public var words: [ModelManifest]
}

public struct WordSetting: Codable, Hashable, Sendable {
    public var modelId: String
    public var enabled: Bool
    /// A lower value is more sensitive.
    public var threshold: Double

    public init(modelId: String, enabled: Bool = true, threshold: Double = 0.5) {
        self.modelId = modelId
        self.enabled = enabled
        self.threshold = threshold
    }

    public init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        modelId = try values.decode(String.self, forKey: .modelId)
        enabled = try values.decodeIfPresent(Bool.self, forKey: .enabled) ?? true
        threshold = try values.decodeIfPresent(Double.self, forKey: .threshold) ?? 0.5
    }
}

public struct WakeSettings: Codable, Hashable, Sendable {
    public var schemaVersion = Spec.schemaVersion
    public var words: [WordSetting] = []
    public var triggerFrames = 1
    public var cooldownMs = 2000

    public init() {}

    public init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        schemaVersion = try values.decode(Int.self, forKey: .schemaVersion)
        words = try values.decodeIfPresent([WordSetting].self, forKey: .words) ?? []
        triggerFrames = try values.decodeIfPresent(Int.self, forKey: .triggerFrames) ?? 1
        cooldownMs = try values.decodeIfPresent(Int.self, forKey: .cooldownMs) ?? 2000
    }

    public func word(_ id: String) -> WordSetting? { words.first { $0.modelId == id } }

    public mutating func set(_ word: WordSetting) {
        if let index = words.firstIndex(where: { $0.modelId == word.modelId }) { words[index] = word } else { words.append(word) }
    }

    public mutating func remove(_ id: String) { words.removeAll { $0.modelId == id } }
}
