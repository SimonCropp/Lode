import AppKit
import CLode
import Foundation
import PlatformHeadsMac

/// The entry points of native/include/lode.h, implemented over AppKit.
///
/// The header is imported for its struct layouts only, with LODE_TYPES_ONLY, so these are the
/// definitions of those symbols rather than a second declaration of them. @_cdecl matches the
/// header by position alone: a parameter left out here shifts every one after it into the wrong
/// register, with nothing to say so.
///
/// Every one that touches AppKit runs inside its own autorelease pool. `NSApplication.run` drains
/// a pool per event, but this app never calls it: the managed loop calls in instead, and with no
/// pool pushed objc4 parks everything autoreleased in one it creates for the thread, which drains
/// only when the thread exits. That is the main thread, so everything a frame autoreleased would
/// stay until the process ended, and a file manager is left open for days.

@_cdecl("lode_version")
public func lodeVersion() -> Int32 {
    Int32(LODE_VERSION)
}

@_cdecl("lode_init")
public func lodeInit(
    _ menu: UnsafePointer<LodeMenuItem>?,
    _ menuCount: Int32,
    _ menuStrings: UnsafePointer<UInt8>?,
    _ menuStringsLength: Int32) -> Int32 {
    autoreleasepool { () -> Int32 in
        let runtime = Runtime.shared
        let bar = Menus.build(
            menu,
            count: menuCount,
            strings: StringBlob(menuStrings, length: menuStringsLength),
            target: runtime.target,
            bar: true)
        return runtime.start(menu: bar, windows: Menus.windows(of: bar)) ? 1 : 0
    }
}

@_cdecl("lode_open_window")
public func lodeOpenWindow(
    _ width: Int32,
    _ height: Int32,
    _ title: UnsafePointer<CChar>?,
    _ placement: UnsafePointer<LodePlacement>?) -> Int32 {
    autoreleasepool { () -> Int32 in
        Runtime.shared.open(
            width: width,
            height: height,
            title: text(title) ?? "Lode",
            placement: placement?.pointee)
    }
}

@_cdecl("lode_close_window")
public func lodeCloseWindow(_ window: Int32) {
    autoreleasepool {
        Runtime.shared.close(window)
    }
}

@_cdecl("lode_present")
public func lodePresent(_ window: Int32, _ screen: UnsafePointer<LodeScreen>?) -> Int32 {
    guard let surface = Runtime.shared.surface(window), let screen else {
        return 0
    }

    autoreleasepool {
        // The managed side presents every turn of its loop, and a screen it has not rebuilt comes
        // with the same generation. Decoded and drawn anyway, every string was copied and every
        // row drawn sixty times a second to put the same pixels on screen.
        let generation = screen.pointee.generation
        if generation != surface.presentedGeneration {
            surface.presentedGeneration = generation
            surface.show(Frame.decode(screen))
        }
    }

    return 1
}

@_cdecl("lode_pump")
public func lodePump() {
    guard Runtime.shared.initialised else {
        return
    }

    autoreleasepool {
        Runtime.shared.pump()
    }
}

@_cdecl("lode_draw")
public func lodeDraw(_ window: Int32, _ screen: UnsafePointer<LodeScreen>?) -> Int32 {
    guard let surface = Runtime.shared.surface(window), let screen else {
        return 0
    }

    autoreleasepool {
        surface.presentedGeneration = screen.pointee.generation
        surface.show(Frame.decode(screen))
    }

    return 1
}

@_cdecl("lode_poll_input")
public func lodePollInput(_ input: UnsafeMutablePointer<LodeInput>?) {
    guard let input else {
        return
    }

    autoreleasepool {
        Runtime.shared.poll(into: input)
    }
}

@_cdecl("lode_window_state")
public func lodeWindowState(_ window: Int32, _ state: UnsafeMutablePointer<LodeWindowState>?) -> Int32 {
    guard let state, let surface = Runtime.shared.surface(window) else {
        return 0
    }

    autoreleasepool {
        state.pointee = surface.state()
    }

    return 1
}

@_cdecl("lode_spot")
public func lodeSpot(_ window: Int32, _ x: Float, _ y: Float, _ spot: UnsafeMutablePointer<LodeSpot>?) -> Int32 {
    guard let spot else {
        return 0
    }

    return autoreleasepool { () -> Int32 in
        guard let found = Runtime.shared.spot(of: CGPoint(x: CGFloat(x), y: CGFloat(y)), in: window) else {
            return 0
        }

        spot.pointee = found
        return 1
    }
}

@_cdecl("lode_on_resize")
public func lodeOnResize(_ resized: LodeResized?) {
    Runtime.shared.resized = resized
}

@_cdecl("lode_measure")
public func lodeMeasure(_ text: UnsafePointer<UInt8>?, _ length: Int32, _ font: Int32) -> Float {
    guard let text, length > 0 else {
        return 0
    }

    return autoreleasepool { () -> Float in
        let string = String(decoding: UnsafeBufferPointer(start: text, count: Int(length)), as: UTF8.self)
        // Up to a whole point. The width comes back as the rectangle the text is then drawn
        // in, and one a hair narrower than the line, as a fraction narrowed to a float can
        // be, is drawn cut short with an ellipsis.
        return Float(Fonts.width(of: string, font).rounded(.up))
    }
}

@_cdecl("lode_line_height")
public func lodeLineHeight(_ font: Int32) -> Float {
    autoreleasepool { () -> Float in
        Float(Fonts.lineHeight(font))
    }
}

@_cdecl("lode_scroller_width")
public func lodeScrollerWidth() -> Float {
    autoreleasepool { () -> Float in
        Float(NSScroller.scrollerWidth(for: .regular, scrollerStyle: .legacy))
    }
}

@_cdecl("lode_popup_menu")
public func lodePopupMenu(
    _ window: Int32,
    _ items: UnsafePointer<LodeMenuItem>?,
    _ count: Int32,
    _ strings: UnsafePointer<UInt8>?,
    _ stringsLength: Int32,
    _ x: Float,
    _ y: Float) -> Int32 {
    autoreleasepool { () -> Int32 in
        let runtime = Runtime.shared
        guard let surface = runtime.surface(window) else {
            return 0
        }

        let menu = Menus.build(
            items,
            count: count,
            strings: StringBlob(strings, length: stringsLength),
            target: runtime.target,
            bar: false)
        return surface.popUp(menu, at: CGPoint(x: CGFloat(x), y: CGFloat(y)))
    }
}

@_cdecl("lode_alert")
public func lodeAlert(
    _ title: UnsafePointer<CChar>?,
    _ message: UnsafePointer<CChar>?,
    _ buttons: UnsafePointer<CChar>?,
    _ warning: Int32) -> Int32 {
    autoreleasepool { () -> Int32 in
        let titles = (text(buttons) ?? "OK").split(separator: "\n").map { String($0) }
        return Dialogs.alert(
            title: text(title) ?? "",
            message: text(message) ?? "",
            buttons: titles.isEmpty ? ["OK"] : titles,
            warning: warning != 0)
    }
}

@_cdecl("lode_prompt")
public func lodePrompt(
    _ title: UnsafePointer<CChar>?,
    _ message: UnsafePointer<CChar>?,
    _ initial: UnsafePointer<CChar>?,
    _ accept: UnsafePointer<CChar>?,
    _ buffer: UnsafeMutablePointer<UInt8>?,
    _ bufferLength: Int32) -> Int32 {
    guard let buffer, bufferLength > 0 else {
        return -1
    }

    return autoreleasepool { () -> Int32 in
        let answer = Dialogs.prompt(
            title: text(title) ?? "",
            message: text(message) ?? "",
            initial: text(initial) ?? "",
            accept: text(accept) ?? "OK")
        guard let answer else {
            return -1
        }

        // Half an answer is worse than none: a name cut short would be a different file.
        let bytes = Array(answer.utf8)
        guard bytes.count <= Int(bufferLength) else {
            return -1
        }

        buffer.update(from: bytes, count: bytes.count)
        return Int32(bytes.count)
    }
}

@_cdecl("lode_trash")
public func lodeTrash(_ path: UnsafePointer<CChar>?, _ buffer: UnsafeMutablePointer<UInt8>?, _ bufferLength: Int32) -> Int32 {
    guard let path else {
        return -1
    }

    return autoreleasepool { () -> Int32 in
        guard let moved = Dialogs.trash(String(cString: path)) else {
            return -1
        }

        return write(moved, to: buffer, bufferLength)
    }
}

@_cdecl("lode_set_clipboard")
public func lodeSetClipboard(_ value: UnsafePointer<CChar>?) {
    guard let value else {
        return
    }

    autoreleasepool {
        Clipboard.set(String(cString: value))
    }
}

@_cdecl("lode_set_clipboard_files")
public func lodeSetClipboardFiles(_ paths: UnsafePointer<UInt8>?, _ length: Int32) {
    guard let paths, length > 0 else {
        return
    }

    autoreleasepool {
        let joined = String(decoding: UnsafeBufferPointer(start: paths, count: Int(length)), as: UTF8.self)
        Pasteboard.setFiles(Pasteboard.split(joined))
    }
}

/// How many bytes there are is the answer whether or not they fitted, so a caller with too small
/// a buffer knows how big a one to come back with, and none are written short: half a path is
/// another file's.
@_cdecl("lode_clipboard")
public func lodeClipboard(_ what: Int32, _ buffer: UnsafeMutablePointer<UInt8>?, _ bufferLength: Int32) -> Int32 {
    autoreleasepool { () -> Int32 in
        var held = Pasteboard.text()
        if what == Int32(LODE_CLIPBOARD_FILES.rawValue) {
            held = Pasteboard.join(Pasteboard.files())
        }

        return write(held, to: buffer, bufferLength)
    }
}

@_cdecl("lode_apps_for")
public func lodeAppsFor(_ path: UnsafePointer<CChar>?, _ buffer: UnsafeMutablePointer<UInt8>?, _ bufferLength: Int32) -> Int32 {
    guard let path else {
        return 0
    }

    return autoreleasepool { () -> Int32 in
        write(Pasteboard.join(Dialogs.apps(for: String(cString: path))), to: buffer, bufferLength)
    }
}

@_cdecl("lode_choose")
public func lodeChoose(
    _ what: Int32,
    _ title: UnsafePointer<CChar>?,
    _ start: UnsafePointer<CChar>?,
    _ accept: UnsafePointer<CChar>?,
    _ buffer: UnsafeMutablePointer<UInt8>?,
    _ bufferLength: Int32) -> Int32 {
    guard let buffer, bufferLength > 0 else {
        return -1
    }

    return autoreleasepool { () -> Int32 in
        let picked = Dialogs.choose(
            app: what == Int32(LODE_CHOOSE_APP.rawValue),
            title: text(title) ?? "",
            start: text(start) ?? "",
            accept: text(accept) ?? "Choose")
        guard let picked else {
            return -1
        }

        // Half a path is another file's.
        let bytes = Array(picked.utf8)
        guard bytes.count <= Int(bufferLength) else {
            return -1
        }

        buffer.update(from: bytes, count: bytes.count)
        return Int32(bytes.count)
    }
}

@_cdecl("lode_default_app")
public func lodeDefaultApp(
    _ what: Int32,
    _ scheme: UnsafePointer<CChar>?,
    _ buffer: UnsafeMutablePointer<UInt8>?,
    _ bufferLength: Int32) -> Int32 {
    autoreleasepool { () -> Int32 in
        var app = ""
        if what == Int32(LODE_OPENS_FOLDERS.rawValue) {
            app = Opening.appForFolders()
        } else if let scheme = text(scheme) {
            app = Opening.app(forLinks: scheme)
        }

        return write(app, to: buffer, bufferLength)
    }
}

@_cdecl("lode_set_default_app")
public func lodeSetDefaultApp(_ what: Int32, _ scheme: UnsafePointer<CChar>?, _ app: UnsafePointer<CChar>?) -> Int32 {
    guard let app = text(app), !app.isEmpty else {
        return 0
    }

    return autoreleasepool { () -> Int32 in
        if what == Int32(LODE_OPENS_FOLDERS.rawValue) {
            return Opening.setAppForFolders(app) ? 1 : 0
        }

        guard let scheme = text(scheme), !scheme.isEmpty else {
            return 0
        }

        return Opening.setApp(app, forLinks: scheme) ? 1 : 0
    }
}

@_cdecl("lode_register_app")
public func lodeRegisterApp(_ app: UnsafePointer<CChar>?) {
    guard let app = text(app), !app.isEmpty else {
        return
    }

    autoreleasepool {
        Opening.register(URL(fileURLWithPath: app))
    }
}

@_cdecl("lode_set_dock_menu")
public func lodeSetDockMenu(
    _ items: UnsafePointer<LodeMenuItem>?,
    _ count: Int32,
    _ strings: UnsafePointer<UInt8>?,
    _ stringsLength: Int32) {
    autoreleasepool {
        let runtime = Runtime.shared
        runtime.dockMenu = Menus.build(
            items,
            count: count,
            strings: StringBlob(strings, length: stringsLength),
            target: runtime.target,
            bar: false,
            dock: true)
    }
}

@_cdecl("lode_focus")
public func lodeFocus(_ window: Int32) {
    autoreleasepool {
        Runtime.shared.surface(window)?.focus()
    }
}

/// Renders into a bitmap of this side's own making, with scale, colour space and font smoothing
/// pinned: see `Capture`. No window is needed, nor an application.
@_cdecl("lode_capture")
public func lodeCapture(
    _ screen: UnsafePointer<LodeScreen>?,
    _ width: Int32,
    _ height: Int32,
    _ pngPath: UnsafePointer<CChar>?) -> Int32 {
    guard let screen, let pngPath else {
        return 0
    }

    return autoreleasepool { () -> Int32 in
        let frame = Frame.decode(screen)
        let size = CGSize(width: CGFloat(width), height: CGFloat(height))
        let written = Capture.png(width: width, height: height, path: String(cString: pngPath)) { context in
            // Top-left origin like the view, so the capture and the window agree.
            context.translateBy(x: 0, y: CGFloat(height))
            context.scaleBy(x: 1, y: -1)
            CanvasRenderer.draw(frame, in: context, size: size, staticControls: true)
        }

        return written ? 1 : 0
    }
}

@_cdecl("lode_on_session_end")
public func lodeOnSessionEnd(_ ended: LodeSessionEnd?) {
    Runtime.shared.sessionEnding = ended
}

@_cdecl("lode_shutdown")
public func lodeShutdown() {
    autoreleasepool {
        Runtime.shared.shutdown()
    }
}

private func text(_ pointer: UnsafePointer<CChar>?) -> String? {
    pointer.map { String(cString: $0) }
}

/// Writes text where it fits, whole or not at all, and answers how many bytes it is either way.
private func write(_ text: String, to buffer: UnsafeMutablePointer<UInt8>?, _ bufferLength: Int32) -> Int32 {
    let bytes = Array(text.utf8)
    if let buffer, !bytes.isEmpty, bytes.count <= Int(bufferLength) {
        buffer.update(from: bytes, count: bytes.count)
    }

    return Int32(bytes.count)
}
