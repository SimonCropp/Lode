import AppKit
import CoreServices
import Foundation
import UniformTypeIdentifiers

/// What the system hands the app to open, and which app it hands a kind of link, or folders, to
/// by default.
enum Opening {
    /// Each as the managed side is told of it: a file or a folder as its path, and anything else,
    /// a link of a scheme the app says it opens, as the link it is.
    static func names(_ urls: [URL]) -> [String] {
        urls.map { $0.isFileURL ? $0.path : $0.absoluteString }
    }

    /// The path of the app that opens a scheme's links by default. Empty where none does.
    static func app(forLinks scheme: String) -> String {
        guard let link = URL(string: "\(scheme)://open") else {
            return ""
        }

        return NSWorkspace.shared.urlForApplication(toOpen: link)?.path ?? ""
    }

    /// The path of the app that opens folders by default, which is Finder unless another has
    /// been made it.
    static func appForFolders() -> String {
        NSWorkspace.shared.urlForApplication(toOpen: UTType.folder)?.path ?? ""
    }

    static func setApp(_ app: String, forLinks scheme: String) -> Bool {
        let url = URL(fileURLWithPath: app)
        register(url)
        return answered { done in
            NSWorkspace.shared.setDefaultApplication(at: url, toOpenURLsWithScheme: scheme, completionHandler: done)
        }
    }

    /// Folders another app opens, and, where the app is not Finder, the file viewer other apps
    /// show a file in, which is a setting of every app's that names the viewer by its identifier.
    /// Finder is that with nothing set, so making it the app takes the setting away.
    static func setAppForFolders(_ app: String) -> Bool {
        let url = URL(fileURLWithPath: app)
        register(url)
        let took = answered { done in
            NSWorkspace.shared.setDefaultApplication(at: url, toOpen: UTType.folder, completionHandler: done)
        }

        guard took else {
            return false
        }

        let identifier = Bundle(url: url)?.bundleIdentifier
        setFileViewer(identifier == finder ? nil : identifier)
        return true
    }

    static let finder = "com.apple.finder"

    /// The key, in the defaults every app reads, that names the app files are shown in.
    static let fileViewerKey = "NSFileViewer"

    static func setFileViewer(_ identifier: String?) {
        let value: CFPropertyList? = identifier.map { $0 as CFString }
        CFPreferencesSetValue(
            fileViewerKey as CFString,
            value,
            kCFPreferencesAnyApplication,
            kCFPreferencesCurrentUser,
            kCFPreferencesAnyHost)
        CFPreferencesSynchronize(kCFPreferencesAnyApplication, kCFPreferencesCurrentUser, kCFPreferencesAnyHost)
    }

    /// Tells the system of the app as it now is: one just made, or one that has just changed
    /// what it says it opens, is otherwise known as it was when last looked at, or not at all.
    static func register(_ app: URL) {
        _ = LSRegisterURL(app as CFURL, true)
    }

    /// Whether the system took what it was asked, waited for here, as everything else the
    /// managed side asks is. It answers when it has done, on a thread of its choosing, which may
    /// be this one: the run loop is turned meanwhile, so an answer due here can arrive.
    private static func answered(_ ask: (@escaping (Error?) -> Void) -> Void) -> Bool {
        let answer = Answer()
        ask { error in
            answer.set(failed: error != nil)
        }

        let deadline = Date().addingTimeInterval(5)
        while answer.failed == nil && Date() < deadline {
            if !RunLoop.current.run(mode: .default, before: Date().addingTimeInterval(0.02)) {
                Thread.sleep(forTimeInterval: 0.02)
            }
        }

        return answer.failed == false
    }

    /// What the system answered, set on its thread and read on this one. Nil until it has.
    private final class Answer: @unchecked Sendable {
        private let lock = NSLock()
        private var value: Bool?

        var failed: Bool? {
            lock.lock()
            defer { lock.unlock() }
            return value
        }

        func set(failed: Bool) {
            lock.lock()
            value = failed
            lock.unlock()
        }
    }
}
