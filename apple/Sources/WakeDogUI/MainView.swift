import SwiftUI
import UniformTypeIdentifiers
import WakeDogCore
#if os(iOS)
import UIKit
#endif

public struct MainView: View {
    let model: AppModel
    @State private var licenseFor: ModelManifest?
    @State private var choosingFile = false

    public init(model: AppModel) { self.model = model }

    public var body: some View {
        Form {
            Section { ListeningPanel(model: model) }
            ForEach(model.words) { word in
                Section { WordCard(model: model, word: word) }
            }
            Section(L("more_words")) {
                ForEach(model.available) { word in
                    AvailableRow(word: word, task: model.task) { licenseFor = word }
                }
                if model.isLoadingShared {
                    Hint(L("shared_loading"))
                } else if model.shared == nil {
                    Button(L("shared_show"), systemImage: "person.2") { model.loadShared() }
                }
                VStack(alignment: .leading, spacing: 4) {
                    Button(L("import_file"), systemImage: "square.and.arrow.down") { choosingFile = true }
                        .disabled(!model.isCommonReady || model.task != nil)
                    if !model.isCommonReady { Hint(L("import_needs_download")) }
                    if let task = model.task, task.wordId == nil { Hint(L("importing")) }
                }
            }
            Section(L("recent_detections")) {
                if model.detections.isEmpty { Hint(L("no_detections")) }
                ForEach(model.detections) { detection in
                    LabeledContent(detection.displayName) {
                        Text(verbatim: detection.details)
                            .monospacedDigit()
                    }
                }
            }
            Section { LanguagePicker() }
            Section { Hint(L(Platform.backgroundHint)) }
        }
        .formStyle(.grouped)
        #if os(macOS)
        .frame(minWidth: 400, minHeight: 400)
        #else
        // With the default style, buttons look like plain text, and a tap anywhere in a row would press the one in it.
        .buttonStyle(.bordered)
        #endif
        .tint(.brand)
        .fileImporter(
            isPresented: $choosingFile, allowedContentTypes: [UTType(filenameExtension: "onnx") ?? .data]
        ) { result in
            if case let .success(url) = result { model.importWord(from: url) }
        }
        .dropDestination(for: URL.self) { urls, _ in
            guard let url = urls.first(where: { $0.pathExtension.lowercased() == "onnx" }) else { return false }
            model.importWord(from: url)
            return true
        }
        .sheet(item: $licenseFor) { word in
            LicenseSheet(word: word, common: model.catalog.common, includesCommon: !model.isCommonReady) {
                model.download(word)
            }
        }
        .alert(
            model.message ?? "",
            isPresented: Binding(get: { model.message != nil }, set: { if !$0 { model.message = nil } })
        ) {}
    }
}

private struct LanguagePicker: View {
    private let language = AppLanguage.current

    var body: some View {
        Picker(L("language"), selection: Binding(get: { language.choice }, set: { language.choose($0) })) {
            Text(L("language_system")).tag(String?.none)
            ForEach(AppLanguage.all, id: \.self) { Text(verbatim: AppLanguage.name($0)).tag(String?.some($0)) }
        }
        if language.needsRestart { Hint(L("language_restart")) }
    }
}

private struct ListeningPanel: View {
    let model: AppModel

    var body: some View {
        VStack(spacing: 10) {
            VStack(spacing: 4) {
                Text(model.highlighted.map { L("detected", $0.displayName) } ?? model.phase.title)
                    .font(.title.bold())
                    .foregroundStyle(model.highlighted == nil ? Color.primary : .brand)
                if let detection = model.highlighted {
                    Text(L("score", detection.score))
                } else if model.phase == .stopped, !model.canStart {
                    Text(L(model.words.isEmpty || !model.isCommonReady ? "download_first" : "enable_a_word"))
                }
            }
            .frame(minHeight: 64)
            if model.phase == .listening {
                Meter(value: model.level, mark: nil).accessibilityLabel(L("microphone_level"))
                Hint(L("microphone_status", model.microphoneName, model.processingMs))
            }
            if model.microphoneDenied {
                Text(L("microphone_needed")).foregroundStyle(.red)
                Link(L(Platform.openSettings), destination: Platform.settings)
            }
            if let error = model.listeningError { Text(L("listening_error", error)).foregroundStyle(.red) }
            if model.phase == .stopped {
                Button(L("start")) { model.start() }
                    .mainAction()
                    .disabled(!model.canStart)
            } else {
                Button(L("stop")) { model.stop() }.secondaryAction()
            }
        }
        .multilineTextAlignment(.center)
        .controlSize(.large)
        .frame(maxWidth: .infinity)
        .padding(.vertical, 8)
    }
}

private struct WordCard: View {
    let model: AppModel
    let word: ModelManifest
    @State private var confirmingDelete = false

    var body: some View {
        let threshold = model.threshold(word)
        let score = model.scores[word.id]
        Toggle(isOn: Binding(get: { model.isEnabled(word) }, set: { model.setEnabled(word, $0) })) {
            Text(word.displayName).font(.headline)
            Text(word.license?.label ?? L("imported"))
        }
        .toggleStyle(.switch)
        VStack(alignment: .leading, spacing: 6) {
            Meter(value: score?.recentPeak ?? 0, mark: threshold).accessibilityHidden(true)
            Text(score.map { L("score_now", $0.now, $0.recentPeak) } ?? L("score_idle"))
                .monospacedDigit()
                .foregroundStyle(.secondary)
        }
        VStack(alignment: .leading, spacing: 6) {
            Text(L("sensitivity", threshold)).monospacedDigit()
            // To the right is more sensitive, which means a lower score is enough.
            Slider(value: Binding(get: { 1 - threshold }, set: { model.setThreshold(word, 1 - $0) }), in: 0.05...0.95)
                .labelsHidden()
                .accessibilityLabel(L("sensitivity", threshold))
            HStack(alignment: .firstTextBaseline) {
                Hint(L("sensitivity_hint"))
                Spacer()
                Button(L("delete"), role: .destructive) { confirmingDelete = true }
                    .tint(.red)
                    .fixedSize()
                    .disabled(model.task != nil)
            }
        }
        // On an iPhone, a confirmation dialog is a small bubble that shows neither the question nor a way to cancel.
        .alert(L("delete_question", word.displayName), isPresented: $confirmingDelete) {
            Button(L("delete"), role: .destructive) { model.delete(word) }
            Button(L("cancel"), role: .cancel) {}
        }
    }
}

private struct AvailableRow: View {
    let word: ModelManifest
    let task: AppModel.ModelTask?
    let onDownload: () -> Void

    var body: some View {
        HStack {
            VStack(alignment: .leading) {
                Text(word.displayName)
                if let quality = word.quality { Hint(quality.summary(sharedBy: word.contributor)) }
                if let license = word.license { Hint(license.label) }
            }
            Spacer()
            if let task, task.wordId == word.id {
                ProgressView(value: task.progress).frame(width: 100)
            } else {
                Button(L("download"), action: onDownload).fixedSize().disabled(task != nil)
            }
        }
    }
}

private struct LicenseSheet: View {
    let word: ModelManifest
    let common: CommonModels
    let includesCommon: Bool
    let onAccept: () -> Void
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        #if os(macOS)
        VStack(alignment: .leading, spacing: 12) {
            details
            HStack {
                Spacer()
                cancel
                accept
            }
            .padding(.top, 8)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(20)
        .frame(width: 420)
        .tint(.brand)
        #else
        ScrollView {
            details
                .padding(20)
                .padding(.top, 8)
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        // The buttons stay in view while a long license scrolls, for example with large text.
        .safeAreaInset(edge: .bottom) {
            VStack(spacing: 8) {
                accept.mainAction()
                cancel.secondaryAction()
            }
            .padding(.horizontal, 20)
            .padding(.vertical, 12)
            .background(.bar)
        }
        .presentationDetents([.fraction(0.75), .large])
        .presentationBackground(Color(uiColor: .secondarySystemBackground))
        .tint(.brand)
        #endif
    }

    private var details: some View {
        let license = word.license ?? common.license
        return VStack(alignment: .leading, spacing: 12) {
            Text(L("license_title", word.displayName)).font(.title3.bold())
            Text(verbatim: "\(license.name) (\(license.id))").foregroundStyle(.secondary)
            if license.nonCommercial { Text(L("license_non_commercial")) }
            if let quality = word.quality { Text(quality.summary(sharedBy: word.contributor)) }
            Text(L("license_attribution", word.attribution ?? common.attribution))
            if includesCommon { Text(L("license_common", common.attribution)) }
            HStack(spacing: 16) {
                if let url = license.url.flatMap(URL.init(string:)) { WebLink(L("license_text"), url) }
                if let url = URL(string: word.source ?? common.source) { WebLink(L("license_source"), url) }
            }
        }
    }

    private var accept: some View {
        Button(L("license_accept")) {
            onAccept()
            dismiss()
        }
        .keyboardShortcut(.defaultAction)
    }

    private var cancel: some View {
        Button(L("cancel"), role: .cancel) { dismiss() }.keyboardShortcut(.cancelAction)
    }
}

private extension Quality {
    /// Helps to decide whether to try a shared word.
    func summary(sharedBy contributor: String?) -> String {
        let gradeName = switch grade {
        case "good": L("grade_good")
        case "fair": L("grade_fair")
        case "experimental": L("grade_experimental")
        default: L("grade_unmeasured")
        }
        var lines = [contributor.map { L("shared_by", $0, gradeName) } ?? L("shared_by_others", gradeName)]
        if let quiet, let noisy { lines.append(L("quality_heard", quiet * 100, noisy * 100)) }
        lines.append(L("quality_alarms", falseAlarms, speechHours))
        lines.append(realVoices.map { L("quality_real_voices", $0.heard, $0.said, $0.people) } ?? L("quality_no_real_voices"))
        return lines.joined(separator: "\n")
    }
}

/// A link that opens the browser, with an icon so that it does not look like a button of the app.
private struct WebLink: View {
    let title: String
    let url: URL

    init(_ title: String, _ url: URL) {
        self.title = title
        self.url = url
    }

    var body: some View {
        Link(destination: url) { Label(title, systemImage: "arrow.up.right.square") }.font(.callout)
    }
}

/// What differs between the Mac and the iPhone.
private enum Platform {
    #if os(macOS)
    static let backgroundHint = "background_hint_mac"
    static let openSettings = "open_settings_mac"
    static let settings = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")!
    #else
    static let backgroundHint = "background_hint_phone"
    static let openSettings = "open_settings_phone"
    static let settings = URL(string: UIApplication.openSettingsURLString)!
    #endif
}

private extension View {
    /// The button that most people want on this screen.
    @ViewBuilder func mainAction() -> some View {
        #if os(macOS)
        buttonStyle(.borderedProminent)
        #else
        buttonStyle(WideButton(isMain: true))
        #endif
    }

    @ViewBuilder func secondaryAction() -> some View {
        #if os(macOS)
        buttonStyle(.bordered)
        #else
        buttonStyle(WideButton(isMain: false))
        #endif
    }
}

#if os(iOS)
/// A button as wide as the screen allows. The system style puts white text on the light brown of dark mode, which is hard to read.
private struct WideButton: ButtonStyle {
    let isMain: Bool
    @Environment(\.isEnabled) private var isEnabled

    func makeBody(configuration: Configuration) -> some View {
        let isFilled = isMain && isEnabled
        configuration.label
            .font(.headline)
            .multilineTextAlignment(.center)
            .foregroundStyle(isFilled ? Color.onBrand : isEnabled ? .brand : .secondary)
            .padding(.horizontal, 16)
            .padding(.vertical, 8)
            .frame(maxWidth: .infinity, minHeight: 50)
            .background(isFilled ? Color.brand : Color(uiColor: .tertiarySystemFill), in: .capsule)
            .contentShape(.capsule)
            .opacity(configuration.isPressed ? 0.6 : 1)
    }
}
#endif

/// A bar from 0 to 1 with an optional line at `mark`.
private struct Meter: View {
    let value: Float
    let mark: Double?

    var body: some View {
        GeometryReader { area in
            let reached = mark.map { Double(value) >= $0 } ?? true
            ZStack(alignment: .leading) {
                Rectangle().fill(.quaternary)
                Rectangle().fill(reached ? Color.brand : .secondary)
                    .frame(width: area.size.width * CGFloat(min(1, max(0, value))))
                if let mark {
                    Rectangle().fill(.primary).frame(width: 2).offset(x: area.size.width * mark - 1)
                }
            }
        }
        .frame(height: 10)
        .clipShape(.rect(cornerRadius: 5))
    }
}

private struct Hint: View {
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View { Text(text).font(.callout).foregroundStyle(.secondary) }
}

private extension Detection {
    /// The time and the score.
    var details: String {
        let locale = AppLanguage.current.locale
        let time = date.formatted(Date.FormatStyle(date: .omitted, time: .standard, locale: locale))
        return "\(time) · \(String(format: "%.2f", locale: locale, score))"
    }
}

private extension License {
    var label: String { nonCommercial ? L("non_commercial", id) : id }
}

private extension Color {
    /// The same brown as the Android app, lighter on a dark background.
    #if os(macOS)
    static let brand = Color(nsColor: NSColor(name: nil) { appearance in
        appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            ? NSColor(srgbRed: 1, green: 0.72, blue: 0.41, alpha: 1)
            : NSColor(srgbRed: 0.54, green: 0.29, blue: 0.03, alpha: 1)
    })
    #else
    static let brand = Color(uiColor: UIColor { traits in
        traits.userInterfaceStyle == .dark
            ? UIColor(red: 1, green: 0.72, blue: 0.41, alpha: 1)
            : UIColor(red: 0.54, green: 0.29, blue: 0.03, alpha: 1)
    })
    /// Text on top of `brand`.
    static let onBrand = Color(uiColor: UIColor { traits in
        traits.userInterfaceStyle == .dark ? UIColor(red: 0.18, green: 0.09, blue: 0, alpha: 1) : .white
    })
    #endif
}
