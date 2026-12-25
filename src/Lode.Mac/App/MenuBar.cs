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
        Item(application, Browser.Command.Options, "Settings…", ",");
        Item(application, Browser.Command.CheckForUpdates, "Check for Updates…");
        items.Add(MenuEntry.Line(application));
        Standard(application, MenuEntry.Hide, "Hide Lode", "h");
        items.Add(MenuEntry.Line(application));
        Standard(application, MenuEntry.Quit, "Quit Lode", "q");

        var file = Menu("File");
        Item(file, Browser.Command.NewWindow, "New Window", "n");
        Item(file, Browser.Command.NewTab, "New Tab", "t");
        Item(file, Browser.Command.NewFolder, "New Folder…", "n", InputModifiers.Shift);
        Item(file, Browser.Command.Clone, "Clone a Repository…", "o", InputModifiers.Shift);
        Item(file, Browser.Command.Open, "Open", downArrow);
        Item(file, Browser.Command.OpenInTab, "Open in New Tab");
        Item(file, Browser.Command.OpenInEditor, "Open in Editor", "e");
        Item(file, Browser.Command.CloseTab, "Close Tab", "w");
        Item(file, Browser.Command.CloseWindow, "Close Window", "w", InputModifiers.Shift);
        Item(file, Browser.Command.ReopenClosedTab, "Reopen Closed Tab", "t", InputModifiers.Shift);
        Item(file, Browser.Command.DuplicateTab, "Duplicate Tab");
        items.Add(MenuEntry.Line(file));
        Item(file, Browser.Command.Rename, "Rename…");
        Item(file, Browser.Command.Trash, "Move to Trash", delete);
        items.Add(MenuEntry.Line(file));
        Item(file, Browser.Command.Compress, "Compress");
        Item(file, Browser.Command.ExtractAll, "Extract All");
        Item(file, Browser.Command.ExtractHere, "Extract Here");
        Item(file, Browser.Command.ExtractTo, "Extract to…");
        items.Add(MenuEntry.Line(file));
        Item(file, Browser.Command.Reveal, "Reveal in Finder", "r", InputModifiers.Option);
        Item(file, Browser.Command.Terminal, "Open in Terminal");

        var edit = Menu("Edit");
        Standard(edit, MenuEntry.Undo, "Undo", "z");
        items.Add(new(MenuEntry.Redo, "Redo", edit, Key: "z", KeyModifiers: InputModifiers.Shift));
        items.Add(MenuEntry.Line(edit));
        Standard(edit, MenuEntry.Cut, "Cut", "x");
        Standard(edit, MenuEntry.Copy, "Copy", "c");
        Standard(edit, MenuEntry.Paste, "Paste", "v");

        // Finder's way to move files, and its key: copied first, then moved to where they go.
        Item(edit, Browser.Command.MoveHere, "Move Items Here", "v", InputModifiers.Option);
        Standard(edit, MenuEntry.SelectAll, "Select All", "a");
        items.Add(MenuEntry.Line(edit));
        Item(edit, Browser.Command.CopyPath, "Copy Path", "c", InputModifiers.Option);
        items.Add(MenuEntry.Line(edit));
        Item(edit, Browser.Command.Search, "Search This Folder", "f");
        Item(edit, Browser.Command.FindInFiles, "Find in Files…", "f", InputModifiers.Option);
        Item(edit, Browser.Command.FindNext, "Next Match", "g");

        // Not the Shift most apps have it on, which is Finder's key for Go to Folder, and
        // that command's here: of two items with one key AppKit only ever runs the first.
        Item(edit, Browser.Command.FindPrevious, "Previous Match", "g", InputModifiers.Option);

        var view = Menu("View");
        Item(view, Browser.Command.Refresh, "Refresh", "r");
        Item(view, Browser.Command.ToggleHidden, "Show or Hide Hidden Files", ".", InputModifiers.Shift);
        Item(view, Browser.Command.PinFolder, "Pin or Unpin This Folder");
        items.Add(MenuEntry.Line(view));

        // Finder has these on 1 and 2 alone, which here are the panes'.
        Item(view, Browser.Command.ViewAsIcons, "as Icons", "1", InputModifiers.Option);
        Item(view, Browser.Command.ViewAsList, "as List", "2", InputModifiers.Option);
        items.Add(MenuEntry.Line(view));
        Item(view, Browser.Command.ShowChanges, "Show or Hide Changes", "1");
        Item(view, Browser.Command.ShowHistory, "Show or Hide History", "2");
        items.Add(MenuEntry.Line(view));
        Item(view, Browser.Command.Palette, "Command Palette…", "k");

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
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.Commit, "Commit…", "\r");
        Item(git, Browser.Command.Stash, "Stash All Changes…");
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.SwitchBranch, "Switch Branch…", "b");
        Item(git, Browser.Command.NewBranch, "New Branch…");
        Item(git, Browser.Command.Worktrees, "Worktrees…");
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.Merge, "Merge into Current Branch…");
        Item(git, Browser.Command.Squash, "Squash and Merge into Current Branch…");
        Item(git, Browser.Command.Rebase, "Rebase Current Branch…");
        Item(git, Browser.Command.CleanUpBranches, "Clean Up Branches…");
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.SyncFork, "Sync Fork");
        Item(git, Browser.Command.SwitchToDefault, "Switch to Default Branch");
        Item(git, Browser.Command.UpdateFromDefault, "Update from Default Branch");
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.Tag, "Tag…");
        Item(git, Browser.Command.PullRequest, "Create Pull Request");
        items.Add(MenuEntry.Line(git));
        Item(git, Browser.Command.Discard, "Discard All Changes…");

        var code = Menu("Code");
        Item(code, Browser.Command.UpdateNugets, "Update NuGet Packages");
        Item(code, Browser.Command.UpdateNugetsAndBuild, "Update NuGet Packages and Build");
        Item(code, Browser.Command.PreviewNugets, "Preview NuGet Updates…");
        items.Add(MenuEntry.Line(code));
        Item(code, Browser.Command.UpdateNpm, "Update npm Packages");
        Item(code, Browser.Command.UpdateNpmAndBuild, "Update npm Packages and Build");
        items.Add(MenuEntry.Line(code));
        Item(code, Browser.Command.Purge, "Git Purge…");

        // The menu macOS lists the open windows at the end of.
        items.Add(new(0, "Window", ListsWindows: true));
        var window = items.Count - 1;
        Standard(window, MenuEntry.Minimize, "Minimize", "m");
        items.Add(MenuEntry.Line(window));
        Item(window, Browser.Command.MoveTabLeft, "Move Tab Left");
        Item(window, Browser.Command.MoveTabRight, "Move Tab Right");
        Item(window, Browser.Command.MoveTabToNewWindow, "Move Tab to New Window");
        return items;
    }
}
