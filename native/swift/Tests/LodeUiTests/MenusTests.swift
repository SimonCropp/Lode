import AppKit
import CLode
import PlatformHeadsMac
import XCTest
@testable import LodeUi

/// A menu as the ABI carries it: one flat list, each item naming by index the one whose submenu
/// it is in.
private struct TestMenu {
    private var strings: [UInt8] = []
    private var items: [LodeMenuItem] = []

    private mutating func place(_ text: String) -> LodeString {
        let bytes = Array(text.utf8)
        let placed = LodeString(offset: Int32(strings.count), length: Int32(bytes.count))
        strings.append(contentsOf: bytes)
        return placed
    }

    /// Adds an item and says where in the list it is, for the items under it to name.
    @discardableResult
    mutating func add(
        _ id: Int32,
        _ title: String,
        parent: Int32 = -1,
        flags marked: [LodeMenuFlags] = [],
        key: String = "",
        holding: [LodeModifiers] = []) -> Int32 {
        let titled = place(title)
        let keyed = place(key)
        items.append(LodeMenuItem(
            id: id,
            parent: parent,
            flags: flags(marked),
            title: titled,
            key: keyed,
            key_modifiers: flags(holding)))
        return Int32(items.count - 1)
    }

    mutating func line(parent: Int32 = -1) {
        add(0, "", parent: parent, flags: [LODE_MENU_SEPARATOR])
    }

    func built(bar: Bool, dock: Bool = false) -> NSMenu {
        strings.withUnsafeBufferPointer { bytes -> NSMenu in
            items.withUnsafeBufferPointer { list -> NSMenu in
                Menus.build(
                    list.baseAddress,
                    count: Int32(list.count),
                    strings: StringBlob(bytes.baseAddress, length: Int32(bytes.count)),
                    target: Runtime.shared.target,
                    bar: bar,
                    dock: dock)
            }
        }
    }

    /// Hands the menu over as the Dock's, through the entry point the managed side calls.
    func setAsDockMenu() {
        strings.withUnsafeBufferPointer { bytes in
            items.withUnsafeBufferPointer { list in
                lodeSetDockMenu(list.baseAddress, Int32(list.count), bytes.baseAddress, Int32(bytes.count))
            }
        }
    }
}

/// The menu bar and the menus popped up over the content, built from the list the managed side
/// hands over. Never shown: what is looked at is what each item would do.
final class MenusTests: XCTestCase {
    /// The item at a path of titles, down through the submenus.
    private func item(_ menu: NSMenu, _ path: String...) throws -> NSMenuItem {
        var current: NSMenu? = menu
        var found: NSMenuItem?
        for title in path {
            found = current?.items.first { $0.title == title }
            current = found?.submenu
        }

        return try XCTUnwrap(found, "Nothing at \(path.joined(separator: " > ")).")
    }

    private func titles(_ menu: NSMenu?) -> [String] {
        (menu?.items ?? []).map { $0.title }
    }

    private func mask(_ item: NSMenuItem) -> NSEvent.ModifierFlags {
        item.keyEquivalentModifierMask.intersection(.deviceIndependentFlagsMask)
    }

    func testTheMenuBarHasEachMenuWithItsItemsUnderIt() throws {
        var menu = TestMenu()
        let app = menu.add(0, "Lode")
        menu.add(raw(LODE_COMMAND_HIDE), "Hide Lode", parent: app, key: "h")
        menu.line(parent: app)
        menu.add(raw(LODE_COMMAND_QUIT), "Quit Lode", parent: app, key: "q")
        let file = menu.add(0, "File")
        menu.add(11, "New Tab", parent: file, key: "t")
        let sort = menu.add(0, "Sort By", parent: file)
        menu.add(12, "Name", parent: sort, flags: [LODE_MENU_CHECKED])
        menu.add(13, "Size", parent: sort)

        let bar = menu.built(bar: true)

        XCTAssertEqual(titles(bar), ["Lode", "File"])
        XCTAssertEqual(titles(try item(bar, "Lode").submenu), ["Hide Lode", "", "Quit Lode"])
        XCTAssertEqual(try item(bar, "Lode").submenu?.items.map { $0.isSeparatorItem }, [false, true, false])
        XCTAssertEqual(titles(try item(bar, "File").submenu), ["New Tab", "Sort By"])
        XCTAssertEqual(titles(try item(bar, "File", "Sort By").submenu), ["Name", "Size"])
        XCTAssertEqual(try item(bar, "File", "Sort By", "Name").state, .on)
        XCTAssertEqual(try item(bar, "File", "Sort By", "Size").state, .off)
        // An item that only holds a submenu is AppKit's to open, which it gives it an action of
        // its own for, and not one the managed side hears of.
        for holder in try [item(bar, "File"), item(bar, "File", "Sort By")] {
            XCTAssertNotEqual(holder.action, #selector(ControlTarget.command(_:)), holder.title)
            XCTAssertFalse(holder.target === Runtime.shared.target, holder.title)
        }
    }

    /// AppKit asks who would answer each item and greys the ones nobody would, as in any app.
    func testTheMenuBarsItemsAreEnabledByAppKit() throws {
        var menu = TestMenu()
        let file = menu.add(0, "File")
        // Read for a popped up menu only: in the bar it is AppKit's to say.
        menu.add(11, "New Tab", parent: file, flags: [LODE_MENU_DISABLED])

        let bar = menu.built(bar: true)

        XCTAssertTrue(bar.autoenablesItems)
        XCTAssertEqual(try item(bar, "File").submenu?.autoenablesItems, true)
        XCTAssertTrue(try item(bar, "File", "New Tab").isEnabled)
    }

    func testAMenuBarItemsKeyIsCommandAndWhateverElseItNames() throws {
        var menu = TestMenu()
        let file = menu.add(0, "File")
        menu.add(11, "New Tab", parent: file, key: "t")
        menu.add(12, "Go to Folder…", parent: file, key: "g", holding: [LODE_MODIFIER_SHIFT])
        menu.add(13, "Show Hidden Files", parent: file, key: ".", holding: [LODE_MODIFIER_OPTION, LODE_MODIFIER_CONTROL])
        menu.add(14, "Refresh", parent: file)

        let bar = menu.built(bar: true)

        let newTab = try item(bar, "File", "New Tab")
        XCTAssertEqual(newTab.keyEquivalent, "t")
        XCTAssertEqual(mask(newTab), [.command])

        let goTo = try item(bar, "File", "Go to Folder…")
        XCTAssertEqual(goTo.keyEquivalent, "g")
        XCTAssertEqual(mask(goTo), [.command, .shift])

        let hidden = try item(bar, "File", "Show Hidden Files")
        XCTAssertEqual(hidden.keyEquivalent, ".")
        XCTAssertEqual(mask(hidden), [.command, .option, .control])

        XCTAssertEqual(try item(bar, "File", "Refresh").keyEquivalent, "")
    }

    /// With no target, so a text box in a prompt cuts and pastes as it does in any app, and the
    /// window's content is asked only when it is what has the keyboard.
    func testTheStandardCommandsAreAppKitsOwnSentToWhateverHasTheKeyboard() throws {
        var menu = TestMenu()
        let edit = menu.add(0, "Edit")
        menu.add(raw(LODE_COMMAND_CUT), "Cut", parent: edit, key: "x")
        menu.add(raw(LODE_COMMAND_COPY), "Copy", parent: edit, key: "c")
        menu.add(raw(LODE_COMMAND_PASTE), "Paste", parent: edit, key: "v")
        menu.add(raw(LODE_COMMAND_SELECT_ALL), "Select All", parent: edit, key: "a")
        menu.add(raw(LODE_COMMAND_UNDO), "Undo", parent: edit, key: "z")
        menu.add(raw(LODE_COMMAND_REDO), "Redo", parent: edit, key: "z")
        menu.add(raw(LODE_COMMAND_HIDE), "Hide Lode", parent: edit, key: "h")
        menu.add(raw(LODE_COMMAND_MINIMIZE), "Minimize", parent: edit, key: "m")

        let bar = menu.built(bar: true)

        let expected: [(String, Selector)] = [
            ("Cut", #selector(NSText.cut(_:))),
            ("Copy", #selector(NSText.copy(_:))),
            ("Paste", #selector(NSText.paste(_:))),
            ("Select All", #selector(NSResponder.selectAll(_:))),
            ("Undo", #selector(CanvasView.undo(_:))),
            ("Redo", #selector(CanvasView.redo(_:))),
            ("Hide Lode", #selector(NSApplication.hide(_:))),
            ("Minimize", #selector(NSWindow.performMiniaturize(_:)))
        ]
        for (title, action) in expected {
            let found = try item(bar, "Edit", title)
            XCTAssertEqual(found.action, action, title)
            XCTAssertNil(found.target, title)
        }
    }

    func testAnItemOfTheManagedSidesOwnReportsItsIdWhenPicked() throws {
        var menu = TestMenu()
        let app = menu.add(0, "Lode")
        menu.add(raw(LODE_COMMAND_QUIT), "Quit Lode", parent: app, key: "q")
        let file = menu.add(0, "File")
        menu.add(11, "New Tab", parent: file, key: "t")
        menu.add(12, "Refresh", parent: file)
        let bar = menu.built(bar: true)
        _ = Polled()

        let refresh = try item(bar, "File", "Refresh")
        XCTAssertEqual(refresh.action, #selector(ControlTarget.command(_:)))
        XCTAssertTrue(refresh.target === Runtime.shared.target)
        XCTAssertEqual(refresh.tag, 12)
        choose(refresh)
        choose(try item(bar, "File", "New Tab"))
        // Quit is the renderer's to hear, and reported rather than obeyed: the managed side
        // saves its tabs on the way out.
        choose(try item(bar, "Lode", "Quit Lode"))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_COMMAND), raw(LODE_EVENT_COMMAND), raw(LODE_EVENT_QUIT)])
        XCTAssertEqual(polled.events.map { $0.id }, [12, 11, 0])
    }

    /// The managed side says which are greyed, there being nobody for AppKit to ask, and a key
    /// shown there would be a second meaning for it.
    func testAPoppedUpMenuIsGreyedAsToldAndShowsNoKeys() throws {
        var menu = TestMenu()
        menu.add(21, "Open", key: "o")
        menu.line()
        menu.add(22, "Rename…", flags: [LODE_MENU_DISABLED])
        menu.add(23, "Show Hidden Files", flags: [LODE_MENU_CHECKED])
        let sort = menu.add(0, "Sort By")
        menu.add(24, "Name", parent: sort, flags: [LODE_MENU_CHECKED, LODE_MENU_DISABLED])
        menu.add(25, "Size", parent: sort)

        let popup = menu.built(bar: false)

        XCTAssertFalse(popup.autoenablesItems)
        XCTAssertEqual(titles(popup), ["Open", "", "Rename…", "Show Hidden Files", "Sort By"])
        XCTAssertEqual(titles(try item(popup, "Sort By").submenu), ["Name", "Size"])
        XCTAssertEqual(try item(popup, "Sort By").submenu?.autoenablesItems, false)

        let open = try item(popup, "Open")
        XCTAssertTrue(open.isEnabled)
        XCTAssertEqual(open.keyEquivalent, "")
        XCTAssertEqual(open.state, .off)

        XCTAssertFalse(try item(popup, "Rename…").isEnabled)
        XCTAssertEqual(try item(popup, "Show Hidden Files").state, .on)
        XCTAssertFalse(try item(popup, "Sort By", "Name").isEnabled)
        XCTAssertEqual(try item(popup, "Sort By", "Name").state, .on)
        XCTAssertTrue(try item(popup, "Sort By", "Size").isEnabled)
    }

    /// AppKit sends an item's action before the menu returns, so what was picked is there for
    /// the call that showed it. An item that only holds a submenu is AppKit's to open, and
    /// leaves nothing.
    func testPickingFromAPoppedUpMenuLeavesItsIdForTheCallThatShowedIt() throws {
        var menu = TestMenu()
        menu.add(21, "Open")
        let sort = menu.add(0, "Sort By")
        menu.add(24, "Name", parent: sort)
        let popup = menu.built(bar: false)

        let name = try item(popup, "Sort By", "Name")
        XCTAssertEqual(name.action, #selector(ControlTarget.popupItem(_:)))
        XCTAssertTrue(name.target === Runtime.shared.target)
        let holder = try item(popup, "Sort By")
        XCTAssertNotEqual(holder.action, #selector(ControlTarget.popupItem(_:)))
        XCTAssertFalse(holder.target === Runtime.shared.target)

        Runtime.shared.pickedMenuItem = 0
        choose(name)
        XCTAssertEqual(Runtime.shared.pickedMenuItem, 24)

        choose(try item(popup, "Open"))
        XCTAssertEqual(Runtime.shared.pickedMenuItem, 21)
    }

    /// Not a list the managed side writes. Each such item goes at the top, rather than being
    /// lost, or looked for outside the list.
    func testAnItemWhoseParentIsNotBeforeItGoesAtTheTop() {
        var menu = TestMenu()
        menu.add(1, "First")
        menu.add(2, "Its own parent", parent: 1)
        menu.add(3, "Under one after it", parent: 9)
        menu.add(4, "Under one before the list", parent: -5)

        let popup = menu.built(bar: false)

        XCTAssertEqual(titles(popup), ["First", "Its own parent", "Under one after it", "Under one before the list"])
        XCTAssertNil(popup.items.first?.submenu)
    }

    /// Nobody is waiting on the Dock's menu as the call that popped one up is, so what is picked
    /// from it is reported as a menu bar item's is, by its id, and read at the next poll. No
    /// keys are shown, nor is it AppKit's to grey.
    func testAnItemOfTheDocksMenuReportsItsIdWhenPicked() throws {
        var menu = TestMenu()
        menu.add(11, "New Tab", key: "t")
        menu.line()
        menu.add(4300, "docs")
        menu.add(4301, "Gone", flags: [LODE_MENU_DISABLED])
        let dock = menu.built(bar: false, dock: true)
        _ = Polled()

        XCTAssertEqual(titles(dock), ["New Tab", "", "docs", "Gone"])
        XCTAssertFalse(dock.autoenablesItems)
        XCTAssertEqual(try item(dock, "New Tab").keyEquivalent, "")
        XCTAssertFalse(try item(dock, "Gone").isEnabled)
        let docs = try item(dock, "docs")
        XCTAssertEqual(docs.action, #selector(ControlTarget.command(_:)))
        XCTAssertTrue(docs.target === Runtime.shared.target)
        choose(docs)
        choose(try item(dock, "New Tab"))

        let polled = Polled()
        XCTAssertEqual(polled.kinds, [raw(LODE_EVENT_COMMAND), raw(LODE_EVENT_COMMAND)])
        XCTAssertEqual(polled.events.map { $0.id }, [4300, 11])
    }

    /// Kept for the Dock to ask for, each time its menu is opened, and the one last handed over.
    func testTheDocksMenuIsTheOneLastHandedOver() {
        let before = Runtime.shared.dockMenu
        defer { Runtime.shared.dockMenu = before }

        var first = TestMenu()
        first.add(11, "New Tab")
        first.setAsDockMenu()
        XCTAssertEqual(titles(Runtime.shared.dockMenu), ["New Tab"])

        var second = TestMenu()
        second.add(11, "New Tab")
        second.line()
        second.add(4300, "docs")
        second.setAsDockMenu()
        XCTAssertEqual(titles(Runtime.shared.dockMenu), ["New Tab", "", "docs"])

        lodeSetDockMenu(nil, 0, nil, 0)
        XCTAssertEqual(titles(Runtime.shared.dockMenu), [])
    }

    /// The menu AppKit lists the open windows at the end of is the one the managed side marks,
    /// whatever it is titled.
    func testTheMenuMarkedForTheWindowsIsFoundInTheMenuBar() throws {
        var menu = TestMenu()
        let file = menu.add(0, "File")
        menu.add(17, "New Window", parent: file, key: "n")
        let window = menu.add(0, "Window", flags: [LODE_MENU_WINDOWS])
        menu.add(raw(LODE_COMMAND_MINIMIZE), "Minimize", parent: window, key: "m")

        let listed = try XCTUnwrap(Menus.windows(of: menu.built(bar: true)))

        XCTAssertEqual(listed.title, "Window")
        XCTAssertEqual(titles(listed), ["Minimize"])
    }

    func testAMenuBarWithNoneMarkedHasNoMenuForTheWindows() {
        var menu = TestMenu()
        let window = menu.add(0, "Window")
        menu.add(raw(LODE_COMMAND_MINIMIZE), "Minimize", parent: window, key: "m")

        XCTAssertNil(Menus.windows(of: menu.built(bar: true)))
        XCTAssertNil(Menus.windows(of: TestMenu().built(bar: true)))
    }

    func testNoItemsIsAnEmptyMenu() {
        XCTAssertTrue(TestMenu().built(bar: true).items.isEmpty)

        let none = Menus.build(nil, count: 3, strings: StringBlob(nil, length: 0), target: Runtime.shared.target, bar: false)
        XCTAssertTrue(none.items.isEmpty)
    }
}
