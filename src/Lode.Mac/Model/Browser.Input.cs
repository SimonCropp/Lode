// What the window does about a click, a key, the wheel and a menu.
sealed partial class Browser
{
    // What has been typed at the rows lately, which picks the first whose name starts with it,
    // and when its last character was: a pause starts it again.
    string typed = "";
    DateTime typedAt;
    static readonly TimeSpan typingPause = TimeSpan.FromSeconds(1);

    // How the last git command ended, which the status line says until the next.
    string lastOutcome = "";

    public void Handle(InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.MouseDown:
                Click(input);
                break;
            case InputKind.RightDown:
                ContextMenu(input);
                break;
            case InputKind.Key:
                Key(input);
                break;
            case InputKind.Wheel:
                // A wheel's lines are rows. Only over the rows: the sidebar and the bars don't scroll.
                if (Body.Contains(input.X, input.Y))
                {
                    Tab.Scroll += input.Precise ? input.Amount : input.Amount * rowHeight;
                    ClampScroll(Tab);
                }

                break;
            case InputKind.ScrollTo when input.Id == listScroller:
                Tab.Scroll = input.Value;
                ClampScroll(Tab);
                break;
            case InputKind.Command:
                Run(input.Id);
                break;
            case InputKind.Close:
            case InputKind.Quit:
                Closed = true;
                break;
            default:
                return;
        }

        Dirty = true;
    }

    void Click(InputEvent input)
    {
        var hit = HitAt(input.X, input.Y);

        // The toolbar, the headers and the list are the tab's they were drawn for. A click on
        // one come before the window was drawn for another tab, the one in front having been
        // closed or left by the click before it, is not for that tab: Push pressed after a
        // tab's close pushed the repository of the tab that took its place.
        if (hit.Kind is HitKind.Back or HitKind.Forward or HitKind.Up or HitKind.Crumb or HitKind.Fetch or HitKind.Pull or HitKind.Push or HitKind.Header or HitKind.List &&
            hit.Tab != Tab)
        {
            return;
        }

        switch (hit.Kind)
        {
            // Nothing for a tab closed since it was drawn: the one now where it was is another.
            case HitKind.Tab:
                if (TabOf(hit) is >= 0 and var shown)
                {
                    Show(shown);
                }

                break;
            case HitKind.CloseTab:
                if (TabOf(hit) is >= 0 and var closed)
                {
                    CloseTab(closed);
                }

                break;
            case HitKind.NewTab:
                Run(Command.NewTab);
                break;
            case HitKind.Back:
                GoBack();
                break;
            case HitKind.Forward:
                GoForward();
                break;
            case HitKind.Up:
                GoUp();
                break;
            case HitKind.Crumb:
            case HitKind.Place:
                Navigate(hit.Path);
                break;
            case HitKind.Fetch:
                Run(Command.Fetch);
                break;
            case HitKind.Pull:
                Run(Command.Pull);
                break;
            case HitKind.Push:
                Run(Command.Push);
                break;
            case HitKind.Header:
                SortBy((SortColumn) hit.Index);
                break;
            case HitKind.Row:
                ClickRow(hit, input);
                break;
            case HitKind.List:
                Tab.Selected.Clear();
                break;
        }
    }

    // Where the tab a hit was drawn for is now, or -1 once it has been closed.
    int TabOf(Hit hit) =>
        hit.Tab == null ? -1 : Tabs.IndexOf(hit.Tab);

    // Where the row a hit was drawn for is now, in the tab shown, or -1: its file is no longer
    // listed, or it was drawn in another tab than the one now in front.
    int RowOf(Hit hit) =>
        hit.Tab == Tab ? Tab.IndexOf(hit.Path) : -1;

    void SortBy(SortColumn column)
    {
        // The column already sorted by turns round. A new one starts as it reads best: names
        // and git from the top, dates and sizes with the newest and biggest first.
        if (SortedBy == column)
        {
            Ascending = !Ascending;
        }
        else
        {
            SortedBy = column;
            Ascending = column is SortColumn.Name or SortColumn.Git;
        }

        foreach (var tab in Tabs)
        {
            Arrange(tab);
        }
    }

    void ClickRow(Hit hit, InputEvent input)
    {
        var tab = Tab;
        var index = RowOf(hit);
        if (index < 0)
        {
            return;
        }

        var entry = tab.Entries[index];
        if (input.Clicks >= 2)
        {
            OpenEntry(entry);
            return;
        }

        if (input.Modifiers.HasFlag(InputModifiers.Command))
        {
            if (!tab.Selected.Remove(entry.FullPath))
            {
                tab.Selected.Add(entry.FullPath);
            }

            tab.Anchor = entry.FullPath;
        }
        else if (input.Modifiers.HasFlag(InputModifiers.Shift) &&
                 tab.IndexOf(tab.Anchor) is >= 0 and var anchor)
        {
            SelectRun(tab, anchor, index);
        }
        else
        {
            tab.Selected.Clear();
            tab.Selected.Add(entry.FullPath);
            tab.Anchor = entry.FullPath;
        }

        tab.Focus = entry.FullPath;
    }

    static void SelectRun(BrowserTab tab, int from, int to)
    {
        tab.Selected.Clear();
        for (var index = Math.Min(from, to); index <= Math.Max(from, to); index++)
        {
            tab.Selected.Add(tab.Entries[index].FullPath);
        }
    }

    /// <summary>
    /// A folder is gone into. A file is opened in the app that is the default for it, and so is
    /// an app, which to the file system is a folder.
    /// </summary>
    void OpenEntry(FileEntry entry)
    {
        if (entry.IsDirectory &&
            !IsBundle(entry.Name))
        {
            Navigate(entry.FullPath);
            return;
        }

        head.Open(entry.FullPath);
    }

    internal static bool IsBundle(string name) =>
        name.EndsWith(".app", StringComparison.OrdinalIgnoreCase);

    void Key(InputEvent input)
    {
        var tab = Tab;
        var shift = input.Modifiers.HasFlag(InputModifiers.Shift);
        var rows = Math.Max(1, (int) (Body.Height / rowHeight) - 1);
        switch (input.Id)
        {
            case KeyCodes.Up:
                Move(tab, -1, shift);
                return;
            case KeyCodes.Down:
                Move(tab, 1, shift);
                return;
            case KeyCodes.PageUp:
                Move(tab, -rows, shift);
                return;
            case KeyCodes.PageDown:
                Move(tab, rows, shift);
                return;
            case KeyCodes.Home:
                Move(tab, -tab.Entries.Count, shift);
                return;
            case KeyCodes.End:
                Move(tab, tab.Entries.Count, shift);
                return;
            case KeyCodes.Return:
            case KeyCodes.Enter:
                Run(Command.Open);
                return;
            case KeyCodes.Escape:
                tab.Selected.Clear();
                typed = "";
                return;
        }

        if (input.Text.Length > 0 &&
            input.Id != KeyCodes.Space)
        {
            Type(tab, input.Text);
        }
    }

    // The keyboard's row moved by a number of rows, stopping at either end, with that row picked,
    // or with Shift the run from where the picking started to it.
    void Move(BrowserTab tab, int by, bool extend)
    {
        if (tab.Entries.Count == 0)
        {
            return;
        }

        var from = tab.IndexOf(tab.Focus);
        // With nothing under the keyboard yet, down starts at the top and up at the bottom.
        var to = from < 0
            ? by > 0 ? 0 : tab.Entries.Count - 1
            : Math.Clamp(from + by, 0, tab.Entries.Count - 1);
        var path = tab.Entries[to].FullPath;
        if (extend &&
            tab.IndexOf(tab.Anchor) is >= 0 and var anchor)
        {
            SelectRun(tab, anchor, to);
        }
        else
        {
            tab.Selected.Clear();
            tab.Selected.Add(path);
            tab.Anchor = path;
        }

        tab.Focus = path;
        Reveal(tab, path);
    }

    void Type(BrowserTab tab, string text)
    {
        var time = now();
        typed = time - typedAt > typingPause ? text : typed + text;
        typedAt = time;
        if (tab.Entries.FirstOrDefault(_ => _.Name.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase)) is { } match)
        {
            Select(tab, match.FullPath);
        }
    }

    /// <summary>
    /// The commands of the menu bar and of the menus over the rows, by the ids their items
    /// report.
    /// </summary>
    public enum Command
    {
        NewTab = 1,
        CloseTab,
        NewFolder,
        Open,
        OpenInTab,
        Rename,
        Trash,
        Reveal,
        Terminal,
        CopyPath,
        Refresh,
        ToggleHidden,
        Back,
        Forward,
        Up,
        Home,
        GoTo,
        NextTab,
        PreviousTab,
        Fetch,
        Pull,
        Push
    }

    void Run(Command command) =>
        Run((int) command);

    public void Run(int id)
    {
        var tab = Tab;
        var picked = Picked(tab);
        switch (id)
        {
            // Edit > Copy with the rows under the keyboard: the paths picked, as text.
            case MenuEntry.Copy:
            case (int) Command.CopyPath:
                head.CopyText(picked.Count == 0 ? tab.Folder : string.Join('\n', picked.Select(_ => _.FullPath)));
                break;
            case MenuEntry.SelectAll:
                tab.Selected.UnionWith(tab.Entries.Select(_ => _.FullPath));
                break;
            case (int) Command.NewTab:
                Show(AddTab(tab.Folder));
                break;
            case (int) Command.CloseTab:
                CloseTab(Active);
                break;
            case (int) Command.NextTab:
                Show((Active + 1) % Tabs.Count);
                break;
            case (int) Command.PreviousTab:
                Show((Active + Tabs.Count - 1) % Tabs.Count);
                break;
            case (int) Command.Open:
                // One thing picked is opened. Several are, where they are all files: going into
                // several folders at once means nothing in one tab.
                if (picked.Count == 1)
                {
                    OpenEntry(picked[0]);
                }
                else
                {
                    foreach (var entry in picked.Where(_ => !_.IsDirectory || IsBundle(_.Name)))
                    {
                        head.Open(entry.FullPath);
                    }
                }

                break;
            case (int) Command.OpenInTab:
                foreach (var entry in picked.Where(_ => _.IsDirectory))
                {
                    AddTab(entry.FullPath);
                }

                break;
            case (int) Command.Back:
                GoBack();
                break;
            case (int) Command.Forward:
                GoForward();
                break;
            case (int) Command.Up:
                GoUp();
                break;
            case (int) Command.Home:
                Navigate(home);
                break;
            case (int) Command.GoTo:
                GoTo();
                break;
            case (int) Command.Refresh:
                Refresh();
                break;
            case (int) Command.ToggleHidden:
                settings.ShowHidden = !settings.ShowHidden;
                foreach (var each in Tabs)
                {
                    Arrange(each);
                }

                break;
            case (int) Command.Reveal:
                head.Reveal(picked.Count == 0 ? tab.Folder : picked[0].FullPath);
                break;
            case (int) Command.Terminal:
                head.OpenTerminal(picked is [{ IsDirectory: true } folder] ? folder.FullPath : tab.Folder);
                break;
            case (int) Command.NewFolder:
                NewFolder();
                break;
            case (int) Command.Rename:
                if (picked.Count == 1)
                {
                    Rename(picked[0]);
                }

                break;
            case (int) Command.Trash:
                Trash(picked);
                break;
            case (int) Command.Fetch:
                Git("Fetch", CodeCommands.FetchQuietly);
                break;
            case (int) Command.Pull:
                Git("Pull", static (repo, cancel) => GitPull.Run(repo, cancel));
                break;
            case (int) Command.Push:
                Git("Push", static (repo, cancel) => GitPush.Run(repo, cancel));
                break;
        }

        Dirty = true;
    }

    // What is picked, in the order shown.
    static List<FileEntry> Picked(BrowserTab tab) =>
        tab.Entries.Where(_ => tab.Selected.Contains(_.FullPath)).ToList();

    void ContextMenu(InputEvent input)
    {
        var tab = Tab;
        var hit = HitAt(input.X, input.Y);
        List<MenuEntry> items;
        if (hit.Kind == HitKind.Row)
        {
            // No menu for a row whose file has gone since it was drawn: it would be for
            // whatever is picked, which is not what the click was on.
            var index = RowOf(hit);
            if (index < 0)
            {
                return;
            }

            // A right click on a row not picked picks it alone, as a click would; on one of
            // several picked it leaves them, and the menu is for them all.
            var entry = tab.Entries[index];
            if (!tab.Selected.Contains(entry.FullPath))
            {
                Select(tab, entry.FullPath);
            }

            var picked = Picked(tab);
            var single = picked.Count == 1;
            items =
            [
                new((int) Command.Open, "Open")
            ];
            if (picked.Any(_ => _.IsDirectory))
            {
                items.Add(new((int) Command.OpenInTab, "Open in New Tab"));
            }

            items.Add(MenuEntry.Line());
            items.Add(new((int) Command.Reveal, "Reveal in Finder"));
            items.Add(new((int) Command.Terminal, "Open in Terminal"));
            items.Add(new((int) Command.CopyPath, single ? "Copy Path" : "Copy Paths"));
            items.Add(MenuEntry.Line());
            items.Add(new((int) Command.Rename, "Rename…", Disabled: !single));
            items.Add(new((int) Command.Trash, "Move to Trash"));
        }
        else if (hit.Kind == HitKind.List)
        {
            tab.Selected.Clear();
            items =
            [
                new((int) Command.NewFolder, "New Folder…"),
                MenuEntry.Line(),
                new((int) Command.Reveal, "Reveal in Finder"),
                new((int) Command.Terminal, "Open in Terminal"),
                new((int) Command.CopyPath, "Copy Path"),
                MenuEntry.Line(),
                new((int) Command.ToggleHidden, "Show Hidden Files", Checked: settings.ShowHidden),
                new((int) Command.Refresh, "Refresh")
            ];
        }
        else
        {
            return;
        }

        // Drawn with what the click picked before the menu is waited on, with nothing drawn
        // until it is answered: over the window as it was, the menu read as being for the row
        // picked before.
        DrawNow?.Invoke();
        var chosen = head.Menu(items, input.X, input.Y);
        if (chosen != 0)
        {
            Run(chosen);
        }
    }

    void GoTo()
    {
        if (head.Prompt("Go to Folder", "The path of a folder, or of a file to show in its folder.", Tab.Folder, "Go") is not { Length: > 0 } answer)
        {
            return;
        }

        var path = Expanded(answer.Trim(), home, Tab.Folder);
        if (Directory.Exists(path))
        {
            Navigate(Path.TrimEndingDirectorySeparator(path) is { Length: > 0 } trimmed ? trimmed : path);
        }
        else if (File.Exists(path) &&
                 Path.GetDirectoryName(path) is { } folder)
        {
            Navigate(folder, path);
        }
        else
        {
            head.Ask("There is nothing at that path", path, ["OK"], true);
        }
    }

    /// <summary>
    /// A typed path as a full one: ~ is the home folder, and one that doesn't start at the top
    /// is from the folder shown.
    /// </summary>
    internal static string Expanded(string typed, string home, string folder)
    {
        if (typed == "~")
        {
            return home;
        }

        if (typed.StartsWith("~/", StringComparison.Ordinal))
        {
            typed = Path.Combine(home, typed[2..]);
        }

        return Path.GetFullPath(typed, folder);
    }

    // Whether a typed name is one a file can have. Empty, or with a / in it, which is a path,
    // or one of the two names every folder already has, is not.
    static bool IsName(string name) =>
        name.Length > 0 &&
        name is not ("." or "..") &&
        name.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) < 0;

    void NewFolder()
    {
        var tab = Tab;
        if (head.Prompt("New Folder", $"In “{tab.Title}”.", "untitled folder", "Create") is not { } answer)
        {
            return;
        }

        var name = answer.Trim();
        var path = Path.Combine(tab.Folder, name);
        if (!IsName(name))
        {
            head.Ask("That can’t be a folder’s name", name, ["OK"], true);
            return;
        }

        if (Path.Exists(path))
        {
            head.Ask($"“{name}” is already here", "Pick another name.", ["OK"], true);
            return;
        }

        try
        {
            Directory.CreateDirectory(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            head.Ask("The folder couldn’t be made", exception.Message, ["OK"], true);
            return;
        }

        tab.SelectWhenRead = path;
        Load(tab);
    }

    void Rename(FileEntry entry)
    {
        var tab = Tab;
        if (head.Prompt("Rename", $"A new name for “{entry.Name}”.", entry.Name, "Rename") is not { } answer)
        {
            return;
        }

        var name = answer.Trim();
        if (name == entry.Name)
        {
            return;
        }

        if (!IsName(name))
        {
            head.Ask("That can’t be a name", name, ["OK"], true);
            return;
        }

        var path = Path.Combine(tab.Folder, name);
        // Another of that name, unless it is this one under another case, which on a Mac's
        // disc is the same file and is only being re-cased.
        if (Path.Exists(path) &&
            !string.Equals(name, entry.Name, StringComparison.OrdinalIgnoreCase))
        {
            head.Ask($"“{name}” is already here", "Pick another name.", ["OK"], true);
            return;
        }

        try
        {
            if (entry.IsDirectory)
            {
                Directory.Move(entry.FullPath, path);
            }
            else
            {
                File.Move(entry.FullPath, path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            head.Ask($"“{entry.Name}” couldn’t be renamed", exception.Message, ["OK"], true);
            return;
        }

        tab.SelectWhenRead = path;
        Load(tab);
    }

    // To the Trash, where it can be put back from, so nothing is asked first, as Finder asks
    // nothing.
    void Trash(List<FileEntry> picked)
    {
        var failed = picked
            .Where(_ => !head.Trash(_.FullPath))
            .Select(_ => _.Name)
            .ToList();
        if (failed.Count > 0)
        {
            head.Ask(
                failed.Count == 1 ? $"“{failed[0]}” couldn’t be moved to the Trash" : $"{failed.Count} items couldn’t be moved to the Trash",
                failed.Count == 1 ? "" : string.Join('\n', failed),
                ["OK"],
                true);
        }

        Load(Tab);
    }

    /// <summary>
    /// Runs a git command on the repository the folder is in, off the main thread, in the list
    /// of commands under way that the status line reads from. The folder is read again once it
    /// is done, and one that failed says why.
    /// </summary>
    void Git(string title, Func<string, Cancel, CodeCommands.RepoResult> run)
    {
        var tab = Tab;
        if (tab.Git.Repo is not { } repo)
        {
            return;
        }

        lastOutcome = "";
        _ = ActionLog.Run(
            title,
            repo,
            async () =>
            {
                var result = await Task.Run(() => run(repo, Cancel.None));
                work.OnMain(() => Finished(title, result));
                return new ActionLog.Outcome(result.Succeeded, result.Succeeded ? "Done" : "Failed", result.Output);
            });
    }

    void Finished(string title, CodeCommands.RepoResult result)
    {
        lastOutcome = result.Succeeded ? $"{title} done" : $"{title} failed";
        foreach (var tab in Tabs.Where(_ => _.Git.Repo == result.Repo))
        {
            Load(tab);
        }

        if (!result.Succeeded)
        {
            head.Ask($"{title} failed", result.Output.Trim(), ["OK"], true);
        }

        Dirty = true;
    }

    // The right of the status line: the git command under way and what it is run on, how many
    // where there are several, or how the last one ended. On the one line there is for it: what
    // the log has to say of those still running is paragraphs, for a question asked before
    // Lode exits.
    string Status()
    {
        var running = actions()
            .Where(_ => _.State == ActionLog.State.Running)
            .ToList();
        return running switch
        {
            [] => lastOutcome,
            [var only] => only.ToString(),
            _ => $"{running.Count} actions running…"
        };
    }
}
