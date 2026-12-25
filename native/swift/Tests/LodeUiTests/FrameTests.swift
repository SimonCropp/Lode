import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// A screen read out of the ABI's structs into values of this side's own: the one place the
/// renderer takes the managed side's word for where memory is.
final class FrameTests: XCTestCase {
    func testEachItemComesAcrossAsItWasWritten() {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 1, 2, 30, 40, color: 0xFF10_2030, radius: 6)
        screen.item(
            LODE_ITEM_TEXT,
            5.5,
            6,
            70,
            20,
            color: 0x80FF_FFFF,
            text: "naïve ☕ 日本.txt",
            font: LODE_FONT_BOLD,
            flags: [LODE_TEXT_RIGHT, LODE_TEXT_TRUNCATE_MIDDLE])
        screen.item(LODE_ITEM_FILE_ICON, 0, 0, 16, 16, text: "/tmp/a file", flags: [LODE_ITEM_DIMMED])

        let items = screen.frame.items

        XCTAssertEqual(items.map { $0.kind }, [raw(LODE_ITEM_FILL), raw(LODE_ITEM_TEXT), raw(LODE_ITEM_FILE_ICON)])
        guard items.count == 3 else {
            return
        }

        XCTAssertEqual(items[0].rect, CGRect(x: 1, y: 2, width: 30, height: 40))
        XCTAssertEqual(items[0].argb, 0xFF10_2030)
        XCTAssertEqual(items[0].radius, 6)
        XCTAssertEqual(items[0].text, "")

        XCTAssertEqual(items[1].rect, CGRect(x: 5.5, y: 6, width: 70, height: 20))
        XCTAssertEqual(items[1].text, "naïve ☕ 日本.txt")
        XCTAssertEqual(items[1].font, raw(LODE_FONT_BOLD))
        XCTAssertTrue(items[1].has(LODE_TEXT_RIGHT))
        XCTAssertTrue(items[1].has(LODE_TEXT_TRUNCATE_MIDDLE))
        XCTAssertFalse(items[1].has(LODE_TEXT_CENTER))
        XCTAssertFalse(items[1].has(LODE_ITEM_DIMMED))

        XCTAssertEqual(items[2].text, "/tmp/a file")
        XCTAssertTrue(items[2].has(LODE_ITEM_DIMMED))
    }

    func testTheScrollersTheTipsAndTheTitleComeAcrossToo() {
        var screen = TestScreen(title: "Lode — docs")
        screen.scroller(7, 985, 98, 15, 398, top: 120, visible: 398, total: 1200)
        screen.tip(10, 20, 100, 24, "a tip, with an é in it")
        screen.background = 0xFF1E_1E1E
        screen.dark = true

        let frame = screen.frame

        XCTAssertEqual(frame.title, "Lode — docs")
        XCTAssertTrue(frame.dark)
        XCTAssertEqual(frame.background.redComponent, CGFloat(0x1E) / 255, accuracy: 0.001)

        XCTAssertEqual(frame.scrollers.count, 1)
        XCTAssertEqual(frame.scrollers.first?.id, 7)
        XCTAssertEqual(frame.scrollers.first?.rect, CGRect(x: 985, y: 98, width: 15, height: 398))
        XCTAssertEqual(frame.scrollers.first?.travel, ScrollerTravel(top: 120, visible: 398, total: 1200))

        XCTAssertEqual(frame.tips.count, 1)
        XCTAssertEqual(frame.tips.first?.rect, CGRect(x: 10, y: 20, width: 100, height: 24))
        XCTAssertEqual(frame.tips.first?.text, "a tip, with an é in it")
    }

    /// What a drag begun now would carry, each path apart, and what letting go over the window
    /// would do. Neither, on a screen that says nothing of them.
    func testTheFilesADragCarriesAndWhatADropDoesComeAcross() {
        var screen = TestScreen()
        screen.drag(["/tmp/a file.txt", "/tmp/café"])
        screen.drop = LODE_DROP_MOVE

        let frame = screen.frame

        XCTAssertEqual(frame.drag, ["/tmp/a file.txt", "/tmp/café"])
        XCTAssertEqual(frame.drop, raw(LODE_DROP_MOVE))

        let plain = TestScreen().frame
        XCTAssertTrue(plain.drag.isEmpty)
        XCTAssertEqual(plain.drop, raw(LODE_DROP_NONE))
    }

    func testTheBoxesToTypeInComeAcrossWithWhatTheySayAndWhichHasTheKeyboard() {
        var screen = TestScreen()
        screen.field(3, 10, 20, 200, 22, text: "naïve", color: 0xFF10_2030, font: LODE_FONT_SMALL, revision: 4)
        screen.field(
            6,
            10,
            50,
            200,
            80,
            text: "one\ntwo",
            font: LODE_FONT_MONO,
            flags: [LODE_FIELD_MULTILINE, LODE_FIELD_FOCUSED])

        let fields = screen.frame.fields

        XCTAssertEqual(fields.map { $0.id }, [3, 6])
        guard fields.count == 2 else {
            return
        }

        XCTAssertEqual(fields[0].rect, CGRect(x: 10, y: 20, width: 200, height: 22))
        XCTAssertEqual(fields[0].text, "naïve")
        XCTAssertEqual(fields[0].font, raw(LODE_FONT_SMALL))
        XCTAssertEqual(fields[0].revision, 4)
        XCTAssertFalse(fields[0].multiline)
        XCTAssertFalse(fields[0].focused)
        XCTAssertEqual(fields[0].color.blueComponent, CGFloat(0x30) / 255, accuracy: 0.001)

        XCTAssertEqual(fields[1].text, "one\ntwo")
        XCTAssertTrue(fields[1].multiline)
        XCTAssertTrue(fields[1].focused)
    }

    func testAScreenWithNothingInItIsAnEmptyFrame() {
        var screen = LodeScreen()

        let frame = withUnsafePointer(to: &screen) { pointer -> Frame in
            Frame.decode(pointer)
        }

        XCTAssertTrue(frame.items.isEmpty)
        XCTAssertTrue(frame.scrollers.isEmpty)
        XCTAssertTrue(frame.tips.isEmpty)
        XCTAssertEqual(frame.title, "")
        XCTAssertFalse(frame.dark)
    }

    /// Nothing the managed side writes, and nothing to read if it did.
    func testACountWithNoListBehindItIsNotRead() {
        var screen = LodeScreen()
        screen.item_count = 3
        screen.scroller_count = 2
        screen.tip_count = 1
        screen.title = LodeString(offset: 0, length: 4)
        screen.strings_length = 4

        let frame = withUnsafePointer(to: &screen) { pointer -> Frame in
            Frame.decode(pointer)
        }

        XCTAssertTrue(frame.items.isEmpty)
        XCTAssertTrue(frame.scrollers.isEmpty)
        XCTAssertTrue(frame.tips.isEmpty)
        XCTAssertEqual(frame.title, "")
    }

    /// Checked against the blob rather than trusted: a bad length would be a read past the end
    /// of a buffer that belongs to the managed side.
    func testAStringThatIsNotWhollyInTheBlobIsEmptyRatherThanRead() {
        let read = texts(
            of: [
                LodeString(offset: 0, length: 3),
                LodeString(offset: 1, length: 2),
                LodeString(offset: 1, length: 3),
                LodeString(offset: 3, length: 1),
                LodeString(offset: -1, length: 2),
                LodeString(offset: 2, length: Int32.max),
                LodeString(offset: 0, length: -3)
            ],
            in: "abc")

        XCTAssertEqual(read, ["abc", "bc", "", "", "", "", ""])
    }

    /// Each string as an item's text, read out of a blob.
    private func texts(of strings: [LodeString], in blob: String) -> [String] {
        let bytes = Array(blob.utf8)
        let items = strings.map { string -> LodeItem in
            LodeItem(
                kind: raw(LODE_ITEM_TEXT),
                x: 0,
                y: 0,
                width: 10,
                height: 10,
                color: 0,
                text: string,
                font: 0,
                flags: 0,
                radius: 0)
        }

        return bytes.withUnsafeBufferPointer { byteList -> [String] in
            items.withUnsafeBufferPointer { itemList -> [String] in
                var screen = LodeScreen()
                screen.strings = byteList.baseAddress
                screen.strings_length = Int32(byteList.count)
                screen.items = itemList.baseAddress
                screen.item_count = Int32(itemList.count)
                let frame = withUnsafePointer(to: &screen) { pointer -> Frame in
                    Frame.decode(pointer)
                }

                return frame.items.map { $0.text }
            }
        }
    }

    /// 0xAARRGGBB, which is how the managed side writes every colour it has.
    func testAColourIsAlphaThenRedGreenAndBlue() {
        let color = NSColor(argb: 0x80FF_8040)

        XCTAssertEqual(color.alphaComponent, CGFloat(0x80) / 255, accuracy: 0.001)
        XCTAssertEqual(color.redComponent, 1, accuracy: 0.001)
        XCTAssertEqual(color.greenComponent, CGFloat(0x80) / 255, accuracy: 0.001)
        XCTAssertEqual(color.blueComponent, CGFloat(0x40) / 255, accuracy: 0.001)
    }
}
