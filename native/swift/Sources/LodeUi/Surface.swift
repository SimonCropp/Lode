import AppKit
import CLode
import Foundation
import PlatformHeadsMac

/// One window: its content, the scrollbars and the boxes to type in over it, and what was last
/// drawn there. What the user does in it is queued with the runtime, which is the process's,
/// each event saying it is from this window.
final class Surface: NSObject {
    /// The number the managed side knows the window by.
    let id: Int32
    unowned let runtime: Runtime

    var window: NSWindow?
    var view: CanvasView?

    /// The generation of the screen last presented here, so one presented again is not decoded
    /// or drawn again. Nil before the first.
    var presentedGeneration: Int32?

    private var delegate: WindowDelegate?
    private var size: CGSize
    private var scrollers: [Int32: KnobScroller] = [:]
    private(set) lazy var fields = FieldSet(surface: self)
    private var appliedDark: Bool?

    init(id: Int32, runtime: Runtime, size: CGSize = CGSize(width: 1100, height: 700)) {
        self.id = id
        self.runtime = runtime
        self.size = size
    }

    /// A window is never one of AppKit's tabs, though System Settings prefers them: see
    /// `Runtime.refuseTabs`.
    static func refuseTabs(_ window: NSWindow) {
        window.tabbingMode = .disallowed
    }

    /// Makes the window and shows it, in front of whatever else is open.
    func open(title: String, placement: LodePlacement?) {
        let view = CanvasView(surface: self, frame: NSRect(origin: .zero, size: size))
        let delegate = WindowDelegate(surface: self)
        let window = HeadWindow.make(view: view, size: size, title: title, delegate: delegate)
        window.minSize = NSSize(width: 560, height: 320)
        Surface.refuseTabs(window)
        if let placement, placement.known != 0 {
            _ = WindowPlacement.restore(
                window,
                to: WindowBounds(x: placement.x, y: placement.y, width: placement.width, height: placement.height))
        }

        self.view = view
        self.window = window
        self.delegate = delegate
        window.makeFirstResponder(view)
        HeadWindow.show(window)
    }

    func queue(
        _ kind: LodeEventKind,
        id: Int32 = 0,
        at point: CGPoint = .zero,
        clicks: Int32 = 0,
        modifiers: Int32 = 0,
        value: Int32 = 0,
        amount: Float = 0,
        precise: Bool = false,
        text: String = "") {
        runtime.queue(
            kind,
            window: self.id,
            id: id,
            at: point,
            clicks: clicks,
            modifiers: modifiers,
            value: value,
            amount: amount,
            precise: precise,
            text: text)
    }

    /// What of the window is a state rather than an event, sampled now.
    func state() -> LodeWindowState {
        var result = LodeWindowState()
        let measured = view?.bounds.size ?? size
        result.width = Float(measured.width)
        result.height = Float(measured.height)
        result.pointer_x = -1
        result.pointer_y = -1

        guard let window, let view else {
            return result
        }

        result.minimized = window.isMiniaturized ? 1 : 0
        if window.isVisible && window.isKeyWindow && !window.isMiniaturized {
            let point = view.convert(window.mouseLocationOutsideOfEventStream, from: nil)
            if view.bounds.contains(point) {
                result.pointer_x = Float(point.x)
                result.pointer_y = Float(point.y)
            }
        }

        // Left unknown while the window is minimized or full screen, neither of which is a
        // place to open at next time.
        if window.isVisible && !window.isMiniaturized && !window.styleMask.contains(.fullScreen),
           let bounds = WindowPlacement.current(of: window) {
            result.placement = LodePlacement(x: bounds.x, y: bounds.y, width: bounds.width, height: bounds.height, known: 1)
        }

        return result
    }

    /// The frame put in the window and drawn now, rather than at AppKit's next turn, which from
    /// inside a resize is after the edge has moved on.
    func show(_ frame: Frame) {
        if appliedDark != frame.dark {
            appliedDark = frame.dark
            // The application's, which every window is of, and the menus and questions with
            // them: every window is handed the one theme.
            NSApplication.shared.appearance = NSAppearance(named: frame.dark ? .darkAqua : .aqua)
            for scroller in scrollers.values {
                scroller.knobStyle = frame.dark ? .light : .dark
            }
        }

        guard let view, let window else {
            return
        }

        if window.title != frame.title {
            window.title = frame.title
        }

        view.model = frame
        view.needsDisplay = true
        view.displayIfNeeded()
        // After drawing, like the scrollbars: the regions are over what was just laid out.
        view.refreshToolTips()
        // And the boxes to type in, which are views over it too.
        fields.position(frame, in: view)
    }

    /// Each scrollbar the frame lists where the frame puts it, and any it no longer lists hidden.
    /// Called from every draw. A frame is assigned only when it moved, since each assignment
    /// lays the scroller out again.
    func position(_ frame: Frame) {
        guard let view else {
            return
        }

        var listed = Set<Int32>()
        for entry in frame.scrollers {
            listed.insert(entry.id)
            let scroller = scrollers[entry.id] ?? makeScroller(entry.id, in: view, dark: frame.dark)
            if scroller.isHidden {
                scroller.isHidden = false
            }

            if scroller.frame != entry.rect {
                scroller.frame = entry.rect
            }

            // Assigned during a drag of the knob as at any other time: `KnobScroller` reports
            // where a drag has got to without moving the knob, so this is what moves it.
            entry.travel.apply(to: scroller)
        }

        for (id, scroller) in scrollers where !listed.contains(id) && !scroller.isHidden {
            scroller.isHidden = true
        }
    }

    /// Its target is this window, held weakly as any control's is: the runtime keeps the window
    /// for as long as it is open.
    private func makeScroller(_ id: Int32, in view: CanvasView, dark: Bool) -> KnobScroller {
        let scroller = KnobScroller.legacy(in: view, target: self, action: #selector(Surface.scrolled(_:)))
        // Placed by each frame, not held to the window's right edge.
        scroller.autoresizingMask = []
        scroller.knobStyle = dark ? .light : .dark
        scroller.knobDragged = { [unowned self] value in
            self.knobDragged(id, to: value)
        }

        scrollers[id] = scroller
        return scroller
    }

    private func travel(of id: Int32) -> ScrollerTravel? {
        view?.model?.scrollers.first { $0.id == id }?.travel
    }

    /// What AppKit tracked itself, which is a press in the slot.
    @objc func scrolled(_ scroller: NSScroller) {
        guard let found = scrollers.first(where: { $0.value === scroller }), let travel = travel(of: found.key) else {
            return
        }

        queue(LODE_EVENT_SCROLL_TO, id: found.key, value: travel.row(for: scroller.hitPart, value: scroller.doubleValue))
    }

    /// The knob dragged to `value` of the way along its travel. AppKit's own tracking loop left
    /// what it scrolls still until the knob was let go.
    private func knobDragged(_ id: Int32, to value: Double) {
        guard let travel = travel(of: id) else {
            return
        }

        queue(LODE_EVENT_SCROLL_TO, id: id, value: travel.row(at: value))
    }

    /// The window's content at a new size, mid resize: the managed side lays a screen out for it
    /// and draws it through `lode_draw`, before this returns.
    func contentResized() {
        guard let view else {
            return
        }

        if let resized = runtime.resized {
            resized(id, Float(view.bounds.width), Float(view.bounds.height))
        } else {
            view.needsDisplay = true
        }
    }

    func popUp(_ menu: NSMenu, at point: CGPoint) -> Int32 {
        guard let view else {
            return 0
        }

        runtime.pickedMenuItem = 0
        _ = menu.popUp(positioning: nil, at: point, in: view)
        return runtime.pickedMenuItem
    }

    func focus() {
        if let window, window.isMiniaturized {
            window.deminiaturize(nil)
        }

        HeadWindow.show(window)
    }

    /// Takes the window off the screen, with everything that was over its content.
    func close() {
        HeadWindow.close(window)
        window = nil
        view = nil
        delegate = nil
        scrollers = [:]
        fields.clear()
        presentedGeneration = nil
        appliedDark = nil
    }
}

final class WindowDelegate: NSObject, NSWindowDelegate {
    private unowned let surface: Surface

    init(surface: Surface) {
        self.surface = surface
    }

    /// Reported rather than obeyed: the managed side saves the tabs, then shuts the window.
    func windowShouldClose(_ sender: NSWindow) -> Bool {
        surface.queue(LODE_EVENT_CLOSE)
        return false
    }

    func windowDidResize(_ notification: Notification) {
        surface.contentResized()
    }

    /// The one a menu's command is now for.
    func windowDidBecomeMain(_ notification: Notification) {
        surface.runtime.fronted(surface.id)
    }
}
