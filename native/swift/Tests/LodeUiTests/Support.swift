import AppKit
import CLode
import ImageIO
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// A value of one of the header's enums as the thirty two bits a struct carries it in.
func raw<Value: RawRepresentable>(_ value: Value) -> Int32 where Value.RawValue: BinaryInteger {
    Int32(value.rawValue)
}

/// Several of the header's flags as the one number a struct carries them in.
func flags<Value: RawRepresentable>(_ values: [Value]) -> Int32 where Value.RawValue: BinaryInteger {
    values.reduce(Int32(0)) { $0 | Int32($1.rawValue) }
}

/// A view or a window needs a window server, which a machine reached over ssh or one with nobody
/// logged in has none of, and AppKit ends the process there rather than failing. Asked before
/// AppKit is touched, so that reads as a test skipped rather than as a suite that crashed.
func requireWindowServer() throws {
    try XCTSkipIf(
        CGSessionCopyCurrentDictionary() == nil,
        "No window server session to make a view in.")
    // A window belongs to an application. Nothing is run: this only brings NSApp into being.
    _ = NSApplication.shared
}

/// What picking a menu's item does, sent straight to its target: with no app running, as in a
/// test process, NSMenu's own performActionForItem sends nothing.
func choose(_ item: NSMenuItem) {
    guard let action = item.action, let target = item.target as? NSObject else {
        return
    }

    _ = target.perform(action, with: item)
}

/// A screen as the managed side hands one over: every string in one blob and each list in an
/// array, pinned only for as long as the renderer is reading them.
struct TestScreen {
    private var strings: [UInt8] = []
    private var items: [LodeItem] = []
    private var scrollers: [LodeScroller] = []
    private var fields: [LodeField] = []
    private var tips: [LodeTip] = []
    private var title = LodeString(offset: 0, length: 0)
    var background: UInt32 = 0xFFFF_FFFF
    var dark = false
    var generation: Int32 = 1
    private var drag = LodeString(offset: 0, length: 0)
    var drop = LODE_DROP_NONE

    init(title: String = "") {
        self.title = place(title)
    }

    private mutating func place(_ text: String) -> LodeString {
        let bytes = Array(text.utf8)
        let placed = LodeString(offset: Int32(strings.count), length: Int32(bytes.count))
        strings.append(contentsOf: bytes)
        return placed
    }

    mutating func item(
        _ kind: LodeItemKind,
        _ x: Float,
        _ y: Float,
        _ width: Float,
        _ height: Float,
        color: UInt32 = 0xFF00_0000,
        text: String = "",
        font: LodeFont = LODE_FONT_BODY,
        flags held: [LodeItemFlags] = [],
        radius: Float = 0) {
        let placed = place(text)
        items.append(LodeItem(
            kind: raw(kind),
            x: x,
            y: y,
            width: width,
            height: height,
            color: color,
            text: placed,
            font: raw(font),
            flags: flags(held),
            radius: radius))
    }

    mutating func scroller(
        _ id: Int32,
        _ x: Float,
        _ y: Float,
        _ width: Float,
        _ height: Float,
        top: Int32,
        visible: Int32,
        total: Int32) {
        scrollers.append(LodeScroller(
            id: id,
            x: x,
            y: y,
            width: width,
            height: height,
            top: top,
            visible: visible,
            total: total))
    }

    mutating func field(
        _ id: Int32,
        _ x: Float,
        _ y: Float,
        _ width: Float,
        _ height: Float,
        text: String = "",
        color: UInt32 = 0xFF00_0000,
        font: LodeFont = LODE_FONT_BODY,
        flags held: [LodeFieldFlags] = [],
        revision: Int32 = 0) {
        let placed = place(text)
        fields.append(LodeField(
            id: id,
            x: x,
            y: y,
            width: width,
            height: height,
            text: placed,
            color: color,
            font: raw(font),
            flags: flags(held),
            revision: revision))
    }

    /// The files a drag begun now would carry, with a zero byte between one and the next.
    mutating func drag(_ paths: [String]) {
        drag = place(paths.joined(separator: "\0"))
    }

    mutating func tip(_ x: Float, _ y: Float, _ width: Float, _ height: Float, _ text: String) {
        let placed = place(text)
        tips.append(LodeTip(x: x, y: y, width: width, height: height, text: placed))
    }

    /// Hands the screen to `body` as the struct the ABI carries.
    func handed<Result>(_ body: (UnsafePointer<LodeScreen>) throws -> Result) rethrows -> Result {
        try strings.withUnsafeBufferPointer { stringBytes -> Result in
            try items.withUnsafeBufferPointer { itemList -> Result in
                try scrollers.withUnsafeBufferPointer { scrollerList -> Result in
                    try tips.withUnsafeBufferPointer { tipList -> Result in
                        try fields.withUnsafeBufferPointer { fieldList -> Result in
                            var screen = LodeScreen(
                                generation: generation,
                                strings: stringBytes.baseAddress,
                                strings_length: Int32(stringBytes.count),
                                items: itemList.baseAddress,
                                item_count: Int32(itemList.count),
                                scrollers: scrollerList.baseAddress,
                                scroller_count: Int32(scrollerList.count),
                                tips: tipList.baseAddress,
                                tip_count: Int32(tipList.count),
                                title: title,
                                background: background,
                                dark: dark ? 1 : 0,
                                fields: fieldList.baseAddress,
                                field_count: Int32(fieldList.count),
                                drag: drag,
                                drop: raw(drop))
                            return try withUnsafePointer(to: &screen) { pointer -> Result in
                                try body(pointer)
                            }
                        }
                    }
                }
            }
        }
    }

    /// The screen as the renderer reads it.
    var frame: Frame {
        handed { pointer -> Frame in
            Frame.decode(pointer)
        }
    }
}

/// Everything the runtime had queued, copied out of its buffers, which are its own until the
/// next poll. The runtime is the process's one, so a test starts by taking one of these to
/// clear whatever the test before it left.
struct Polled {
    let input: LodeInput
    let events: [LodeEvent]
    private let strings: [UInt8]

    init() {
        var input = LodeInput()
        Runtime.shared.poll(into: &input)
        self.input = input
        events = Array(UnsafeBufferPointer(start: input.events, count: Int(input.event_count)))
        strings = Array(UnsafeBufferPointer(start: input.strings, count: Int(input.strings_length)))
    }

    var kinds: [Int32] {
        events.map { $0.kind }
    }

    /// What an event typed, cut from the strings that came with it.
    func text(_ event: LodeEvent) -> String {
        strings.withUnsafeBufferPointer { bytes -> String in
            StringBlob(bytes.baseAddress, length: Int32(bytes.count))
                .text(offset: event.text.offset, length: event.text.length)
        }
    }
}

/// A bitmap to draw into and read back, a point to a pixel, in sRGB.
struct Bitmap {
    let width: Int
    let height: Int
    let context: CGContext

    /// - Parameter flipped: With the top left as the origin, as the view's and a capture's are.
    init(width: Int, height: Int, flipped: Bool = true) throws {
        self.width = width
        self.height = height
        let space = try XCTUnwrap(CGColorSpace(name: CGColorSpace.sRGB))
        context = try XCTUnwrap(CGContext(
            data: nil,
            width: width,
            height: height,
            bitsPerComponent: 8,
            bytesPerRow: 0,
            space: space,
            bitmapInfo: CGImageAlphaInfo.premultipliedLast.rawValue))
        if flipped {
            context.translateBy(x: 0, y: CGFloat(height))
            context.scaleBy(x: 1, y: -1)
        }
    }

    /// A png file's pixels.
    init(png path: String) throws {
        let source = try XCTUnwrap(CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil))
        let image = try XCTUnwrap(CGImageSourceCreateImageAtIndex(source, 0, nil))
        try self.init(width: image.width, height: image.height, flipped: false)
        context.draw(image, in: CGRect(x: 0, y: 0, width: image.width, height: image.height))
    }

    func draw(_ screen: TestScreen, staticControls: Bool = false) {
        CanvasRenderer.draw(
            screen.frame,
            in: context,
            size: CGSize(width: width, height: height),
            staticControls: staticControls)
    }

    /// The red, green and blue at a point, counted from the top left: a bitmap's first row is
    /// its top one, whichever way its context draws.
    func channels(_ x: Int, _ y: Int) -> [Int] {
        guard let data = context.data, x >= 0, y >= 0, x < width, y < height else {
            return [0, 0, 0]
        }

        let bytes = data.assumingMemoryBound(to: UInt8.self)
        let start = y * context.bytesPerRow + x * 4
        return [Int(bytes[start]), Int(bytes[start + 1]), Int(bytes[start + 2])]
    }

    /// The colour at a point as 0xRRGGBB.
    func pixel(_ x: Int, _ y: Int) -> UInt32 {
        let found = channels(x, y)
        return UInt32(found[0]) << 16 | UInt32(found[1]) << 8 | UInt32(found[2])
    }

    /// How far the colour at a point is from 0xRRGGBB: the most any channel is out by.
    func distance(_ x: Int, _ y: Int, from color: UInt32) -> Int {
        let found = channels(x, y)
        let wanted = [Int((color >> 16) & 0xFF), Int((color >> 8) & 0xFF), Int(color & 0xFF)]
        return max(abs(found[0] - wanted[0]), abs(found[1] - wanted[1]), abs(found[2] - wanted[2]))
    }

    /// The points of a rectangle where something is drawn over the colour behind. Further from
    /// it than the faint edge antialiasing leaves beside a shape.
    func inked(_ rect: CGRect, on background: UInt32) -> [(x: Int, y: Int)] {
        var found: [(x: Int, y: Int)] = []
        let top = max(0, Int(rect.minY))
        let left = max(0, Int(rect.minX))
        for y in top..<max(top, min(height, Int(rect.maxY))) {
            for x in left..<max(left, min(width, Int(rect.maxX))) where distance(x, y, from: background) > 24 {
                found.append((x: x, y: y))
            }
        }

        return found
    }

    /// Everything drawn anywhere in the bitmap.
    func inked(on background: UInt32) -> [(x: Int, y: Int)] {
        inked(CGRect(x: 0, y: 0, width: width, height: height), on: background)
    }

    /// The first and last column of a rectangle with anything drawn in them. Nil where nothing is.
    func span(_ rect: CGRect, on background: UInt32) -> ClosedRange<Int>? {
        let columns = inked(rect, on: background).map { $0.x }
        guard let first = columns.min(), let last = columns.max() else {
            return nil
        }

        return first...last
    }

    /// How much is drawn in a rectangle: every point's distance from the colour behind, added up.
    func weight(_ rect: CGRect, on background: UInt32) -> Int {
        inked(rect, on: background).reduce(0) { $0 + distance($1.x, $1.y, from: background) }
    }
}

/// That the colour at a point is 0xRRGGBB, give or take what rounding a colour to bytes moves it.
func assertPixel(
    _ bitmap: Bitmap,
    _ x: Int,
    _ y: Int,
    is color: UInt32,
    file: StaticString = #filePath,
    line: UInt = #line) {
    XCTAssertLessThanOrEqual(
        bitmap.distance(x, y, from: color),
        3,
        "The pixel at \(x), \(y) is \(String(bitmap.pixel(x, y), radix: 16)) and not \(String(color, radix: 16)).",
        file: file,
        line: line)
}
