// A repository's worktrees, listed in a picker: going to one, adding one, and renaming or
// deleting one that was added. What each does to the repository is the core's.

sealed partial class Browser
{
    const int worktreeOpen = 1;
    const int worktreeCopyName = 2;
    const int worktreeCopyFolder = 3;
    const int worktreeRename = 4;
    const int worktreeDelete = 5;

    void Worktrees()
    {
        if (One("Worktrees") is not { } repo)
        {
            return;
        }

        var main = repo;
        var opened = new Picker
        {
            Title = $"Worktrees of “{BrowserTab.NameOf(repo)}”",
            Placeholder = "Filter worktrees",
            Message = "Reading the worktrees…",
            Accept = "Go To",
            Picked = row =>
            {
                if (row.Value is GitWorktrees.Worktree worktree)
                {
                    GoToWorktree(main, worktree);
                }
            },
            Buttons =
            [
                new("New Worktree…", NewWorktree)
            ],
            Menu = WorktreeMenu,
            MenuPicked = (row, id) => WorktreeMenuPicked(main, row, id)
        };
        Pick(opened);
        Read(
            () => (Main: GitWorktrees.MainFolder(repo), Listing: GitWorktrees.Read(repo, Cancel.None)),
            read =>
            {
                main = read.Main;
                Fill(opened, read.Listing.Worktrees.Select(WorktreeRow).ToList(), read.Listing.Error);
            });
    }

    static PickRow WorktreeRow(GitWorktrees.Worktree worktree)
    {
        var note = "";
        if (worktree.Missing)
        {
            note = "its folder has gone";
        }
        else if (worktree.Main)
        {
            note = "the main worktree";
        }
        else if (worktree.Locked)
        {
            note = "locked";
        }

        return new(worktree.Name)
        {
            Symbol = "folder",
            Note = note,
            Detail = worktree.CheckedOut,
            Value = worktree
        };
    }

    // One whose folder has gone still has its branch, to git, till it is removed.
    void GoToWorktree(string main, GitWorktrees.Worktree worktree)
    {
        if (!worktree.Missing)
        {
            Navigate(worktree.Path);
            return;
        }

        if (head.Ask(
                $"Remove the worktree “{worktree.Name}”?",
                $"Its folder has gone: {worktree.Path}\n\nRemoved, its branch can be checked out again.",
                ["Remove", "Cancel"],
                false) == 0)
        {
            GitIn("Remove worktree", main, cancel => GitWorktrees.Remove(main, worktree.Path, false, cancel));
        }
    }

    /// <summary>
    /// New worktree: asks for the branch, one there is or a new one made at the commit checked
    /// out, then the folder, beside the main worktree unless changed, and opens it in a tab.
    /// </summary>
    void NewWorktree()
    {
        ClosePicker();
        if (One("New worktree") is not { } repo)
        {
            return;
        }

        var answer = head.Prompt(
            "New Worktree",
            "The branch to check out in it: one there is, or the name of a new one, made at the commit checked out here.",
            "",
            "Next");
        if (answer?.Trim() is not {Length: > 0} name)
        {
            return;
        }

        Read(
            () => GitBranches.Read(repo, Cancel.None),
            listing =>
            {
                // A branch there is, by its own name or as its remote has it, or a new one.
                var branch = listing.All.FirstOrDefault(_ => _.Name == name) ??
                             listing.All.FirstOrDefault(_ => _.Remote && GitBranches.LocalName(_) == name);
                if (branch != null)
                {
                    AddWorktree(repo, branch);
                    return;
                }

                var folder = WorktreeFolder(GitWorktrees.FolderFor(GitWorktrees.MainFolder(repo), name), name);
                if (folder != null)
                {
                    GitIn("New worktree", repo, cancel => GitWorktrees.AddWithNewBranch(repo, name, folder, cancel), () => Show(AddTab(folder)));
                }
            });
    }

    void AddWorktree(string repo, GitBranches.Branch branch)
    {
        if (branch.Worktree is { } has)
        {
            Tell($"“{branch.Name}” is checked out in a worktree already", has);
            return;
        }

        var folder = WorktreeFolder(GitBranches.WorktreeFolder(repo, branch), branch.Name);
        if (folder != null)
        {
            GitIn("New worktree", repo, cancel => GitBranches.AddWorktree(repo, branch, folder, cancel), () => Show(AddTab(folder)));
        }
    }

    // Where a new worktree goes, offered beside the main one and named for it and the branch.
    // Null where it was left, or the folder is there already.
    string? WorktreeFolder(string offered, string branch)
    {
        var answer = head.Prompt("New Worktree", $"The folder “{branch}” is checked out in, which is made.", offered, "Create");
        if (answer?.Trim() is not {Length: > 0} typed)
        {
            return null;
        }

        var folder = Expanded(typed, home, Tab.Folder);
        if (Path.Exists(folder))
        {
            Tell("There is something at that path already", folder);
            return null;
        }

        return folder;
    }

    static List<MenuEntry> WorktreeMenu(PickRow row)
    {
        if (row.Value is not GitWorktrees.Worktree worktree)
        {
            return [];
        }

        // The main worktree is the repository itself, and one git has locked is not to be moved.
        var fixedInPlace = worktree.Main || worktree.Locked;
        return
        [
            new(worktreeOpen, "Open in New Tab", Disabled: worktree.Missing),
            MenuEntry.Line(),
            new(worktreeCopyName, "Copy Name"),
            new(worktreeCopyFolder, "Copy Folder"),
            MenuEntry.Line(),
            new(worktreeRename, "Rename…", Disabled: fixedInPlace || worktree.Missing),
            new(worktreeDelete, "Delete…", Disabled: fixedInPlace)
        ];
    }

    void WorktreeMenuPicked(string main, PickRow row, int id)
    {
        if (row.Value is not GitWorktrees.Worktree worktree)
        {
            return;
        }

        switch (id)
        {
            case worktreeCopyName:
                head.CopyText(worktree.Name);
                return;
            case worktreeCopyFolder:
                head.CopyText(worktree.Path);
                return;
        }

        ClosePicker();
        switch (id)
        {
            case worktreeOpen:
                Show(AddTab(worktree.Path));
                return;
            case worktreeRename:
                RenameWorktree(main, worktree);
                return;
            case worktreeDelete:
                DeleteWorktree(main, worktree);
                return;
        }
    }

    void RenameWorktree(string main, GitWorktrees.Worktree worktree)
    {
        var answer = head.Prompt("Rename Worktree", $"A new name for the folder “{worktree.Name}”. Its branch and changes go with it.", worktree.Name, "Rename");
        if (answer?.Trim() is not {Length: > 0} name ||
            name == worktree.Name)
        {
            return;
        }

        if (!IsName(name))
        {
            Tell("That can’t be a folder’s name", name);
            return;
        }

        var to = Path.Combine(Path.GetDirectoryName(worktree.Path) ?? main, name);
        LeaveWorktree(main, worktree);
        GitIn("Rename worktree", main, cancel => GitWorktrees.Move(main, worktree.Path, to, cancel));
    }

    // Deleted with its folder, and so with what is uncommitted in it, which is counted first.
    void DeleteWorktree(string main, GitWorktrees.Worktree worktree)
    {
        if (worktree.Missing)
        {
            GoToWorktree(main, worktree);
            return;
        }

        Read(
            () => reader(worktree.Path, Cancel.None)?.Changes ?? 0,
            changes =>
            {
                var lost = "Nothing in it is uncommitted.";
                if (changes > 0)
                {
                    lost = $"{GitState.CountOf(changes, "change")} in it not committed, which would be lost.";
                }

                if (head.Ask(
                        $"Delete the worktree “{worktree.Name}”?",
                        $"Its folder is deleted with it, and its branch stays. {lost}",
                        ["Cancel", "Delete"],
                        true) != 1)
                {
                    return;
                }

                LeaveWorktree(main, worktree);
                GitIn("Delete worktree", main, cancel => GitWorktrees.Remove(main, worktree.Path, true, cancel));
            });
    }

    // A tab in a worktree about to be moved or deleted goes to the main one first.
    void LeaveWorktree(string main, GitWorktrees.Worktree worktree)
    {
        foreach (var tab in Tabs.Where(_ => Locations.IsWithin(_.Folder, worktree.Path)))
        {
            tab.Back.Clear();
            tab.Forward.Clear();
            Go(tab, main, null);
        }
    }
}
