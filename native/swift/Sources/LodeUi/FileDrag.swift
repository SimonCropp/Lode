import AppKit
import CLode

/// Files dragged: when a press that moved is a drag, what a drag of files carries, and what
/// letting go of one is to do. Where they may be let go is the managed side's to say, as where a
/// click landed is.
enum FileDrag {
    /// How far the pointer moves with the button held before it is a drag, rather than a click
    /// that slipped.
    static let slop: CGFloat = 4

    static func isDrag(from pressed: CGPoint, to point: CGPoint) -> Bool {
        abs(point.x - pressed.x) >= slop || abs(point.y - pressed.y) >= slop
    }

    /// What the managed side said letting go would do, a `LodeDrop`, as AppKit has it, within
    /// what the drag's source allows: a move the source won't have is a copy where it will have
    /// that, as Option held makes any drag, and nothing where it will have neither.
    static func operation(_ drop: Int32, allowed: NSDragOperation) -> NSDragOperation {
        switch drop {
        case Int32(LODE_DROP_MOVE.rawValue):
            if allowed.contains(.move) {
                return .move
            }

            if allowed.contains(.copy) {
                return .copy
            }

            return []
        case Int32(LODE_DROP_COPY.rawValue):
            if allowed.contains(.copy) {
                return .copy
            }

            return []
        default:
            return []
        }
    }

    /// What was done, as the managed side is told of it: a `LodeDrop`.
    static func drop(for operation: NSDragOperation) -> Int32 {
        if operation == .move {
            return Int32(LODE_DROP_MOVE.rawValue)
        }

        if operation == .copy {
            return Int32(LODE_DROP_COPY.rawValue)
        }

        return Int32(LODE_DROP_NONE.rawValue)
    }

    /// One item to drag for each file, drawn as its icon, in a pile under the pointer: each a
    /// little down and right of the one before, to a few deep, so several read as several.
    static func items(for paths: [String], at point: CGPoint) -> [NSDraggingItem] {
        let side: CGFloat = 32
        var items: [NSDraggingItem] = []
        for (index, path) in paths.enumerated() {
            let item = NSDraggingItem(pasteboardWriter: NSURL(fileURLWithPath: path))
            let offset = CGFloat(min(index, 4)) * 3
            let frame = NSRect(
                x: point.x - side / 2 + offset,
                y: point.y - side / 2 + offset,
                width: side,
                height: side)
            item.setDraggingFrame(frame, contents: NSWorkspace.shared.icon(forFile: path))
            items.append(item)
        }

        return items
    }
}
