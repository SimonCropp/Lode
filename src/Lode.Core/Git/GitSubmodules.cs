/// <summary>
/// Submodules kept checked out at the commits the repository records for them, through what
/// moves those, as git pull --recurse-submodules keeps them: Sync fork, a pull, a switch. Git, as
/// Lode runs it, moves only the commit recorded, leaving each submodule's folder at the one it
/// had: every submodule upstream had moved on was then listed as changed, and committing
/// everything would have put it back.
/// </summary>
static class GitSubmodules
{
    /// <summary>
    /// Runs <paramref name="change"/>, then checks each submodule it moved out at the commit now
    /// recorded for it, as git submodule update --recursive does, fetching it if need be: only
    /// those that had the commit recorded for them checked out before. One at another commit,
    /// moved there by hand to try something say, is left where it is, as is one not checked out
    /// at all. What git said of it is added to what the change gives, which stays as it was,
    /// done or not, as the change is: one that couldn't be checked out says so, and how to do it
    /// once what stopped it is put right.
    /// </summary>
    internal static CodeCommands.RepoResult KeepingInStep(string repo, Cancel cancel, Func<CodeCommands.RepoResult> change)
    {
        // Most repositories have none, and nothing more is asked of git for them.
        if (!File.Exists(Path.Combine(repo, ".gitmodules")))
        {
            return change();
        }

        var before = InStep(repo);
        var result = change();
        if (before.Count == 0)
        {
            return result;
        }

        // Read whether cancelled meanwhile or not, as the change, once begun, was left to its
        // end: the update then says it was cancelled, rather than nothing being said.
        var after = Recorded(repo);
        var moved = before
            .Where(_ => after.TryGetValue(_.Key, out var now) && now != _.Value)
            .Select(_ => _.Key)
            .ToList();
        if (moved.Count == 0)
        {
            return result;
        }

        // Literal, so a path like [x] isn't taken as a pattern.
        var update = CodeCommands.Git(repo, cancel, network: true, ["--literal-pathspecs", "submodule", "update", "--recursive", "--", .. moved]);
        var said = update.Output;
        if (!update.Succeeded)
        {
            said = $"Couldn't check every submodule out at the commit now recorded for it, so those that weren't are as they were: git submodule update --recursive does it once what stopped it is put right.\n{update.Output}";
        }

        return result with
        {
            Output = $"{result.Output}\n{said}".Trim()
        };
    }

    // The submodules the index records, by path, that are checked out at the commit it records
    // for them.
    static Dictionary<string, string> InStep(string repo) =>
        Recorded(repo)
            .Where(_ => IsCheckedOutAt(Path.Combine(repo, _.Key.Replace('/', Path.DirectorySeparatorChar)), _.Value))
            .ToDictionary(StringComparer.Ordinal);

    // The submodules the index records, each by its path, with the commit recorded for it. Read
    // from the index's own file, as it is kept read: git ls-files listed every file in it, for
    // a large repository hundreds of thousands of lines, twice for each switch. Git only where
    // the file is one Lode doesn't read, split say.
    static Dictionary<string, string> Recorded(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is { } git)
            {
                return RecordedIn(IndexFile.Read(git));
            }
        }
        catch (Exception exception)
            when (InProcessState.IsUnreadable(exception))
        {
        }

        return RecordedByGit(repo);
    }

    // A submodule's mode, 160000, and one in conflict at a stage other than 0, which is left for
    // the conflict to settle.
    static Dictionary<string, string> RecordedIn(IndexFile index)
    {
        var recorded = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var entry = 0; entry < index.Entries.Length; entry++)
        {
            if (index.Entries[entry] is {Mode: Trees.Gitlink, Stage: 0} recordedEntry)
            {
                recorded[index.PathText(entry)] = recordedEntry.Id.ToString();
            }
        }

        return recorded;
    }

    // As git lists them. None where git can't say.
    static Dictionary<string, string> RecordedByGit(string repo)
    {
        var recorded = new Dictionary<string, string>(StringComparer.Ordinal);
        var listed = CodeCommands.GitOutput(repo, Cancel.None, ["ls-files", "--stage", "-z"]);
        if (!listed.Succeeded)
        {
            return recorded;
        }

        // Each "<mode> <commit> <stage><tab><path>", a submodule's mode 160000, and one in
        // conflict at a stage other than 0, which is left for the conflict to settle.
        foreach (var entry in listed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = entry.IndexOf('\t');
            if (tab < 0 ||
                entry[..tab].Split(' ') is not ["160000", var commit, "0"])
            {
                continue;
            }

            recorded[entry[(tab + 1)..]] = commit;
        }

        return recorded;
    }

    // Whether the submodule in folder has commit checked out. Not where it isn't checked out, or
    // where that can't be told: it is left alone then.
    static bool IsCheckedOutAt(string folder, string commit)
    {
        try
        {
            return GitRepository.HeadOf(folder) is { } head &&
                   head.ToString() == commit;
        }
        catch (Exception exception)
            when (
                exception is
                    GitFilesException or
                    IOException or
                    UnauthorizedAccessException or
                    ArgumentException)
        {
            return false;
        }
    }
}
