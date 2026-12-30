import Foundation
import XCTest

final class LocalizationTests: XCTestCase {
    private let package = TestFiles.repository.appendingPathComponent("macos")

    private func matches(_ pattern: String, in text: String) throws -> [[String]] {
        let range = NSRange(text.startIndex..., in: text)
        return try NSRegularExpression(pattern: pattern, options: .anchorsMatchLines).matches(in: text, range: range).map { match in
            (1 ..< match.numberOfRanges).map { String(text[Range(match.range(at: $0), in: text)!]) }
        }
    }

    /// Key to the placeholders of its text, such as "%.2f".
    private func strings(_ language: String) throws -> [String: [String]] {
        let file = package.appendingPathComponent("Resources/\(language).lproj/Localizable.strings")
        let entries = try matches(#"^"(.+?)" = "(.*)";$"#, in: String(contentsOf: file, encoding: .utf8))
        return try Dictionary(uniqueKeysWithValues: entries.map { ($0[0], try matches(#"(%[.0-9]*[@a-z])"#, in: $0[1]).map { $0[0] }) })
    }

    func testBothLanguagesHaveEveryTextThatTheAppUses() throws {
        let english = try strings("en")
        XCTAssertEqual(try strings("ko"), english)

        let sources = package.appendingPathComponent("Sources/WakeDog")
        let code = try FileManager.default.contentsOfDirectory(at: sources, includingPropertiesForKeys: nil)
            .map { try String(contentsOf: $0, encoding: .utf8) }.joined()
        for key in try matches(#"\bL\("([a-z_]+)""#, in: code).map({ $0[0] }) { XCTAssertNotNil(english[key], key) }
        for key in english.keys { XCTAssertTrue(code.contains("\"\(key)\""), "\(key) is not used") }
    }
}
