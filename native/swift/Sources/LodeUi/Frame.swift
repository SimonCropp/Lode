import AppKit
import CLode
import PlatformHeadsMac

/// A screen as Swift values, copied out of the C structs while the managed side's buffers are
/// still pinned: a draw can come later, from AppKit's own loop, when they no longer are.
struct Frame {
    struct Item {
        let kind: Int32
        let rect: CGRect
        let argb: UInt32
        let color: NSColor
        let text: String
        let font: Int32
        let flags: Int32
        let radius: CGFloat

        func has(_ flag: LodeItemFlags) -> Bool {
            flags & Int32(flag.rawValue) != 0
        }
    }

    struct Scroller {
        let id: Int32
        let rect: CGRect
        let travel: ScrollerTravel
    }

    struct Field {
        let id: Int32
        let rect: CGRect
        let text: String
        let color: NSColor
        let font: Int32
        let flags: Int32
        let revision: Int32

        var multiline: Bool {
            flags & Int32(LODE_FIELD_MULTILINE.rawValue) != 0
        }

        var focused: Bool {
            flags & Int32(LODE_FIELD_FOCUSED.rawValue) != 0
        }
    }

    let items: [Item]
    let scrollers: [Scroller]
    let fields: [Field]
    let tips: [(rect: NSRect, text: String)]
    let title: String
    let background: NSColor
    let dark: Bool

    /// The files a drag begun now would carry, as their paths. None while nothing that can be
    /// dragged is pressed.
    let drag: [String]

    /// What letting go of what is dragged over the window would do: a `LodeDrop`.
    let drop: Int32

    static func decode(_ screen: UnsafePointer<LodeScreen>) -> Frame {
        let source = screen.pointee
        let strings = StringBlob(source.strings, length: source.strings_length)

        func text(_ string: LodeString) -> String {
            strings.text(offset: string.offset, length: string.length)
        }

        var items: [Item] = []
        if let first = source.items, source.item_count > 0 {
            items.reserveCapacity(Int(source.item_count))
            for item in UnsafeBufferPointer(start: first, count: Int(source.item_count)) {
                items.append(Item(
                    kind: item.kind,
                    rect: rect(item.x, item.y, item.width, item.height),
                    argb: item.color,
                    color: NSColor(argb: item.color),
                    text: text(item.text),
                    font: item.font,
                    flags: item.flags,
                    radius: CGFloat(item.radius)))
            }
        }

        var scrollers: [Scroller] = []
        if let first = source.scrollers, source.scroller_count > 0 {
            for scroller in UnsafeBufferPointer(start: first, count: Int(source.scroller_count)) {
                scrollers.append(Scroller(
                    id: scroller.id,
                    rect: rect(scroller.x, scroller.y, scroller.width, scroller.height),
                    travel: ScrollerTravel(top: Int(scroller.top), visible: Int(scroller.visible), total: Int(scroller.total))))
            }
        }

        var fields: [Field] = []
        if let first = source.fields, source.field_count > 0 {
            for field in UnsafeBufferPointer(start: first, count: Int(source.field_count)) {
                fields.append(Field(
                    id: field.id,
                    rect: rect(field.x, field.y, field.width, field.height),
                    text: text(field.text),
                    color: NSColor(argb: field.color),
                    font: field.font,
                    flags: field.flags,
                    revision: field.revision))
            }
        }

        var tips: [(rect: NSRect, text: String)] = []
        if let first = source.tips, source.tip_count > 0 {
            for tip in UnsafeBufferPointer(start: first, count: Int(source.tip_count)) {
                tips.append((rect(tip.x, tip.y, tip.width, tip.height), text(tip.text)))
            }
        }

        return Frame(
            items: items,
            scrollers: scrollers,
            fields: fields,
            tips: tips,
            title: text(source.title),
            background: NSColor(argb: source.background),
            dark: source.dark != 0,
            drag: Pasteboard.split(text(source.drag)),
            drop: source.drop)
    }

    private static func rect(_ x: Float, _ y: Float, _ width: Float, _ height: Float) -> CGRect {
        CGRect(x: CGFloat(x), y: CGFloat(y), width: CGFloat(width), height: CGFloat(height))
    }
}

extension NSColor {
    /// From 0xAARRGGBB, in sRGB, which is what the managed side's colours are written in.
    convenience init(argb: UInt32) {
        self.init(
            srgbRed: CGFloat((argb >> 16) & 0xFF) / 255,
            green: CGFloat((argb >> 8) & 0xFF) / 255,
            blue: CGFloat(argb & 0xFF) / 255,
            alpha: CGFloat((argb >> 24) & 0xFF) / 255)
    }
}
