import Foundation
import Observation

/// The language of the app's texts: the device's, or the one that the user chose.
///
/// The choice is kept where the system settings keep the language of a single app, so both always agree.
/// The system only looks there when the app starts. `L` uses this class instead, so its texts change at once.
@Observable
final class AppLanguage {
    static let current = AppLanguage()

    /// The languages that the app is translated to, such as "ko". English is first, because the system falls back to the first one.
    static let all = ["en"] + Bundle.main.localizations.filter { $0 != "en" && $0 != "Base" }.sorted()

    private static let key = "AppleLanguages"

    /// Nil for the device's language.
    private(set) var choice: String?
    private(set) var code: String
    private(set) var bundle: Bundle
    /// For numbers and times.
    private(set) var locale: Locale

    private init() {
        // Only the app's own value. UserDefaults would otherwise answer with the device's languages.
        let own = Bundle.main.bundleIdentifier.flatMap { UserDefaults.standard.persistentDomain(forName: $0)?[Self.key] }
        let choice = (own as? [String]).flatMap { $0.isEmpty ? nil : Self.best(for: $0) }
        let code = choice ?? Self.deviceLanguage
        self.choice = choice
        self.code = code
        bundle = Self.bundle(code)
        locale = Self.locale(code)
    }

    func choose(_ choice: String?) {
        if let choice {
            UserDefaults.standard.set([choice], forKey: Self.key)
        } else {
            UserDefaults.standard.removeObject(forKey: Self.key)
        }
        self.choice = choice
        code = choice ?? Self.deviceLanguage
        bundle = Self.bundle(code)
        locale = Self.locale(code)
    }

    /// Some texts of the system, such as the menus of the Mac app, stay in the language that the app started with.
    var needsRestart: Bool { code != Self.startLanguage }

    /// What a language calls itself.
    static func name(_ code: String) -> String { Locale(identifier: code).localizedString(forIdentifier: code) ?? code }

    private static var startLanguage: String { Bundle.main.preferredLocalizations.first ?? "en" }

    /// Only right while the app has no value of its own.
    private static var deviceLanguage: String { best(for: UserDefaults.standard.stringArray(forKey: key) ?? []) }

    private static func best(for preferences: [String]) -> String {
        Bundle.preferredLocalizations(from: all, forPreferences: preferences).first ?? "en"
    }

    private static func bundle(_ code: String) -> Bundle {
        Bundle.main.path(forResource: code, ofType: "lproj").flatMap(Bundle.init(path:)) ?? .main
    }

    private static func locale(_ code: String) -> Locale {
        // This one also has the user's own formats, such as the 24-hour clock.
        if code == startLanguage { return .current }
        var parts = Locale.Components(locale: .current)
        parts.languageComponents = Locale.Language.Components(identifier: code)
        parts.languageComponents.region = Locale.current.region
        return Locale(components: parts)
    }
}

/// A translated text from the app's Localizable.strings, which is in apple/Resources.
/// A view that shows it is drawn again when the language changes.
public func L(_ key: String, _ values: CVarArg...) -> String {
    let language = AppLanguage.current
    return String(format: language.bundle.localizedString(forKey: key, value: nil, table: nil), locale: language.locale, arguments: values)
}
