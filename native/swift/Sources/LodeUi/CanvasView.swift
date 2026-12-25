import AppKit
import CLode
import PlatformHeadsMac

/// The window's content: the frame last presented, drawn, and what the user does to it, reported.
/// It decides nothing. Which row a click landed on is the managed side's to work out, from the
/// layout it made.
final class CanvasView: NSView {
    var model: Frame?
    private weak var surface: Surface?
    private let toolTips = ToolTipRegions()

    /// Where the button went down, which a drag is measured from. Nil once it is up.
    private var pressedAt: CGPoint?

    /// Whether a drag of files begun here is under way, which the press that began it is then
    /// AppKit's, with no more of it reported as the pointer moving.
    private(set) var draggingFiles = false

    /// Where what is dragged over the content was last reported to be, and with which keys held,
    /// so it is reported again only when one of those changes: AppKit asks every so often with
    /// the pointer still.
    private var draggedOver: (point: CGPoint, modifiers: Int32)?

    init(surface: Surface, frame: NSRect) {
        self.surface = surface
        super.init(frame: frame)
        wantsLayer = true
        registerForDraggedTypes([.fileURL])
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
        surface?.position(model)
    }

    /// Registered again only when they changed: see `ToolTipRegions`.
    func refreshToolTips() {
        toolTips.apply(model?.tips ?? [], to: self)
    }

    override func mouseDown(with event: NSEvent) {
        // Control and a click is the secondary button, as everywhere on a Mac.
        let secondary = event.modifierFlags.contains(.control)
        pressedAt = secondary ? nil : convert(event.locationInWindow, from: nil)
        send(secondary ? LODE_EVENT_RIGHT_DOWN : LODE_EVENT_MOUSE_DOWN, event)
    }

    override func mouseUp(with event: NSEvent) {
        pressedAt = nil
        send(LODE_EVENT_MOUSE_UP, event)
    }

    override func mouseDragged(with event: NSEvent) {
        if beginDrag(with: event) {
            return
        }

        send(LODE_EVENT_MOUSE_DRAGGED, event)
    }

    /// Begins a drag of the files the frame says one would carry, once the pointer is far enough
    /// from where it was pressed to be dragging. True where it did, or one is under way already.
    private func beginDrag(with event: NSEvent) -> Bool {
        if draggingFiles {
            return true
        }

        guard let model, !model.drag.isEmpty, let pressedAt else {
            return false
        }

        let point = convert(event.locationInWindow, from: nil)
        if !FileDrag.isDrag(from: pressedAt, to: point) {
            return false
        }

        draggingFiles = true
        let session = beginDraggingSession(with: FileDrag.items(for: model.drag, at: point), event: event, source: self)
        session.animatesToStartingPositionsOnCancelOrFail = true
        return true
    }

    /// Files dragged over the content, from here or from another app: where they are is
    /// reported, and what letting go there would do is what the managed side made of the last
    /// report, in the frame since.
    override func draggingEntered(_ sender: NSDraggingInfo) -> NSDragOperation {
        // Told what is dragged once, as it comes over: what it can be let go on depends on it.
        draggedOver = nil
        return dragged(sender, carrying: Pasteboard.join(Pasteboard.files(on: sender.draggingPasteboard)))
    }

    override func draggingUpdated(_ sender: NSDraggingInfo) -> NSDragOperation {
        dragged(sender, carrying: "")
    }

    override func draggingExited(_ sender: NSDraggingInfo?) {
        draggedOver = nil
        surface?.queue(LODE_EVENT_DRAG_LEFT)
    }

    override func performDragOperation(_ sender: NSDraggingInfo) -> Bool {
        draggedOver = nil
        let operation = self.operation(for: sender)
        let paths = Pasteboard.files(on: sender.draggingPasteboard)
        if paths.isEmpty || operation == [] {
            surface?.queue(LODE_EVENT_DRAG_LEFT)
            return false
        }

        surface?.queue(
            LODE_EVENT_DROP,
            id: FileDrag.drop(for: operation),
            at: convert(sender.draggingLocation, from: nil),
            modifiers: CanvasView.modifiers(NSEvent.modifierFlags),
            value: isOwn(sender) ? 1 : 0,
            text: Pasteboard.join(paths))
        return true
    }

    private func dragged(_ sender: NSDraggingInfo, carrying paths: String) -> NSDragOperation {
        let point = convert(sender.draggingLocation, from: nil)
        let held = CanvasView.modifiers(NSEvent.modifierFlags)
        if draggedOver?.point != point || draggedOver?.modifiers != held {
            draggedOver = (point, held)
            surface?.queue(
                LODE_EVENT_DRAG_OVER,
                at: point,
                modifiers: held,
                value: isOwn(sender) ? 1 : 0,
                text: paths)
        }

        return operation(for: sender)
    }

    private func operation(for sender: NSDraggingInfo) -> NSDragOperation {
        FileDrag.operation(model?.drop ?? 0, allowed: sender.draggingSourceOperationMask)
    }

    private func isOwn(_ sender: NSDraggingInfo) -> Bool {
        (sender.draggingSource as AnyObject?) === self
    }

    override func rightMouseDown(with event: NSEvent) {
        send(LODE_EVENT_RIGHT_DOWN, event)
    }

    private func send(_ kind: LodeEventKind, _ event: NSEvent) {
        surface?.queue(
            kind,
            at: convert(event.locationInWindow, from: nil),
            clicks: Int32(event.clickCount),
            modifiers: CanvasView.modifiers(event))
    }

    /// Down the content positive, where AppKit counts up the screen.
    /// Two fingers are never moved quite straight, so a scroll is taken as going the one way:
    /// across where it went further across than down, and otherwise down. A wheel turned with
    /// Shift held is one AppKit has already made go across.
    override func scrollWheel(with event: NSEvent) {
        let down = event.scrollingDeltaY
        let across = event.scrollingDeltaX
        if down == 0 && across == 0 {
            return
        }

        var kind = LODE_EVENT_WHEEL
        var delta = down
        if abs(across) > abs(down) {
            kind = LODE_EVENT_WHEEL_ACROSS
            delta = across
        }

        surface?.queue(
            kind,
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

        surface?.queue(
            LODE_EVENT_KEY,
            id: Int32(event.keyCode),
            modifiers: CanvasView.modifiers(event),
            text: typed)
    }

    private static func isText(_ scalar: Unicode.Scalar) -> Bool {
        let value = scalar.value
        return value >= 0x20 && value != 0x7F && !(0xF700...0xF8FF).contains(value)
    }

    /// Edit > Copy, Edit > Paste and Edit > Select All, which AppKit sends to whatever has the
    /// keyboard. Here that is the files, so the managed side is told, as for a menu item of its
    /// own. Cut is left unanswered, so AppKit greys it: a file is moved by pasting it, not by
    /// taking it away first.
    @objc func copy(_ sender: Any?) {
        surface?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_COPY.rawValue))
    }

    @objc func paste(_ sender: Any?) {
        surface?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_PASTE.rawValue))
    }

    override func selectAll(_ sender: Any?) {
        surface?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_SELECT_ALL.rawValue))
    }

    /// Edit > Undo and Edit > Redo, which with the files under the keyboard are of what was
    /// last done to them, and the managed side's. A box to type in is a view over this one, so
    /// one it does not answer itself comes here next: that is of the typing, and the window's
    /// own, as it is in any app.
    @objc func undo(_ sender: Any?) {
        if typingInABox {
            window?.undoManager?.undo()
            return
        }

        surface?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_UNDO.rawValue))
    }

    @objc func redo(_ sender: Any?) {
        if typingInABox {
            window?.undoManager?.redo()
            return
        }

        surface?.queue(LODE_EVENT_COMMAND, id: Int32(LODE_COMMAND_REDO.rawValue))
    }

    /// Whether the keyboard is in a box to type in: what has it is then the text view AppKit
    /// edits every such box through.
    private var typingInABox: Bool {
        window?.firstResponder is NSText
    }

    static func modifiers(_ event: NSEvent) -> Int32 {
        modifiers(event.modifierFlags)
    }

    static func modifiers(_ held: NSEvent.ModifierFlags) -> Int32 {
        let flags = held.intersection(.deviceIndependentFlagsMask)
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

/// A drag of files begun here: Finder or any app may copy or move them, as this window may, and
/// the managed side is told when it is over, wherever it ended, since no button coming up is
/// reported for the press that began it.
extension CanvasView: NSDraggingSource {
    func draggingSession(_ session: NSDraggingSession, sourceOperationMaskFor context: NSDraggingContext) -> NSDragOperation {
        [.copy, .move]
    }

    func draggingSession(_ session: NSDraggingSession, endedAt screenPoint: NSPoint, operation: NSDragOperation) {
        draggingFiles = false
        pressedAt = nil
        surface?.queue(LODE_EVENT_DRAG_ENDED)
    }
}
