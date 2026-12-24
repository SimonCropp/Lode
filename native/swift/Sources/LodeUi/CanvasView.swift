import AppKit
import CLode
import PlatformHeadsMac

/// The window's content: the frame last presented, drawn, and what the user does to it, reported.
/// It decides nothing. Which row a click landed on is the managed side's to work out, from the
/// layout it made.
final class CanvasView: NSView {
    var model: Frame?
    private weak var runtime: Runtime?
    private let toolTips = ToolTipRegions()

    init(runtime: Runtime, frame: NSRect) {
        self.runtime = runtime
        super.init(frame: frame)
        wantsLayer = true
    }

    required init?(coder: NSCoder) {
        nil
    }

    override var isFlipped: Bool {
        true
    }

    override var acceptsFirstResponder: Bool {
        true
    }

    /// The click that brings the window forward also lands, as it does in Finder: without this
    /// the first click on a file in a window behind another only raised the window.
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool {
        true
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let context = NSGraphicsContext.current?.cgContext, let model else {
            return
        }

        CanvasRenderer.draw(model, in: context, size: bounds.size)
        // Here, where the frame was just drawn, so the scrollbars move with what they scroll.
        runtime?.position(model)
    }

    /// Registered again only when they changed: see `ToolTipRegions`.
    func refreshToolTips() {
        toolTips.apply(model?.tips ?? [], to: self)
    }

    override func mouseDown(with event: NSEvent) {
        // Control and a click is the secondary button, as everywhere on a Mac.
        let secondary = event.modifierFlags.contains(.control)
        send(secondary ? LODE_EVENT_RIGHT_DOWN : LODE_EVENT_MOUSE_DOWN, event)
    }

    override func mouseUp(with event: NSEvent) {
        send(LODE_EVENT_MOUSE_UP, event)
    }

    override func mouseDragged(with event: NSEvent) {
        send(LODE_EVENT_MOUSE_DRAGGED, event)
    }

    override func rightMouseDown(with event: NSEvent) {
        send(LODE_EVENT_RIGHT_DOWN, event)
    }

    private func send(_ kind: LodeEventKind, _ event: NSEvent) {
        runtime?.queue(
            kind,
            at: convert(event.locationInWindow, from: nil),
            clicks: Int32(event.clickCount),
            modifiers: CanvasView.modifiers(event))
    }

    /// Down the content positive, where AppKit counts up the screen.
    override func scrollWheel(with event: NSEvent) {
        let delta = event.scrollingDeltaY
        if delta == 0 {
            return
        }

        runtime?.queue(
            LODE_EVENT_WHEEL,
            at: convert(event.locationInWindow, from: nil),
            modifiers: CanvasView.modifiers(event),
            amount: Float(-delta),
            precise: event.hasPreciseScrollingDeltas)
    }

    /// Every key that is not a menu's, which AppKit has taken by now. What it typed goes along
    /// only where it is text: an arrow's "character" is a private code point, and one typed
    /// with Command or Control held is a shortcut nobody claimed, not a letter.
    override func keyDown(with event: NSEvent) {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        var typed = ""
        if !flags.contains(.command) && !flags.contains(.control) {
            typed = String((event.characters ?? "").unicodeScalars.filter { CanvasView.isText($0) })
        }

        runtime?.queue(
            LODE_EVENT_KEY,
            id: Int32(event.keyCode),
            modifiers: CanvasView.modifiers(event),
            text: typed)
    }

    private static func isText(_ scalar: Unicode.Scalar) -> Bool {
        let value = scalar.value
        return value >= 0x20 && value != 0x7F && !(0xF700...0xF8FF).contains(value)
    }

    /// Edit > Copy and Edit > Select All, which AppKit sends to whatever has the keyboard. Here
    /// that is the files, so the managed side is told, as for a menu item of its own.
    @objc func copy(_ sender: Any?) {
        runtime?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_COPY.rawValue))
    }

    override func selectAll(_ sender: Any?) {
        runtime?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_SELECT_ALL.rawValue))
    }

    static func modifiers(_ event: NSEvent) -> Int32 {
        let flags = event.modifierFlags.intersection(.deviceIndependentFlagsMask)
        var result: Int32 = 0
        if flags.contains(.shift) {
            result |= Int32(LODE_MODIFIER_SHIFT.rawValue)
        }

        if flags.contains(.control) {
            result |= Int32(LODE_MODIFIER_CONTROL.rawValue)
        }

        if flags.contains(.option) {
            result |= Int32(LODE_MODIFIER_OPTION.rawValue)
        }

        if flags.contains(.command) {
            result |= Int32(LODE_MODIFIER_COMMAND.rawValue)
        }

        return result
    }
}
