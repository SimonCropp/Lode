import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// The boxes to type in: where each is put, what it is made to say and when, which keys it hands
/// on, and when the keyboard is moved. The window is never shown, so nothing here is typed by a
/// keyboard: what a key does to a box is AppKit's own.
final class FieldsTests: XCTestCase {
    private var surface: Surface!
    private var view: CanvasView!
    private var window: NSWindow!

    override func setUpWithError() throws {
        try super.setUpWithError()
        try requireWindowServer()
        _ = Polled()
        surface = Surface(id: 5, runtime: Runtime.shared)
        view = CanvasView(surface: surface, frame: NSRect(x: 0, y: 0, width: 400, height: 300))
        window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 400, height: 300),
            styleMask: [.borderless],
            backing: .buffered,
            defer: true)
        window.isReleasedWhenClosed = false
        window.contentView = view
    }

    override func tearDown() {
        surface.close()
        window = nil
        view = nil
        surface = nil
        super.tearDown()
    }

    private func place(_ screen: TestScreen) {
        surface.fields.position(screen.frame, in: view)
    }

    /// A box of one line is as high as a line of its font, centred down the rectangle the frame
    /// gave, as an item of text is; one of several lines fills its rectangle.
    func testEachBoxListedIsPutWhereTheFrameSays() throws {
        var screen = TestScreen()
        screen.field(1, 10, 20, 200, 30, text: "Lode")
        screen.field(2, 10, 80, 200, 90, text: "one\ntwo", flags: [LODE_FIELD_MULTILINE])

        place(screen)

        XCTAssertEqual(view.subviews.count, 2)
        let line = try XCTUnwrap(surface.fields.box(1))
        let high = Fonts.lineHeight(raw(LODE_FONT_BODY))
        XCTAssertEqual(line.view.frame.minX, 10)
        XCTAssertEqual(line.view.frame.width, 200)
        XCTAssertEqual(line.view.frame.height, high)
        XCTAssertEqual(line.view.frame.midY, 35, accuracy: 1)
        XCTAssertEqual(line.text, "Lode")

        let block = try XCTUnwrap(surface.fields.box(2))
        XCTAssertEqual(block.view.frame, NSRect(x: 10, y: 80, width: 200, height: 90))
        XCTAssertEqual(block.text, "one\ntwo")
    }

    /// Hidden rather than taken out, and the same one shown again, with what was typed in it.
    func testABoxNoLongerListedIsHiddenAndComesBackWhenItIs() throws {
        var screen = TestScreen()
        screen.field(1, 10, 20, 200, 30, text: "Lode")
        place(screen)
        let box = try XCTUnwrap(surface.fields.box(1))

        place(TestScreen())
        XCTAssertTrue(box.view.isHidden)

        place(screen)
        XCTAssertFalse(box.view.isHidden)
        XCTAssertEqual(view.subviews.count, 1)
        XCTAssertTrue(surface.fields.box(1) === box)
    }

    /// What is typed is the box's own: a frame that hands back what the box reported, a poll
    /// late, does not put back what has been typed over since. Only a frame whose revision is
    /// another's changes what the box says.
    func testWhatABoxSaysIsChangedOnlyByAFrameOfAnotherRevision() throws {
        var first = TestScreen()
        first.field(1, 10, 20, 200, 30, text: "Lo", revision: 1)
        place(first)
        let box = try XCTUnwrap(surface.fields.box(1))
        let field = try XCTUnwrap(box.view as? NSTextField)
        field.stringValue = "Lode"

        place(first)
        XCTAssertEqual(box.text, "Lode")

        var cleared = TestScreen()
        cleared.field(1, 10, 20, 200, 30, text: "", revision: 2)
        place(cleared)
        XCTAssertEqual(box.text, "")
    }

    func testWhatIsTypedIsReportedAsAllTheBoxNowSays() throws {
        var screen = TestScreen()
        screen.field(4, 10, 20, 200, 30)
        place(screen)
        let box = try XCTUnwrap(surface.fields.box(4) as? LineBox)
        let field = try XCTUnwrap(box.view as? NSTextField)
        _ = Polled()

        field.stringValue = "naïve ☕"
        box.controlTextDidChange(Notification(name: NSControl.textDidChangeNotification, object: field))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_FIELD_CHANGED)])
        XCTAssertEqual(polled.events.first?.id, 4)
        XCTAssertEqual(polled.events.first.map { polled.text($0) }, "naïve ☕")
    }

    /// Escape and Tab from any box, and from a box of one line Return, with Option too, the
    /// arrows up and down, the page keys, Home and End: a list under a box is moved through
    /// without leaving the box. A box of several lines keeps Return and the arrows, which are a
    /// new line and the caret's.
    func testTheKeysABoxHasNoUseForAreHandedOnByTheirKeyCodes() {
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.cancelOperation(_:)), multiline: false), 53)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.cancelOperation(_:)), multiline: true), 53)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.insertTab(_:)), multiline: true), 48)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.insertBacktab(_:)), multiline: false), 48)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.insertNewline(_:)), multiline: false), 36)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.moveUp(_:)), multiline: false), 126)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.moveDown(_:)), multiline: false), 125)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.pageUp(_:)), multiline: false), 116)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.pageDown(_:)), multiline: false), 121)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.insertNewlineIgnoringFieldEditor(_:)), multiline: false), 36)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.scrollToBeginningOfDocument(_:)), multiline: false), 115)
        XCTAssertEqual(FieldKeys.code(for: #selector(NSResponder.scrollToEndOfDocument(_:)), multiline: false), 119)

        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.insertNewline(_:)), multiline: true))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.moveUp(_:)), multiline: true))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.moveDown(_:)), multiline: true))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.insertNewlineIgnoringFieldEditor(_:)), multiline: true))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.scrollToEndOfDocument(_:)), multiline: true))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.moveToEndOfDocument(_:)), multiline: false))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.deleteBackward(_:)), multiline: false))
        XCTAssertNil(FieldKeys.code(for: #selector(NSResponder.moveLeft(_:)), multiline: false))
    }

    func testAKeyHandedOnIsReportedAsAKeyWithNoText() throws {
        var screen = TestScreen()
        screen.field(4, 10, 20, 200, 30)
        place(screen)
        let box = try XCTUnwrap(surface.fields.box(4) as? LineBox)
        let field = try XCTUnwrap(box.view as? NSTextField)
        _ = Polled()

        let handed = box.control(field, textView: NSTextView(), doCommandBy: #selector(NSResponder.insertNewline(_:)))
        let kept = box.control(field, textView: NSTextView(), doCommandBy: #selector(NSResponder.moveLeft(_:)))

        XCTAssertTrue(handed)
        XCTAssertFalse(kept)
        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_KEY)])
        XCTAssertEqual(polled.events.first?.id, 36)
        XCTAssertEqual(polled.events.first.map { polled.text($0) }, "")
    }

    /// The keyboard is put where a frame says when that is not where it is, and left alone where
    /// the frame says what the one before did while the user has clicked into another box.
    func testTheKeyboardIsMovedWhenAFrameWantsItElsewhereAndLeftWhereAClickPutItSince() {
        // Where the frame wants it already.
        XCTAssertTrue(FieldSet.leaves(wanted: 2, before: 1, actual: 2))
        XCTAssertTrue(FieldSet.leaves(wanted: 0, before: nil, actual: 0))
        // The frame names another box than the one before did.
        XCTAssertFalse(FieldSet.leaves(wanted: 2, before: 1, actual: 1))
        XCTAssertFalse(FieldSet.leaves(wanted: 2, before: nil, actual: 0))
        // Escape in a box: the frame wants it back with the files.
        XCTAssertFalse(FieldSet.leaves(wanted: 0, before: 2, actual: 2))
        // A click into another box, which the frame was laid out before hearing of.
        XCTAssertTrue(FieldSet.leaves(wanted: 1, before: 1, actual: 2))
        XCTAssertTrue(FieldSet.leaves(wanted: 0, before: 0, actual: 2))
        // A click on the content with a box still named: it is wanted back in the box.
        XCTAssertFalse(FieldSet.leaves(wanted: 1, before: 1, actual: 0))
    }

    /// Lists of paths cross the boundary with a zero byte between one and the next, which no
    /// path has in it: a file's name can have a line's end in it.
    func testPathsAreJoinedAndSplitByAZeroByte() {
        let paths = ["/tmp/a file", "/tmp/two\nlines", "/tmp/日本.txt"]

        XCTAssertEqual(Pasteboard.split(Pasteboard.join(paths)), paths)
        XCTAssertEqual(Pasteboard.split(""), [])
        XCTAssertEqual(Pasteboard.join([]), "")
    }
}
