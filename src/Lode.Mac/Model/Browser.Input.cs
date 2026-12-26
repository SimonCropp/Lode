// What the window does about a click, a key, the wheel and a menu.
sealed partial class Browser
{
    // What has been typed at the rows lately, which picks the first whose name starts with it,
    // and when its last character was: a pause starts it again.
    string typed = "";
    DateTime typedAt;
    static readonly TimeSpan typingPause = TimeSpan.FromSeconds(1);

    public void Handle(InputEvent input)
    {
        if (input.Kind is InputKind.MouseDown or InputKind.RightDown or InputKind.MouseDragged or InputKind.Key or InputKind.Wheel or InputKind.WheelAcross)
        {
            lastInput = now();
        }

        switch (input.Kind)
        {
            case InputKind.MouseDown:
                Click(input);
                break;
            case InputKind.RightDown:
                ContextMenu(input);
                break;
            case InputKind.MouseDragged:
                if (resizingTree)
                {
                    ResizeTree(input.X);
                }
                else if (!DragDiff(input))
                {
                    DragTab(input);
                }

                break;
            case InputKind.MouseUp:
                if (resizingTree)
                {
                    settings.Save();
                }

                resizingTree = false;
                diffPress = null;
                DropTab();
                pressedTab = null;
                draggingTab = false;
                Release();
                break;
            case InputKind.DragOver:
                DragOver(input);
                break;
            case InputKind.DragLeft:
                DragLeft();
                break;
            case InputKind.Drop:
                Drop(input);
                break;
            case InputKind.DragEnded:
                DragEnded();
                break;
            case InputKind.Open:
                Arrive(input.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries));
                break;
            case InputKind.Key:
                Key(input);
                break;
            case InputKind.WheelAcross:
                // Only a diff goes across: its long lines are not wrapped.
                if (picker == null)
                {
                    WheelDiffAcross(input);
                }

                break;
            case InputKind.Wheel:
                // A wheel's lines are rows. Only over the rows, the settings shown in their
                // place, and the lines of the Actions panel: the bars don't scroll. A picker's
                // rows alone while one is up.
                var lines = input.Precise ? input.Amount : input.Amount * rowHeight;
                if (picker is { } wheeled)
                {
                    if (LayoutOf(wheeled).Rows.Contains(input.X, input.Y))
                    {
                        ScrollPicker(wheeled, lines);
                    }
                }
                else if (WheelPane(input, lines))
                {
                }
                else if (WheelDiff(input, lines))
                {
                }
                else if (ActionsLines.Contains(input.X, input.Y))
                {
                    actionsScroll += lines;
                    ClampActionsScroll();
                }
                else if (SidebarBounds.Contains(input.X, input.Y))
                {
                    // Held to what there is when the sidebar is next drawn.
                    treeScroll = Math.Max(0, treeScroll + lines);
                }
                else if (FindStrip.Contains(input.X, input.Y))
                {
                }
                else if (ShowingOptions)
                {
                    if (OptionsRows.Contains(input.X, input.Y))
                    {
                        ScrollOptions(optionsScroll + lines);
                    }
                }
                else if (Tab.Found is { } wheeledFound)
                {
                    if (FoundArea.Contains(input.X, input.Y))
                    {
                        wheeledFound.Scroll += lines;
                        ClampFound(wheeledFound);
                    }
                }
                else if (Body.Contains(input.X, input.Y))
                {
                    Tab.Scroll += lines;
                    ClampScroll(Tab);
                }

                break;
            case InputKind.ScrollTo when input.Id == listScroller:
                Tab.Scroll = input.Value;
                ClampScroll(Tab);
                break;
            case InputKind.ScrollTo when input.Id == actionsScroller:
                actionsScroll = input.Value;
                ClampActionsScroll();
                break;
            case InputKind.ScrollTo when input.Id == optionsScroller:
                ScrollOptions(input.Value);
                break;
            case InputKind.ScrollTo when input.Id == treeScroller:
                treeScroll = input.Value;
                break;
            case InputKind.ScrollTo when input.Id == foundScroller:
                if (Tab.Found is { } scrolledFound)
                {
                    scrolledFound.Scroll = input.Value;
                    ClampFound(scrolledFound);
                }

                break;
            case InputKind.ScrollTo when input.Id is changesScroller or historyScroller or commitFilesScroller:
                ScrollPaneTo(input.Id, input.Value);
                break;
            case InputKind.ScrollTo when input.Id == diffScroller:
                if (ShownDiff is { } scrolledDiff)
                {
                    scrolledDiff.First = (int) Math.Round(input.Value / diffRowHeight);
                }

                break;
            case InputKind.ScrollTo when input.Id == pickerScroller:
                if (picker is { } scrolled)
                {
                    ScrollPickerTo(scrolled, (int) Math.Round(input.Value / pickRowHeight));
                }

                break;
            case InputKind.Command:
                Run(input.Id);
                break;
            case InputKind.FieldChanged:
                FieldChanged((Typing) input.Id, input.Text);
                break;
            case InputKind.FieldFocused:
                FieldFocused((Typing) input.Id);
                break;
            case InputKind.Close:
                Close();
                break;
            case InputKind.Quit:
                Quit();
                break;
            default:
                return;
        }

        Dirty = true;
    }

    void Click(InputEvent input)
    {
        var hit = HitAt(input.X, input.Y);
        if (picker is { } shown)
        {
            ClickPicker(shown, hit, input);
            return;
        }

        // A click anywhere but in a box, or on the strip a box is of, takes the keyboard back to
        // the rows.
        if (hit.Kind == HitKind.Box)
        {
            if (hit.Tab == Tab)
            {
                TypingIn = (Typing) hit.Index;
                recalled = -1;
            }

            return;
        }

        if (hit.Kind is not (HitKind.FindStrip or HitKind.FindToggle or HitKind.FindRun or HitKind.FindReplace or HitKind.SearchClear or HitKind.DiffFindButton))
        {
            TypingIn = Typing.Rows;
        }

        // The arrows are for whichever was clicked last: the files of Changes, or the rows or the
        // diff.
        paneKeys = IsPane(hit.Kind);

        if (hit.Kind is HitKind.FoundRow or HitKind.FoundArea or HitKind.FoundButton)
        {
            ClickFound(hit, input);
            return;
        }

        if (hit.Kind is HitKind.DiffArea or HitKind.DiffClose or HitKind.DiffButton or HitKind.DiffTick or HitKind.DiffRow or HitKind.DiffOptions or HitKind.DiffExpandUp or HitKind.DiffExpandDown or HitKind.DiffFindButton)
        {
            if (hit.Tab == Tab)
            {
                ClickDiff(hit, input);
            }

            return;
        }

        // A pane's lines are the tab's they were drawn for too.
        if (IsPane(hit.Kind))
        {
            if (hit.Tab == Tab)
            {
                ClickPane(hit, input);
            }

            return;
        }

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
                if (TabOf(hit) is >= 0 and var front)
                {
                    Show(front);
                    Pressed(Tabs[front], input);
                }

                break;
            case HitKind.TreeToggle:
                if (hit.Item is TreeNode node)
                {
                    ToggleNode(node);
                }

                break;
            case HitKind.TreeHeading:
                ToggleSection(hit.Path);
                break;
            case HitKind.SidebarEdge:
                resizingTree = true;
                break;
            case HitKind.SearchClear:
                if (hit.Tab == Tab)
                {
                    SetFilter(Tab, "");
                }

                break;
            case HitKind.FindClose:
                CloseFind();
                break;
            case HitKind.FindRun:
                RunFind();
                break;
            case HitKind.FindReplace:
                ReplaceAll();
                break;
            case HitKind.FindToggle:
                Toggle((FindToggle) hit.Index);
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
                ClickFolder(hit.Path, input);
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
            case HitKind.Action:
                if (hit.Action is { } action)
                {
                    ShowAction(action);
                }

                break;
            case HitKind.ActionClose:
                if (hit.Action is { } ended)
                {
                    CloseAction(ended);
                }

                break;
            case HitKind.ClearActions:
                ActionLog.ClearFinished();
                break;
            case HitKind.Option:
                ClickOption((Option) hit.Index, input);
                break;
            case HitKind.OptionsDone:
                ShowingOptions = false;
                break;
            case HitKind.OptionsTab:
                ShowOptions((OptionsTab) hit.Index);
                break;
            case HitKind.UpdateNotice:
                OfferUpdate();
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

    void ClickRow(Hit hit, InputEvent input)
    {
        var tab = Tab;
        var index = RowOf(hit);
        if (index < 0)
        {
            return;
        }

        var entry = tab.Entries[index];
        held = [];
        pressedPicked = null;
        if (input.Clicks >= 2)
        {
            OpenEntry(entry);
            return;
        }

        // One of several picked, pressed with nothing held: they stay picked until the button
        // is let go, as the press may be the start of dragging them all.
        if (input.Modifiers == InputModifiers.None &&
            tab.Selected.Count > 1 &&
            tab.Selected.Contains(entry.FullPath))
        {
            pressedPicked = entry.FullPath;
            tab.Focus = entry.FullPath;
            Hold(tab, entry);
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
        Hold(tab, entry);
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
        // In a zip an app is a folder like any other: there is nothing there to run.
        if (entry.IsDirectory &&
            (entry.InArchive || !IsBundle(entry.Name)))
        {
            Navigate(entry.FullPath);
            return;
        }

        if (entry.InArchive)
        {
            OpenFromZip(Tab, [entry]);
            return;
        }

        // A zip is gone into as a folder, and so is a tar.
        if (Zip.IsArchive(entry.Name))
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
        if (picker is { } shown)
        {
            PickerKey(shown, input);
            return;
        }

        // The keys are the rows', which the settings are shown in place of: with those up, a
        // key picks nothing that can't be seen, and Escape and Return put the rows back.
        if (ShowingOptions)
        {
            if (input.Id is KeyCodes.Escape or KeyCodes.Return or KeyCodes.Enter)
            {
                ShowingOptions = false;
            }

            return;
        }

        if (TypingIn != Typing.Rows)
        {
            BoxKey(input);
            return;
        }

        // The files of Changes, where that is what was clicked last: the arrows go down them, each
        // one's diff shown as it is come to, and the rest of the keys are still the diff's.
        if (ChangesKey(input))
        {
            return;
        }

        // A diff first: one can be over Find Results, of what Replace would make of a file.
        if (ShownDiff is { } diff)
        {
            DiffKey(diff, input);
            return;
        }

        if (Tab.Found is { } found)
        {
            FoundKey(found, input);
            return;
        }

        var tab = Tab;
        var shift = input.Modifiers.HasFlag(InputModifiers.Shift);
        if (IconKey(tab, input, shift))
        {
            return;
        }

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
        Push,
        Discard,
        SyncFork,
        SwitchToDefault,
        UpdateFromDefault,
        Tag,
        PullRequest,
        Options,
        SwitchBranch,
        NewBranch,
        Worktrees,
        Merge,
        Squash,
        Rebase,
        CleanUpBranches,
        Clone,
        Palette,
        ShowChanges,
        ShowHistory,
        Commit,
        Stash,
        UpdateNugets,
        UpdateNugetsAndBuild,
        PreviewNugets,
        UpdateNpm,
        UpdateNpmAndBuild,
        Purge,
        CheckForUpdates,
        ReopenClosedTab,
        DuplicateTab,
        MoveTabLeft,
        MoveTabRight,
        PinFolder,
        Search,
        FindInFiles,
        FindNext,
        FindPrevious,
        MoveHere,
        Compress,
        ExtractAll,
        ExtractHere,
        ExtractTo,
        ViewAsIcons,
        ViewAsList,
        NewWindow,
        CloseWindow,
        MoveTabToNewWindow,
        OpenInEditor,
        StagePicked,
        UnstagePicked,
        CommitPicked,
        DiscardPicked,
        IgnorePicked
    }

    static bool IsPane(HitKind kind) =>
        kind is HitKind.Pane or HitKind.PaneTab or HitKind.PaneClose or HitKind.PaneLine or HitKind.PaneTick or HitKind.PaneTickAll or HitKind.PaneButton or HitKind.PaneCommit or HitKind.PaneFile;

    void Run(Command command) =>
        Run((int) command);

    public void Run(int id)
    {
        // A folder of the Dock's menu, whatever the window is showing.
        if (RunDock(id))
        {
            Dirty = true;
            return;
        }

        // A command from the menu bar with a picker up: the picker gives way to it, but for
        // Edit's, which are for the box typed in, and do nothing to the rows behind.
        if (picker != null)
        {
            if (id is MenuEntry.Cut or MenuEntry.Copy or MenuEntry.Paste or MenuEntry.SelectAll or MenuEntry.Undo or MenuEntry.Redo)
            {
                return;
            }

            ClosePicker();
        }

        var tab = Tab;

        // Over what Find in Files found there is no folder: only what is the window's own, or
        // the results', is run.
        if (tab.Found != null &&
            !ForResults(id))
        {
            return;
        }

        // A zip is shown, not changed, and is a folder to nothing but Lode.
        if (tab.InZip &&
            !ForZip(id))
        {
            return;
        }

        // With the settings shown in place of the rows, a command is for the folder, as with
        // nothing picked: what is picked can't be seen, and is not to be opened, renamed or put
        // in the Trash unseen.
        // Nothing is picked while the rows can't be seen: the settings, or a diff, in their place.
        List<FileEntry> picked = [];
        if (!ShowingOptions &&
            !ShowingDiff)
        {
            picked = Picked(tab);
        }

        switch (id)
        {
            // Edit > Copy over what Find in Files found: all of it, as text.
            case MenuEntry.Copy when tab.Found is { } copied:
                head.CopyText(copied.Results.ToText());
                break;
            // The lines picked in a diff, as text.
            case MenuEntry.Copy when CopyDiffLines():
                break;
            // Edit > Copy with the rows under the keyboard: the files picked, as files, with
            // their paths as text.
            case MenuEntry.Copy:
                CopyPicked(tab, picked);
                break;
            case (int) Command.CopyPath:
                head.CopyText(picked.Count == 0 ? tab.Folder : string.Join('\n', picked.Select(_ => _.FullPath)));
                break;
            case MenuEntry.Paste when !ShowingOptions && !ShowingDiff:
                Paste(tab);
                break;
            case (int) Command.MoveHere when !ShowingOptions && !ShowingDiff:
                Paste(tab, true);
                break;
            case MenuEntry.Undo:
                Undo();
                break;
            case MenuEntry.Redo:
                Redo();
                break;
            case MenuEntry.SelectAll when PickAllChanges():
                break;
            case MenuEntry.SelectAll when !ShowingOptions && !ShowingDiff:
                tab.Selected.UnionWith(tab.Entries.Select(_ => _.FullPath));
                break;
            case (int) Command.Options:
                ShowingOptions = true;
                TypingIn = Typing.Rows;
                ShowOptions(OptionsShown);
                break;
            case (int) Command.ReopenClosedTab:
                ReopenClosedTab();
                break;
            case (int) Command.DuplicateTab:
                DuplicateTab(tab);
                break;
            case (int) Command.MoveTabLeft:
                MoveTab(Active, Active - 1);
                break;
            case (int) Command.MoveTabRight:
                MoveTab(Active, Active + 1);
                break;
            case (int) Command.PinFolder:
                TogglePin(tab.Folder);
                break;
            case (int) Command.Search:
                // Over a diff, the key finds in the diff: the folder's rows are under it.
                ShowingOptions = false;
                if (CanFindInDiff)
                {
                    OpenDiffFind();
                    break;
                }

                TypingIn = Typing.Search;
                break;
            case (int) Command.FindInFiles:
                FindInFiles();
                break;
            case (int) Command.FindNext:
                FindStep(true);
                break;
            case (int) Command.FindPrevious:
                FindStep(false);
                break;
            case (int) Command.NewTab:
                Show(AddTab(tab.Folder));
                break;
            case (int) Command.NewWindow:
                NewWindow(tab);
                break;
            case (int) Command.CloseWindow:
                Close();
                break;
            case (int) Command.MoveTabToNewWindow:
                Windows?.MoveToNew(this, tab);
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
                else if (tab.InZip)
                {
                    OpenFromZip(tab, picked);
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
            case (int) Command.OpenInEditor:
                EditPicked(picked);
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
                ShowHidden(!settings.ShowHidden);
                break;
            case (int) Command.Reveal:
                head.Reveal(Revealed(tab, picked));
                break;
            case (int) Command.Terminal:
                OpenTerminal(picked is [{ IsDirectory: true } folder] ? folder.FullPath : tab.Folder);
                break;
            case (int) Command.NewFolder:
                NewFolder();
                break;
            // A file promoted to a repository's root is a shortcut to it there, which is not
            // where to rename it or delete it, as its menu says by not offering to.
            case (int) Command.Rename:
                if (picked is [{Promoted: false} renamed])
                {
                    Rename(renamed);
                }

                break;
            case (int) Command.Trash:
                if (!picked.Any(_ => _.Promoted))
                {
                    Trash(picked);
                }

                break;
            case (int) Command.Compress:
                Compress(tab, picked);
                break;
            case (int) Command.ExtractAll:
                Extract(tab, picked, false);
                break;
            case (int) Command.ExtractHere:
                Extract(tab, picked, true);
                break;
            case (int) Command.ExtractTo:
                ExtractTo(tab, picked);
                break;
            case (int) Command.ViewAsIcons:
                ShowIcons(tab, true);
                break;
            case (int) Command.ViewAsList:
                ShowIcons(tab, false);
                break;
            case (int) Command.Fetch:
                Fetch();
                break;
            case (int) Command.Pull:
                Pull();
                break;
            case (int) Command.Push:
                Push();
                break;
            case (int) Command.Discard:
                Discard();
                break;
            case (int) Command.SyncFork:
                SyncFork();
                break;
            case (int) Command.SwitchToDefault:
                SwitchToDefault();
                break;
            case (int) Command.UpdateFromDefault:
                UpdateFromDefault();
                break;
            case (int) Command.SwitchBranch:
                SwitchBranch();
                break;
            case (int) Command.NewBranch:
                NewBranch();
                break;
            case (int) Command.Worktrees:
                Worktrees();
                break;
            case (int) Command.Merge:
                MergeInto(GitMerging.Kind.Merge);
                break;
            case (int) Command.Squash:
                MergeInto(GitMerging.Kind.Squash);
                break;
            case (int) Command.Rebase:
                MergeInto(GitMerging.Kind.Rebase);
                break;
            case (int) Command.CleanUpBranches:
                CleanUpBranches();
                break;
            case (int) Command.Clone:
                CloneRepository();
                break;
            case (int) Command.Palette:
                CommandPalette();
                break;
            case (int) Command.ShowChanges:
                ShowPane(GitPane.Changes);
                break;
            case (int) Command.ShowHistory:
                ShowPane(GitPane.History);
                break;
            case (int) Command.Commit:
                Commit();
                break;
            case (int) Command.Stash:
                StashAll();
                break;
            case (int) Command.UpdateNugets:
                UpdateNugets(false);
                break;
            case (int) Command.UpdateNugetsAndBuild:
                UpdateNugets(true);
                break;
            case (int) Command.PreviewNugets:
                PreviewNugets();
                break;
            case (int) Command.UpdateNpm:
                UpdateNpm(false);
                break;
            case (int) Command.UpdateNpmAndBuild:
                UpdateNpm(true);
                break;
            case (int) Command.Purge:
                Purge();
                break;
            case (int) Command.CheckForUpdates:
                CheckForUpdates();
                break;
            case (int) Command.StagePicked:
                StagePicked(tab, picked, true);
                break;
            case (int) Command.UnstagePicked:
                StagePicked(tab, picked, false);
                break;
            case (int) Command.CommitPicked:
                CommitPicked(tab, picked);
                break;
            case (int) Command.DiscardPicked:
                DiscardPicked(tab, picked);
                break;
            case (int) Command.IgnorePicked:
                IgnorePicked(tab, picked);
                break;
            case (int) Command.Tag:
                Tag();
                break;
            case (int) Command.PullRequest:
                CreatePullRequest();
                break;
        }

        Dirty = true;
    }

    // What can be run with Find Results in front: the tabs' and the window's own commands, and
    // the results'. The rest are a folder's, and it has none.
    static bool ForResults(int id) =>
        id is MenuEntry.Copy or MenuEntry.Undo or MenuEntry.Redo ||
        (Command) id is
        Command.NewTab or
        Command.NewWindow or
        Command.CloseTab or
        Command.CloseWindow or
        Command.NextTab or
        Command.PreviousTab or
        Command.ReopenClosedTab or
        Command.MoveTabLeft or
        Command.MoveTabRight or
        Command.Options or
        Command.Palette or
        Command.Refresh or
        Command.FindInFiles or
        Command.FindNext or
        Command.FindPrevious or
        Command.Home or
        Command.GoTo or
        Command.Clone or
        Command.CheckForUpdates;

    // What is picked, in the order shown.
    static List<FileEntry> Picked(BrowserTab tab) =>
        tab.Entries.Where(_ => tab.Selected.Contains(_.FullPath)).ToList();

    void ContextMenu(InputEvent input)
    {
        var tab = Tab;
        var hit = HitAt(input.X, input.Y);
        if (picker is { } shown)
        {
            PickerMenu(shown, hit, input);
            return;
        }

        if (IsPane(hit.Kind))
        {
            if (hit.Tab == tab)
            {
                PaneMenu(hit, input);
            }

            return;
        }

        if (hit is {Kind: HitKind.Action, Action: { } action})
        {
            ActionMenu(action, input);
            return;
        }

        switch (hit.Kind)
        {
            case HitKind.Tab:
                TabMenu(hit, input);
                return;
            case HitKind.Place:
            case HitKind.Crumb when hit.Tab == tab:
                FolderMenu(hit, input);
                return;
            case HitKind.Header when hit.Tab == tab:
                HeaderMenu(input);
                return;
            case HitKind.FoundRow when hit.Tab == tab:
                FoundMenu(hit, input);
                return;
            case HitKind.DiffRow or HitKind.DiffTick when hit.Tab == tab:
                DiffMenu(hit, input);
                return;
            case HitKind.DiffArea or HitKind.DiffClose or HitKind.DiffButton or HitKind.DiffOptions or HitKind.DiffExpandUp or HitKind.DiffExpandDown or HitKind.DiffFindButton:
                return;
        }

        List<MenuEntry> items;
        List<string> apps = [];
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
            if (tab.InZip)
            {
                items = ZipRowMenu(picked);
            }
            else
            {
                apps = AddOpenWithMenu(items, picked);

                // Text files, in the editor of Settings, where there is one: with none it would
                // do as Open does.
                if (AllText(picked) &&
                    Editors.Chosen(settings) is { } editor)
                {
                    items.Add(new((int) Command.OpenInEditor, $"Open in {editor.Name}"));
                }

                if (picked.Any(_ => _.IsDirectory))
                {
                    items.Add(new((int) Command.OpenInTab, "Open in New Tab"));
                }

                // Something the search box found is somewhere beneath: its folder is a click away.
                if (tab.Filter.Length > 0 &&
                    single)
                {
                    items.Add(new(showInFolder, "Show in Enclosing Folder"));
                }

                items.Add(MenuEntry.Line());
                items.Add(new((int) Command.Reveal, "Reveal in Finder"));
                items.Add(new((int) Command.Terminal, "Open in Terminal"));
                items.Add(new((int) Command.CopyPath, single ? "Copy Path" : "Copy Paths"));
                if (picked is [{IsDirectory: true} folder])
                {
                    items.Add(new(pinPicked, PinTitle(IsPinned(folder.FullPath))));
                }

                items.Add(MenuEntry.Line());
                AddArchiveMenu(items, picked);
                items.Add(MenuEntry.Line());
                AddGitMenu(items, tab, picked);
                var promoted = picked.Any(_ => _.Promoted);
                items.Add(new((int) Command.Rename, "Rename…", Disabled: !single || promoted));
                items.Add(new((int) Command.Trash, "Move to Trash", Disabled: promoted));
                items.Add(MenuEntry.Line());
                items.Add(new((int) Command.Palette, "Command Palette…"));
            }
        }
        else if (hit.Kind == HitKind.List && tab.InZip)
        {
            tab.Selected.Clear();
            items = ZipListMenu(tab);
        }
        else if (hit.Kind == HitKind.List)
        {
            tab.Selected.Clear();
            items =
            [
                new((int) Command.NewFolder, "New Folder…"),
                new(MenuEntry.Paste, "Paste", Disabled: PastedFiles().Count == 0),
                new((int) Command.MoveHere, "Move Items Here", Disabled: PastedFiles().Count == 0),
                MenuEntry.Line(),
                new((int) Command.Reveal, "Reveal in Finder"),
                new((int) Command.Terminal, "Open in Terminal"),
                new((int) Command.CopyPath, "Copy Path"),
                MenuEntry.Line()
            ];
            AddGitMenu(items, tab, []);
            items.AddRange(
            [
                new((int) Command.ToggleHidden, "Show Hidden Files", Checked: settings.ShowHidden),
                new((int) Command.Refresh, "Refresh"),
                MenuEntry.Line(),
                new((int) Command.ViewAsIcons, "as Icons", Checked: ShowsIcons(tab)),
                new((int) Command.ViewAsList, "as List", Checked: !ShowsIcons(tab)),
                MenuEntry.Line()
            ]);
            AddSortMenu(items, tab);
            items.Add(MenuEntry.Line());
            items.Add(new((int) Command.Palette, "Command Palette…"));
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
        switch (chosen)
        {
            case 0:
                break;
            case showInFolder:
                if (Picked(tab) is [var found])
                {
                    ShowInFolder(found);
                }

                break;
            case pinPicked:
                if (Picked(tab) is [var pinned])
                {
                    TogglePin(pinned.FullPath);
                }

                break;
            case openWithOther:
                OpenWithOther(Picked(tab));
                break;
            case >= openWithBase when chosen - openWithBase < apps.Count:
                OpenWith(apps[chosen - openWithBase], Picked(tab));
                break;
            case >= sortBase:
                SortBy((SortColumn) (chosen - sortBase));
                break;
            default:
                Run(chosen);
                break;
        }

        Dirty = true;
    }

    // Ids of the rows' menu that are no command of the menu bar's.
    const int showInFolder = 4000;
    const int pinPicked = 4001;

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
        else if (Zip.Split(path) is {Inner.Length: > 0} inZip &&
                 Zip.Find(inZip) is var kind and not Zip.Kind.Missing &&
                 Path.GetDirectoryName(path) is { } within)
        {
            // Somewhere in a zip: a folder of it is gone into, and a file shown in its folder.
            if (kind == Zip.Kind.Folder)
            {
                Navigate(Path.TrimEndingDirectorySeparator(path));
            }
            else
            {
                Navigate(within, path);
            }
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

        history.RecordCreated("new folder", [path]);

        // The search box emptied, as what was made may not match it, and is what is to be seen.
        if (tab.Filter.Length > 0)
        {
            SetFilter(tab, "");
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

        // Beside what it was: something the search box found is in a folder beneath.
        var path = Path.Combine(entry.Folder, name);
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

        history.RecordRename(entry.FullPath, path);
        tab.SelectWhenRead = path;
        Load(tab);
        SearchAgain(tab);
    }

    // What the search box found beneath the folder is found again, once something that may be
    // among it has been renamed or put in the Trash.
    void SearchAgain(BrowserTab tab)
    {
        if (tab.Filter.Length > 0)
        {
            SetFilter(tab, tab.Filter);
        }
    }

    // To the Trash, where it can be put back from, by Undo or in Finder, so nothing is asked
    // first, as Finder asks nothing.
    void Trash(List<FileEntry> picked)
    {
        var moved = files.Recycle(IntPtr.Zero, picked.Select(_ => _.FullPath).ToList());
        history.RecordDelete(moved
            .Where(_ => _.InBin != null)
            .Select(_ => (_.Original, _.InBin!))
            .ToList());
        var failed = picked
            .Where(entry => !moved.Any(_ => _.Original == entry.FullPath))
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
        SearchAgain(Tab);
    }
}
