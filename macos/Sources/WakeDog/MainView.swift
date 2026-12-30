import SwiftUI
import UniformTypeIdentifiers
import WakeDogCore

struct MainView: View {
    let model: AppModel
    @State private var licenseFor: ModelManifest?
    @State private var choosingFile = false

    private var available: [ModelManifest] {
        model.catalog.words.filter { word in !model.isCommonReady || !model.words.contains { $0.id == word.id } }
    }

    var body: some View {
        Form {
            Section { ListeningPanel(model: model) }
            ForEach(model.words) { word in
                Section { WordCard(model: model, word: word) }
            }
            Section(L("more_words")) {
                ForEach(available) { word in
                    AvailableRow(word: word, task: model.task) { licenseFor = word }
                }
                VStack(alignment: .leading, spacing: 4) {
                    Button(L("import_file")) { choosingFile = true }
                        .disabled(!model.isCommonReady || model.task != nil)
                    if !model.isCommonReady { Hint(L("import_needs_download")) }
                    if let task = model.task, task.wordId == nil { Hint(L("importing")) }
                }
            }
            Section(L("recent_detections")) {
                if model.detections.isEmpty { Hint(L("no_detections")) }
                ForEach(model.detections) { detection in
                    LabeledContent(detection.displayName) {
                        Text(verbatim: "\(detection.date.formatted(date: .omitted, time: .standard)) · \(String(format: "%.2f", detection.score))")
                            .monospacedDigit()
                    }
                }
            }
            Section { Hint(L("background_hint")) }
        }
        .formStyle(.grouped)
        .frame(minWidth: 400, minHeight: 400)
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
                Link(L("open_settings"), destination: URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone")!)
            }
            if let error = model.listeningError { Text(L("listening_error", error)).foregroundStyle(.red) }
            if model.phase == .stopped {
                Button(L("start")) { model.start() }
                    .buttonStyle(.borderedProminent)
                    .disabled(!model.canStart)
            } else {
                Button(L("stop")) { model.stop() }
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
                    .disabled(model.task != nil)
            }
        }
        .confirmationDialog(L("delete_question", word.displayName), isPresented: $confirmingDelete) {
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
                if let license = word.license { Hint(license.label) }
            }
            Spacer()
            if let task, task.wordId == word.id {
                ProgressView(value: task.progress).frame(width: 100)
            } else {
                Button(L("download"), action: onDownload).disabled(task != nil)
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
        let license = word.license ?? common.license
        VStack(alignment: .leading, spacing: 12) {
            Text(L("license_title", word.displayName)).font(.headline)
            Text(verbatim: "\(license.name) (\(license.id))")
            if license.nonCommercial { Text(L("license_non_commercial")) }
            Text(L("license_attribution", word.attribution ?? common.attribution))
            if includesCommon { Text(L("license_common", common.attribution)) }
            HStack(spacing: 16) {
                if let url = license.url.flatMap(URL.init(string:)) { Link(L("license_text"), destination: url) }
                if let url = URL(string: word.source ?? common.source) { Link(L("license_source"), destination: url) }
            }
            HStack {
                Spacer()
                Button(L("cancel"), role: .cancel) { dismiss() }.keyboardShortcut(.cancelAction)
                Button(L("license_accept")) {
                    onAccept()
                    dismiss()
                }
                .keyboardShortcut(.defaultAction)
            }
            .padding(.top, 8)
        }
        .fixedSize(horizontal: false, vertical: true)
        .padding(20)
        .frame(width: 420)
        .tint(.brand)
    }
}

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

private extension License {
    var label: String { nonCommercial ? L("non_commercial", id) : id }
}

private extension Color {
    /// The same brown as the Android app, lighter on a dark background.
    static let brand = Color(nsColor: NSColor(name: nil) { appearance in
        appearance.bestMatch(from: [.aqua, .darkAqua]) == .darkAqua
            ? NSColor(srgbRed: 1, green: 0.72, blue: 0.41, alpha: 1)
            : NSColor(srgbRed: 0.54, green: 0.29, blue: 0.03, alpha: 1)
    })
}
