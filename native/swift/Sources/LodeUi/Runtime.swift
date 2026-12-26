import AppKit
import CLode
import Foundation
import PlatformHeadsMac

/// Process wide, because the ABI is: the application, its menu bar and its windows, addressed by
/// free functions, and one queue of what the user did in any of them.
///
/// Everything here runs on the thread that calls in, which is the managed side's main thread and
/// therefore the process main thread. AppKit requires that, and it is also why the loop stays in
/// C# rather than being inverted into `NSApplication.run`.
final class Runtime {
    static let shared = Runtime()

    /// Whether the application is up, with its menu bar, so that windows can be opened.
    var initialised = false

    /// The windows open, by the number each was given.
    private(set) var windows: [Int32: Surface] = [:]

    /// The number the last window opened was given. Never given again, so a number the managed
    /// side still holds for a window since shut is no other window's.
    private var lastWindow: Int32 = 0

    /// The window that was last the app's main one: still the one in front while another app
    /// is, when AppKit says the app has none.
    private var lastFront: Int32 = 0

    /// What `lode_on_session_end` was handed: the managed side's last chance to save its tabs.
    var sessionEnding: LodeSessionEnd?

    /// What `lode_on_resize` was handed.
    var resized: LodeResized?

    /// What a menu shown by `lode_popup_menu` was answered with, set by its item's action, which
    /// AppKit sends before the menu returns.
    var pickedMenuItem: Int32 = 0

    /// What `lode_set_dock_menu` was last handed: the Dock asks for it each time its menu opens.
    var dockMenu: NSMenu?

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

    /// What AppKit asks the app. Held here because `NSApplication.delegate` does not keep it
    /// alive.
    private lazy var appDelegate = AppDelegate(runtime: self, terminate: terminateGuard)

    private init() {
    }

    /// The tabs are drawn by the managed side. AppKit's own would be a second row of them, and it
    /// adds Show Tab Bar to the View menu for it, which showed an empty strip. Refused before
    /// the menu bar is up, it adds neither.
    static func refuseTabs() {
        NSWindow.allowsAutomaticWindowTabbing = false
    }

    /// Makes the application, with its menu bar and no window yet.
    func start(menu: NSMenu, windows listing: NSMenu?) -> Bool {
        if initialised {
            return true
        }

        Runtime.refuseTabs()
        HeadWindow.launch(menu: menu, delegate: appDelegate)
        // Where AppKit lists the windows open, and ticks the one in front.
        if let listing {
            NSApplication.shared.windowsMenu = listing
        }

        // A thumbnail made since a frame was drawn is in it at the next draw, whichever window
        // it is in.
        Thumbnails.changed = { [weak self] in
            for surface in (self?.windows ?? [:]).values {
                surface.view?.needsDisplay = true
            }
        }

        initialised = true
        return true
    }

    /// Opens a window, in front, and answers the number it is known by from now on. 0 before
    /// the application is up.
    func open(width: Int32, height: Int32, title: String, placement: LodePlacement?) -> Int32 {
        guard initialised else {
            return 0
        }

        lastWindow += 1
        let surface = Surface(
            id: lastWindow,
            runtime: self,
            size: CGSize(width: CGFloat(width), height: CGFloat(height)))
        windows[surface.id] = surface
        surface.open(title: title, placement: placement)
        lastFront = surface.id
        return surface.id
    }

    /// Shuts a window, for good. What it had queued and not yet handed over goes with it: the
    /// managed side has no window to hand it to.
    func close(_ id: Int32) {
        guard let surface = windows.removeValue(forKey: id) else {
            return
        }

        surface.close()
        events.removeAll { $0.window == id }
    }

    func surface(_ id: Int32) -> Surface? {
        windows[id]
    }

    /// Told by a window that it is now the app's main one.
    func fronted(_ id: Int32) {
        if windows[id] != nil {
            lastFront = id
        }
    }

    /// The window in front: the app's main one, and with none, as another app is in front or
    /// the last one in front was shut, the one that last was, or else the highest of those
    /// left. 0 with no window open.
    var front: Int32 {
        if windows.isEmpty {
            return 0
        }

        if let main = NSApp?.mainWindow, let found = windows.values.first(where: { $0.window === main }) {
            lastFront = found.id
            return found.id
        }

        if windows[lastFront] != nil {
            return lastFront
        }

        for window in NSApp?.orderedWindows ?? [] {
            if let found = windows.values.first(where: { $0.window === window }) {
                return found.id
            }
        }

        return windows.keys.max() ?? 0
    }

    /// - Parameter window: The window it happened in, or 0 for what is of no window: a menu's
    ///   command, a quit, and what the system handed over to open.
    func queue(
        _ kind: LodeEventKind,
        window: Int32 = 0,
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
            window: window,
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

    /// What the system handed the app to open, reported to the managed side, which decides what
    /// opening each is. Queued whether or not a window is up yet: one the app was started
    /// with comes before any is, and waits for the first poll.
    func opened(_ urls: [URL]) {
        let named = Opening.names(urls)
        if !named.isEmpty {
            queue(LODE_EVENT_OPEN, text: named.joined(separator: "\0"))
        }
    }

    /// Hands over everything queued, in buffers of this side's own that stay as they are until
    /// the next poll, and says which window is in front.
    func poll(into input: UnsafeMutablePointer<LodeInput>) {
        polledEvents?.deallocate()
        polledEvents = nil
        polledStrings?.deallocate()
        polledStrings = nil

        var result = LodeInput()
        result.system_dark = UserDefaults.standard.string(forKey: "AppleInterfaceStyle") == "Dark" ? 1 : 0
        result.front = front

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

    /// Drains what is queued and waits out the frame, returning as soon as an event leaves
    /// something for the next poll, and waiting longer while no window can be seen: see
    /// `EventPump`.
    func pump() {
        let unseen = windows.values.allSatisfy { $0.window == nil || EventPump.isUnseen($0.window) }
        EventPump.pump(unseen: unseen) { !events.isEmpty }
    }

    /// Where a point of a window's content is on the screen, and which of the windows here is
    /// front-most there, with where in its content that is. Nil for a window that isn't open.
    func spot(of point: CGPoint, in id: Int32) -> LodeSpot? {
        guard let surface = windows[id], let view = surface.view, let window = surface.window else {
            return nil
        }

        let onScreen = window.convertPoint(toScreen: view.convert(point, to: nil))
        var result = Spots.spot(onScreen, primaryHeight: NSScreen.screens.first?.frame.height ?? 0)

        // The front-most window there of any app's: one of another's over a window of Lode's
        // is what would be let go on, not the window beneath it.
        let number = NSWindow.windowNumber(at: onScreen, belowWindowWithWindowNumber: 0)
        if let over = windows.values.first(where: { $0.window?.windowNumber == number }),
           let overView = over.view,
           let overWindow = over.window {
            let local = overView.convert(overWindow.convertPoint(fromScreen: onScreen), from: nil)
            result.window = over.id
            result.x = Float(local.x)
            result.y = Float(local.y)
        }

        return result
    }

    /// Shuts every window. The application stays up: AppKit has no way to take one down.
    func shutdown() {
        for surface in windows.values {
            surface.close()
        }

        windows = [:]
        lastFront = 0
        initialised = false
    }
}

/// A point of the screen as the managed side counts it: from the top left of the primary
/// display with y down, as a window's placement is, where AppKit counts from its bottom left
/// with y up. The primary display's height is a parameter rather than looked up, so a test can
/// convert without a screen to look it up on.
enum Spots {
    static func spot(_ onScreen: CGPoint, primaryHeight: CGFloat) -> LodeSpot {
        var result = LodeSpot()
        result.screen_x = Int32(onScreen.x.rounded())
        result.screen_y = Int32((primaryHeight - onScreen.y).rounded())
        return result
    }
}

/// The application's delegate. A quit is the guard's to answer, reported rather than obeyed
/// unless the session is ending; what the system hands the app to open, and the Dock's menu,
/// are the managed side's.
final class AppDelegate: NSObject, NSApplicationDelegate {
    private unowned let runtime: Runtime
    private let terminate: TerminateGuard

    init(runtime: Runtime, terminate: TerminateGuard) {
        self.runtime = runtime
        self.terminate = terminate
    }

    func applicationShouldTerminate(_ sender: NSApplication) -> NSApplication.TerminateReply {
        terminate.applicationShouldTerminate(sender)
    }

    /// Folders and files, from Finder, the Dock or another app, and links of the schemes the app
    /// says it opens. Implemented, AppKit hands everything here, and asks for no file to be
    /// opened one at a time.
    func application(_ application: NSApplication, open urls: [URL]) {
        runtime.opened(urls)
    }

    func applicationDockMenu(_ sender: NSApplication) -> NSMenu? {
        runtime.dockMenu
    }
}

/// What every menu item here sends to. Held for the process, because a menu item's target is a
/// weak reference.
final class ControlTarget: NSObject {
    private unowned let runtime: Runtime

    init(runtime: Runtime) {
        self.runtime = runtime
    }

    /// A menu bar item of the managed side's own, or one of the Dock's menu, whose tag is its
    /// id. Of no window: the managed side takes it as for the one in front.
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
