import AppKit

/// The questions the managed side asks, as panels of this app that are waited on. `runModal`
/// pumps AppKit itself, so the window behind stays drawn while one is up.
enum Dialogs {
    static func alert(title: String, message: String, buttons: [String], warning: Bool) -> Int32 {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        alert.alertStyle = warning ? .warning : .informational
        for button in buttons {
            alert.addButton(withTitle: button)
        }

        // A panel put up by an app that is not frontmost opens behind whatever is.
        NSApplication.shared.activate(ignoringOtherApps: true)
        let pressed = alert.runModal().rawValue - NSApplication.ModalResponse.alertFirstButtonReturn.rawValue
        return Int32(pressed)
    }

    /// A line of text, in a box under the question with the keyboard in it and its text selected,
    /// so a name can be typed over or its end changed. Nil when cancelled.
    static func prompt(title: String, message: String, initial: String, accept: String) -> String? {
        let alert = NSAlert()
        alert.messageText = title
        alert.informativeText = message
        alert.addButton(withTitle: accept)
        alert.addButton(withTitle: "Cancel")
        let field = NSTextField(frame: NSRect(x: 0, y: 0, width: 340, height: 24))
        field.stringValue = initial
        field.lineBreakMode = .byTruncatingHead
        alert.accessoryView = field
        alert.window.initialFirstResponder = field
        NSApplication.shared.activate(ignoringOtherApps: true)
        return alert.runModal() == .alertFirstButtonReturn ? field.stringValue : nil
    }

    static func trash(_ path: String) -> Bool {
        do {
            try FileManager.default.trashItem(at: URL(fileURLWithPath: path), resultingItemURL: nil)
            return true
        } catch {
            return false
        }
    }
}
