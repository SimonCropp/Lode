import AppKit

/// The clipboard, read, and files put on it. Text is put on it by PlatformHeads' `Clipboard`.
enum Pasteboard {
    /// What lists of paths cross the boundary with between one path and the next: a zero byte,
    /// which no path has in it, where a line's end is one a file's name can have.
    private static let separator: Character = "\0"

    static func split(_ joined: String) -> [String] {
        joined.split(separator: separator).map { String($0) }
    }

    static func join(_ paths: [String]) -> String {
        paths.joined(separator: String(separator))
    }

    static func text() -> String {
        NSPasteboard.general.string(forType: .string) ?? ""
    }

    /// The files copied, in Finder or here, as their paths, or those a drag carries on a board
    /// of its own. None where what it holds is not files: a link to a page is a URL too, and is
    /// not one to put in a folder.
    static func files(on board: NSPasteboard = .general) -> [String] {
        let options: [NSPasteboard.ReadingOptionKey: Any] = [.urlReadingFileURLsOnly: true]
        guard let found = board.readObjects(forClasses: [NSURL.self], options: options) as? [URL] else {
            return []
        }

        return found.map { $0.path }
    }

    /// The files, for Finder or any app to paste, and their paths as text, a line each, for an app
    /// that pastes text: a terminal, or an editor. Cleared first, as `Clipboard.set` clears it.
    static func setFiles(_ paths: [String]) {
        if paths.isEmpty {
            return
        }

        let board = NSPasteboard.general
        board.clearContents()
        let urls = paths.map { NSURL(fileURLWithPath: $0) }
        if board.writeObjects(urls) {
            _ = board.addTypes([.string], owner: nil)
        }

        board.setString(paths.joined(separator: "\n"), forType: .string)
    }
}
