import AppKit
import UniformTypeIdentifiers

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

    /// Where it now is in the Trash, which it is put back from, or nil when it could not be
    /// moved there. Empty where the system moved it and didn't say where to.
    static func trash(_ path: String) -> String? {
        var moved: NSURL?
        do {
            try FileManager.default.trashItem(at: URL(fileURLWithPath: path), resultingItemURL: &moved)
            return moved?.path ?? ""
        } catch {
            return nil
        }
    }

    /// The apps that can open a file, as their paths, the one that opens it by default first.
    static func apps(for path: String) -> [String] {
        let url = URL(fileURLWithPath: path)
        var found: [String] = []
        if let preferred = NSWorkspace.shared.urlForApplication(toOpen: url) {
            found.append(preferred.path)
        }

        for app in NSWorkspace.shared.urlsForApplications(toOpen: url) where !found.contains(app.path) {
            found.append(app.path)
        }

        return found
    }

    /// A folder, or an app, picked in the system's own panel, as its path. Nil when cancelled.
    static func choose(app: Bool, title: String, start: String, accept: String) -> String? {
        let panel = NSOpenPanel()
        panel.message = title
        panel.prompt = accept
        panel.allowsMultipleSelection = false
        if app {
            panel.canChooseFiles = true
            panel.canChooseDirectories = false
            panel.allowedContentTypes = [.applicationBundle]
            panel.directoryURL = URL(fileURLWithPath: start.isEmpty ? "/Applications" : start)
        } else {
            panel.canChooseFiles = false
            panel.canChooseDirectories = true
            panel.canCreateDirectories = true
            if !start.isEmpty {
                panel.directoryURL = URL(fileURLWithPath: start)
            }
        }

        NSApplication.shared.activate(ignoringOtherApps: true)
        guard panel.runModal() == .OK else {
            return nil
        }

        return panel.url?.path
    }
}
