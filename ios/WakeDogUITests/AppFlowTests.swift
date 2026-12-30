import XCTest

/// Uses the app like a person would: downloads "hey jarvis", then starts and stops listening.
/// Needs the internet, and starts from a fresh install.
final class AppFlowTests: XCTestCase {
    private let app = XCUIApplication()

    private func keepScreenshot(_ name: String) {
        let attachment = XCTAttachment(screenshot: app.screenshot())
        attachment.name = name
        attachment.lifetime = .keepAlways
        add(attachment)
    }

    func testDownloadsAWordAndListens() {
        continueAfterFailure = false
        app.launchArguments = ["-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
        app.launch()

        let start = app.buttons["Start listening"]
        XCTAssertTrue(start.waitForExistence(timeout: 20))
        XCTAssertFalse(start.isEnabled, "There is no word to listen for yet")
        keepScreenshot("1-first-start")

        let showShared = app.buttons["Show words that others shared"]
        for _ in 0 ..< 5 where !showShared.isHittable { app.swipeUp() }
        let sharedWord = app.staticTexts.matching(NSPredicate(format: "label BEGINSWITH 'Shared by'")).firstMatch
        // GitHub limits how often one address may download, and CI computers share theirs with many others.
        for _ in 0 ..< 5 {
            showShared.tap()
            if sharedWord.waitForExistence(timeout: 20) { break }
            let close = app.alerts.buttons.firstMatch
            if close.exists { close.tap() }
        }
        XCTAssertTrue(sharedWord.exists, "The shared words did not appear")
        keepScreenshot("1-shared")
        for _ in 0 ..< 5 where !start.isHittable { app.swipeDown() }

        app.buttons["Download"].firstMatch.tap()
        let accept = app.buttons["Accept and download"]
        XCTAssertTrue(accept.waitForExistence(timeout: 20))
        XCTAssertTrue(app.staticTexts["License of “hey jarvis”"].exists)
        keepScreenshot("2-license")
        accept.tap()

        XCTAssertTrue(app.switches.firstMatch.waitForExistence(timeout: 120), "The download did not finish")
        keepScreenshot("3-downloaded")

        start.tap()
        // iOS asks about the microphone and then about notifications.
        let allow = XCUIApplication(bundleIdentifier: "com.apple.springboard").buttons["Allow"].firstMatch
        for _ in 0 ..< 2 where allow.waitForExistence(timeout: 10) {
            allow.tap()
            _ = allow.waitForNonExistence(timeout: 5)
        }
        // A simulator on a computer without a microphone has nothing to listen to.
        let listening = app.staticTexts.matching(NSPredicate(format: "label IN %@", ["Listening…", "Waiting for a microphone…"]))
        XCTAssertTrue(listening.firstMatch.waitForExistence(timeout: 20))
        keepScreenshot("4-listening")

        app.buttons["Stop"].tap()
        XCTAssertTrue(app.staticTexts["Not listening"].waitForExistence(timeout: 10))
    }
}
