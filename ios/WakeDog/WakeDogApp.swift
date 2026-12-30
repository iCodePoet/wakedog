import SwiftUI
import WakeDogUI

@main
struct WakeDogApp: App {
    @State private var model = Result { try AppModel() }
    @Environment(\.scenePhase) private var scenePhase

    var body: some Scene {
        WindowGroup {
            NavigationStack {
                switch model {
                case let .success(model): MainView(model: model).navigationTitle("WakeDog").navigationBarTitleDisplayMode(.inline)
                case let .failure(error): ContentUnavailableView("WakeDog", systemImage: "exclamationmark.triangle", description: Text(error.localizedDescription))
                }
            }
        }
        .onChange(of: scenePhase) {
            if scenePhase == .background, case let .success(model) = model { model.notifyIfPaused() }
        }
    }
}
