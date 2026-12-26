import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// What the user did, in whichever window, kept until the managed side asks, and handed over in
/// buffers it can read until it asks again. No window is opened: nothing here needs one.
final class RuntimeTests: XCTestCase {
    private let runtime = Runtime.shared

    override func setUp() {
        super.setUp()
        _ = Polled()
    }

    func testWhatHappenedIsHandedOverOldestFirstWithEverythingSaidOfIt() {
        runtime.queue(LODE_EVENT_MOUSE_DOWN, at: CGPoint(x: 12.5, y: 30), clicks: 2, modifiers: 9)
        runtime.queue(LODE_EVENT_WHEEL, at: CGPoint(x: 1, y: 2), modifiers: 1, amount: -3.5, precise: true)
        runtime.queue(LODE_EVENT_SCROLL_TO, id: 4, value: 120)
        runtime.queue(LODE_EVENT_COMMAND, id: -2)

        let polled = Polled()

        XCTAssertEqual(
            polled.kinds,
            [raw(LODE_EVENT_MOUSE_DOWN), raw(LODE_EVENT_WHEEL), raw(LODE_EVENT_SCROLL_TO), raw(LODE_EVENT_COMMAND)])
        guard polled.events.count == 4 else {
            return
        }

        let press = polled.events[0]
        XCTAssertEqual(press.x, 12.5)
        XCTAssertEqual(press.y, 30)
        XCTAssertEqual(press.clicks, 2)
        XCTAssertEqual(press.modifiers, 9)
        XCTAssertEqual(press.precise, 0)

        let wheel = polled.events[1]
        XCTAssertEqual(wheel.x, 1)
        XCTAssertEqual(wheel.y, 2)
        XCTAssertEqual(wheel.modifiers, 1)
        XCTAssertEqual(wheel.amount, -3.5)
        XCTAssertEqual(wheel.precise, 1)

        XCTAssertEqual(polled.events[2].id, 4)
        XCTAssertEqual(polled.events[2].value, 120)
        XCTAssertEqual(polled.events[3].id, -2)
    }

    /// As UTF-8 in one blob, each event saying where in it its own text is.
    func testWhatAKeyTypedComesWithIt() {
        runtime.queue(LODE_EVENT_KEY, id: 0, text: "a")
        runtime.queue(LODE_EVENT_KEY, id: 36)
        runtime.queue(LODE_EVENT_KEY, id: 14, modifiers: 4, text: "é")
        runtime.queue(LODE_EVENT_KEY, id: 0, text: "日本")

        let polled = Polled()

        XCTAssertEqual(polled.events.map { polled.text($0) }, ["a", "", "é", "日本"])
        XCTAssertEqual(polled.events.map { $0.text.length }, [1, 0, 2, 6])
        XCTAssertEqual(polled.events.map { $0.id }, [0, 36, 14, 0])
        XCTAssertEqual(polled.input.strings_length, 9)
    }

    func testAnEventIsHandedOverOnce() {
        runtime.queue(LODE_EVENT_CLOSE)
        runtime.queue(LODE_EVENT_KEY, text: "x")

        XCTAssertEqual(Polled().events.count, 2)

        let after = Polled().input
        XCTAssertEqual(after.event_count, 0)
        XCTAssertNil(after.events)
        XCTAssertEqual(after.strings_length, 0)
        XCTAssertNil(after.strings)
    }

    /// The managed side reads them after the call has returned, and handling one can put up a
    /// menu, which runs AppKit and queues more: none of that may move what it is still reading.
    func testWhatAPollHandedOverIsLeftAloneUntilTheNext() throws {
        runtime.queue(LODE_EVENT_KEY, id: 7, text: "kept")
        var input = LodeInput()
        runtime.poll(into: &input)

        runtime.queue(LODE_EVENT_KEY, id: 8, text: "queued since")

        XCTAssertEqual(input.event_count, 1)
        let events = try XCTUnwrap(input.events)
        let event = events.pointee
        XCTAssertEqual(event.id, 7)
        XCTAssertEqual(
            StringBlob(input.strings, length: input.strings_length).text(offset: event.text.offset, length: event.text.length),
            "kept")

        let next = Polled()
        XCTAssertEqual(next.events.map { next.text($0) }, ["queued since"])
    }

    /// The size it would open at, and a pointer that is nowhere: -1 for both is how the managed
    /// side is told there is no row to light up.
    func testTheStateSampledOfAWindowNotYetOpenedIsThatItWouldOpenWith() {
        let state = Surface(id: 3, runtime: runtime).state()

        XCTAssertEqual(state.width, 1100)
        XCTAssertEqual(state.height, 700)
        XCTAssertEqual(state.pointer_x, -1)
        XCTAssertEqual(state.pointer_y, -1)
        XCTAssertEqual(state.minimized, 0)
        XCTAssertEqual(state.placement.known, 0)

        let sized = Surface(id: 4, runtime: runtime, size: CGSize(width: 800, height: 600)).state()
        XCTAssertEqual(sized.width, 800)
        XCTAssertEqual(sized.height, 600)
    }

    /// What is done in a window says which, so the managed side hands it to that window's tabs.
    /// A menu's command and a quit say none: they are for whichever is in front, and for all.
    func testAnEventSaysWhichWindowItIsFrom() {
        let surface = Surface(id: 4, runtime: runtime)
        surface.queue(LODE_EVENT_KEY, id: 36)
        runtime.queue(LODE_EVENT_KEY, window: 9, id: 48)
        runtime.target.command(NSMenuItem(title: "New Window", action: nil, keyEquivalent: ""))
        runtime.target.quit(nil)

        let polled = Polled()

        XCTAssertEqual(polled.events.map { $0.window }, [4, 9, 0, 0])
        XCTAssertEqual(polled.events.map { $0.id }, [36, 48, 0, 0])
    }

    func testWithNoWindowOpenNoneIsInFrontAndNoneAnswers() {
        XCTAssertEqual(Polled().input.front, 0)
        XCTAssertEqual(runtime.front, 0)
        XCTAssertTrue(runtime.windows.isEmpty)
        XCTAssertNil(runtime.surface(1))
        XCTAssertNil(runtime.spot(of: .zero, in: 1))

        // Shutting one that isn't open, or telling of one come to the front, is nothing.
        runtime.close(1)
        runtime.fronted(1)
        XCTAssertEqual(runtime.front, 0)
    }

    /// Before the application is up there is nothing to open a window of.
    func testNoWindowIsOpenedBeforeTheApplicationIsUp() {
        XCTAssertFalse(runtime.initialised)

        XCTAssertEqual(runtime.open(width: 800, height: 600, title: "Lode", placement: nil), 0)

        XCTAssertTrue(runtime.windows.isEmpty)
    }

    /// As a window's placement is counted, so where a tab dragged out of one is let go is
    /// where a window can be opened.
    func testAPointOfTheScreenIsCountedFromTheTopLeftOfThePrimaryDisplay() {
        let spot = Spots.spot(CGPoint(x: 120.4, y: 700.6), primaryHeight: 900)

        XCTAssertEqual(spot.screen_x, 120)
        XCTAssertEqual(spot.screen_y, 199)
        // Which window is there is looked up apart: none until it is.
        XCTAssertEqual(spot.window, 0)

        // A display to the left of the primary one, or above it, is at points below zero.
        let beyond = Spots.spot(CGPoint(x: -300, y: 1000), primaryHeight: 900)
        XCTAssertEqual(beyond.screen_x, -300)
        XCTAssertEqual(beyond.screen_y, -100)
    }

    /// A menu bar item of the managed side's own carries its id as its tag.
    func testAMenuBarItemIsReportedByItsTagAndQuitAsItself() {
        let item = NSMenuItem(title: "New Tab", action: nil, keyEquivalent: "")
        item.tag = 17

        runtime.target.command(item)
        runtime.target.quit(nil)

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_COMMAND), raw(LODE_EVENT_QUIT)])
        XCTAssertEqual(polled.events.first?.id, 17)
    }

    func testAPoppedUpMenusItemLeavesItsTagAsWhatWasPicked() {
        let item = NSMenuItem(title: "Rename…", action: nil, keyEquivalent: "")
        item.tag = 31
        runtime.pickedMenuItem = 0

        runtime.target.popupItem(item)

        XCTAssertEqual(runtime.pickedMenuItem, 31)
        // Answered there and then, to the call that showed the menu: nothing is queued for it.
        XCTAssertTrue(Polled().events.isEmpty)
    }

    /// AppKit's tab bar, from its own View > Show Tab Bar, was an empty strip over Lode's tabs.
    func testAppKitGivesNoWindowTabsOfItsOwn() {
        let before = NSWindow.allowsAutomaticWindowTabbing
        defer {
            NSWindow.allowsAutomaticWindowTabbing = before
        }

        NSWindow.allowsAutomaticWindowTabbing = true
        Runtime.refuseTabs()
        XCTAssertFalse(NSWindow.allowsAutomaticWindowTabbing)

        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 300),
            styleMask: [.titled],
            backing: .buffered,
            defer: true)
        window.isReleasedWhenClosed = false
        Surface.refuseTabs(window)
        XCTAssertEqual(window.tabbingMode, .disallowed)
    }

    func testWhatToCallForAResizeAndAtTheSessionsEndIsKept() {
        lodeOnResize { _, _, _ in }
        lodeOnSessionEnd { }

        XCTAssertNotNil(runtime.resized)
        XCTAssertNotNil(runtime.sessionEnding)

        lodeOnResize(nil)
        lodeOnSessionEnd(nil)

        XCTAssertNil(runtime.resized)
        XCTAssertNil(runtime.sessionEnding)
    }
}
