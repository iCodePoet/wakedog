import SwiftUI

@main
struct WakeDogApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate

    var body: some Scene {
        Window("WakeDog", id: "main") {
            switch delegate.model {
            case let .success(model): MainView(model: model)
            case let .failure(error): ContentUnavailableView("WakeDog", systemImage: "exclamationmark.triangle", description: Text(error.localizedDescription))
            }
        }
        .defaultSize(width: 480, height: 720)
        .windowResizability(.contentMinSize)

        MenuBarExtra {
            if case let .success(model) = delegate.model { MenuContent(model: model) }
        } label: {
            if case let .success(model) = delegate.model { MenuBarIcon(model: model) }
        }
    }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    let model = Result { try AppModel() }

    /// WakeDog keeps listening from the menu bar when its window is closed.
    func applicationShouldTerminateAfterLastWindowClosed(_: NSApplication) -> Bool { false }
}

private struct MenuBarIcon: View {
    private static let listening = template("MenuBarListening")
    private static let idle = template("MenuBarIdle")

    let model: AppModel

    /// A one-color picture that macOS tints to match the menu bar.
    private static func template(_ name: String) -> NSImage {
        let image = NSImage(named: name) ?? NSImage()
        image.isTemplate = true
        return image
    }

    var body: some View {
        // The dog lifts an ear while it listens.
        Image(nsImage: model.phase == .listening ? Self.listening : Self.idle)
            .accessibilityLabel(model.phase.title)
    }
}

private struct MenuContent: View {
    let model: AppModel
    @Environment(\.openWindow) private var openWindow

    var body: some View {
        Text(model.phase.title)
        if model.phase == .stopped {
            Button(L("start")) { model.start() }.disabled(!model.canStart)
        } else {
            Button(L("stop")) { model.stop() }
        }
        Divider()
        Button(L("open")) {
            openWindow(id: "main")
            NSApp.activate()
        }
        Button(L("quit")) { NSApp.terminate(nil) }.keyboardShortcut("q")
    }
}

extension AppModel.Phase {
    var title: String {
        switch self {
        case .stopped: L("phase_stopped")
        case .starting: L("phase_starting")
        case .listening: L("phase_listening")
        case .waitingForMicrophone: L("phase_waiting")
        }
    }
}
