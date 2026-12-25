import AppKit
import CLode

/// The keys a box to type in hands on to the managed side rather than keeps, each as the key code
/// the content reports it by.
enum FieldKeys {
    /// The key a command of AppKit's stands for, or nil for one the box keeps. By the command's
    /// name: AppKit hands a box what a key means, Return as insertNewline, rather than the key.
    /// A box of several lines keeps Return and the arrows, which are a new line and the caret's.
    static func code(for selector: Selector, multiline: Bool) -> Int32? {
        let name = NSStringFromSelector(selector)
        switch name {
        case "cancelOperation:":
            return 53
        case "insertTab:", "insertBacktab:":
            return 48
        default:
            break
        }

        if multiline {
            return nil
        }

        switch name {
        // Return with Option held is a new line to AppKit, which a box of one line has no
        // place for: handed on as Return, with what is held said beside it.
        case "insertNewline:", "insertNewlineIgnoringFieldEditor:":
            return 36
        case "moveUp:":
            return 126
        case "moveDown:":
            return 125
        case "pageUp:", "scrollPageUp:":
            return 116
        case "pageDown:", "scrollPageDown:":
            return 121
        // Home and End, which scroll and leave the caret where it is.
        case "scrollToBeginningOfDocument:":
            return 115
        case "scrollToEndOfDocument:":
            return 119
        default:
            return nil
        }
    }

    /// What is held with the key being handled now.
    static func modifiers() -> Int32 {
        guard let event = NSApplication.shared.currentEvent else {
            return 0
        }

        return CanvasView.modifiers(event)
    }
}

/// A box of one line that says when the keyboard comes to it: a click in it is AppKit's, and
/// never reaches the content to be reported as a press.
final class LineField: NSTextField {
    var gotKeyboard: (() -> Void)?

    override func becomeFirstResponder() -> Bool {
        let became = super.becomeFirstResponder()
        if became {
            gotKeyboard?()
        }

        return became
    }
}

/// A box of several lines that says when the keyboard comes to it.
final class BlockText: NSTextView {
    var gotKeyboard: (() -> Void)?

    override func becomeFirstResponder() -> Bool {
        let became = super.becomeFirstResponder()
        if became {
            gotKeyboard?()
        }

        return became
    }
}

/// One box to type in, as AppKit's own control, with no edge or background of its own: the
/// managed side draws the box, and this is the text in it.
protocol FieldBox: AnyObject {
    var view: NSView { get }

    /// What the box says now.
    var text: String { get }

    var hasKeyboard: Bool { get }

    func apply(_ entry: Frame.Field)

    func focus(in window: NSWindow)
}

final class LineBox: NSObject, FieldBox, NSTextFieldDelegate {
    private let id: Int32
    private unowned let surface: Surface
    private let field = LineField(frame: .zero)
    private var revision: Int32?

    init(id: Int32, surface: Surface) {
        self.id = id
        self.surface = surface
        super.init()
        field.isBordered = false
        field.isBezeled = false
        field.drawsBackground = false
        field.focusRingType = .none
        field.usesSingleLineMode = true
        field.lineBreakMode = .byClipping
        field.cell?.isScrollable = true
        field.cell?.wraps = false
        field.delegate = self
        field.gotKeyboard = { [unowned self] in
            self.surface.queue(LODE_EVENT_FIELD_FOCUSED, id: self.id)
        }
    }

    var view: NSView {
        field
    }

    var text: String {
        field.stringValue
    }

    /// While it is typed in, the keyboard is with the editor AppKit lends it, and it has one only
    /// then.
    var hasKeyboard: Bool {
        field.currentEditor() != nil
    }

    func apply(_ entry: Frame.Field) {
        // As high as a line and centred down the box, as an item of text is: AppKit draws a
        // field's text from its top.
        let height = Fonts.lineHeight(entry.font)
        let frame = CGRect(
            x: entry.rect.minX,
            y: (entry.rect.midY - height / 2).rounded(),
            width: entry.rect.width,
            height: height)
        if field.frame != frame {
            field.frame = frame
        }

        let font = Fonts.font(entry.font)
        if field.font != font {
            field.font = font
        }

        if field.textColor != entry.color {
            field.textColor = entry.color
        }

        if revision == entry.revision {
            return
        }

        revision = entry.revision
        if field.stringValue == entry.text {
            return
        }

        field.stringValue = entry.text
        // The caret after what the managed side put there, to go on typing from.
        if let editor = field.currentEditor() {
            editor.selectedRange = NSRange(location: (entry.text as NSString).length, length: 0)
        }
    }

    func focus(in window: NSWindow) {
        if !hasKeyboard {
            window.makeFirstResponder(field)
        }
    }

    func controlTextDidChange(_ notification: Notification) {
        surface.queue(LODE_EVENT_FIELD_CHANGED, id: id, text: field.stringValue)
    }

    func control(_ control: NSControl, textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
        guard let code = FieldKeys.code(for: commandSelector, multiline: false) else {
            return false
        }

        surface.queue(LODE_EVENT_KEY, id: code, modifiers: FieldKeys.modifiers())
        return true
    }
}

final class BlockBox: NSObject, FieldBox, NSTextViewDelegate {
    private let id: Int32
    private unowned let surface: Surface
    private let scroll = NSScrollView(frame: .zero)
    private let block = BlockText(frame: .zero)
    private var revision: Int32?

    init(id: Int32, surface: Surface) {
        self.id = id
        self.surface = surface
        super.init()
        scroll.drawsBackground = false
        scroll.borderType = .noBorder
        scroll.hasVerticalScroller = true
        scroll.hasHorizontalScroller = false
        scroll.autohidesScrollers = true
        block.drawsBackground = false
        block.isRichText = false
        block.allowsUndo = true
        block.isVerticallyResizable = true
        block.isHorizontallyResizable = false
        block.autoresizingMask = [.width]
        block.minSize = NSSize(width: 0, height: 0)
        block.maxSize = NSSize(width: CGFloat.greatestFiniteMagnitude, height: CGFloat.greatestFiniteMagnitude)
        block.textContainerInset = NSSize(width: 0, height: 0)
        block.textContainer?.widthTracksTextView = true
        block.textContainer?.lineFragmentPadding = 0
        // What is typed is a commit's message, which git keeps as typed: no quote curled, no two
        // hyphens made a dash.
        block.isAutomaticQuoteSubstitutionEnabled = false
        block.isAutomaticDashSubstitutionEnabled = false
        block.isAutomaticTextReplacementEnabled = false
        block.delegate = self
        block.gotKeyboard = { [unowned self] in
            self.surface.queue(LODE_EVENT_FIELD_FOCUSED, id: self.id)
        }

        scroll.documentView = block
    }

    var view: NSView {
        scroll
    }

    var text: String {
        block.string
    }

    var hasKeyboard: Bool {
        guard let window = block.window else {
            return false
        }

        return window.firstResponder === block
    }

    func apply(_ entry: Frame.Field) {
        if scroll.frame != entry.rect {
            scroll.frame = entry.rect
            let room = scroll.contentSize
            block.frame = NSRect(x: 0, y: 0, width: room.width, height: max(block.frame.height, room.height))
        }

        let font = Fonts.font(entry.font)
        if block.font != font {
            block.font = font
        }

        if block.textColor != entry.color {
            block.textColor = entry.color
            block.insertionPointColor = entry.color
        }

        if revision == entry.revision {
            return
        }

        revision = entry.revision
        if block.string != entry.text {
            block.string = entry.text
        }
    }

    func focus(in window: NSWindow) {
        if window.firstResponder !== block {
            window.makeFirstResponder(block)
        }
    }

    func textDidChange(_ notification: Notification) {
        surface.queue(LODE_EVENT_FIELD_CHANGED, id: id, text: block.string)
    }

    func textView(_ textView: NSTextView, doCommandBy commandSelector: Selector) -> Bool {
        guard let code = FieldKeys.code(for: commandSelector, multiline: true) else {
            return false
        }

        surface.queue(LODE_EVENT_KEY, id: code, modifiers: FieldKeys.modifiers())
        return true
    }
}

/// The boxes to type in that a frame lists, each put where the frame says, and any it no longer
/// lists hidden rather than taken out: the search box is the same box for as long as the window
/// is open, with its undo and where its caret was.
final class FieldSet {
    private unowned let surface: Surface
    private var boxes: [Int32: FieldBox] = [:]

    /// The box the frame last placed said the keyboard is in, 0 for none of them, and nil before
    /// any frame.
    private var keyboard: Int32?

    init(surface: Surface) {
        self.surface = surface
    }

    func box(_ id: Int32) -> FieldBox? {
        boxes[id]
    }

    func position(_ frame: Frame, in view: CanvasView) {
        var listed = Set<Int32>()
        var wanted: Int32 = 0
        for entry in frame.fields {
            listed.insert(entry.id)
            let box = boxes[entry.id] ?? make(entry, in: view)
            if box.view.isHidden {
                box.view.isHidden = false
            }

            box.apply(entry)
            if entry.focused {
                wanted = entry.id
            }
        }

        // The box the keyboard is in now, which a click may have changed since the frame was
        // laid out. A box no longer listed gives it up: nothing can be typed into what is hidden.
        var actual: Int32 = 0
        for (id, box) in boxes where box.hasKeyboard {
            if listed.contains(id) {
                actual = id
            } else {
                view.window?.makeFirstResponder(view)
            }
        }

        for (id, box) in boxes where !listed.contains(id) && !box.view.isHidden {
            box.view.isHidden = true
        }

        let before = keyboard
        keyboard = wanted
        if FieldSet.leaves(wanted: wanted, before: before, actual: actual) {
            return
        }

        guard let window = view.window else {
            return
        }

        if let box = boxes[wanted], listed.contains(wanted) {
            box.focus(in: window)
        } else if window.firstResponder !== view {
            window.makeFirstResponder(view)
        }
    }

    /// Whether the keyboard is left where it is. It is where the frame wants it, or the frame
    /// wants what the one before did and the user has clicked into another box since: the frame
    /// was laid out before the managed side heard of the click, and the next one will name that
    /// box. A click on the content, which takes the keyboard out of every box, is not that: where
    /// the frame still names a box, the managed side has heard of the click and wants it back.
    static func leaves(wanted: Int32, before: Int32?, actual: Int32) -> Bool {
        if wanted == actual {
            return true
        }

        return wanted == before && actual != 0
    }

    private func make(_ entry: Frame.Field, in view: CanvasView) -> FieldBox {
        let box: FieldBox
        if entry.multiline {
            box = BlockBox(id: entry.id, surface: surface)
        } else {
            box = LineBox(id: entry.id, surface: surface)
        }

        view.addSubview(box.view)
        boxes[entry.id] = box
        return box
    }

    func clear() {
        for box in boxes.values {
            box.view.removeFromSuperview()
        }

        boxes = [:]
        keyboard = nil
    }
}
