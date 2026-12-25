import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// A frame drawn into a bitmap and the pixels looked at. What the window shows is managed code's
/// to say, and tested there; this is whether each kind of item lands where it was put, the right
/// way up, in its colour.
final class CanvasRendererTests: XCTestCase {
    private let white: UInt32 = 0xFFFFFF

    private func drawn(_ screen: TestScreen, width: Int, height: Int, staticControls: Bool = false) throws -> Bitmap {
        let bitmap = try Bitmap(width: width, height: height)
        bitmap.draw(screen, staticControls: staticControls)
        return bitmap
    }

    func testTheBackgroundIsBehindEverything() throws {
        var screen = TestScreen()
        screen.background = 0xFF20_4060

        let bitmap = try drawn(screen, width: 60, height: 40)

        for (x, y) in [(0, 0), (59, 0), (0, 39), (59, 39), (30, 20)] {
            assertPixel(bitmap, x, y, is: 0x204060)
        }
    }

    /// In a bitmap taller than it is wide, so that one drawn from the bottom left, as AppKit
    /// counts where it is not told otherwise, would be somewhere else.
    func testAFillIsWhereItWasPutCountedFromTheTopLeft() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 10, 20, 30, 40, color: 0xFFCC_2200)

        let bitmap = try drawn(screen, width: 100, height: 200)

        assertPixel(bitmap, 10, 20, is: 0xCC2200)
        assertPixel(bitmap, 39, 59, is: 0xCC2200)
        assertPixel(bitmap, 9, 20, is: white)
        assertPixel(bitmap, 10, 19, is: white)
        assertPixel(bitmap, 40, 59, is: white)
        assertPixel(bitmap, 39, 60, is: white)
        assertPixel(bitmap, 25, 160, is: white)
    }

    func testWhatIsListedLaterIsDrawnOverWhatCameBefore() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 0, 0, 20, 20, color: 0xFFFF_0000)
        screen.item(LODE_ITEM_FILL, 10, 0, 20, 20, color: 0xFF00_00FF)

        let bitmap = try drawn(screen, width: 40, height: 20)

        assertPixel(bitmap, 5, 10, is: 0xFF0000)
        assertPixel(bitmap, 15, 10, is: 0x0000FF)
        assertPixel(bitmap, 25, 10, is: 0x0000FF)
    }

    /// A row lit under the pointer is a colour with what is behind it showing through.
    func testAColourThatIsPartlyClearLetsWhatIsBehindShowThrough() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 0, 0, 20, 20, color: 0x8000_0000)

        let bitmap = try drawn(screen, width: 20, height: 20)

        assertPixel(bitmap, 10, 10, is: 0x7F7F7F)
    }

    func testAFillWithARadiusHasItsCornersCutOff() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILL, 0, 0, 40, 40, color: 0xFF00_0000, radius: 12)

        let bitmap = try drawn(screen, width: 40, height: 40)

        assertPixel(bitmap, 0, 0, is: white)
        assertPixel(bitmap, 39, 0, is: white)
        assertPixel(bitmap, 0, 39, is: white)
        assertPixel(bitmap, 39, 39, is: white)
        assertPixel(bitmap, 20, 20, is: 0x000000)
        assertPixel(bitmap, 20, 0, is: 0x000000)
        assertPixel(bitmap, 0, 20, is: 0x000000)
    }

    /// Whole pixels, not a line straddling two and drawn as a grey twice as wide.
    func testAStrokeIsTheEdgeOfItsRectangleOnePointWideAndInsideIt() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_STROKE, 10, 10, 30, 20, color: 0xFF00_0000)

        let bitmap = try drawn(screen, width: 60, height: 40)

        assertPixel(bitmap, 10, 20, is: 0x000000)
        assertPixel(bitmap, 39, 20, is: 0x000000)
        assertPixel(bitmap, 25, 10, is: 0x000000)
        assertPixel(bitmap, 25, 29, is: 0x000000)
        assertPixel(bitmap, 25, 20, is: white)
        assertPixel(bitmap, 9, 20, is: white)
        assertPixel(bitmap, 40, 20, is: white)
        assertPixel(bitmap, 25, 9, is: white)
        assertPixel(bitmap, 25, 30, is: white)
    }

    func testTextIsDrawnInItsColourInsideItsRectangle() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_TEXT, 20, 10, 200, 24, color: 0xFFCC_0000, text: "Lode")

        let bitmap = try drawn(screen, width: 240, height: 60)

        let inked = bitmap.inked(on: white)
        XCTAssertFalse(inked.isEmpty)
        // From the left of its rectangle, and four letters are nowhere near a hundred points.
        XCTAssertTrue(inked.allSatisfy { $0.x >= 19 && $0.x < 120 && $0.y >= 10 && $0.y < 34 })
        // Red, where a letter's edge is the colour mixed with the white behind it.
        XCTAssertTrue(inked.contains { point -> Bool in
            let found = bitmap.channels(point.x, point.y)
            return found[0] > 180 && found[0] - found[1] > 60 && found[0] - found[2] > 60
        })
    }

    /// A size is put against the right of its column, and a tab's title in the middle of the tab.
    func testTextIsPutToTheRightOrTheMiddleWhenAsked() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_TEXT, 20, 0, 200, 20, text: "Lode")
        screen.item(LODE_ITEM_TEXT, 20, 20, 200, 20, text: "Lode", flags: [LODE_TEXT_RIGHT])
        screen.item(LODE_ITEM_TEXT, 20, 40, 200, 20, text: "Lode", flags: [LODE_TEXT_CENTER])

        let bitmap = try drawn(screen, width: 240, height: 60)

        let left = try XCTUnwrap(bitmap.span(CGRect(x: 0, y: 0, width: 240, height: 20), on: white))
        let right = try XCTUnwrap(bitmap.span(CGRect(x: 0, y: 20, width: 240, height: 20), on: white))
        let middle = try XCTUnwrap(bitmap.span(CGRect(x: 0, y: 40, width: 240, height: 20), on: white))
        XCTAssertTrue((19...25).contains(left.lowerBound), "\(left)")
        XCTAssertLessThan(left.upperBound, 100)
        XCTAssertTrue((213...220).contains(right.upperBound), "\(right)")
        XCTAssertGreaterThan(right.lowerBound, 140)
        XCTAssertEqual(Double(middle.lowerBound + middle.upperBound) / 2, 120, accuracy: 3)
        // The same word each time, only moved.
        XCTAssertEqual(Double(right.count), Double(left.count), accuracy: 2)
        XCTAssertEqual(Double(middle.count), Double(left.count), accuracy: 2)
    }

    /// With an ellipsis, at the end or in the middle, and never over what is beside it: the
    /// managed side gives each column its width and draws the next one straight after.
    func testTextWiderThanItsRectangleIsCutShortInsideIt() throws {
        let name = "a rather long name for a file that goes on and on.txt"
        var screen = TestScreen()
        screen.item(LODE_ITEM_TEXT, 20, 0, 80, 20, text: name)
        screen.item(LODE_ITEM_TEXT, 20, 20, 80, 20, text: name, flags: [LODE_TEXT_TRUNCATE_MIDDLE])

        let bitmap = try drawn(screen, width: 400, height: 40)

        var shapes: [Set<Int>] = []
        for band in [0, 20] {
            let rect = CGRect(x: 0, y: band, width: 400, height: 20)
            let span = try XCTUnwrap(bitmap.span(rect, on: white))
            XCTAssertGreaterThanOrEqual(span.lowerBound, 19)
            XCTAssertLessThanOrEqual(span.upperBound, 101)
            // Cut short rather than left out: most of what it was given is used.
            XCTAssertGreaterThan(span.count, 40)
            shapes.append(Set(bitmap.inked(rect, on: white).map { $0.x * 100 + ($0.y - band) }))
        }

        // One ends at the ellipsis and the other at the name's extension.
        XCTAssertNotEqual(shapes[0], shapes[1])
    }

    func testTextWithNothingToSayOrNowhereToGoDrawsNothing() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_TEXT, 10, 10, 100, 20, text: "")
        screen.item(LODE_ITEM_TEXT, 10, 10, 0, 20, text: "Lode")

        let bitmap = try drawn(screen, width: 120, height: 40)

        XCTAssertTrue(bitmap.inked(on: white).isEmpty)
    }

    func testASymbolIsDrawnInItsColourFittedInsideItsRectangle() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_SYMBOL, 20, 10, 24, 24, color: 0xFFCC_0000, text: "house")

        let bitmap = try drawn(screen, width: 80, height: 50)

        let inked = bitmap.inked(on: white)
        XCTAssertFalse(inked.isEmpty)
        XCTAssertTrue(inked.allSatisfy { $0.x >= 19 && $0.x <= 44 && $0.y >= 9 && $0.y <= 34 })
        XCTAssertTrue(inked.contains { point -> Bool in
            let found = bitmap.channels(point.x, point.y)
            return found[0] > 180 && found[0] - found[1] > 60 && found[0] - found[2] > 60
        })
    }

    /// A name from a newer macOS than the one this is running on, or one mistyped.
    func testASymbolThereIsNoneOfDrawsNothing() throws {
        var screen = TestScreen()
        screen.item(LODE_ITEM_SYMBOL, 10, 10, 24, 24, text: "lode.no.such.symbol")
        screen.item(LODE_ITEM_SYMBOL, 40, 10, 0, 24, text: "house")

        let bitmap = try drawn(screen, width: 80, height: 50)

        XCTAssertTrue(bitmap.inked(on: white).isEmpty)
    }

    /// A hidden file's icon is drawn at half strength, as Finder draws it.
    func testAFilesIconIsDrawnInItsRectangleAndFainterWhenDimmed() throws {
        let folder = NSTemporaryDirectory()
        var screen = TestScreen()
        screen.item(LODE_ITEM_FILE_ICON, 10, 10, 32, 32, text: folder)
        screen.item(LODE_ITEM_FILE_ICON, 60, 10, 32, 32, text: folder, flags: [LODE_ITEM_DIMMED])
        screen.item(LODE_ITEM_FILE_ICON, 110, 10, 32, 32, text: "")

        let bitmap = try drawn(screen, width: 160, height: 52)

        let whole = bitmap.weight(CGRect(x: 10, y: 10, width: 32, height: 32), on: white)
        let dimmed = bitmap.weight(CGRect(x: 60, y: 10, width: 32, height: 32), on: white)
        XCTAssertGreaterThan(whole, 0)
        XCTAssertGreaterThan(dimmed, 0)
        XCTAssertLessThan(dimmed, whole)
        // Nothing between them, under them, or where no path was given.
        XCTAssertTrue(bitmap.inked(CGRect(x: 43, y: 0, width: 16, height: 52), on: white).isEmpty)
        XCTAssertTrue(bitmap.inked(CGRect(x: 0, y: 43, width: 160, height: 9), on: white).isEmpty)
        XCTAssertTrue(bitmap.inked(CGRect(x: 93, y: 0, width: 67, height: 52), on: white).isEmpty)
    }

    /// A folder has nothing for Quick Look to show, so its thumbnail is its icon, where it was
    /// put, and fainter when dimmed, as the icon is. A capture waits for the answer, so this is
    /// what is drawn the first time, and not what would be until one came.
    func testAThumbnailOfWhatQuickLookHasNothingForIsItsIcon() throws {
        let folder = NSTemporaryDirectory()
        var screen = TestScreen()
        screen.item(LODE_ITEM_THUMBNAIL, 10, 10, 64, 64, color: 7, text: folder)
        screen.item(LODE_ITEM_THUMBNAIL, 90, 10, 64, 64, color: 7, text: folder, flags: [LODE_ITEM_DIMMED])
        screen.item(LODE_ITEM_THUMBNAIL, 170, 10, 64, 64, text: "")

        let bitmap = try drawn(screen, width: 250, height: 84)

        let whole = bitmap.weight(CGRect(x: 10, y: 10, width: 64, height: 64), on: white)
        let dimmed = bitmap.weight(CGRect(x: 90, y: 10, width: 64, height: 64), on: white)
        XCTAssertGreaterThan(whole, 0)
        XCTAssertGreaterThan(dimmed, 0)
        XCTAssertLessThan(dimmed, whole)
        XCTAssertTrue(bitmap.inked(CGRect(x: 75, y: 0, width: 14, height: 84), on: white).isEmpty)
        XCTAssertTrue(bitmap.inked(CGRect(x: 155, y: 0, width: 95, height: 84), on: white).isEmpty)
    }

    /// A page with little on it is as white as the list it is shown on, so what Quick Look shows
    /// of a file has an edge round it: the whole of each side of what is drawn, which with no
    /// edge is nothing at all.
    func testAThumbnailHasAnEdgeRoundIt() throws {
        let file = NSTemporaryDirectory() + "lode-thumbnail-edge.txt"
        try "\n".write(toFile: file, atomically: true, encoding: .utf8)
        defer {
            try? FileManager.default.removeItem(atPath: file)
        }

        // Made before the drawing, which does not wait for one, and kept for it.
        try XCTSkipIf(
            Thumbnails.image(for: file, stamp: 7, side: 64, wait: true) == nil,
            "Quick Look makes no thumbnail of a text file here.")
        var screen = TestScreen()
        screen.item(LODE_ITEM_THUMBNAIL, 10, 10, 64, 64, color: 7, text: file)

        let bitmap = try drawn(screen, width: 84, height: 84)

        let inked = bitmap.inked(CGRect(x: 10, y: 10, width: 64, height: 64), on: white)
        let left = try XCTUnwrap(inked.map { $0.x }.min())
        let right = try XCTUnwrap(inked.map { $0.x }.max())
        let top = try XCTUnwrap(inked.map { $0.y }.min())
        let bottom = try XCTUnwrap(inked.map { $0.y }.max())
        for x in left...right {
            XCTAssertGreaterThan(bitmap.distance(x, top, from: white), 24)
            XCTAssertGreaterThan(bitmap.distance(x, bottom, from: white), 24)
        }

        for y in top...bottom {
            XCTAssertGreaterThan(bitmap.distance(left, y, from: white), 24)
            XCTAssertGreaterThan(bitmap.distance(right, y, from: white), 24)
        }

        // Nothing beside it.
        XCTAssertTrue(bitmap.inked(CGRect(x: 0, y: 0, width: 84, height: 10), on: white).isEmpty)
        XCTAssertTrue(bitmap.inked(CGRect(x: 0, y: 74, width: 84, height: 10), on: white).isEmpty)
    }

    /// A file that changed is given another number by the managed side, and is another
    /// thumbnail: kept under the path alone, the one made before the change was shown for good.
    func testAThumbnailIsKeptByItsFilesPathAndTheNumberGivenWithIt() {
        XCTAssertEqual(Thumbnails.key("/tmp/a.png", 1), Thumbnails.key("/tmp/a.png", 1))
        XCTAssertNotEqual(Thumbnails.key("/tmp/a.png", 1), Thumbnails.key("/tmp/a.png", 2))
        XCTAssertNotEqual(Thumbnails.key("/tmp/a.png", 1), Thumbnails.key("/tmp/b.png", 1))
    }

    /// A diff's lines are laid out by the managed side a character at a time, which only holds
    /// where every character is as wide as every other.
    func testEveryCharacterOfTheCodeFontIsAsWideAsEveryOther() {
        let narrow = Fonts.width(of: "iiiiiiiiii", raw(LODE_FONT_MONO))
        let wide = Fonts.width(of: "WWWWWWWWWW", raw(LODE_FONT_MONO))

        XCTAssertGreaterThan(narrow, 0)
        XCTAssertEqual(narrow, wide, accuracy: 0.01)
        XCTAssertEqual(Fonts.width(of: "iiiii", raw(LODE_FONT_MONO)) * 2, narrow, accuracy: 0.01)
    }

    private func picture(_ width: Int, _ height: Int, color: NSColor) throws -> String {
        let made = try Bitmap(width: width, height: height, flipped: false)
        made.context.setFillColor(color.cgColor)
        made.context.fill(CGRect(x: 0, y: 0, width: width, height: height))
        let image = try XCTUnwrap(made.context.makeImage())
        let path = NSTemporaryDirectory() + "LodeUiTests-\(UUID().uuidString).png"
        let data = try XCTUnwrap(NSBitmapImageRep(cgImage: image).representation(using: .png, properties: [:]))
        try data.write(to: URL(fileURLWithPath: path))
        return path
    }

    /// A picture bigger than its rectangle is made to fit, its shape kept, in the middle.
    func testAPictureIsFittedInsideItsRectangleWithItsShapeKept() throws {
        let path = try picture(200, 100, color: NSColor(srgbRed: 0, green: 0.4, blue: 0.8, alpha: 1))
        defer {
            try? FileManager.default.removeItem(atPath: path)
        }

        var screen = TestScreen()
        screen.item(LODE_ITEM_IMAGE, 10, 10, 100, 100, text: path)

        let bitmap = try drawn(screen, width: 120, height: 120)

        // Twice as wide as it is high, so a hundred points wide and fifty high, half way down.
        let columns = try XCTUnwrap(bitmap.span(CGRect(x: 0, y: 0, width: 120, height: 120), on: white))
        XCTAssertLessThanOrEqual(abs(columns.lowerBound - 10), 1)
        XCTAssertLessThanOrEqual(abs(columns.upperBound - 109), 1)
        assertPixel(bitmap, 60, 60, is: 0x0066CC)
        assertPixel(bitmap, 60, 28, is: white)
        assertPixel(bitmap, 60, 92, is: white)
    }

    /// A picture of a few points is not drawn up to the size of the room there is for it.
    func testAPictureSmallerThanItsRectangleIsDrawnAsBigAsItIs() throws {
        let path = try picture(20, 10, color: .black)
        defer {
            try? FileManager.default.removeItem(atPath: path)
        }

        var screen = TestScreen()
        screen.item(LODE_ITEM_IMAGE, 10, 10, 100, 100, text: path)

        let bitmap = try drawn(screen, width: 120, height: 120)

        let inked = bitmap.inked(on: white)
        XCTAssertFalse(inked.isEmpty)
        XCTAssertTrue(inked.allSatisfy { $0.x >= 49 && $0.x <= 70 && $0.y >= 54 && $0.y <= 65 })
    }

    func testAFileThatIsNoPictureDrawsNothing() throws {
        let path = NSTemporaryDirectory() + "LodeUiTests-\(UUID().uuidString).png"
        try Data("not a picture".utf8).write(to: URL(fileURLWithPath: path))
        defer {
            try? FileManager.default.removeItem(atPath: path)
        }

        var screen = TestScreen()
        screen.item(LODE_ITEM_IMAGE, 0, 0, 40, 40, text: path)
        screen.item(LODE_ITEM_IMAGE, 40, 0, 40, 40, text: path + ".gone")
        screen.item(LODE_ITEM_IMAGE, 0, 40, 40, 40, text: "")

        let bitmap = try drawn(screen, width: 80, height: 80)

        XCTAssertTrue(bitmap.inked(on: white).isEmpty)
    }

    /// In the window a box to type in is AppKit's own view, over the content, which a bitmap has
    /// none of: a capture draws what it says, and the window's own drawing leaves it to the view.
    func testACaptureDrawsWhatABoxToTypeInSaysAndTheWindowsOwnDrawingDoesNot() throws {
        var screen = TestScreen()
        screen.field(1, 20, 10, 200, 24, text: "Lode", color: 0xFFCC_0000)
        screen.field(2, 20, 50, 200, 60, text: "one\ntwo", flags: [LODE_FIELD_MULTILINE])

        let captured = try drawn(screen, width: 240, height: 120, staticControls: true)
        let line = captured.inked(CGRect(x: 0, y: 0, width: 240, height: 40), on: white)
        XCTAssertFalse(line.isEmpty)
        XCTAssertTrue(line.allSatisfy { $0.x >= 19 && $0.x < 120 && $0.y >= 10 && $0.y < 34 })
        // Two lines, from the box's top: something in its first line's height and its second's.
        let high = Int(Fonts.lineHeight(raw(LODE_FONT_BODY)))
        XCTAssertFalse(captured.inked(CGRect(x: 20, y: 50, width: 200, height: high), on: white).isEmpty)
        XCTAssertFalse(captured.inked(CGRect(x: 20, y: 50 + high, width: 200, height: high), on: white).isEmpty)

        XCTAssertTrue(try drawn(screen, width: 240, height: 120).inked(on: white).isEmpty)
    }

    func testAKindThatIsNotOneOfTheHeadersDrawsNothing() throws {
        var screen = TestScreen()
        screen.item(LodeItemKind(rawValue: 99), 0, 0, 20, 20, text: "Lode")

        let bitmap = try drawn(screen, width: 20, height: 20)

        XCTAssertTrue(bitmap.inked(on: white).isEmpty)
    }

    /// The window's scrollbars are AppKit's own views, over the content, which a bitmap has none
    /// of. So a capture draws the knob itself, to show how far down a list is.
    func testACapturesScrollbarHasItsKnobAsFarDownAsTheRowsAre() throws {
        func knob(top: Int32) throws -> Bitmap {
            var screen = TestScreen()
            screen.scroller(1, 80, 0, 15, 200, top: top, visible: 100, total: 400)
            return try drawn(screen, width: 100, height: 200, staticControls: true)
        }

        // A quarter of the rows show, so the knob is a quarter of its slot: 49 points of 196.
        let atTheTop = try knob(top: 0)
        XCTAssertGreaterThan(atTheTop.distance(87, 20, from: white), 40)
        assertPixel(atTheTop, 87, 100, is: white)
        assertPixel(atTheTop, 87, 180, is: white)

        let halfWay = try knob(top: 150)
        assertPixel(halfWay, 87, 20, is: white)
        XCTAssertGreaterThan(halfWay.distance(87, 100, from: white), 40)
        assertPixel(halfWay, 87, 180, is: white)

        let atTheEnd = try knob(top: 300)
        assertPixel(atTheEnd, 87, 20, is: white)
        assertPixel(atTheEnd, 87, 100, is: white)
        XCTAssertGreaterThan(atTheEnd.distance(87, 180, from: white), 40)
    }

    func testTheKnobIsLightOverADarkWindow() throws {
        var screen = TestScreen()
        screen.background = 0xFF20_2020
        screen.dark = true
        screen.scroller(1, 80, 0, 15, 200, top: 0, visible: 100, total: 400)

        let bitmap = try drawn(screen, width: 100, height: 200, staticControls: true)

        XCTAssertGreaterThan(bitmap.channels(87, 20)[0], 0x20 + 40)
        assertPixel(bitmap, 87, 180, is: 0x202020)
    }

    func testAListThatAllShowsHasNoKnobAndNorHasTheWindowsOwnDrawing() throws {
        var fits = TestScreen()
        fits.scroller(1, 80, 0, 15, 200, top: 0, visible: 400, total: 300)
        XCTAssertTrue(try drawn(fits, width: 100, height: 200, staticControls: true).inked(on: white).isEmpty)

        var scrolls = TestScreen()
        scrolls.scroller(1, 80, 0, 15, 200, top: 0, visible: 100, total: 400)
        XCTAssertTrue(try drawn(scrolls, width: 100, height: 200).inked(on: white).isEmpty)
    }

    /// The system's own, at the sizes Finder's lists use. A role the header has none for is the
    /// body's, rather than a read past the end of the list.
    func testTheFontsAreTheSystemsAtTheSizesOfAFindersList() {
        XCTAssertEqual(Fonts.font(raw(LODE_FONT_BODY)).pointSize, 13)
        XCTAssertEqual(Fonts.font(raw(LODE_FONT_BOLD)).pointSize, 13)
        XCTAssertEqual(Fonts.font(raw(LODE_FONT_SMALL)).pointSize, 11)
        XCTAssertEqual(Fonts.font(raw(LODE_FONT_MONO)).pointSize, 12)
        XCTAssertTrue(Fonts.font(raw(LODE_FONT_MONO)).isFixedPitch)
        XCTAssertFalse(Fonts.font(raw(LODE_FONT_BODY)).isFixedPitch)
        XCTAssertTrue(Fonts.font(raw(LODE_FONT_BOLD)).fontDescriptor.symbolicTraits.contains(.bold))
        XCTAssertFalse(Fonts.font(raw(LODE_FONT_BODY)).fontDescriptor.symbolicTraits.contains(.bold))
        XCTAssertEqual(Fonts.font(99), Fonts.font(raw(LODE_FONT_BODY)))
        XCTAssertEqual(Fonts.font(-1), Fonts.font(raw(LODE_FONT_BODY)))
        XCTAssertEqual(Fonts.lineHeight(99), Fonts.lineHeight(raw(LODE_FONT_BODY)))
    }
}
