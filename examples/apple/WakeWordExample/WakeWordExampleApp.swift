import SwiftUI
import WakeDog

@main
struct WakeWordExampleApp: App {
    var body: some Scene {
        WindowGroup { ContentView() }
    }
}

/// Listens while the app runs, on iPhone, iPad and Mac.
struct ContentView: View {
    @State private var listener: WakeWordListener?
    @State private var text = "Say your word."

    var body: some View {
        Text(text)
            .padding()
            .frame(minWidth: 300, minHeight: 200)
            .onAppear(perform: listen)
    }

    private func listen() {
        guard listener == nil else { return }
        // Put your word model next to this file.
        guard let model = Bundle.main.url(forResource: "my_word", withExtension: "onnx") else {
            text = "There is no my_word.onnx in the app."
            return
        }
        do {
            let listener = try WakeWordListener(WakeWord(model)) { detection in
                // Your code goes here.
                text += "\nHeard \(detection.word) (\(detection.score))"
            }
            listener.start()
            self.listener = listener
        } catch {
            text = error.localizedDescription
        }
    }
}
