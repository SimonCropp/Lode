/// <summary>
/// The Git submenu of files, as folders have one of what is for a whole repository: what is
/// picked staged or unstaged, ticked to commit, discarded or ignored. A folder picked with a file
/// stands for all that has changed in it.
/// </summary>
static class FileGitMenu
{
    /// <summary>
    /// The submenu for <paramref name="paths"/>, or null where they aren't all in one repository
    /// in the code folder. What <paramref name="stateOf"/> last read of it says what there is to
    /// do, and what is done is to what is read then. <paramref name="showChanges"/> shows the
    /// Changes pane, for Commit; null where there is none to show, when it isn't offered.
    /// </summary>
    public static QuickMenu.Command? For(Control owner, Settings settings, IReadOnlyList<string> paths, Func<string, GitState?> stateOf, Action? showChanges)
    {
        if (settings.CodeDirectory is not { } top)
        {
            return null;
        }

        // By the folders they are in, which is one but for what a search found: the actions bar
        // has the menu made each time the selection changes, of thousands say.
        var folders = paths
            .Select(_ => Path.GetDirectoryName(_) ?? _)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (!folders.All(settings.IsCode))
        {
            return null;
        }

        var repos = folders
            .Select(_ => CodeCommands.RepoContaining(_, top))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (repos is not [{ } repo])
        {
            return null;
        }

        return QuickMenu.Submenu("Git", QuickMenu.Deferred(() => Commands(owner, repo, paths, stateOf, showChanges))) with
        {
            Glyph = Icons.Git
        };
    }

    static List<QuickMenu.Command?> Commands(Control owner, string repo, IReadOnlyList<string> paths, Func<string, GitState?> stateOf, Action? showChanges)
    {
        // Null where the repository hasn't been read, when nothing is known not to have changed.
        List<GitFile>? changed = null;
        if (stateOf(repo) is { } state)
        {
            var isAmong = Among(repo, paths);
            changed = state.Files
                .Where(_ => isAmong(_.Path) || IsInNewFolder(repo, _, paths))
                .ToList();
        }

        var any = changed is not {Count: 0};
        var untracked = changed is {Count: > 0} && changed.All(_ => _.Change == GitChange.Untracked);
        List<QuickMenu.Command?> commands =
        [
            new("Stage", () => Stage(repo, paths, true), any)
            {
                Glyph = Icons.New
            },
            new("Unstage", () => Stage(repo, paths, false), any && !untracked)
            {
                Glyph = Icons.Undo
            }
        ];
        if (showChanges != null)
        {
            commands.Add(
                new("Commit…", () => Commit(owner, repo, paths, showChanges), any)
                {
                    Glyph = Icons.Changes
                });
        }

        commands.AddRange(
        [
            null,
            new("Discard changes…", () => Discard(owner, repo, paths), any)
            {
                Glyph = Icons.Discard
            },
            // Git goes on tracking what it tracks already, whatever is ignored.
            new("Ignore", () => Ignore(owner, repo, paths), untracked)
        ]);
        return commands;
    }

    // Whether a file of the repository is one of those picked, or in a folder that is.
    static Func<string, bool> Among(string repo, IReadOnlyList<string> paths)
    {
        var files = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folders = paths
            .Where(Directory.Exists)
            .ToList();
        return path =>
        {
            var full = Path.Combine(repo, path.Replace('/', Path.DirectorySeparatorChar));
            return files.Contains(full) ||
                   folders.Any(_ => Locations.IsWithin(full, _));
        };
    }

    // A folder git doesn't track is the one entry, whichever of its files was picked.
    static bool IsInNewFolder(string repo, GitFile file, IReadOnlyList<string> paths)
    {
        if (file.Change != GitChange.Untracked)
        {
            return false;
        }

        var full = Path.Combine(repo, file.Path.Replace('/', Path.DirectorySeparatorChar));
        return paths.Any(_ => Locations.IsWithin(_, full));
    }

    static List<Change> Among(string repo, GitChanges changes, IReadOnlyList<string> paths)
    {
        var isAmong = Among(repo, paths);
        return changes.Files
            .Where(_ => isAmong(_.Path))
            .ToList();
    }

    /// <summary>
    /// Stages what has changed of files, or takes it back out of what is staged, in the Actions
    /// panel. Their ticks in Changes then follow what is staged.
    /// </summary>
    internal static Task Stage(string repo, IReadOnlyList<string> paths, bool stage)
    {
        var title = "Git unstage";
        if (stage)
        {
            title = "Git stage";
        }

        return ActionLog.Run(
            title,
            [repo],
            async (_, cancel) =>
            {
                var changes = await Task.Run(() => GitChanges.ReadOrWhyNot(repo, cancel), cancel);
                if (changes.Failure is { } failure)
                {
                    return CodeCommands.GitOutcome([new(repo, false, failure)]);
                }

                var found = Among(repo, changes, paths);

                // Staged, a file in conflict is settled, to git, whatever is left marked in it.
                if (found.FirstOrDefault(_ => _ is {Kind: GitChange.Conflicted, Settled: false}) is { } conflicted)
                {
                    return CodeCommands.GitOutcome([new(repo, false, $"{conflicted.Path} is in conflict: settle it in Changes first.")]);
                }

                CommitDrafts.Follow(repo, found.Select(_ => _.Path));
                var result = await Task.Run(
                    () =>
                    {
                        if (stage)
                        {
                            return GitChanges.Stage(repo, found, cancel);
                        }

                        return GitChanges.Unstage(repo, found, changes.HasCommits, cancel);
                    },
                    cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome([result]);
            });
    }

    // What has changed of the files, read afresh. Null, having said why, with none.
    static async Task<(GitChanges Changes, List<Change> Found)?> Read(Control owner, string repo, IReadOnlyList<string> paths)
    {
        var changes = await Task.Run(() => GitChanges.ReadOrWhyNot(repo, Cancel.None));
        if (owner.IsDisposed)
        {
            return null;
        }

        var found = Among(repo, changes, paths);
        if (changes.Failure == null &&
            found.Count > 0)
        {
            return (changes, found);
        }

        MessageBoxes.Show(owner, changes.Failure ?? "Nothing there has changed since the last commit.", "Git", MessageBoxButtons.OK, MessageBoxIcon.Information);
        return null;
    }

    static async void Commit(Control owner, string repo, IReadOnlyList<string> paths, Action showChanges) =>
        await TickToCommit(owner, repo, paths, showChanges);

    /// <summary>
    /// Shows Changes with the files ticked and nothing else: committed once a summary is typed,
    /// never straight away.
    /// </summary>
    internal static async Task TickToCommit(Control owner, string repo, IReadOnlyList<string> paths, Action showChanges)
    {
        if (await Read(owner, repo, paths) is not var (changes, found))
        {
            return;
        }

        var ticked = found
            .Select(_ => _.Path)
            .ToHashSet(StringComparer.Ordinal);
        var draft = CommitDrafts.Of(repo);
        CommitDrafts.SetTicks(repo, changes.Files.Select(_ => _.Path).Where(_ => !ticked.Contains(_)), false);

        // One with some of its lines picked keeps them.
        CommitDrafts.SetTicks(repo, ticked.Where(_ => draft.TickOf(_) != null), true);
        showChanges();
    }

    static async void Discard(Control owner, string repo, IReadOnlyList<string> paths) =>
        await DiscardChanges(owner, repo, paths);

    /// <summary>
    /// Puts the files back as the last commit has them, having asked, the files as they are going
    /// to the Recycle Bin first, as Changes does.
    /// </summary>
    internal static async Task DiscardChanges(Control owner, string repo, IReadOnlyList<string> paths)
    {
        if (await Read(owner, repo, paths) is not var (changes, found))
        {
            return;
        }

        if (changes.Merging)
        {
            MessageBoxes.Show(owner, "Nothing is discarded part way through a merge. Commit it, or abort it, first.", "Git", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var what = $"the changes to {found[0].Path}";
        if (found.Count > 1)
        {
            what = $"the changes to {found.Count:N0} files";
        }

        if (ChangesPane.AskDiscard(owner, $"Discard {what}?\n\nThe files as they are now go to the Recycle Bin.") != DialogResult.OK)
        {
            return;
        }

        var onDisk = await Task.Run(() => GitChanges.OnDisk(repo, found));
        if (owner.IsDisposed ||
            !await DiffView.Recycler(owner.Handle)(onDisk))
        {
            return;
        }

        await ActionLog.Run(
            "Git discard",
            [repo],
            async (_, cancel) =>
            {
                var result = await Task.Run(() => GitChanges.Restore(repo, found, changes.HasCommits, cancel), cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome([result]);
            });
    }

    static void Ignore(Control owner, string repo, IReadOnlyList<string> paths)
    {
        try
        {
            foreach (var path in paths)
            {
                var relative = Path.GetRelativePath(repo, path).Replace('\\', '/');
                if (Directory.Exists(path))
                {
                    GitChanges.AddIgnoreLine(repo, GitChanges.IgnoreFolderLine(relative));
                }
                else
                {
                    GitChanges.AddIgnoreLine(repo, GitChanges.IgnoreLine(relative));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageBoxes.Show(owner, exception.Message, "Git", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        GitCache.MarkStale([repo]);
    }
}
