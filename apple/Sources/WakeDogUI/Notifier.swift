import AudioToolbox
import UserNotifications
#if os(macOS)
import AppKit
#endif

/// Tells the user about a detection: a sound on the Mac, a vibration on the iPhone and, when
/// allowed, a notification.
@MainActor
final class Notifier: NSObject, UNUserNotificationCenterDelegate {
    private static let pausedId = "paused"

    private let center = UNUserNotificationCenter.current()

    override init() {
        super.init()
        center.delegate = self
    }

    func requestPermission() {
        #if os(macOS)
        center.requestAuthorization(options: [.alert]) { _, _ in }
        #else
        center.requestAuthorization(options: [.alert, .sound]) { _, _ in }
        #endif
    }

    func show(_ detection: Detection) {
        let content = UNMutableNotificationContent()
        content.title = L("detected", detection.displayName)
        content.body = L("score", detection.score)
        // The Mac sound and the vibration also work without the notification permission.
        #if os(macOS)
        NSSound(named: "Glass")?.play()
        #else
        AudioServicesPlaySystemSound(kSystemSoundID_Vibrate)
        content.sound = .default
        #endif
        // The same identifier replaces the previous notification instead of piling them up.
        center.add(UNNotificationRequest(identifier: "detection", content: content, trigger: nil))
    }

    /// Says that listening paused while the app is not on screen.
    func showPaused() {
        let content = UNMutableNotificationContent()
        content.title = L("paused_title")
        content.body = L("paused_hint")
        content.sound = .default
        center.add(UNNotificationRequest(identifier: Self.pausedId, content: content, trigger: nil))
    }

    func clearPaused() {
        center.removeDeliveredNotifications(withIdentifiers: [Self.pausedId])
    }

    /// Without this, the system shows nothing while the app is in front.
    nonisolated func userNotificationCenter(
        _: UNUserNotificationCenter, willPresent _: UNNotification
    ) async -> UNNotificationPresentationOptions { [.banner, .list, .sound] }
}
