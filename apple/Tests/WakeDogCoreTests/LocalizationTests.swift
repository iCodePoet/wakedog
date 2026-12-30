import Foundation
import XCTest

final class LocalizationTests: XCTestCase {
    private let repository = TestFiles.repository

    private func matches(_ pattern: String, in text: String) throws -> [[String]] {
        let range = NSRange(text.startIndex..., in: text)
        return try NSRegularExpression(pattern: pattern, options: .anchorsMatchLines).matches(in: text, range: range).map { match in
            (1 ..< match.numberOfRanges).map { String(text[Range(match.range(at: $0), in: text)!]) }
        }
    }

    /// Key to the placeholders of its text, such as "%.2f".
    private func strings(_ language: String) throws -> [String: [String]] {
        let file = repository.appendingPathComponent("apple/Resources/\(language).lproj/Localizable.strings")
        let entries = try matches(#"^"(.+?)" = "(.*)";$"#, in: String(contentsOf: file, encoding: .utf8))
        return try Dictionary(uniqueKeysWithValues: entries.map { ($0[0], try matches(#"(%[.0-9]*[@a-z])"#, in: $0[1]).map { $0[0] }) })
    }

    func testBothLanguagesHaveEveryTextThatTheAppsUse() throws {
        let english = try strings("en")
        XCTAssertEqual(try strings("ko"), english)

        let sources = ["apple/Sources/WakeDogUI", "macos/Sources/WakeDog", "ios/WakeDog"]
        let code = try sources.flatMap {
            try FileManager.default.contentsOfDirectory(at: repository.appendingPathComponent($0), includingPropertiesForKeys: nil)
        }
        .filter { $0.pathExtension == "swift" }
        .map { try String(contentsOf: $0, encoding: .utf8) }.joined()
        for key in try matches(#"\bL\("([a-z_]+)""#, in: code).map({ $0[0] }) { XCTAssertNotNil(english[key], key) }
        for key in english.keys { XCTAssertTrue(code.contains("\"\(key)\""), "\(key) is not used") }
    }
}
