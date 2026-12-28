// The files of Changes picked: one by a click, more with Command and Shift, as the rows are, or
// by the arrows, and ticked, opened and discarded together.

sealed partial class Browser
{
    // Whether the keyboard is on the files of Changes, which it is once one is clicked or the pane
    // is asked for, until something else is clicked.
    bool paneKeys;

    static List<Change> PickedChanges(RepoPanes state) =>
        state.Changes.Files
            .Where(_ => state.PickedPaths.Contains(_.Path))
            .ToList();

    static void PickChange(RepoPanes state, string path)
    {
        state.PickedPaths.Clear();
        state.PickedPaths.Add(path);
        state.FocusPath = path;
        state.AnchorPath = path;
    }

    // Each path once: a file taken out of git and still on disk has two rows, picked as one.
    static List<string> ChangePaths(RepoPanes state) =>
        state.Changes.Files
            .Select(_ => _.Path)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    // The run of files from the one picking started at to another, or that one alone where the
    // first is no longer listed.
    static void PickChangesTo(RepoPanes state, string path)
    {
        var paths = ChangePaths(state);
        var to = paths.IndexOf(path);
        var from = -1;
        if (state.AnchorPath is { } anchor)
        {
            from = paths.IndexOf(anchor);
        }

        if (from < 0 ||
            to < 0)
        {
            PickChange(state, path);
            return;
        }

        state.PickedPaths.Clear();
        for (var index = Math.Min(from, to); index <= Math.Max(from, to); index++)
        {
            state.PickedPaths.Add(paths[index]);
        }

        state.FocusPath = path;
    }

    void ClickChange(string repo, RepoPanes state, Change change, InputEvent input)
    {
        if (input.Modifiers.HasFlag(InputModifiers.Command))
        {
            if (!state.PickedPaths.Remove(change.Path))
            {
                state.PickedPaths.Add(change.Path);
            }

            state.FocusPath = change.Path;
            state.AnchorPath = change.Path;
        }
        else if (input.Modifiers.HasFlag(InputModifiers.Shift))
        {
            PickChangesTo(state, change.Path);
        }
        else
        {
            PickChange(state, change.Path);
        }

        // The diff is of the one clicked, where that left it picked.
        if (state.PickedPaths.Contains(change.Path))
        {
            ShowDiff(repo, state, change, null);
        }

        if (input is
            {
                Clicks: >= 2,
                Modifiers: InputModifiers.None
            } &&
            change.Kind != GitChange.Deleted)
        {
            head.Open(FullPath(repo, change.Path));
        }
    }

    // A tick clicked is for every file picked where it is on one of several, and otherwise for its
    // own alone.
    static void ClickTick(string repo, RepoPanes state, string path)
    {
        var tick = CommitDrafts.Of(repo).TickOf(path) == false;
        if (state.PickedPaths.Count > 1 &&
            state.PickedPaths.Contains(path))
        {
            CommitDrafts.SetTicks(repo, state.PickedPaths.ToList(), tick);
            return;
        }

        CommitDrafts.SetTicks(repo, [path], tick);
    }

    // The keys the files of Changes have a use for. The rest are left to the diff beside them, or
    // to the rows.
    bool ChangesKey(InputEvent input)
    {
        if (!paneKeys ||
            Pane != GitPane.Changes ||
            Tab.Git.Repo is not { } repo)
        {
            return false;
        }

        var state = PanesOf(repo);
        if (state.Changes.Failure != null ||
            state.Changes.Files.Count == 0)
        {
            return false;
        }

        switch (input.Id)
        {
            case KeyCodes.Up:
                MoveChange(repo, state, -1, input.Modifiers.HasFlag(InputModifiers.Shift));
                return true;
            case KeyCodes.Down:
                MoveChange(repo, state, 1, input.Modifiers.HasFlag(InputModifiers.Shift));
                return true;
            case KeyCodes.Space when state.PickedPaths.Count > 0:
                if (!state.Changes.Merging)
                {
                    // All as the one the keyboard is on becomes.
                    var focus = state.FocusPath;
                    if (focus == null ||
                        !state.PickedPaths.Contains(focus))
                    {
                        focus = state.PickedPaths.First();
                    }

                    ClickTick(repo, state, focus);
                }

                return true;
            case KeyCodes.Return or KeyCodes.Enter when state.PickedPaths.Count > 0:
                foreach (var change in PickedChanges(state).Where(_ => _.Kind != GitChange.Deleted))
                {
                    head.Open(FullPath(repo, change.Path));
                }

                return true;
            case KeyCodes.Escape when ShownDiff == null && state.PickedPaths.Count > 0:
                state.PickedPaths.Clear();
                state.FocusPath = null;
                state.AnchorPath = null;
                return true;
        }

        return false;
    }

    void MoveChange(string repo, RepoPanes state, int by, bool extend)
    {
        var paths = ChangePaths(state);
        var from = -1;
        if (state.FocusPath is { } focus)
        {
            from = paths.IndexOf(focus);
        }

        // With none under the keyboard yet, down starts at the top and up at the bottom.
        var to = Math.Clamp(from + by, 0, paths.Count - 1);
        if (from < 0 &&
            by < 0)
        {
            to = paths.Count - 1;
        }

        var path = paths[to];
        if (extend)
        {
            PickChangesTo(state, path);
        }
        else
        {
            PickChange(state, path);
        }

        // Brought into view, a line at a time.
        var line = 0;
        while (state.Changes.Files[line].Path != path)
        {
            line++;
        }

        state.ChangesFirst = Math.Clamp(state.ChangesFirst, Math.Max(0, line - Math.Max(1, state.ChangesFit) + 1), line);
        ShowDiff(repo, state, state.Changes.Files[line], null);
    }

    // Edit > Select All, with the keyboard on the files of Changes.
    bool PickAllChanges()
    {
        if (!paneKeys ||
            TypingIn != Typing.Rows ||
            Pane != GitPane.Changes ||
            Tab.Git.Repo is not { } repo ||
            PanesOf(repo) is not {Changes: {Failure: null, Files.Count: > 0}} state)
        {
            return false;
        }

        state.PickedPaths.UnionWith(state.Changes.Files.Select(_ => _.Path));
        state.FocusPath ??= state.Changes.Files[0].Path;
        state.AnchorPath ??= state.FocusPath;
        return true;
    }

    // The menu of several files picked: what makes sense of them all.
    void SeveralChangesMenu(string repo, RepoPanes state, List<Change> picked, InputEvent input)
    {
        var changes = state.Changes;
        var conflicted = picked.Any(_ => _.Kind == GitChange.Conflicted);
        var untracked = picked.All(_ => _.Kind == GitChange.Untracked);
        List<MenuEntry> items =
        [
            new(changeStage, "Stage", Disabled: conflicted || !picked.Any(_ => _.Unstaged)),
            new(changeUnstage, "Unstage", Disabled: conflicted || !picked.Any(_ => _.Staged)),
            MenuEntry.Line(),
            new(changeDiscard, "Discard Changes…", Disabled: changes.Merging || conflicted),
            MenuEntry.Line(),
            new(changeOpen, "Open", Disabled: picked.All(_ => _.Kind == GitChange.Deleted)),
            new(changeCopyPath, "Copy Paths"),
            MenuEntry.Line(),
            new(changeIgnore, "Ignore Files", Disabled: !untracked)
        ];
        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case changeStage:
                StageChanges(repo, state, picked, true);
                break;
            case changeUnstage:
                StageChanges(repo, state, picked, false);
                break;
            case changeDiscard:
                DiscardChanges(repo, state, picked);
                break;
            case changeOpen:
                foreach (var change in picked.Where(_ => _.Kind != GitChange.Deleted))
                {
                    head.Open(FullPath(repo, change.Path));
                }

                break;
            case changeCopyPath:
                head.CopyText(string.Join('\n', picked.Select(_ => FullPath(repo, _.Path))));
                break;
            case changeIgnore:
                Ignore(repo, string.Join('\n', picked.Select(_ => GitChanges.IgnoreLine(_.Path))));
                break;
        }
    }
}
