import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// What a resize was last reported as. A global, because what `lode_on_resize` is handed is a C
/// function, which can hold on to nothing.
private var resizedTo: [Float] = []

/// The window's content: what a press, a key and a turn of the wheel are reported as, and where
/// the scrollbars are put. The view is in a window, since a press is the window's until the view
/// is asked where in itself it landed, but the window is never shown.
final class CanvasViewTests: XCTestCase {
    private let runtime = Runtime.shared
    private var view: CanvasView!
    private var window: NSWindow!

    override func setUpWithError() throws {
        try super.setUpWithError()
        try requireWindowServer()
        _ = Polled()
        view = CanvasView(runtime: runtime, frame: NSRect(x: 0, y: 0, width: 400, height: 300))
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 300),
            styleMask: [.borderless],
            backing: .buffered,
            defer: true)
        window.isReleasedWhenClosed = false
        window.contentView = view
    }

    override func tearDown() {
        // The runtime is the process's one: left with this test's view, the next test's poll
        // would report a size and scrollbars that are gone.
        runtime.shutdown()
        lodeOnResize(nil)
        window = nil
        view = nil
        super.tearDown()
    }

    private func mouse(
        _ type: NSEvent.EventType,
        x: CGFloat,
        y: CGFloat,
        holding: NSEvent.ModifierFlags = [],
        clicks: Int = 1) throws -> NSEvent {
        try XCTUnwrap(NSEvent.mouseEvent(
            with: type,
            location: NSPoint(x: x, y: y),
            modifierFlags: holding,
            timestamp: 0,
            windowNumber: window.windowNumber,
            context: nil,
            eventNumber: 0,
            clickCount: clicks,
            pressure: 1))
    }

    private func key(_ characters: String, code: UInt16, holding: NSEvent.ModifierFlags = []) throws -> NSEvent {
        try XCTUnwrap(NSEvent.keyEvent(
            with: .keyDown,
            location: .zero,
            modifierFlags: holding,
            timestamp: 0,
            windowNumber: window.windowNumber,
            context: nil,
            characters: characters,
            charactersIgnoringModifiers: characters,
            isARepeat: false,
            keyCode: code))
    }

    private func wheel(_ units: CGScrollEventUnit, _ amount: Int32) throws -> NSEvent {
        let moved = try XCTUnwrap(CGEvent(
            scrollWheelEvent2Source: nil,
            units: units,
            wheelCount: 1,
            wheel1: amount,
            wheel2: 0,
            wheel3: 0))
        return try XCTUnwrap(NSEvent(cgEvent: moved))
    }

    /// The managed side lays the window out from the top left, and AppKit counts a window's
    /// points up from the bottom: a press near the top is one a long way up.
    func testAPressIsReportedWhereItLandedCountedFromTheTopLeft() throws {
        view.mouseDown(with: try mouse(.leftMouseDown, x: 40, y: 250, holding: [.shift, .command], clicks: 2))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_MOUSE_DOWN)])
        guard let press = polled.events.first else {
            return
        }

        XCTAssertEqual(press.x, 40)
        XCTAssertEqual(press.y, 50)
        XCTAssertEqual(press.clicks, 2)
        XCTAssertEqual(press.modifiers, flags([LODE_MODIFIER_SHIFT, LODE_MODIFIER_COMMAND]))
    }

    /// Control and a click is the secondary button, as everywhere on a Mac.
    func testEachButtonAndADragHasAKindOfItsOwn() throws {
        view.mouseUp(with: try mouse(.leftMouseUp, x: 1, y: 1))
        view.mouseDragged(with: try mouse(.leftMouseDragged, x: 1, y: 1))
        view.rightMouseDown(with: try mouse(.rightMouseDown, x: 1, y: 1))
        view.mouseDown(with: try mouse(.leftMouseDown, x: 1, y: 1, holding: [.control]))

        XCTAssertEqual(
            Polled().kinds,
            [raw(LODE_EVENT_MOUSE_UP), raw(LODE_EVENT_MOUSE_DRAGGED), raw(LODE_EVENT_RIGHT_DOWN), raw(LODE_EVENT_RIGHT_DOWN)])
    }

    func testTheKeysHeldAreReportedAsTheHeadersFlags() throws {
        let held: [(NSEvent.ModifierFlags, [LodeModifiers])] = [
            ([], []),
            ([.shift], [LODE_MODIFIER_SHIFT]),
            ([.control], [LODE_MODIFIER_CONTROL]),
            ([.option], [LODE_MODIFIER_OPTION]),
            ([.command], [LODE_MODIFIER_COMMAND]),
            (
                [.shift, .control, .option, .command],
                [LODE_MODIFIER_SHIFT, LODE_MODIFIER_CONTROL, LODE_MODIFIER_OPTION, LODE_MODIFIER_COMMAND]),
            // Caps lock, and what an arrow key comes with, are not ones the managed side hears of.
            ([.capsLock, .function, .numericPad], [])
        ]
        for (holding, expected) in held {
            let event = try mouse(.leftMouseDown, x: 0, y: 0, holding: holding)
            XCTAssertEqual(CanvasView.modifiers(event), flags(expected), "\(holding.rawValue)")
        }
    }

    func testAKeyIsReportedByItsCodeWithWhatItTyped() throws {
        view.keyDown(with: try key("a", code: 0))
        view.keyDown(with: try key("A", code: 0, holding: [.shift]))
        view.keyDown(with: try key(" ", code: 49))
        view.keyDown(with: try key("é", code: 14, holding: [.option]))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, Array(repeating: raw(LODE_EVENT_KEY), count: 4))
        XCTAssertEqual(polled.events.map { $0.id }, [0, 0, 49, 14])
        XCTAssertEqual(polled.events.map { polled.text($0) }, ["a", "A", " ", "é"])
        XCTAssertEqual(
            polled.events.map { $0.modifiers },
            [0, raw(LODE_MODIFIER_SHIFT), 0, raw(LODE_MODIFIER_OPTION)])
    }

    /// An arrow's "character" is a private code point, and return, delete and escape are
    /// controls. A letter typed with Command or Control held is a shortcut nobody claimed. Sent
    /// along as text, each would be typed into the name being looked for among the files.
    func testAKeyThatTypesNothingComesWithNoText() throws {
        view.keyDown(with: try key("\u{F701}", code: 125, holding: [.function, .numericPad]))
        view.keyDown(with: try key("\r", code: 36))
        view.keyDown(with: try key("\u{7F}", code: 51))
        view.keyDown(with: try key("\u{1B}", code: 53))
        view.keyDown(with: try key("k", code: 40, holding: [.command]))
        view.keyDown(with: try key("k", code: 40, holding: [.control]))

        let polled = Polled()
        XCTAssertEqual(polled.events.map { $0.id }, [125, 36, 51, 53, 40, 40])
        XCTAssertEqual(polled.events.map { polled.text($0) }, ["", "", "", "", "", ""])
        XCTAssertEqual(polled.input.strings_length, 0)
    }

    /// Down the content is positive, where AppKit counts up the screen. A trackpad reports
    /// points and a wheel lines, and the managed side scrolls by a different amount for each.
    func testTheWheelIsReportedDownPositiveSayingWhetherItIsInPoints() throws {
        view.scrollWheel(with: try wheel(.pixel, -12))
        view.scrollWheel(with: try wheel(.pixel, 12))
        view.scrollWheel(with: try wheel(.line, -3))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, Array(repeating: raw(LODE_EVENT_WHEEL), count: 3))
        guard polled.events.count == 3 else {
            return
        }

        XCTAssertGreaterThan(polled.events[0].amount, 0)
        XCTAssertLessThan(polled.events[1].amount, 0)
        XCTAssertGreaterThan(polled.events[2].amount, 0)
        XCTAssertEqual(polled.events.map { $0.precise }, [1, 1, 0])
    }

    func testAWheelThatDidNotTurnIsNotReported() throws {
        view.scrollWheel(with: try wheel(.pixel, 0))

        XCTAssertTrue(Polled().events.isEmpty)
    }

    /// Edit > Copy and Edit > Select All go to whatever has the keyboard, which here is the
    /// files. Cut and Paste are left unanswered, so AppKit greys them while it is.
    func testCopyAndSelectAllAreAnsweredAndReportedAsCommands() {
        XCTAssertTrue(view.acceptsFirstResponder)
        XCTAssertTrue(view.responds(to: #selector(NSText.copy(_:))))
        XCTAssertTrue(view.responds(to: #selector(NSResponder.selectAll(_:))))
        XCTAssertFalse(view.responds(to: #selector(NSText.cut(_:))))
        XCTAssertFalse(view.responds(to: #selector(NSText.paste(_:))))

        view.copy(nil)
        view.selectAll(nil)

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_COMMAND), raw(LODE_EVENT_COMMAND)])
        XCTAssertEqual(polled.events.map { $0.id }, [raw(LODE_COMMAND_COPY), raw(LODE_COMMAND_SELECT_ALL)])
    }

    /// Without the last, the first click on a file in a window behind another only raised it.
    func testItIsLaidOutFromTheTopAndTakesTheClickThatBringsItForward() {
        XCTAssertTrue(view.isFlipped)
        XCTAssertTrue(view.acceptsFirstMouse(for: nil))
    }

    func testThePollReportsTheContentsSize() {
        runtime.view = view

        let input = Polled().input

        XCTAssertEqual(input.width, 400)
        XCTAssertEqual(input.height, 300)
        // And no pointer: with no window of the runtime's own there is nowhere for it to be.
        XCTAssertEqual(input.pointer_x, -1)
        XCTAssertEqual(input.pointer_y, -1)
    }

    func testEachScrollbarListedIsPutWhereTheFrameSaysWithItsKnobWhereTheRowsAre() throws {
        var screen = TestScreen()
        screen.scroller(3, 385, 10, 15, 280, top: 150, visible: 100, total: 400)
        runtime.view = view

        runtime.position(screen.frame)

        XCTAssertEqual(view.subviews.count, 1)
        let scroller = try XCTUnwrap(view.subviews.first as? NSScroller)
        XCTAssertEqual(scroller.frame, NSRect(x: 385, y: 10, width: 15, height: 280))
        XCTAssertEqual(scroller.doubleValue, 0.5, accuracy: 0.001)
        XCTAssertEqual(scroller.knobProportion, 0.25, accuracy: 0.001)
        XCTAssertFalse(scroller.isHidden)
        XCTAssertTrue(scroller.isEnabled)
    }

    /// Hidden rather than taken out, and the same one shown again: a folder that fits and then
    /// doesn't, as files are added to it, is not a new scrollbar every time.
    func testAScrollbarNoLongerListedIsHiddenAndComesBackWhenItIs() throws {
        var listing = TestScreen()
        listing.scroller(3, 385, 10, 15, 280, top: 0, visible: 100, total: 400)
        runtime.view = view
        runtime.position(listing.frame)
        let scroller = try XCTUnwrap(view.subviews.first)

        runtime.position(TestScreen().frame)
        XCTAssertTrue(scroller.isHidden)

        runtime.position(listing.frame)
        XCTAssertFalse(scroller.isHidden)
        XCTAssertEqual(view.subviews.count, 1)
    }

    /// A press in the slot, which AppKit follows itself and then says where the knob went, and a
    /// drag of the knob, which is reported as it goes. Both as the points to show from.
    func testAScrollbarMovedIsReportedAsWhereToShowFrom() throws {
        var screen = TestScreen()
        screen.scroller(3, 385, 10, 15, 280, top: 0, visible: 100, total: 400)
        let frame = screen.frame
        runtime.view = view
        view.model = frame
        runtime.position(frame)
        let scroller = try XCTUnwrap(view.subviews.first as? KnobScroller)

        scroller.doubleValue = 0.5
        runtime.target.scrolled(scroller)
        scroller.knobDragged?(0.25)

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_SCROLL_TO), raw(LODE_EVENT_SCROLL_TO)])
        XCTAssertEqual(polled.events.map { $0.id }, [3, 3])
        XCTAssertEqual(polled.events.map { $0.value }, [150, 75])
    }

    /// AppKit follows a drag of the window's edge in a loop of its own, so this is the managed
    /// side's only chance to lay the window out for each size it passes through.
    func testAResizeIsHandedToTheManagedSideWithTheContentsSize() {
        resizedTo = []
        lodeOnResize { width, height in
            resizedTo = [width, height]
        }
        runtime.view = view

        WindowDelegate(runtime: runtime).windowDidResize(Notification(name: NSWindow.didResizeNotification, object: window))

        XCTAssertEqual(resizedTo, [400, 300])
    }

    /// Reported rather than obeyed: the managed side saves the tabs, then shuts the window.
    func testTheCloseButtonIsReportedAndTheWindowLeftOpen() {
        let delegate = WindowDelegate(runtime: runtime)

        XCTAssertFalse(delegate.windowShouldClose(window))

        XCTAssertEqual(Polled().kinds, [raw(LODE_EVENT_CLOSE)])
    }
}
