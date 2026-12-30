import AppKit
import UserNotifications

/// Tells the user about a detection with a sound and, when allowed, a notification.
@MainActor
final class Notifier: NSObject, UNUserNotificationCenterDelegate {
    private let center = UNUserNotificationCenter.current()

    override init() {
        super.init()
        center.delegate = self
    }

    func requestPermission() {
        center.requestAuthorization(options: [.alert]) { _, _ in }
    }

    func show(_ detection: Detection) {
        // Played here so that it also works without the notification permission.
        NSSound(named: "Glass")?.play()
        let content = UNMutableNotificationContent()
        content.title = L("detected", detection.displayName)
        content.body = L("score", detection.score)
        // The same identifier replaces the previous notification instead of piling them up.
        center.add(UNNotificationRequest(identifier: "detection", content: content, trigger: nil))
    }

    /// Without this, macOS shows nothing while the app is in front.
    nonisolated func userNotificationCenter(
        _: UNUserNotificationCenter, willPresent _: UNNotification
    ) async -> UNNotificationPresentationOptions { [.banner, .list] }
}
