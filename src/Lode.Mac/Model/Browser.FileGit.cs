// Git's part of the menus over a repository's rows: what is picked staged and unstaged, committed,
// discarded and ignored, and, with nothing picked, all there is in the folder shown. A folder
// stands for all that has changed in it.

sealed partial class Browser
{
    // The Git submenu, and the line after it: nothing outside a repository. What the tab last read
    // of the repository says what there is to do, and what is done is to what is read then.
    static void AddGitMenu(List<MenuEntry> items, BrowserTab tab, List<FileEntry> picked)
    {
        if (tab.Git.Repo is not { } repo ||
            tab.InZip)
        {
            return;
        }

        var parent = items.Count;
        items.Add(new(0, "Git"));
        var changed = Changed(tab, repo, Folders(tab, picked));
        var unchanged = changed is {Count: 0};
        var all = "";
        if (picked.Count == 0)
        {
            all = " All";
            if (!Locations.Same(tab.Folder, repo))
            {
                all = " All in This Folder";
            }
        }

        items.Add(new((int) Command.StagePicked, $"Stage{all}", parent, Disabled: unchanged));
        items.Add(new((int) Command.UnstagePicked, $"Unstage{all}", parent, Disabled: changed?.All(_ => _.Change is GitChange.Untracked) == true));
        if (picked.Count == 0)
        {
            items.Add(new((int) Command.Commit, "Commit…", parent, Disabled: tab.Git.State is {Changes: 0}));
            items.Add(new((int) Command.Stash, "Stash All Changes…", parent, Disabled: tab.Git.State is {Changes: 0}));
            items.Add(new((int) Command.Discard, "Discard All Changes…", parent, Disabled: tab.Git.State is {Changes: 0}));
            items.Add(MenuEntry.Line(parent));
            items.Add(new((int) Command.Fetch, "Fetch", parent));
            items.Add(new((int) Command.Pull, "Pull", parent));
            items.Add(new((int) Command.Push, "Push", parent));
            items.Add(new((int) Command.SwitchBranch, "Switch Branch…", parent));
        }
        else
        {
            items.Add(new((int) Command.CommitPicked, "Commit…", parent, Disabled: unchanged));
            items.Add(new((int) Command.DiscardPicked, "Discard Changes…", parent, Disabled: unchanged));

            // Git goes on tracking what it tracks already, whatever is ignored.
            var ignorable = changed is {Count: > 0} && changed.All(_ => _.Change == GitChange.Untracked);
            items.Add(new((int) Command.IgnorePicked, "Ignore", parent, Disabled: !ignorable));
        }

        items.Add(MenuEntry.Line());
    }

    // What a command over the rows is for: the files and folders picked, or the folder shown.
    static List<string> Folders(BrowserTab tab, List<FileEntry> picked)
    {
        if (picked.Count == 0)
        {
            return [tab.Folder];
        }

        return picked
            .Select(_ => _.FullPath)
            .ToList();
    }

    // What has changed at some paths or beneath them, as the tab last read it. Null where the
    // repository couldn't be read, when nothing is known not to have.
    static List<GitFile>? Changed(BrowserTab tab, string repo, List<string> paths)
    {
        if (tab.Git.State is not { } state)
        {
            return null;
        }

        // A folder git doesn't track is the one entry, whatever in it was picked.
        return state.Files
            .Where(
                file =>
                {
                    var full = FullPath(repo, file.Path);
                    return paths.Any(_ => Locations.IsWithin(full, _) || file.Change == GitChange.Untracked && Locations.IsWithin(_, full));
                })
            .ToList();
    }

    static string FullPath(string repo, string path) =>
        Path.Combine(repo, path.Replace('/', Path.DirectorySeparatorChar));

    // What has changed at some paths, or beneath them, read afresh, and handed on where there is
    // any.
    void WithChanges(string title, BrowserTab tab, List<FileEntry> picked, Action<string, RepoPanes, List<Change>> then)
    {
        var paths = Folders(tab, picked);
        if (One(title) is not { } repo)
        {
            return;
        }

        ReadChanges(
            repo,
            () =>
            {
                var state = PanesOf(repo);
                if (state.Changes.Failure is { } failure)
                {
                    Tell("Git couldn’t read what has changed", failure);
                    return;
                }

                var found = state.Changes.Files
                    .Where(change => paths.Any(_ => Locations.IsWithin(FullPath(repo, change.Path), _)))
                    .ToList();
                if (found.Count == 0)
                {
                    Tell($"Nothing to {title.ToLowerInvariant()}", "Nothing there has changed since the last commit.");
                    return;
                }

                then(repo, state, found);
            });
    }

    void StagePicked(BrowserTab tab, List<FileEntry> picked, bool stage)
    {
        var title = "Unstage";
        if (stage)
        {
            title = "Stage";
        }

        WithChanges(title, tab, picked, (repo, state, found) => StageChanges(repo, state, found, stage));
    }

    /// <summary>
    /// Stages files, or takes them back out of what is staged. Their ticks in Changes, and those
    /// of the rest that nobody has set, then follow what is staged.
    /// </summary>
    void StageChanges(string repo, RepoPanes state, IReadOnlyList<Change> changes, bool stage)
    {
        // Staged, a file in conflict is settled, to git, whatever is left marked in it.
        if (changes.FirstOrDefault(_ => _ is {Kind: GitChange.Conflicted, Settled: false}) is { } conflicted)
        {
            Tell($"“{conflicted.Path}” is in conflict", "Settle it in an editor, or right-click it in Changes to use one side’s file.");
            return;
        }

        CommitDrafts.Follow(repo, changes.Select(_ => _.Path));
        if (stage)
        {
            GitIn("Stage", repo, cancel => GitChanges.Stage(repo, changes, cancel));
            return;
        }

        var hasCommits = state.Changes.HasCommits;
        GitIn("Unstage", repo, cancel => GitChanges.Unstage(repo, changes, hasCommits, cancel));
    }

    // Changes shown with what is picked ticked and nothing else, and the keyboard in the summary:
    // committed once that is typed, never straight away.
    void CommitPicked(BrowserTab tab, List<FileEntry> picked) =>
        WithChanges(
            "Commit",
            tab,
            picked,
            (repo, state, found) =>
            {
                var draft = CommitDrafts.Of(repo);
                var paths = found
                    .Select(_ => _.Path)
                    .ToHashSet(StringComparer.Ordinal);
                CommitDrafts.SetTicks(repo, state.Changes.Files.Select(_ => _.Path).Where(_ => !paths.Contains(_)), false);

                // One with some of its lines picked keeps them.
                CommitDrafts.SetTicks(repo, paths.Where(_ => draft.TickOf(_) != null), true);
                AskForPane(GitPane.Changes);
                ShowingOptions = false;
                TypingIn = Typing.Summary;
            });

    void DiscardPicked(BrowserTab tab, List<FileEntry> picked) =>
        WithChanges(
            "Discard",
            tab,
            picked,
            (repo, state, found) =>
            {
                if (state.Changes.Merging)
                {
                    Tell("Nothing is discarded part way through a merge", "Commit it, or abort it, first.");
                    return;
                }

                DiscardChanges(repo, state, found);
            });

    void IgnorePicked(BrowserTab tab, List<FileEntry> picked)
    {
        if (tab.Git.Repo is not { } repo)
        {
            return;
        }

        var lines = new List<string>();
        foreach (var entry in picked)
        {
            var path = Path.GetRelativePath(repo, entry.FullPath).Replace('\\', '/');
            if (entry.IsDirectory)
            {
                lines.Add(GitChanges.IgnoreFolderLine(path));
            }
            else
            {
                lines.Add(GitChanges.IgnoreLine(path));
            }
        }

        if (lines.Count > 0)
        {
            Ignore(repo, string.Join('\n', lines));
        }
    }
}
