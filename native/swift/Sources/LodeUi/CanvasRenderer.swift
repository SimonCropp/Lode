import AppKit
import CLode
import PlatformHeadsMac
import UniformTypeIdentifiers

/// The fonts a LodeFont names. The system's own, at the sizes Finder's lists use, so the window
/// reads as a Mac app's rather than as a port's, and the system's own for code, at the size
/// Xcode and Terminal start with.
enum Fonts {
    private static let all: [NSFont] = [
        NSFont.systemFont(ofSize: 13),
        NSFont.boldSystemFont(ofSize: 13),
        NSFont.systemFont(ofSize: 11),
        NSFont.monospacedSystemFont(ofSize: 12, weight: .regular)
    ]

    private static let heights: [CGFloat] = all.map {
        NSLayoutManager().defaultLineHeight(for: $0).rounded(.up)
    }

    private static func index(_ role: Int32) -> Int {
        let index = Int(role)
        return all.indices.contains(index) ? index : 0
    }

    static func font(_ role: Int32) -> NSFont {
        all[index(role)]
    }

    static func lineHeight(_ role: Int32) -> CGFloat {
        heights[index(role)]
    }

    static func width(of text: String, _ role: Int32) -> CGFloat {
        (text as NSString).size(withAttributes: [.font: font(role)]).width
    }
}

/// Draws a frame's items, in the order listed. It holds nothing of the frame, so the window and a
/// capture draw the same pixels from the same code.
enum CanvasRenderer {
    /// What Finder shows for a path, kept by path: asked for again at every draw, a folder of a
    /// few thousand files spent each frame in Launch Services.
    private static let icons: NSCache<NSString, NSImage> = {
        let cache = NSCache<NSString, NSImage>()
        cache.countLimit = 4096
        return cache
    }()

    /// A symbol in a colour at a size, kept because configuring one makes a new image.
    private static var symbols: [String: NSImage] = [:]

    /// A picture by the path of its file, kept because reading one is reading and decoding the
    /// file. The managed side names each by what is in it, so a file that changed is another path.
    private static let pictures: NSCache<NSString, NSImage> = {
        let cache = NSCache<NSString, NSImage>()
        cache.countLimit = 64
        return cache
    }()

    /// - Parameter staticControls: Draws a scrollbar's knob itself. The window's are AppKit's
    ///   own, views over the content, which a capture into a bitmap has none of.
    static func draw(_ frame: Frame, in context: CGContext, size: CGSize, staticControls: Bool = false) {
        context.setFillColor(frame.background.cgColor)
        context.fill(CGRect(origin: .zero, size: size))

        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: context, flipped: true)
        for item in frame.items {
            draw(item, capturing: staticControls)
        }

        if staticControls {
            for scroller in frame.scrollers {
                drawKnob(scroller, dark: frame.dark)
            }

            for field in frame.fields {
                drawField(field)
            }
        }

        NSGraphicsContext.restoreGraphicsState()
    }

    /// - Parameter capturing: Drawn the once, into a bitmap, so what is made off the main
    ///   thread, a thumbnail, is waited for.
    private static func draw(_ item: Frame.Item, capturing: Bool) {
        switch item.kind {
        case Int32(LODE_ITEM_FILL.rawValue):
            item.color.setFill()
            path(item.rect, item.radius).fill()
        case Int32(LODE_ITEM_STROKE.rawValue):
            // Half a point in, so a line a point wide covers whole pixels rather than straddling two.
            let edge = path(item.rect.insetBy(dx: 0.5, dy: 0.5), item.radius)
            edge.lineWidth = 1
            item.color.setStroke()
            edge.stroke()
        case Int32(LODE_ITEM_TEXT.rawValue):
            drawText(item)
        case Int32(LODE_ITEM_SYMBOL.rawValue):
            drawSymbol(item)
        case Int32(LODE_ITEM_FILE_ICON.rawValue):
            drawIcon(item)
        case Int32(LODE_ITEM_IMAGE.rawValue):
            drawImage(item)
        case Int32(LODE_ITEM_THUMBNAIL.rawValue):
            drawThumbnail(item, wait: capturing)
        default:
            break
        }
    }

    private static func path(_ rect: CGRect, _ radius: CGFloat) -> NSBezierPath {
        radius > 0 ? NSBezierPath(roundedRect: rect, xRadius: radius, yRadius: radius) : NSBezierPath(rect: rect)
    }

    private static func drawText(_ item: Frame.Item) {
        if item.text.isEmpty || item.rect.width <= 0 {
            return
        }

        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = item.has(LODE_TEXT_TRUNCATE_MIDDLE) ? .byTruncatingMiddle : .byTruncatingTail
        if item.has(LODE_TEXT_CENTER) {
            paragraph.alignment = .center
        } else if item.has(LODE_TEXT_RIGHT) {
            paragraph.alignment = .right
        }

        let attributes: [NSAttributedString.Key: Any] = [
            .font: Fonts.font(item.font),
            .foregroundColor: item.color,
            .paragraphStyle: paragraph
        ]
        let height = Fonts.lineHeight(item.font)
        let rect = CGRect(
            x: item.rect.minX,
            y: (item.rect.midY - height / 2).rounded(),
            width: item.rect.width,
            height: height)
        (item.text as NSString).draw(with: rect, options: [.usesLineFragmentOrigin], attributes: attributes)
    }

    private static func drawSymbol(_ item: Frame.Item) {
        let side = min(item.rect.width, item.rect.height)
        if side <= 0 {
            return
        }

        let key = "\(item.text)|\(item.argb)|\(side)"
        var image = symbols[key]
        if image == nil {
            let configuration = NSImage.SymbolConfiguration(pointSize: side * 0.8, weight: .regular)
                .applying(NSImage.SymbolConfiguration(paletteColors: [item.color]))
            image = NSImage(systemSymbolName: item.text, accessibilityDescription: nil)?
                .withSymbolConfiguration(configuration)
            symbols[key] = image
        }

        guard let image else {
            return
        }

        // A symbol is as wide as its shape, so it is fitted and centred rather than stretched.
        let size = image.size
        if size.width <= 0 || size.height <= 0 {
            return
        }

        let scale = min(item.rect.width / size.width, item.rect.height / size.height, 1)
        let drawn = CGSize(width: size.width * scale, height: size.height * scale)
        let rect = CGRect(
            x: item.rect.midX - drawn.width / 2,
            y: item.rect.midY - drawn.height / 2,
            width: drawn.width,
            height: drawn.height)
        image.draw(in: rect, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }

    private static func drawIcon(_ item: Frame.Item) {
        if item.text.isEmpty {
            return
        }

        let key = item.text as NSString
        var image = icons.object(forKey: key)
        if image == nil {
            let loaded = fileIcon(at: item.text)
            icons.setObject(loaded, forKey: key)
            image = loaded
        }

        image?.draw(
            in: item.rect,
            from: .zero,
            operation: .sourceOver,
            fraction: item.has(LODE_ITEM_DIMMED) ? 0.5 : 1,
            respectFlipped: true,
            hints: nil)
    }

    /// The icon of what is at a path. With nothing there, something in a zip say, which is no
    /// file until it is taken out, the icon of its kind: a folder's for a path that ends in a
    /// slash, and otherwise that of whatever has its extension.
    private static func fileIcon(at path: String) -> NSImage {
        if FileManager.default.fileExists(atPath: path) {
            return NSWorkspace.shared.icon(forFile: path)
        }

        if path.hasSuffix("/") {
            return NSWorkspace.shared.icon(for: UTType.folder)
        }

        let kind = UTType(filenameExtension: (path as NSString).pathExtension) ?? UTType.data
        return NSWorkspace.shared.icon(for: kind)
    }

    /// What Quick Look shows of the file, fitted in the rectangle with its shape kept and an edge
    /// round it, and its icon until that is made, or where Quick Look has nothing for it.
    private static func drawThumbnail(_ item: Frame.Item, wait: Bool) {
        if item.text.isEmpty || item.rect.width <= 0 || item.rect.height <= 0 {
            return
        }

        let side = max(item.rect.width, item.rect.height)
        guard let image = Thumbnails.image(for: item.text, stamp: item.argb, side: side, wait: wait),
              image.size.width > 0,
              image.size.height > 0 else {
            drawIcon(item)
            return
        }

        let size = image.size
        let scale = min(item.rect.width / size.width, item.rect.height / size.height)
        let drawn = CGSize(width: size.width * scale, height: size.height * scale)
        let rect = CGRect(
            x: (item.rect.midX - drawn.width / 2).rounded(),
            y: (item.rect.midY - drawn.height / 2).rounded(),
            width: drawn.width,
            height: drawn.height)
        image.draw(
            in: rect,
            from: .zero,
            operation: .sourceOver,
            fraction: item.has(LODE_ITEM_DIMMED) ? 0.5 : 1,
            respectFlipped: true,
            hints: nil)

        // A page of text is as white as the list it is on, and a dark picture as dark as a dark
        // one: a grey that shows on either says where it ends. Half a point in, as any line is.
        let edge = NSBezierPath(rect: rect.integral.insetBy(dx: 0.5, dy: 0.5))
        edge.lineWidth = 1
        NSColor(white: 0.5, alpha: item.has(LODE_ITEM_DIMMED) ? 0.2 : 0.4).setStroke()
        edge.stroke()
    }

    /// As big as it is, or smaller where the rectangle is, never bigger: a picture of a few points
    /// drawn up to the size of the window says nothing of what it looks like.
    private static func drawImage(_ item: Frame.Item) {
        if item.text.isEmpty || item.rect.width <= 0 || item.rect.height <= 0 {
            return
        }

        let key = item.text as NSString
        var image = pictures.object(forKey: key)
        if image == nil {
            guard let loaded = NSImage(contentsOfFile: item.text) else {
                return
            }

            pictures.setObject(loaded, forKey: key)
            image = loaded
        }

        guard let image else {
            return
        }

        let size = image.size
        if size.width <= 0 || size.height <= 0 {
            return
        }

        let scale = min(item.rect.width / size.width, item.rect.height / size.height, 1)
        let drawn = CGSize(width: size.width * scale, height: size.height * scale)
        let rect = CGRect(
            x: (item.rect.midX - drawn.width / 2).rounded(),
            y: (item.rect.midY - drawn.height / 2).rounded(),
            width: drawn.width,
            height: drawn.height)
        image.draw(in: rect, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
    }

    /// What a box to type in says. In the window that is AppKit's own control, over the content,
    /// which a capture into a bitmap has none of: one line centred down its box, as the control
    /// has it, and several lines from the box's top, wrapped, with what runs past its foot left
    /// out.
    private static func drawField(_ field: Frame.Field) {
        if field.text.isEmpty || field.rect.width <= 0 || field.rect.height <= 0 {
            return
        }

        let paragraph = NSMutableParagraphStyle()
        paragraph.lineBreakMode = field.multiline ? .byWordWrapping : .byClipping
        let attributes: [NSAttributedString.Key: Any] = [
            .font: Fonts.font(field.font),
            .foregroundColor: field.color,
            .paragraphStyle: paragraph
        ]
        var rect = field.rect
        if !field.multiline {
            let height = Fonts.lineHeight(field.font)
            rect = CGRect(x: rect.minX, y: (rect.midY - height / 2).rounded(), width: rect.width, height: height)
        }

        NSGraphicsContext.saveGraphicsState()
        NSBezierPath(rect: field.rect).addClip()
        (field.text as NSString).draw(with: rect, options: [.usesLineFragmentOrigin], attributes: attributes)
        NSGraphicsContext.restoreGraphicsState()
    }

    /// Where the knob would be, as a rounded bar, so a capture shows how far down a list is.
    private static func drawKnob(_ scroller: Frame.Scroller, dark: Bool) {
        let travel = scroller.travel
        if travel.total <= travel.visible || travel.total <= 0 {
            return
        }

        let track = scroller.rect.insetBy(dx: 3, dy: 2)
        let height = max(20, track.height * CGFloat(travel.visible) / CGFloat(travel.total))
        let y = track.minY + (track.height - height) * CGFloat(travel.value)
        (dark ? NSColor(white: 1, alpha: 0.4) : NSColor(white: 0, alpha: 0.35)).setFill()
        let knob = CGRect(x: track.minX, y: y, width: track.width, height: height)
        NSBezierPath(roundedRect: knob, xRadius: track.width / 2, yRadius: track.width / 2).fill()
    }
}
