/// <summary>
/// The menu bar: every command the window has, each with the key a Mac user would reach for,
/// which is Finder's where Finder has the same command.
/// </summary>
static class MenuBar
{
    // The characters AppKit takes for keys that type none.
    const string upArrow = "\uF700";
    const string downArrow = "\uF701";
    const string delete = "\u0008";

    public static List<MenuEntry> Build()
    {
        var items = new List<MenuEntry>();

        int Menu(string title)
        {
            items.Add(new(0, title));
            return items.Count - 1;
        }

        void Item(int menu, Browser.Command command, string title, string key = "", InputModifiers modifiers = InputModifiers.None) =>
            items.Add(new((int) command, title, menu, Key: key, KeyModifiers: modifiers));

        void Standard(int menu, int id, string title, string key) =>
            items.Add(new(id, title, menu, Key: key));

        // The first is the application's own, which AppKit titles with the app's name.
        var application = Menu("Lode");
        Standard(application, MenuEntry.Hide, "Hide Lode", "h");
        items.Add(MenuEntry.Line(application));
        Standard(application, MenuEntry.Quit, "Quit Lode", "q");

        var file = Menu("File");
        Item(file, Browser.Command.NewTab, "New Tab", "t");
        Item(file, Browser.Command.NewFolder, "New Folder…", "n", InputModifiers.Shift);
        Item(file, Browser.Command.Open, "Open", downArrow);
        Item(file, Browser.Command.OpenInTab, "Open in New Tab");
        Item(file, Browser.Command.CloseTab, "Close Tab", "w");
        items.Add(MenuEntry.Line(file));
        Item(file, Browser.Command.Rename, "Rename…");
        Item(file, Browser.Command.Trash, "Move to Trash", delete);
        items.Add(MenuEntry.Line(file));
        Item(file, Browser.Command.Reveal, "Reveal in Finder", "r", InputModifiers.Option);
        Item(file, Browser.Command.Terminal, "Open in Terminal");

        var edit = Menu("Edit");
        Standard(edit, MenuEntry.Cut, "Cut", "x");
        Standard(edit, MenuEntry.Copy, "Copy", "c");
        Standard(edit, MenuEntry.Paste, "Paste", "v");
        Standard(edit, MenuEntry.SelectAll, "Select All", "a");
        items.Add(MenuEntry.Line(edit));
        Item(edit, Browser.Command.CopyPath, "Copy Path", "c", InputModifiers.Option);

        var view = Menu("View");
        Item(view, Browser.Command.Refresh, "Refresh", "r");
        Item(view, Browser.Command.ToggleHidden, "Show or Hide Hidden Files", ".", InputModifiers.Shift);

        var go = Menu("Go");
        Item(go, Browser.Command.Back, "Back", "[");
        Item(go, Browser.Command.Forward, "Forward", "]");
        Item(go, Browser.Command.Up, "Enclosing Folder", upArrow);
        items.Add(MenuEntry.Line(go));
        Item(go, Browser.Command.Home, "Home", "h", InputModifiers.Shift);
        Item(go, Browser.Command.GoTo, "Go to Folder…", "g", InputModifiers.Shift);
        items.Add(MenuEntry.Line(go));
        Item(go, Browser.Command.NextTab, "Show Next Tab", "]", InputModifiers.Shift);
        Item(go, Browser.Command.PreviousTab, "Show Previous Tab", "[", InputModifiers.Shift);

        var git = Menu("Git");
        Item(git, Browser.Command.Fetch, "Fetch", "f", InputModifiers.Shift);
        Item(git, Browser.Command.Pull, "Pull", "p", InputModifiers.Shift);
        Item(git, Browser.Command.Push, "Push", "u", InputModifiers.Shift);

        var window = Menu("Window");
        Standard(window, MenuEntry.Minimize, "Minimize", "m");
        return items;
    }
}
