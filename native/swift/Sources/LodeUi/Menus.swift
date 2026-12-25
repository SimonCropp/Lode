import AppKit
import CLode
import PlatformHeadsMac

/// A menu from the flat list the ABI carries: each item names the one whose submenu it is in, by
/// index, and parents come first.
enum Menus {
    /// - Parameter bar: The menu bar, whose items AppKit enables by asking who would answer them
    ///   and whose keys are shown. A menu popped up over the content has neither: the managed
    ///   side says which items are greyed, and a key there would be a second meaning for it.
    /// - Parameter dock: The Dock's menu, which nothing waits on as it does on one popped up:
    ///   what is picked is reported as a command, as the menu bar's is.
    static func build(
        _ items: UnsafePointer<LodeMenuItem>?,
        count: Int32,
        strings: StringBlob,
        target: ControlTarget,
        bar: Bool,
        dock: Bool = false) -> NSMenu {
        let root = NSMenu()
        root.autoenablesItems = bar
        guard let items, count > 0 else {
            return root
        }

        var built: [NSMenuItem] = []
        for entry in UnsafeBufferPointer(start: items, count: Int(count)) {
            let item = make(entry, strings: strings, target: target, bar: bar, dock: dock)
            built.append(item)

            let parent = Int(entry.parent)
            guard parent >= 0, parent < built.count - 1 else {
                root.addItem(item)
                continue
            }

            let owner = built[parent]
            if owner.submenu == nil {
                let submenu = NSMenu(title: owner.title)
                submenu.autoenablesItems = bar
                owner.submenu = submenu
            }

            owner.submenu?.addItem(item)
        }

        return root
    }

    /// What marks the item of the menu bar whose menu AppKit lists the open windows in.
    private static let listsWindows = NSUserInterfaceItemIdentifier("lode.windows")

    /// The menu of a menu bar built here that is to list the open windows, if one was marked.
    static func windows(of bar: NSMenu) -> NSMenu? {
        bar.items.first { $0.identifier == listsWindows }?.submenu
    }

    private static func make(
        _ entry: LodeMenuItem,
        strings: StringBlob,
        target: ControlTarget,
        bar: Bool,
        dock: Bool) -> NSMenuItem {
        if entry.flags & Int32(LODE_MENU_SEPARATOR.rawValue) != 0 {
            return .separator()
        }

        let title = strings.text(offset: entry.title.offset, length: entry.title.length)
        let item = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        item.state = entry.flags & Int32(LODE_MENU_CHECKED.rawValue) != 0 ? .on : .off
        if !bar {
            item.isEnabled = entry.flags & Int32(LODE_MENU_DISABLED.rawValue) == 0
            if entry.id != 0 {
                item.action = dock ? #selector(ControlTarget.command(_:)) : #selector(ControlTarget.popupItem(_:))
                item.target = target
                item.tag = Int(entry.id)
            }

            return item
        }

        if entry.flags & Int32(LODE_MENU_WINDOWS.rawValue) != 0 {
            item.identifier = listsWindows
        }

        act(item, on: entry.id, target: target)
        let key = strings.text(offset: entry.key.offset, length: entry.key.length)
        if !key.isEmpty {
            item.keyEquivalent = key
            var mask: NSEvent.ModifierFlags = [.command]
            if entry.key_modifiers & Int32(LODE_MODIFIER_SHIFT.rawValue) != 0 {
                mask.insert(.shift)
            }

            if entry.key_modifiers & Int32(LODE_MODIFIER_OPTION.rawValue) != 0 {
                mask.insert(.option)
            }

            if entry.key_modifiers & Int32(LODE_MODIFIER_CONTROL.rawValue) != 0 {
                mask.insert(.control)
            }

            item.keyEquivalentModifierMask = mask
        }

        return item
    }

    /// The standard commands go to whatever has the keyboard, with no target, so a text box in a
    /// prompt cuts and pastes as it does in any app. The rest are the managed side's, by tag.
    private static func act(_ item: NSMenuItem, on id: Int32, target: ControlTarget) {
        switch id {
        case 0:
            break
        case Int32(LODE_COMMAND_CUT.rawValue):
            item.action = #selector(NSText.cut(_:))
        case Int32(LODE_COMMAND_COPY.rawValue):
            item.action = #selector(NSText.copy(_:))
        case Int32(LODE_COMMAND_PASTE.rawValue):
            item.action = #selector(NSText.paste(_:))
        case Int32(LODE_COMMAND_SELECT_ALL.rawValue):
            item.action = #selector(NSResponder.selectAll(_:))
        case Int32(LODE_COMMAND_UNDO.rawValue):
            item.action = #selector(CanvasView.undo(_:))
        case Int32(LODE_COMMAND_REDO.rawValue):
            item.action = #selector(CanvasView.redo(_:))
        case Int32(LODE_COMMAND_HIDE.rawValue):
            item.action = #selector(NSApplication.hide(_:))
        case Int32(LODE_COMMAND_MINIMIZE.rawValue):
            item.action = #selector(NSWindow.performMiniaturize(_:))
        case Int32(LODE_COMMAND_QUIT.rawValue):
            item.action = #selector(ControlTarget.quit(_:))
            item.target = target
        default:
            item.action = #selector(ControlTarget.command(_:))
            item.target = target
            item.tag = Int(id)
        }
    }
}
