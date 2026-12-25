import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// The entry points the managed side calls that need no window: what it measures text with
/// before anything is drawn, what a build with no screen draws the window to a file with, and
/// what each makes of being handed nothing.
final class ExportsTests: XCTestCase {
    private func measure(_ text: String, _ font: LodeFont = LODE_FONT_BODY) -> Float {
        let bytes = Array(text.utf8)
        return bytes.withUnsafeBufferPointer { list -> Float in
            lodeMeasure(list.baseAddress, Int32(list.count), raw(font))
        }
    }

    private func temporary(_ name: String) -> String {
        NSTemporaryDirectory() + "LodeUiTests-\(UUID().uuidString)-\(name)"
    }

    /// What the managed side checks before it calls anything else, refusing a library built from
    /// another version of the header rather than reading a struct laid out another way.
    func testTheVersionIsTheHeaders() {
        XCTAssertEqual(lodeVersion(), Int32(LODE_VERSION))
    }

    /// The width comes back as the rectangle the text is then drawn in. A fraction narrowed to a
    /// float can come out a hair under the line's own width, and text a hair too wide for its
    /// rectangle is drawn cut short, with an ellipsis.
    func testTextIsMeasuredUpToAWholePoint() {
        for text in ["Lode", "i", "Date Modified", "main · 3 changes · 1 ahead · 2 behind", "naïve ☕ 日本.txt"] {
            let width = measure(text)
            XCTAssertGreaterThan(width, 0, text)
            XCTAssertEqual(width, width.rounded(), text)
            XCTAssertGreaterThanOrEqual(CGFloat(width), Fonts.width(of: text, raw(LODE_FONT_BODY)), text)
            XCTAssertLessThan(CGFloat(width), Fonts.width(of: text, raw(LODE_FONT_BODY)) + 1, text)
        }
    }

    func testMoreTextIsWiderAndEachFontHasAWidthOfItsOwn() {
        XCTAssertGreaterThan(measure("Lode Lode"), measure("Lode"))
        XCTAssertGreaterThan(measure("Date Modified", LODE_FONT_BOLD), measure("Date Modified", LODE_FONT_BODY))
        XCTAssertLessThan(measure("Date Modified", LODE_FONT_SMALL), measure("Date Modified", LODE_FONT_BODY))
    }

    func testNoTextIsNoWidth() {
        XCTAssertEqual(measure(""), 0)
        XCTAssertEqual(lodeMeasure(nil, 4, 0), 0)
        XCTAssertEqual(measure("Lode", LodeFont(rawValue: 99)), measure("Lode"))
    }

    func testALineIsAWholeNumberOfPointsHighAndSmallerForTheSmallFont() {
        let body = lodeLineHeight(raw(LODE_FONT_BODY))
        let small = lodeLineHeight(raw(LODE_FONT_SMALL))

        XCTAssertGreaterThan(body, 13)
        XCTAssertEqual(body, body.rounded())
        XCTAssertGreaterThan(small, 11)
        XCTAssertEqual(small, small.rounded())
        XCTAssertLessThanOrEqual(small, body)
    }

    /// Asked before the window is opened: the managed side lays its first screen out before
    /// there is anything to draw it in.
    func testAScrollbarHasAWidth() {
        XCTAssertGreaterThan(lodeScrollerWidth(), 0)
        XCTAssertFalse(Runtime.shared.initialised)
    }

    func testInAWindowThatIsNotOpenNothingIsPresentedOrDrawn() {
        XCTAssertFalse(Runtime.shared.initialised)

        XCTAssertEqual(lodePresent(1, nil), 0)
        XCTAssertEqual(lodeDraw(1, nil), 0)
        XCTAssertEqual(TestScreen().handed { pointer -> Int32 in lodePresent(1, pointer) }, 0)
        XCTAssertEqual(TestScreen().handed { pointer -> Int32 in lodeDraw(1, pointer) }, 0)
    }

    /// A number the managed side holds for a window since shut, or never opened, is no
    /// window's: nothing is written for it, and nothing is done.
    func testAWindowThatIsNotOpenAnswersNothing() {
        XCTAssertFalse(Runtime.shared.initialised)
        XCTAssertEqual(lodeOpenWindow(800, 600, nil, nil), 0)

        var state = LodeWindowState()
        XCTAssertEqual(lodeWindowState(3, &state), 0)
        XCTAssertEqual(lodeWindowState(3, nil), 0)
        var spot = LodeSpot()
        XCTAssertEqual(lodeSpot(3, 10, 10, &spot), 0)
        XCTAssertEqual(lodeSpot(3, 10, 10, nil), 0)
        XCTAssertEqual(lodePopupMenu(3, nil, 0, nil, 0, 10, 10), 0)

        lodeFocus(3)
        lodeCloseWindow(3)
        // And with no application up there are no events to hand it.
        lodePump()
    }

    /// The window as a build with no screen draws it, and as the readme shows it: with no
    /// window, at the size asked for whatever the display, and the same way up as the window.
    func testACaptureIsAPngOfTheSizeAskedForDrawnFromTheTopLeft() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 0, 0, 40, 20, color: 0xFFCC_2200)
        screen.scroller(1, 105, 0, 15, 80, top: 0, visible: 40, total: 160)
        let path = temporary("capture.png")
        defer {
            try? FileManager.default.removeItem(atPath: path)
        }

        let written = screen.handed { pointer -> Int32 in
            path.withCString { name -> Int32 in
                lodeCapture(pointer, 120, 80, name)
            }
        }

        XCTAssertEqual(written, 1)
        let bitmap = try Bitmap(png: path)
        XCTAssertEqual(bitmap.width, 120)
        XCTAssertEqual(bitmap.height, 80)
        assertPixel(bitmap, 5, 5, is: 0xCC2200)
        assertPixel(bitmap, 39, 19, is: 0xCC2200)
        assertPixel(bitmap, 5, 70, is: 0xFFFFFF)
        assertPixel(bitmap, 60, 5, is: 0xFFFFFF)
        // The scrollbar's knob, which the window leaves to AppKit and a capture draws itself.
        XCTAssertGreaterThan(bitmap.distance(112, 10, from: 0xFFFFFF), 40)
        assertPixel(bitmap, 112, 60, is: 0xFFFFFF)
    }

    func testNothingIsCapturedWithNoScreenNoPathOrNoSize() {
        let path = temporary("never.png")

        let withNoScreen = path.withCString { name -> Int32 in
            lodeCapture(nil, 10, 10, name)
        }
        let withNoPath = TestScreen().handed { pointer -> Int32 in
            lodeCapture(pointer, 10, 10, nil)
        }
        let withNoSize = TestScreen().handed { pointer -> Int32 in
            path.withCString { name -> Int32 in
                lodeCapture(pointer, 0, 10, name)
            }
        }

        XCTAssertEqual(withNoScreen, 0)
        XCTAssertEqual(withNoPath, 0)
        XCTAssertEqual(withNoSize, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: path))
    }

    /// Answered as cancelled, without a panel being put up for an answer that could not be
    /// handed back.
    func testAPromptWithNowhereToPutItsAnswerIsNotAsked() {
        XCTAssertEqual(lodePrompt(nil, nil, nil, nil, nil, 16), -1)

        var buffer = [UInt8](repeating: 0, count: 16)
        let answered = buffer.withUnsafeMutableBufferPointer { bytes -> Int32 in
            lodePrompt(nil, nil, nil, nil, bytes.baseAddress, 0)
        }
        XCTAssertEqual(answered, -1)
    }

    func testAFileMovedToTheTrashIsGoneFromWhereItWas() throws {
        let path = temporary("trashed.txt")
        try Data("x".utf8).write(to: URL(fileURLWithPath: path))
        defer {
            try? FileManager.default.removeItem(atPath: path)
            // And out of the Trash again, so a run leaves nothing behind it.
            if let trash = try? FileManager.default.url(for: .trashDirectory, in: .userDomainMask, appropriateFor: nil, create: false) {
                try? FileManager.default.removeItem(at: trash.appendingPathComponent((path as NSString).lastPathComponent))
            }
        }

        var buffer = [UInt8](repeating: 0, count: 4096)
        let length = buffer.withUnsafeMutableBufferPointer { bytes -> Int32 in
            path.withCString { name -> Int32 in
                lodeTrash(name, bytes.baseAddress, Int32(bytes.count))
            }
        }

        XCTAssertGreaterThanOrEqual(length, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: path))

        // Where it went is said, so it can be put back: something is there, and it is this file.
        let moved = String(decoding: buffer.prefix(Int(max(length, 0))), as: UTF8.self)
        if !moved.isEmpty {
            defer {
                try? FileManager.default.removeItem(atPath: moved)
            }

            XCTAssertEqual(try String(contentsOfFile: moved, encoding: .utf8), "x")
        }
    }

    /// Moved all the same where there is nowhere to say where to: how long the answer is still
    /// comes back.
    func testAFileIsMovedToTheTrashWithNowhereToSayWhereItWent() throws {
        let path = temporary("trashed unsaid.txt")
        try Data("x".utf8).write(to: URL(fileURLWithPath: path))
        defer {
            try? FileManager.default.removeItem(atPath: path)
            if let trash = try? FileManager.default.url(for: .trashDirectory, in: .userDomainMask, appropriateFor: nil, create: false) {
                try? FileManager.default.removeItem(at: trash.appendingPathComponent((path as NSString).lastPathComponent))
            }
        }

        let length = path.withCString { name -> Int32 in
            lodeTrash(name, nil, 0)
        }

        XCTAssertGreaterThanOrEqual(length, 0)
        XCTAssertFalse(FileManager.default.fileExists(atPath: path))
    }

    /// Said, so the managed side can tell the user, rather than a click that did nothing.
    func testWhatCouldNotBeMovedToTheTrashIsSaidSo() {
        let missing = temporary("never there.txt").withCString { name -> Int32 in
            lodeTrash(name, nil, 0)
        }

        XCTAssertEqual(missing, -1)
        XCTAssertEqual(lodeTrash(nil, nil, 0), -1)
    }

    /// The folder every Mac has is opened by Finder, so there is at least that to offer, and
    /// each is an app's path.
    func testTheAppsThatCanOpenAFileAreListedAsTheirPaths() {
        var buffer = [UInt8](repeating: 0, count: 64 * 1024)
        let length = buffer.withUnsafeMutableBufferPointer { bytes -> Int32 in
            "/System/Library/CoreServices/SystemVersion.plist".withCString { name -> Int32 in
                lodeAppsFor(name, bytes.baseAddress, Int32(bytes.count))
            }
        }

        XCTAssertGreaterThanOrEqual(length, 0)
        let apps = Pasteboard.split(String(decoding: buffer.prefix(Int(max(length, 0))), as: UTF8.self))
        for app in apps {
            XCTAssertTrue(app.hasSuffix(".app"), app)
        }

        XCTAssertEqual(Set(apps).count, apps.count)
        XCTAssertEqual(lodeAppsFor(nil, nil, 0), 0)
    }

    /// Which app opens what is the machine's own setting, which nothing here changes: asked to
    /// make no app the one, or to hand an app the links of no scheme, nothing is set.
    func testNoAppIsMadeTheOneThatOpensAnythingWithoutAnAppOrAScheme() {
        XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_LINKS), nil, nil), 0)
        XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_FOLDERS), nil, nil), 0)
        "x-lode-tests".withCString { scheme in
            XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_LINKS), scheme, nil), 0)
            "".withCString { app in
                XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_LINKS), scheme, app), 0)
                XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_FOLDERS), nil, app), 0)
            }
        }

        "/Applications/Not There.app".withCString { app in
            XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_LINKS), nil, app), 0)
            "".withCString { scheme in
                XCTAssertEqual(lodeSetDefaultApp(raw(LODE_OPENS_LINKS), scheme, app), 0)
            }
        }

        lodeRegisterApp(nil)
        "".withCString { app in
            lodeRegisterApp(app)
        }
    }

    /// No app, as nothing: a scheme no app says it opens, and no scheme at all.
    func testLinksNoAppOpensHaveNoApp() {
        var buffer = [UInt8](repeating: 0, count: 1024)
        let length = buffer.withUnsafeMutableBufferPointer { bytes -> Int32 in
            "x-lode-tests-\(UUID().uuidString.lowercased())".withCString { scheme -> Int32 in
                lodeDefaultApp(raw(LODE_OPENS_LINKS), scheme, bytes.baseAddress, Int32(bytes.count))
            }
        }

        XCTAssertEqual(length, 0)
        XCTAssertEqual(lodeDefaultApp(raw(LODE_OPENS_LINKS), nil, nil, 0), 0)
    }

    /// Answered as cancelled, without a panel being put up for an answer that could not be
    /// handed back.
    func testAChoiceWithNowhereToPutItsAnswerIsNotAsked() {
        XCTAssertEqual(lodeChoose(raw(LODE_CHOOSE_FOLDER), nil, nil, nil, nil, 16), -1)

        var buffer = [UInt8](repeating: 0, count: 16)
        let answered = buffer.withUnsafeMutableBufferPointer { bytes -> Int32 in
            lodeChoose(raw(LODE_CHOOSE_APP), nil, nil, nil, bytes.baseAddress, 0)
        }
        XCTAssertEqual(answered, -1)
    }
}
