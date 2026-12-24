import AppKit
import CLode
import Foundation
import PlatformHeadsMac

/// Process wide, because the ABI is: one window, addressed by free functions.
///
/// Everything here runs on the thread that calls in, which is the managed side's main thread and
/// therefore the process main thread. AppKit requires that, and it is also why the loop stays in
/// C# rather than being inverted into `NSApplication.run`.
final class Runtime {
    static let shared = Runtime()

    var window: NSWindow?
    var view: CanvasView?
    var initialised = false

    /// The generation of the screen last presented, so one presented again is not decoded or drawn
    /// again. Nil before the first.
    var presentedGeneration: Int32?

    /// What `lode_on_session_end` was handed: the managed side's last chance to save its tabs.
    var sessionEnding: LodeSessionEnd?

    /// What `lode_on_resize` was handed.
    var resized: LodeResized?

    /// What a menu shown by `lode_popup_menu` was answered with, set by its item's action, which
    /// AppKit sends before the menu returns.
    var pickedMenuItem: Int32 = 0

    private var delegate: WindowDelegate?
    private var size = CGSize(width: 1100, height: 700)
    private var scrollers: [Int32: KnobScroller] = [:]
    private var appliedDark: Bool?
    private(set) lazy var target = ControlTarget(runtime: self)

    /// What has happened since the last poll, and what those events' strings are cut from.
    private var events: [LodeEvent] = []
    private var eventStrings: [UInt8] = []

    /// What the last poll handed over, which the managed side reads until it polls again.
    private var polledEvents: UnsafeMutablePointer<LodeEvent>?
    private var polledStrings: UnsafeMutablePointer<UInt8>?

    /// A quit from the menu or the Dock, reported rather than obeyed, so the managed side leaves
    /// its loop and saves its tabs on the way out rather than AppKit ending the process from
    /// inside the pump.
    ///
    /// A logout, restart or shutdown runs `sessionEnding` instead, there and then, and AppKit ends
    /// the process once it returns: refused, the quit would cancel the logout. Held here because
    /// `NSApplication.delegate` does not keep it alive.
    private lazy var terminateGuard = TerminateGuard({ [unowned self] in
        self.queue(LODE_EVENT_QUIT)
    }) { [unowned self] in
        self.sessionEnding?()
    }

    private init() {
    }

    func open(width: Int32, height: Int32, title: String, placement: LodePlacement?, menu: NSMenu) -> Bool {
        if initialised {
            return true
        }

        size = CGSize(width: CGFloat(width), height: CGFloat(height))
        HeadWindow.launch(menu: menu, delegate: terminateGuard)

        let view = CanvasView(runtime: self, frame: NSRect(origin: .zero, size: size))
        let delegate = WindowDelegate(runtime: self)
        let window = HeadWindow.make(view: view, size: size, title: title, delegate: delegate)
        window.minSize = NSSize(width: 560, height: 320)
        if let placement, placement.known != 0 {
            _ = WindowPlacement.restore(
                window,
                to: WindowBounds(x: placement.x, y: placement.y, width: placement.width, height: placement.height))
        }

        self.view = view
        self.window = window
        self.delegate = delegate
        initialised = true
        window.makeFirstResponder(view)
        HeadWindow.show(window)
        return true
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
        var string = LodeString(offset: 0, length: 0)
        if !text.isEmpty {
            let bytes = Array(text.utf8)
            string = LodeString(offset: Int32(eventStrings.count), length: Int32(bytes.count))
            eventStrings.append(contentsOf: bytes)
        }

        events.append(LodeEvent(
            kind: Int32(kind.rawValue),
            id: id,
            x: Float(point.x),
            y: Float(point.y),
            clicks: clicks,
            modifiers: modifiers,
            value: value,
            amount: amount,
            precise: precise ? 1 : 0,
            text: string))
    }

    /// Hands over everything queued, in buffers of this side's own that stay as they are until
    /// the next poll, and samples what is a state rather than an event.
    func poll(into input: UnsafeMutablePointer<LodeInput>) {
        polledEvents?.deallocate()
        polledEvents = nil
        polledStrings?.deallocate()
        polledStrings = nil

        var result = LodeInput()
        let measured = view?.bounds.size ?? size
        result.width = Float(measured.width)
        result.height = Float(measured.height)
        result.pointer_x = -1
        result.pointer_y = -1
        result.system_dark = UserDefaults.standard.string(forKey: "AppleInterfaceStyle") == "Dark" ? 1 : 0

        if let window, let view {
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
        }

        if !events.isEmpty {
            let buffer = UnsafeMutablePointer<LodeEvent>.allocate(capacity: events.count)
            buffer.initialize(from: events, count: events.count)
            polledEvents = buffer
            result.events = UnsafePointer(buffer)
            result.event_count = Int32(events.count)
            events.removeAll(keepingCapacity: true)
        }

        if !eventStrings.isEmpty {
            let buffer = UnsafeMutablePointer<UInt8>.allocate(capacity: eventStrings.count)
            buffer.initialize(from: eventStrings, count: eventStrings.count)
            polledStrings = buffer
            result.strings = UnsafePointer(buffer)
            result.strings_length = Int32(eventStrings.count)
            eventStrings.removeAll(keepingCapacity: true)
        }

        input.pointee = result
    }

    func present(_ frame: Frame) {
        show(frame)
        pump()
    }

    /// The frame put in the window and drawn now, rather than at AppKit's next turn, which from
    /// inside a resize is after the edge has moved on.
    func show(_ frame: Frame) {
        if appliedDark != frame.dark {
            appliedDark = frame.dark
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
    }

    /// Drains what is queued and waits out the frame, returning as soon as an event leaves
    /// something for the next poll, and waiting longer while the window cannot be seen: see
    /// `EventPump`.
    func pump() {
        EventPump.pump(unseen: window == nil || EventPump.isUnseen(window)) { !events.isEmpty }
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

    private func makeScroller(_ id: Int32, in view: CanvasView, dark: Bool) -> KnobScroller {
        let scroller = KnobScroller.legacy(in: view, target: target, action: #selector(ControlTarget.scrolled(_:)))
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
    func scrolled(_ scroller: NSScroller) {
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

        if let resized {
            resized(Float(view.bounds.width), Float(view.bounds.height))
        } else {
            view.needsDisplay = true
        }
    }

    func popUp(_ menu: NSMenu, at point: CGPoint) -> Int32 {
        guard let view else {
            return 0
        }

        pickedMenuItem = 0
        _ = menu.popUp(positioning: nil, at: point, in: view)
        return pickedMenuItem
    }

    func focus() {
        if let window, window.isMiniaturized {
            window.deminiaturize(nil)
        }

        HeadWindow.show(window)
    }

    func shutdown() {
        HeadWindow.close(window)
        window = nil
        view = nil
        delegate = nil
        scrollers = [:]
        presentedGeneration = nil
        appliedDark = nil
        initialised = false
    }
}

/// What every AppKit control here sends to. Held for the process, because a menu item's target
/// is a weak reference.
final class ControlTarget: NSObject {
    private unowned let runtime: Runtime

    init(runtime: Runtime) {
        self.runtime = runtime
    }

    @objc func scrolled(_ sender: NSScroller) {
        runtime.scrolled(sender)
    }

    /// A menu bar item of the managed side's own, whose tag is its id.
    @objc func command(_ sender: NSMenuItem) {
        runtime.queue(LODE_EVENT_COMMAND, id: Int32(sender.tag))
    }

    @objc func popupItem(_ sender: NSMenuItem) {
        runtime.pickedMenuItem = Int32(sender.tag)
    }

    @objc func quit(_ sender: Any?) {
        runtime.queue(LODE_EVENT_QUIT)
    }
}

final class WindowDelegate: NSObject, NSWindowDelegate {
    private unowned let runtime: Runtime

    init(runtime: Runtime) {
        self.runtime = runtime
    }

    /// Reported rather than obeyed: the managed side saves the tabs, then shuts the window.
    func windowShouldClose(_ sender: NSWindow) -> Bool {
        runtime.queue(LODE_EVENT_CLOSE)
        return false
    }

    func windowDidResize(_ notification: Notification) {
        runtime.contentResized()
    }
}
