import AppKit
import QuickLookThumbnailing

/// What Quick Look shows of a file, made off the main thread and kept, by the file's path and
/// the number the managed side gives with it, which it changes when the file does.
enum Thumbnails {
    private static let made: NSCache<NSString, NSImage> = {
        let cache = NSCache<NSString, NSImage>()
        cache.countLimit = 1024
        return cache
    }()

    /// Those asked for, made or not: one Quick Look has nothing for is not asked for again at
    /// every draw.
    private static var asked = Set<String>()

    /// Called on the main thread once one asked for is made, for whatever shows it to be drawn
    /// again.
    static var changed: (() -> Void)?

    /// What a file's thumbnail is kept under.
    static func key(_ path: String, _ stamp: UInt32) -> String {
        "\(stamp):\(path)"
    }

    /// The thumbnail, where it is made. Where it is not it is asked for, once, and there is
    /// none until it comes: unless `wait` is set, as for a capture, which is drawn the once, and
    /// so waits for it.
    static func image(for path: String, stamp: UInt32, side: CGFloat, wait: Bool) -> NSImage? {
        let kept = key(path, stamp)
        if let image = made.object(forKey: kept as NSString) {
            return image
        }

        if asked.contains(kept) {
            return nil
        }

        // Started again rather than left to grow for as long as the window is open.
        if asked.count > 8192 {
            asked.removeAll()
        }

        asked.insert(kept)
        let request = QLThumbnailGenerator.Request(
            fileAt: URL(fileURLWithPath: path),
            size: CGSize(width: side, height: side),
            scale: 2,
            representationTypes: .thumbnail)
        if wait {
            return waited(for: request, key: kept)
        }

        QLThumbnailGenerator.shared.generateBestRepresentation(for: request) { representation, _ in
            guard let image = representation?.nsImage else {
                return
            }

            DispatchQueue.main.async {
                made.setObject(image, forKey: kept as NSString)
                changed?()
            }
        }

        return nil
    }

    /// Held by the main thread while Quick Look answers on a thread of its own.
    private final class Answer: @unchecked Sendable {
        var image: NSImage?
    }

    private static func waited(for request: QLThumbnailGenerator.Request, key: String) -> NSImage? {
        let answer = Answer()
        let done = DispatchSemaphore(value: 0)
        QLThumbnailGenerator.shared.generateBestRepresentation(for: request) { representation, _ in
            answer.image = representation?.nsImage
            done.signal()
        }

        if done.wait(timeout: .now() + 5) == .timedOut {
            return nil
        }

        if let image = answer.image {
            made.setObject(image, forKey: key as NSString)
        }

        return answer.image
    }
}
