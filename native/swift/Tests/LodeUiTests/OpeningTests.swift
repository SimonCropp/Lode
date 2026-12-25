import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// What the system hands the app to open, as the managed side is told of it. Which app the
/// system hands a kind of link, or folders, to is the machine's own setting, and is left alone.
final class OpeningTests: XCTestCase {
    override func setUp() {
        super.setUp()
        _ = Polled()
    }

    /// A folder or a file by its path, as one typed after lode is, and a link as it was written.
    func testAFileOrFolderIsNamedByItsPathAndALinkAsItIs() {
        let link = "x-github-client://openRepo/https://github.com/SimonCropp/Lode?branch=main&filepath=src%2Freadme.md"

        let names = Opening.names([
            URL(fileURLWithPath: "/Users/alex/Code Folder", isDirectory: true),
            URL(fileURLWithPath: "/Users/alex/notes.txt"),
            URL(string: link)!
        ])

        XCTAssertEqual(names, ["/Users/alex/Code Folder", "/Users/alex/notes.txt", link])
    }

    /// One event for all that was handed over at once, each name apart from the next by a zero,
    /// which no path nor link has in it.
    func testWhatTheAppIsHandedIsReportedInOneEvent() {
        Runtime.shared.opened([
            URL(fileURLWithPath: "/Users/alex/Code Folder", isDirectory: true),
            URL(string: "git-client://clone?repo=https%3A%2F%2Fgithub.com%2FSimonCropp%2FLode")!
        ])

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_OPEN)])
        XCTAssertEqual(
            polled.events.map { polled.text($0) },
            ["/Users/alex/Code Folder\0git-client://clone?repo=https%3A%2F%2Fgithub.com%2FSimonCropp%2FLode"])
    }

    func testHandedNothingReportsNothing() {
        Runtime.shared.opened([])

        XCTAssertEqual(Polled().input.event_count, 0)
    }

    /// AppKit hands the app's delegate what it is to open, and asks it for the Dock's menu.
    func testTheAppsDelegateHandsOnWhatIsOpenedAndAnswersWithTheDocksMenu() throws {
        try requireWindowServer()
        let runtime = Runtime.shared
        let before = runtime.dockMenu
        defer { runtime.dockMenu = before }
        let delegate = AppDelegate(runtime: runtime, terminate: TerminateGuard({}))
        let menu = NSMenu()
        runtime.dockMenu = menu

        delegate.application(NSApplication.shared, open: [URL(fileURLWithPath: "/Users/alex/notes.txt")])

        let polled = Polled()
        XCTAssertEqual(polled.events.map { polled.text($0) }, ["/Users/alex/notes.txt"])
        XCTAssertTrue(delegate.applicationDockMenu(NSApplication.shared) === menu)
    }
}
