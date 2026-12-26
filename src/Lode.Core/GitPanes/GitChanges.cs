/// <summary>
/// A file with changes not yet committed, as the Changes pane lists it, or one a commit changed,
/// as History lists it: its path from the top of the repository, with forward slashes, and, for a
/// rename, where it was. One in conflict says how it is left to settle.
/// </summary>
sealed record Change(string Path, string? OldPath, GitChange Kind, Conflict? Conflict = null)
{
    /// <summary>
    /// Whether anything of it is staged, git add run on it in a terminal say, whatever has been
    /// changed since. One in conflict counts as staged, as git holds its commit until it is
    /// settled.
    /// </summary>
    public bool Staged { get; init; }

    /// <summary>
    /// Whether anything of it is not staged: all of a file git doesn't track, and what was
    /// changed since the rest was staged.
    /// </summary>
    public bool Unstaged { get; init; }

    /// <summary>
    /// A file in conflict whose conflicts are all settled in its text, no markers left, so it can
    /// go in the commit of the merge as it is.
    /// </summary>
    public bool Settled =>
        Kind == GitChange.Conflicted &&
        Conflict is {Manual: false, Markers: 0};

    /// <summary>
    /// The paths a commit of it takes in: a rename both where it is and where it was, so the old
    /// path goes in the same commit. Edited since, or deleted, it is Modified or Deleted, as what
    /// is on disk says most of a file, and still a rename: committing where it is alone would
    /// leave where it was in the commit, a copy.
    /// </summary>
    public IEnumerable<string> Paths()
    {
        yield return Path;
        if (OldPath != null)
        {
            yield return OldPath;
        }
    }
}

/// <summary>
/// How a file in conflict is left to settle: how many conflicts git marked in its text, and,
/// where one side deleted it, or it isn't text, that its markers can't settle it, so one side's
/// file is to be picked, as GitHub Desktop has a side picked for one.
/// </summary>
sealed record Conflict(int Markers, bool Manual, bool OursDeleted = false, bool TheirsDeleted = false)
{
    /// <summary>
    /// What the row says of it, as GitHub Desktop says it.
    /// </summary>
    public string Note
    {
        get
        {
            if (Manual)
            {
                return "Pick a side";
            }

            if (Markers == 0)
            {
                return "No conflicts left";
            }

            return GitState.CountOf(Markers, "conflict");
        }
    }
}

/// <summary>
/// A rebase git is part way through, stopped by conflicts say: the branch being rebased, whose
/// commit being replayed is git's theirs, and what it goes onto, git's ours, as a branch at that
/// commit is named, or the commit's short sha. Either is null where it can't be told: the branch
/// for a commit rebased detached.
/// </summary>
sealed record Rebase(string? Branch, string? Onto);

/// <summary>
/// A cherry-pick git is part way through, stopped by conflicts say: the commit being picked, by
/// its short sha, git's theirs, onto the branch checked out, git's ours.
/// </summary>
sealed record CherryPick(string Commit);

/// <summary>
/// A file only some of whose changed lines are to be committed, with the patch of those lines
/// against the last commit, as <see cref="LinePatch"/> writes it from the diff
/// <see cref="GitFileDiff.ReadToCommit"/> reads: a character a byte, as Latin-1 reads them.
/// </summary>
sealed record PartialChange(Change File, string Patch);

/// <summary>
/// What is uncommitted in a repository, file by file, for the Changes pane: each file git doesn't
/// track on its own, not the folder it is in, as each is ticked to commit on its own. With the
/// branch, null when detached, whether there is a commit yet, and whether a merge, cherry pick,
/// revert or rebase is part way, when git commits everything or nothing.
/// </summary>
/// <param name="MergingFrom">Part way through a merge, the branch being merged in, feature say,
/// as git's message for the merge names it; null where it can't be told.</param>
/// <param name="MergeSummary">Part way through a merge, the first line of git's message for it,
/// to start the summary with.</param>
/// <param name="MergeDescription">Part way through a merge, the rest of git's message for it, to
/// start the description with: a revert's This reverts commit, or the commits merged in, as
/// merge.log lists them. Null where there is none.</param>
/// <param name="Head">The commit checked out, null before the first, or where it wasn't read.</param>
/// <param name="Failure">Where git couldn't read what is uncommitted, what it said, with nothing
/// else read; null where it could.</param>
/// <param name="Rebasing">Part way through a rebase, which it is; <paramref name="Merging"/> too
/// then, as going on with it takes every file git tracks.</param>
/// <param name="CherryPicking">Part way through a cherry-pick, which commit;
/// <paramref name="Merging"/> too then, as going on with it commits what it changed whole.</param>
sealed record GitChanges(string? Branch, bool HasCommits, bool Merging, IReadOnlyList<Change> Files, string? MergingFrom = null, string? MergeSummary = null, string? Head = null, string? Failure = null, Rebase? Rebasing = null, CherryPick? CherryPicking = null, string? MergeDescription = null)
{
    public static GitChanges Empty { get; } = new(null, true, false, []);

    /// <summary>
    /// Git couldn't read what is uncommitted, and said <paramref name="why"/>.
    /// </summary>
    public static GitChanges Failed(string why) =>
        Empty with
        {
            Failure = why
        };

    /// <summary>
    /// Whether a file is left to resolve, which git won't commit until it is: one in conflict
    /// with markers still in it, or a side yet to pick.
    /// </summary>
    public bool Conflicted => ConflictsLeft > 0;

    /// <summary>
    /// How many files are left to resolve.
    /// </summary>
    public int ConflictsLeft => Files
        .Count(_ => _ is
        {
            Kind: GitChange.Conflicted,
            Settled: false
        });

    /// <summary>
    /// Reads what is uncommitted. Null when git can't, no git installed say.
    /// </summary>
    public static GitChanges? Read(string repo, Cancel cancel)
    {
        var read = ReadOrWhyNot(repo, cancel);
        if (read.Failure != null)
        {
            return null;
        }

        return read;
    }

    /// <summary>
    /// Reads what is uncommitted, or, where git can't, what it said, as <see cref="Failure"/>,
    /// for the Changes pane to show: no git installed, say, or a repository git refuses as owned
    /// by another user, as it does one on exFAT or a share until it is a safe.directory.
    /// </summary>
    public static GitChanges ReadOrWhyNot(string repo, Cancel cancel)
    {
        // Without --no-optional-locks status writes the index back, and the watch on the code
        // folder hears the index change, has the pane read again, which writes it again.
        var result = CodeCommands.GitOutput(
            repo,
            cancel,
            [
                "--no-optional-locks",
                "status",
                "--porcelain=v2",
                "--branch",
                "-z",
                "--untracked-files=all",
                "--ignore-submodules=dirty"
            ]);
        if (!result.Succeeded)
        {
            var why = result.Error;
            if (why.Length == 0)
            {
                why = $"git status failed, ending with {result.ExitCode}.";
            }

            return Failed(why);
        }

        var rebasing = RebaseOf(repo, cancel);
        CherryPick? cherryPicking = null;
        if (rebasing == null)
        {
            cherryPicking = CherryPickOf(repo);
        }

        var merging = rebasing != null || IsMerging(repo);
        var parsed = Parse(result.Output, merging);
        var files = parsed.Files
            .Select(_ => WithMarkers(repo, _))
            .ToList();

        // Part way through a rebase or a cherry-pick, git's message is the commit being replayed
        // or picked's, which going on with it keeps, so neither the summary nor the description
        // starts as it.
        var (from, summary, description) = MergeMessage(repo, merging && rebasing == null && cherryPicking == null, parsed.Branch);
        return parsed with
        {
            Files = files,
            MergingFrom = from,
            MergeSummary = summary,
            MergeDescription = description,
            Rebasing = rebasing,
            CherryPicking = cherryPicking
        };
    }

    // The cherry-pick git is part way through in the repository, from the commit it keeps while
    // it is, or null where it is part way through none.
    static CherryPick? CherryPickOf(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git ||
                FirstLine(Path.Combine(git, "CHERRY_PICK_HEAD")) is not {Length: > 0} commit)
            {
                return null;
            }

            return new(commit[..Math.Min(7, commit.Length)]);
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The rebase git is part way through in the repository, from the folder it keeps while it
    // is, or null where it is part way through none.
    static Rebase? RebaseOf(string repo, Cancel cancel)
    {
        if (RebaseFolder(repo) is not { } folder)
        {
            return null;
        }

        string? branch = null;
        const string heads = "refs/heads/";
        if (FirstLine(Path.Combine(folder, "head-name")) is { } head &&
            head.StartsWith(heads, StringComparison.Ordinal))
        {
            branch = head[heads.Length..];
        }

        return new(branch, OntoName(repo, FirstLine(Path.Combine(folder, "onto")), cancel));
    }

    // The folder git keeps a rebase in while it is part way, rebase-merge, or rebase-apply for
    // one applying patches, or null where there is none. Git am keeps its own in rebase-apply
    // too, marked as applying, which is no rebase to go on with or give up.
    static string? RebaseFolder(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return null;
            }

            foreach (var name in (string[]) ["rebase-merge", "rebase-apply"])
            {
                var folder = Path.Combine(git, name);
                if (Directory.Exists(folder) &&
                    !File.Exists(Path.Combine(folder, "applying")))
                {
                    return folder;
                }
            }

            return null;
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return null;
        }
    }

    // What a rebase goes onto, by the branch at that commit, the repository's own before a
    // remote's, as git rebase main or git pull --rebase was given main or origin/main; otherwise
    // the commit's short sha. Null where the commit isn't known.
    static string? OntoName(string repo, string? onto, Cancel cancel)
    {
        if (onto is not {Length: > 0})
        {
            return null;
        }

        var refs = CodeCommands.GitOutput(repo, cancel, ["for-each-ref", $"--points-at={onto}", "--format=%(refname)", "refs/heads", "refs/remotes"]);
        if (refs.Succeeded)
        {
            // In the order git lists them, by name, so a branch of the repository's own first;
            // origin/HEAD is only where origin's default branch is, named already.
            var names = refs.Output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(_ => !_.EndsWith("/HEAD", StringComparison.Ordinal))
                .ToList();
            foreach (var prefix in (string[]) ["refs/heads/", "refs/remotes/"])
            {
                if (names.FirstOrDefault(_ => _.StartsWith(prefix, StringComparison.Ordinal)) is { } name)
                {
                    return name[prefix.Length..];
                }
            }
        }

        return onto[..Math.Min(7, onto.Length)];
    }

    // The first line of a file git keeps, or null where it isn't there.
    static string? FirstLine(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            return File.ReadLines(path).FirstOrDefault()?.Trim();
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return null;
        }
    }

    // A file in conflict with how many conflicts are still marked in it, read from the file as
    // it is: git marks each with a line starting <<<<<<<. One gone, or that isn't text, a NUL in
    // it, markers can't settle: a side is to be picked.
    static Change WithMarkers(string repo, Change change)
    {
        if (change.Conflict is not {Manual: false} conflict)
        {
            return change;
        }

        try
        {
            var path = Path.Combine(repo, change.Path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path))
            {
                return change with
                {
                    Conflict = conflict with
                    {
                        Manual = true
                    }
                };
            }

            using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            if (CountMarkers(reader) is not { } markers)
            {
                return change with
                {
                    Conflict = conflict with
                    {
                        Manual = true
                    }
                };
            }

            return change with
            {
                Conflict = conflict with
                {
                    Markers = markers
                }
            };
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return change;
        }
    }

    /// <summary>
    /// How many conflicts git marked in <paramref name="text"/>: lines starting <<<<<<<.
    /// </summary>
    internal static int CountMarkers(string text) =>
        CountMarkers(new StringReader(text), textOnly: false) ?? 0;

    // How many lines start <<<<<<<, as the text is read, a piece at a time, as many as it has
    // whatever its size, ending at what ends a line as EnumerateLines has it. Null for a NUL in
    // it, the moment one is read, when textOnly. Read whole, as it was, every conflicted file was
    // decoded into a string on each read of the changes, a binary one too, for its NUL, the first
    // of which is usually in its first bytes.
    internal static int? CountMarkers(TextReader reader, bool textOnly = true)
    {
        const string marker = "<<<<<<<";
        Span<char> buffer = stackalloc char[4096];
        var count = 0;

        // How many characters of the marker the line has started with, or -1 once it is clear
        // it doesn't start with it.
        var matched = 0;
        int read;
        while ((read = reader.Read(buffer)) > 0)
        {
            foreach (var character in buffer[..read])
            {
                if (character == '\0' &&
                    textOnly)
                {
                    return null;
                }

                if (character is '\r' or '\n' or '\f' or '\u0085' or '\u2028' or '\u2029')
                {
                    matched = 0;
                    continue;
                }

                if (matched < 0)
                {
                    continue;
                }

                if (character != '<')
                {
                    matched = -1;
                    continue;
                }

                matched++;
                if (matched == marker.Length)
                {
                    count++;
                    matched = -1;
                }
            }
        }

        return count;
    }

    // The branch being merged in, and git's message for the merge, from the message git keeps
    // while it is part way: its first line, "Merge branch 'feature'", "Merge branch 'feature'
    // of https://...", "Merge remote-tracking branch 'origin/main'", or a revert's, and the rest,
    // a revert's This reverts commit, or the commits merged in, as merge.log lists them. The
    // lines git comments out, the conflicts it lists say, are left out, as the commit, its
    // message given whole, would keep them.
    static (string? From, string? Summary, string? Description) MergeMessage(string repo, bool merging, string? branch)
    {
        if (!merging ||
            CodeCommands.GitDirectory(repo) is not { } git)
        {
            return (null, null, null);
        }

        try
        {
            var path = Path.Combine(git, "MERGE_MSG");
            if (!File.Exists(path))
            {
                return (null, null, null);
            }

            var lines = File.ReadAllText(path).ReplaceLineEndings("\n").Split('\n');
            var first = lines[0].Trim();
            string? description = null;

            // Only a message with more than its first line has the config read.
            if (lines.Skip(1).Any(_ => !string.IsNullOrWhiteSpace(_)))
            {
                var comment = CommentPrefix(git, branch);
                var rest = string.Join('\n', lines.Skip(1).Where(_ => !_.StartsWith(comment, StringComparison.Ordinal))).Trim();
                if (rest.Length > 0)
                {
                    description = rest;
                }
            }

            return (MergedBranch(first), first, description);
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return (null, null, null);
        }
    }

    // What starts a line git comments out of a message: core.commentChar, or core.commentString,
    // whichever the config sets last, as git takes it, otherwise #. Auto has git pick a
    // character the message doesn't start a line with as it opens an editor; until then, and so
    // for the message it keeps for a merge, it is #.
    static string CommentPrefix(string git, string? branch)
    {
        string? prefix = null;
        try
        {
            foreach (var (key, value) in GitConfig.Read(git, CodeCommands.CommonDirectory(git), branch).List())
            {
                if (key is "core.commentchar" or "core.commentstring")
                {
                    prefix = value;
                }
            }
        }
        catch (Exception exception)
            when (
                exception is
                    GitFilesException or
                    IOException or
                    UnauthorizedAccessException)
        {
        }

        if (prefix is not {Length: > 0} or "auto")
        {
            return "#";
        }

        return prefix;
    }

    /// <summary>
    /// The branch git's message for a merge names, the first quoted, or null.
    /// </summary>
    internal static string? MergedBranch(string? message)
    {
        if (message == null ||
            !message.StartsWith("Merge ", StringComparison.Ordinal))
        {
            return null;
        }

        var start = message.IndexOf('\'');
        if (start < 0)
        {
            return null;
        }

        var end = message.IndexOf('\'', start + 1);
        if (end < 0)
        {
            return null;
        }

        return message[(start + 1)..end];
    }

    /// <summary>
    /// Whether git is part way through a merge, cherry pick or revert, which it commits whole.
    /// </summary>
    internal static bool IsMerging(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return false;
            }

            return File.Exists(Path.Combine(git, "MERGE_HEAD")) ||
                   File.Exists(Path.Combine(git, "CHERRY_PICK_HEAD")) ||
                   File.Exists(Path.Combine(git, "REVERT_HEAD"));
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// What git status --porcelain=v2 --branch -z said, as <see cref="GitState.Parse"/> reads it,
    /// but keeping where a renamed file was, which git gives as the entry after it.
    /// </summary>
    internal static GitChanges Parse(string output, bool merging)
    {
        string? branch = null;
        string? head = null;
        var hasCommits = true;
        var files = new List<Change>();
        var text = output.AsSpan();
        var entries = text.Split('\0');
        while (entries.MoveNext())
        {
            var entry = text[entries.Current];
            if (entry.StartsWith("# branch.oid ", StringComparison.Ordinal))
            {
                var oid = entry["# branch.oid ".Length..];
                hasCommits = oid is not "(initial)";
                if (hasCommits)
                {
                    head = oid.ToString();
                }

                continue;
            }

            if (entry.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                var name = entry["# branch.head ".Length..];
                if (name is not "(detached)")
                {
                    branch = name.ToString();
                }

                continue;
            }

            // "1 XY sub mH mI mW hH hI path", X what is staged, Y what isn't, "." for nothing.
            if (entry.StartsWith("1 ", StringComparison.Ordinal))
            {
                files.Add(
                    new(PathAfter(entry, 8), null, GitState.ChangeOf(entry[2], entry[3]))
                    {
                        Staged = entry[2] != '.',
                        Unstaged = entry[3] != '.'
                    });
                continue;
            }

            // As "1", then how alike before the path, and where it was as the next entry. A copy
            // leaves where it came from as it was.
            if (entry.StartsWith("2 ", StringComparison.Ordinal))
            {
                var path = PathAfter(entry, 9);
                var kind = GitState.ChangeOf(entry[2], entry[3]);
                string? old = null;
                if (entries.MoveNext() &&
                    entry[2] == 'R')
                {
                    old = text[entries.Current].ToString();
                }

                // A copy is a new file, whatever it was copied from.
                if (entry[2] == 'C' &&
                    kind == GitChange.Renamed)
                {
                    kind = GitChange.Added;
                }

                files.Add(
                    new(path, old, kind)
                    {
                        Staged = entry[2] != '.',
                        Unstaged = entry[3] != '.'
                    });
                continue;
            }

            if (entry.StartsWith("u ", StringComparison.Ordinal))
            {
                // "u XY ...": D where a side deleted it, DU deleted by us, UD by them. Taken to
                // have a conflict marked until the file is read, so it isn't settled unread.
                // AU, added by us, and UA, by them, have a file from that side only, as each
                // name has of a file the two sides renamed differently: the other side has
                // none there, which is a deletion as much as one it deleted.
                var oursDeleted = entry[2] == 'D' || entry.Slice(2, 2) is "UA";
                var theirsDeleted = entry[3] == 'D' || entry.Slice(2, 2) is "AU";
                files.Add(
                    new(PathAfter(entry, 10), null, GitChange.Conflicted, new(1, oursDeleted || theirsDeleted, oursDeleted, theirsDeleted))
                    {
                        Staged = true,
                        Unstaged = true
                    });
                continue;
            }

            if (entry.StartsWith("? ", StringComparison.Ordinal))
            {
                files.Add(
                    new(entry[2..].ToString(), null, GitChange.Untracked)
                    {
                        Unstaged = true
                    });
            }
        }

        files.Sort((first, second) => string.CompareOrdinal(first.Path, second.Path));
        return new(branch, hasCommits, merging, files, Head: head);
    }

    // The path, after as many fields before it as there are, each followed by a space. The path
    // may have spaces of its own.
    static string PathAfter(CharSpan entry, int fields)
    {
        for (var field = 0; field < fields; field++)
        {
            entry = entry[(entry.IndexOf(' ') + 1)..];
        }

        return entry.ToString();
    }

    /// <summary>
    /// The message git is given: the summary, then, after a blank line, the description.
    /// </summary>
    internal static string Message(string summary, string description)
    {
        summary = summary.Trim();
        description = description.Trim();
        if (description.Length == 0)
        {
            return summary;
        }

        return $"{summary}\n\n{description}";
    }

    /// <summary>
    /// A commit's message as a summary and description, to commit again: its first paragraph, on
    /// one line however many it was written over, as git's subject is, then the rest.
    /// </summary>
    internal static (string Summary, string Description) SplitMessage(string message)
    {
        message = message.ReplaceLineEndings("\n").Trim();
        var subject = message;
        var description = "";
        var end = message.IndexOf("\n\n", StringComparison.Ordinal);
        if (end >= 0)
        {
            subject = message[..end];
            description = message[(end + 2)..].Trim();
        }

        var summary = string.Join(' ', subject.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        return (summary, description);
    }

    /// <summary>
    /// Commits the files ticked whole and the lines picked of the others, each of those read
    /// again first: one whose diff is not what its lines were picked from any more stops the
    /// commit, as the lines picked can't be told, and is given back to be ticked whole again.
    /// Amending, in place of <paramref name="amending"/>, only while that is still the last
    /// commit and not pushed.
    /// </summary>
    public static (CodeCommands.RepoResult Result, Change? Stale) CommitPicked(
        string repo,
        IReadOnlyList<Change> whole,
        IReadOnlyList<(Change File, LinePicks Picks)> picked,
        bool hasCommits,
        bool merging,
        string message,
        string? amending,
        Cancel cancel)
    {
        if (amending != null &&
            GitHistory.WhyNotRewrite(repo, amending, cancel) is { } why)
        {
            return (new(repo, false, $"Nothing was committed: {why}. Stop amending to make a new commit."), null);
        }

        var partial = new List<PartialChange>();
        foreach (var (file, picks) in picked)
        {
            var diff = GitFileDiff.ReadToCommit(new(repo, file, null, hasCommits), picks.PatchHash, cancel);
            if (diff == null)
            {
                return (new(repo, false, $"{file.Path} changed after its lines were picked, so nothing was committed. It is ticked whole again: pick its lines again, or commit it whole."), file);
            }

            var patch = LinePatch.Format(diff, picks, file.Kind == GitChange.Deleted);
            if (patch != null)
            {
                partial.Add(new(file, patch));
            }
        }

        return (Commit(repo, whole, merging, message, cancel, partial, amending != null), null);
    }

    /// <summary>
    /// Commits <paramref name="ticked"/>, and only them, with <paramref name="message"/>, leaving
    /// whatever else is staged staged. Part way through a merge git commits everything or
    /// nothing, so then it is everything; part way through a rebase, it goes on with the rebase,
    /// as <see cref="ContinueRebase"/> does, rather than commit, and part way through a
    /// cherry-pick, with that, as <see cref="ContinueCherryPick"/> does. Each step is let finish
    /// once started, as one stopped part way leaves the index locked.
    /// </summary>
    /// <param name="partial">Files only some of whose lines go in, each with the patch of those
    /// lines against the last commit.</param>
    /// <param name="amend">Whether the commit goes in place of the last, as git commit --amend
    /// makes one: the last commit's files with the ticked ones as they are now, and its author.
    /// With none ticked, only its message changes.</param>
    // How git tidies a message given with -F and no editor, said to it outright: space at the
    // ends of lines and empty lines at the ends go, and lines starting with # stay. Left to
    // commit.cleanup, strip there takes each # line for a comment, so a summary of #123 Fix it
    // had the commit refused for an empty message, and such a line of the description went.
    const string AsTyped = "--cleanup=whitespace";

    public static CodeCommands.RepoResult Commit(string repo, IReadOnlyList<Change> ticked, bool merging, string message, Cancel cancel, IReadOnlyList<PartialChange>? partial = null, bool amend = false)
    {
        // A commit of its own would be one more on top of what the rebase has replayed so far,
        // the rebase still stopped, and then replayed again by it: the commit being replayed is
        // the one to take the files.
        if (merging &&
            RebaseFolder(repo) != null)
        {
            return ContinueRebase(repo, cancel);
        }

        // Committed as a merge is, with the summary typed, the commit picked would lose its own
        // message, and every change to a file git tracks would go in with it.
        if (merging &&
            CherryPickOf(repo) != null)
        {
            return ContinueCherryPick(repo, cancel);
        }

        var folder = Path.Combine(Path.GetTempPath(), "Lode", "Commits", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            // Git takes the message as it is, # lines too, as it does with -F and no editor,
            // unless commit.cleanup says otherwise: see AsTyped.
            var messageFile = Path.Combine(folder, "message.txt");
            File.WriteAllText(messageFile, message, new UTF8Encoding(false));
            if (merging)
            {
                var added = CodeCommands.GitToItsEnd(repo, cancel, "add", "-A");
                if (!added.Succeeded)
                {
                    return added;
                }

                return CodeCommands.GitToItsEnd(repo, cancel, "commit", AsTyped, "-F", messageFile);
            }

            // commit --only takes each path as it is on disk, so one whose removal is staged, with
            // a file there all the same, would go back in, tracked again: those are committed
            // from an index of their own, as some lines are.
            var removed = RemovedButOnDisk(repo, ticked);
            if (partial is {Count: > 0} ||
                removed.Count > 0)
            {
                return CommitSomeLines(repo, folder, messageFile, ticked, partial ?? [], removed, amend, cancel);
            }

            // Git has to know of a file before a commit of only some paths can take it in. A
            // deleted file, or where a renamed one was, add would refuse: commit takes those as
            // they are, gone.
            var untracked = ticked
                .Where(_ => _.Kind == GitChange.Untracked)
                .Select(_ => _.Path)
                .ToList();
            if (untracked.Count > 0)
            {
                var untrackedFile = PathsFile(folder, "untracked", untracked);
                var added = CodeCommands.GitToItsEnd(
                    repo,
                    cancel,
                    "--literal-pathspecs",
                    "add",
                    $"--pathspec-from-file={untrackedFile}",
                    "--pathspec-file-nul");
                if (!added.Succeeded)
                {
                    return added;
                }
            }

            // --only commits these paths as they are on disk, and none of the others staged,
            // which stay staged. Literal, so a name like [x].txt isn't taken as a pattern, and in
            // a file, as a command line holds only so many. Amending, --only with no paths at all
            // changes only the message, leaving what is staged staged.
            List<string> arguments = ["--literal-pathspecs", "commit", "--only", AsTyped, "-F", messageFile];
            if (amend)
            {
                arguments.Add("--amend");
            }

            if (ticked.Count == 0)
            {
                return CodeCommands.GitToItsEnd(repo, cancel, arguments.ToArray());
            }

            var pathsFile = PathsFile(folder, "paths", ticked.SelectMany(_ => _.Paths()).ToList());
            arguments.AddRange([$"--pathspec-from-file={pathsFile}", "--pathspec-file-nul"]);
            var committed = CodeCommands.GitToItsEnd(repo, cancel, arguments.ToArray());
            if (!committed.Succeeded)
            {
                return committed;
            }

            // A pre-commit hook that rewrites the files and adds them, a formatter say, adds
            // them to an index git made for the commit, so the repository's has them as they
            // were before it, and each would show as changed still: it takes the commit's
            // version of each. Not cancelled: the commit is made.
            var reset = CodeCommands.GitToItsEnd(
                repo,
                Cancel.None,
                "--literal-pathspecs",
                "reset",
                "-q",
                $"--pathspec-from-file={pathsFile}",
                "--pathspec-file-nul");
            if (!reset.Succeeded)
            {
                return committed with
                {
                    Output = $"{committed.Output}\n{reset.Output}".Trim()
                };
            }

            return committed;
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// A commit of whole files and of only some lines of others, as commit --only makes one of
    /// whole files: from an index of its own, the last commit's, with the whole files added to it
    /// and the patches of the lines applied. The real index then takes the commit's version of
    /// each path committed, so what of those files wasn't committed shows as changed still, and
    /// whatever else was staged stays staged. Git's hooks run on the commit as on any. Should the
    /// commit fail, the real index is as it was.
    /// </summary>
    /// <param name="removed">Paths whose removal is staged, with a file on disk all the same,
    /// which go from the commit, the file left on disk, untracked, or, renamed only in the case
    /// of its name, going in by its new one.</param>
    static CodeCommands.RepoResult CommitSomeLines(string repo, string folder, string messageFile, IReadOnlyList<Change> whole, IReadOnlyList<PartialChange> partial, IReadOnlyList<string> removed, bool amend, Cancel cancel)
    {
        var environment = new Dictionary<string, string>
        {
            ["GIT_INDEX_FILE"] = Path.Combine(folder, "index")
        };
        var head = CodeCommands.GitOutput(repo, cancel, ["rev-parse", "--verify", "--quiet", "HEAD"]);
        string[] readTree = ["read-tree", "--empty"];
        if (head.Succeeded)
        {
            readTree = ["read-tree", "HEAD"];
        }

        var read = CodeCommands.GitToItsEnd(repo, cancel, environment, readTree);
        if (!read.Succeeded)
        {
            return read;
        }

        // From the index alone: the files stay on disk, untracked. Before the whole files are
        // added, as a file renamed only in the case of its name is on disk by the name it had
        // too: with that still in the index, add took the file as it, by the old name, and the
        // removal then took the file from the commit altogether.
        if (removed.Count > 0)
        {
            var removedFile = PathsFile(folder, "removed", removed);
            var taken = CodeCommands.GitToItsEnd(
                repo,
                cancel,
                environment,
                "--literal-pathspecs",
                "rm",
                "--cached",
                "--quiet",
                "--ignore-unmatch",
                $"--pathspec-from-file={removedFile}",
                "--pathspec-file-nul");
            if (!taken.Succeeded)
            {
                return taken;
            }
        }

        // Untracked, deleted and renamed alike: add -A takes each as it is on disk, gone or not,
        // but for those removed, which it would take back in.
        var wholePaths = whole
            .SelectMany(_ => _.Paths())
            .Except(removed, StringComparer.Ordinal)
            .ToList();
        if (wholePaths.Count > 0)
        {
            var wholeFile = PathsFile(folder, "whole", wholePaths);
            var added = CodeCommands.GitToItsEnd(
                repo,
                cancel,
                environment,
                "--literal-pathspecs",
                "add",
                "-A",
                $"--pathspec-from-file={wholeFile}",
                "--pathspec-file-nul");
            if (!added.Succeeded)
            {
                return added;
            }
        }

        // Git refuses a patch with nothing in it. A character a byte, as the patches were read
        // from git's diffs, so the lines go in with the bytes the files have, whatever their
        // encoding.
        if (partial.Count > 0)
        {
            var patchFile = Path.Combine(folder, "lines.patch");
            File.WriteAllText(patchFile, string.Concat(partial.Select(_ => _.Patch)), Encoding.Latin1);
            var applied = CodeCommands.GitToItsEnd(repo, cancel, environment, "apply", "--cached", "--unidiff-zero", "--whitespace=nowarn", patchFile);
            if (!applied.Succeeded)
            {
                return applied;
            }
        }

        // Amending, the index read from the last commit is what goes in its place.
        string[] commit = ["commit", AsTyped, "-F", messageFile];
        if (amend)
        {
            commit = ["commit", "--amend", AsTyped, "-F", messageFile];
        }

        var committed = CodeCommands.GitToItsEnd(repo, cancel, environment, commit);
        if (!committed.Succeeded)
        {
            return committed;
        }

        // Not cancelled from here: the commit is made, and the real index has to know of it.
        var pathsFile = PathsFile(
            folder,
            "committed",
            [
                .. whole
                    .SelectMany(_ => _.Paths()),
                .. partial.Select(_ => _.File.Path)
            ]);
        var reset = CodeCommands.GitToItsEnd(
            repo,
            Cancel.None,
            "--literal-pathspecs",
            "reset",
            "-q",
            $"--pathspec-from-file={pathsFile}",
            "--pathspec-file-nul");
        if (!reset.Succeeded)
        {
            return reset;
        }

        return committed;
    }

    // The paths of ticked changes whose removal is staged, with a file on disk all the same,
    // which a commit isn't to take in: one taken out of the index alone, by git rm --cached,
    // ignored, say, and where a renamed file was, a new file there since, or the file itself,
    // renamed only in the case of its name, which Windows finds by either. But not one ticked as
    // a new file too, as a row of the same path shares the tick: that goes in as it is on disk.
    static List<string> RemovedButOnDisk(string repo, IReadOnlyList<Change> ticked)
    {
        var untracked = ticked
            .Where(_ => _.Kind == GitChange.Untracked)
            .Select(_ => _.Path)
            .ToHashSet(StringComparer.Ordinal);
        var removed = new List<string>();
        foreach (var change in ticked)
        {
            // Deleted with the file on disk can only be its removal staged: deleted on disk
            // alone, it isn't there.
            if (change.Kind == GitChange.Deleted)
            {
                removed.Add(change.Path);
            }

            if (change.OldPath is { } old)
            {
                removed.Add(old);
            }
        }

        return removed
            .Where(_ => !untracked.Contains(_) &&
                        File.Exists(Path.Combine(repo, _.Replace('/', Path.DirectorySeparatorChar))))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Stages files as they are on disk, one deleted as gone, as git add does.
    /// </summary>
    public static CodeCommands.RepoResult Stage(string repo, IReadOnlyList<Change> changes, Cancel cancel)
    {
        // Only those with something left to stage: of one deleted, its deletion staged already,
        // git knows nothing any more, and refuses the lot for it.
        var paths = changes
            .Where(_ => _.Unstaged)
            .Select(_ => _.Path)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return WithPaths(repo, paths, file => CodeCommands.GitToItsEnd(repo, cancel, "--literal-pathspecs", "add", "-A", $"--pathspec-from-file={file}", "--pathspec-file-nul"));
    }

    /// <summary>
    /// Takes files back out of what is staged, left on disk as they are: as the last commit has
    /// them, or, before the first, not known to git.
    /// </summary>
    public static CodeCommands.RepoResult Unstage(string repo, IReadOnlyList<Change> changes, bool hasCommits, Cancel cancel)
    {
        var paths = changes
            .Where(_ => _.Staged)
            .SelectMany(_ => _.Paths())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        string[] command = ["restore", "--staged"];
        if (!hasCommits)
        {
            // Forced, as git won't take out one changed since it was staged. Only from the
            // index: the file stays.
            command = ["rm", "--cached", "--force", "--quiet"];
        }

        return WithPaths(repo, paths, file => CodeCommands.GitToItsEnd(repo, cancel, ["--literal-pathspecs", .. command, $"--pathspec-from-file={file}", "--pathspec-file-nul"]));
    }

    // Runs git with paths in a file, as a command line holds only so many. Not at all with none,
    // which some commands take for every path.
    static CodeCommands.RepoResult WithPaths(string repo, IReadOnlyList<string> paths, Func<string, CodeCommands.RepoResult> run)
    {
        if (paths.Count == 0)
        {
            return new(repo, true, "");
        }

        var folder = Path.Combine(Path.GetTempPath(), "Lode", "Commits", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            return run(PathsFile(folder, "paths", paths));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // A file of paths, each ended by a NUL, for git's --pathspec-from-file.
    static string PathsFile(string folder, string name, IReadOnlyList<string> paths)
    {
        var file = Path.Combine(folder, name);
        var text = new StringBuilder();
        foreach (var path in paths)
        {
            text.Append(path).Append('\0');
        }

        File.WriteAllText(file, text.ToString(), new UTF8Encoding(false));
        return file;
    }

    /// <summary>
    /// Settles a file in conflict with one side's file whole, as GitHub Desktop's Use the
    /// modified file from main does: the branch checked out's with <paramref name="ours"/>,
    /// otherwise the branch merged in's. Part way through a rebase, git's ours is what it goes
    /// onto, and its theirs the commit being replayed, the branch's own. Where that side deleted
    /// it, it is deleted.
    /// </summary>
    public static CodeCommands.RepoResult UseSide(string repo, Change change, bool ours, Cancel cancel)
    {
        var deleted = change.Conflict is { } conflict &&
                      (ours ? conflict.OursDeleted : conflict.TheirsDeleted);
        if (deleted)
        {
            return CodeCommands.GitToItsEnd(repo, cancel, "--literal-pathspecs", "rm", "--quiet", "--", change.Path);
        }

        var side = "--theirs";
        if (ours)
        {
            side = "--ours";
        }

        var checkout = CodeCommands.GitToItsEnd(repo, cancel, "--literal-pathspecs", "checkout", side, "--", change.Path);
        if (!checkout.Succeeded)
        {
            return checkout;
        }

        return CodeCommands.GitToItsEnd(repo, cancel, "--literal-pathspecs", "add", "--", change.Path);
    }

    /// <summary>
    /// Takes files in conflict as they are now, settled: as edited, or gone where deleted.
    /// </summary>
    public static CodeCommands.RepoResult MarkResolved(string repo, IReadOnlyList<Change> changes, Cancel cancel) =>
        CodeCommands.GitToItsEnd(repo, cancel, ["--literal-pathspecs", "add", "--all", "--", .. changes.Select(_ => _.Path)]);

    /// <summary>
    /// Gives up the merge, cherry pick, revert or rebase part way, the branch and its files as
    /// they were before it, as GitHub Desktop's Abort merge and Abort rebase do. Submodules
    /// brought along part way go back with it: see <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static CodeCommands.RepoResult Abort(string repo, Cancel cancel) =>
        GitSubmodules.KeepingInStep(repo, cancel, () => AbortUnfinished(repo, cancel));

    static CodeCommands.RepoResult AbortUnfinished(string repo, Cancel cancel)
    {
        var command = "merge";
        if (RebaseFolder(repo) != null)
        {
            command = "rebase";
        }
        else if (CodeCommands.GitDirectory(repo) is { } git)
        {
            if (File.Exists(Path.Combine(git, "CHERRY_PICK_HEAD")))
            {
                command = "cherry-pick";
            }
            else if (File.Exists(Path.Combine(git, "REVERT_HEAD")))
            {
                command = "revert";
            }
        }

        return CodeCommands.GitToItsEnd(repo, cancel, command, "--abort");
    }

    /// <summary>
    /// Goes on with the rebase part way, as GitHub Desktop's Continue rebase does: the files git
    /// tracks staged as they are, settled, for the commit being replayed, which keeps its own
    /// message, then the rest of the branch replayed. Files git doesn't track stay out of it, as
    /// they are no part of what is rebased. Stopped by conflicts again, it is left part way.
    /// Submodules come along to the commits the branch replayed has for them: see
    /// <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static CodeCommands.RepoResult ContinueRebase(string repo, Cancel cancel) =>
        GitSubmodules.KeepingInStep(repo, cancel, () => ContinueRebasing(repo, cancel));

    static CodeCommands.RepoResult ContinueRebasing(string repo, Cancel cancel)
    {
        var added = CodeCommands.GitToItsEnd(repo, cancel, "add", "--update");
        if (!added.Succeeded)
        {
            return added;
        }

        // Git opens an editor for the message of a commit whose conflicts were settled, which
        // nobody could answer in a hidden window: an editor of ":" is none at all to it.
        var environment = new Dictionary<string, string>
        {
            ["GIT_EDITOR"] = ":"
        };

        // Not part way through a squash or fixup, whose message git has its own comments all
        // through: those are left for it to take out, as it does.
        string[] keeping = [];
        if (RebaseFolder(repo) is { } folder &&
            !File.Exists(Path.Combine(folder, "message-squash")) &&
            !File.Exists(Path.Combine(folder, "message-fixup")))
        {
            keeping = KeepingItsOwnLines(Path.Combine(folder, "message"));
        }

        return CodeCommands.GitToItsEnd(repo, cancel, environment, [.. keeping, "rebase", "--continue"]);
    }

    // The characters git picks a comment character from itself, where core.commentChar is auto.
    const string commentCharacters = "#;@!$%^&|:";

    /// <summary>
    /// What git is run with, ahead of its command, to commit with the message in
    /// <paramref name="messageFile"/>, the one it keeps for the commit a rebase or cherry-pick
    /// stopped at, so that the message keeps its own lines. Git takes a line starting with its
    /// comment character, # unless core.commentChar says otherwise, for a comment, no part of the
    /// message, once an editor has had it, as going on with a rebase, and going on with a
    /// cherry-pick always: the conflicts it listed at the message's end are such lines. A line
    /// of the commit's own went with them, "#123 Fix the thing" leaving a commit with no summary.
    /// Where the message has such a line, the conflicts listed are taken off it, in the file,
    /// and git is given a comment character none of its lines starts with. Nothing where it has
    /// none, git taking out only what it listed, or where the message can't be read.
    /// </summary>
    internal static string[] KeepingItsOwnLines(string messageFile)
    {
        try
        {
            // A character a byte, written back with the bytes it had, whatever its encoding.
            var text = File.ReadAllText(messageFile, Encoding.Latin1);
            var (own, comment) = OwnLines(text.Split('\n'));
            var taken = own.Any(_ => _.Length > 0 && commentCharacters.Contains(_[0]));
            if (comment != null)
            {
                taken = own.Any(_ => _.StartsWith(comment, StringComparison.Ordinal));
            }

            var free = commentCharacters.FirstOrDefault(character => !own.Any(_ => _.Length > 0 && _[0] == character));
            if (!taken ||
                free == default)
            {
                return [];
            }

            if (comment != null)
            {
                File.WriteAllText(messageFile, $"{string.Join('\n', own)}\n", Encoding.Latin1);
            }

            return ["-c", $"core.commentChar={free}"];
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return [];
        }
    }

    // The lines of a message before the conflicts git listed at its end, under "Conflicts:",
    // each path after a tab, all commented, and what they are commented with; or all of its
    // lines, and null, where git listed none.
    static (string[] Own, string? Comment) OwnLines(string[] lines)
    {
        const string heading = " Conflicts:";
        var at = Array.FindLastIndex(lines, _ => _.Length > heading.Length && _.EndsWith(heading, StringComparison.Ordinal));
        if (at < 0)
        {
            return (lines, null);
        }

        var comment = lines[at][..^heading.Length];
        var listed = lines
            .Skip(at + 1)
            .Where(_ => _.Length > 0)
            .ToList();
        if (listed.Count == 0 ||
            comment.Any(char.IsWhiteSpace) ||
            !listed.All(_ => _.StartsWith($"{comment}\t", StringComparison.Ordinal)))
        {
            return (lines, null);
        }

        // With the empty line git put before them.
        while (at > 0 &&
               lines[at - 1].Length == 0)
        {
            at--;
        }

        return (lines[..at], comment);
    }

    /// <summary>
    /// Goes on with the cherry-pick part way, as Continue rebase goes on with a rebase: the files
    /// that were in conflict staged as they are, settled, then the commit made, with the
    /// picked one's own message and author. Those it changed cleanly are staged already, and any
    /// other change, to a file it didn't change, stays uncommitted, as git's own cherry-pick
    /// --continue leaves it. Stopped again, a hook refusing the commit say, it is left part way.
    /// </summary>
    public static CodeCommands.RepoResult ContinueCherryPick(string repo, Cancel cancel)
    {
        var unmerged = CodeCommands.GitOutput(repo, cancel, ["diff", "--name-only", "-z", "--diff-filter=U"]);
        if (!unmerged.Succeeded)
        {
            return new(repo, false, unmerged.Error);
        }

        var paths = unmerged.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (paths.Length > 0)
        {
            var added = CodeCommands.GitToItsEnd(repo, cancel, ["--literal-pathspecs", "add", "--all", "--", .. paths]);
            if (!added.Succeeded)
            {
                return added;
            }
        }

        // As for a rebase: git opens an editor for the message of a commit whose conflicts were
        // settled, and ":" is none at all to it.
        var environment = new Dictionary<string, string>
        {
            ["GIT_EDITOR"] = ":"
        };
        string[] keeping = [];
        if (CodeCommands.GitDirectory(repo) is { } git)
        {
            keeping = KeepingItsOwnLines(Path.Combine(git, "MERGE_MSG"));
        }

        return CodeCommands.GitToItsEnd(repo, cancel, environment, [.. keeping, "cherry-pick", "--continue"]);
    }

    /// <summary>
    /// The files on disk that discarding <paramref name="changes"/> writes over or takes away,
    /// for the Recycle Bin to have first, whatever their kind: a file whose change is Deleted
    /// can still be there, taken out of the index alone by git rm --cached, and where a rename
    /// was from can hold a new file. So can what is in the way of a file the last commit has,
    /// which git takes away to put the file back, though no row of it was among them: a folder
    /// where the file was, with all that is in it, and a file where a folder it was in was. Each
    /// once, as two rows can share a path, and a file in a folder that goes whole not at all.
    /// </summary>
    public static List<string> OnDisk(string repo, IReadOnlyList<Change> changes)
    {
        var files = new List<string>();
        var folders = new List<string>();
        foreach (var change in changes)
        {
            // What the last commit has of it, which is what git puts back: where a rename was
            // from, or the file itself, unless it is new.
            var committed = change.OldPath;
            if (committed == null &&
                change.Kind is not (GitChange.Untracked or GitChange.Added))
            {
                committed = change.Path;
            }

            foreach (var name in change.Paths())
            {
                var path = Path.Combine(repo, name.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(path))
                {
                    files.Add(path);
                    continue;
                }

                if (name != committed)
                {
                    continue;
                }

                // An empty folder in the way goes too, with nothing to lose. A submodule's folder
                // is in nothing's way: it is what the last commit has there, at another commit
                // than the one recorded say, and git leaves all that is in it where it is.
                if (Directory.Exists(path))
                {
                    if (!IsSubmodule(repo, name) &&
                        Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories).Any())
                    {
                        folders.Add(path);
                    }

                    continue;
                }

                if (FileAbove(repo, path) is { } above)
                {
                    files.Add(above);
                }
            }
        }

        return files
            .Where(file => !folders.Any(folder => Locations.IsWithin(file, folder)))
            .Concat(folders)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Whether what the last commit has at the path is a submodule, a commit of another
    // repository, which git lists with the mode 160000, rather than a file.
    static bool IsSubmodule(string repo, string path)
    {
        var listed = CodeCommands.GitOutput(repo, Cancel.None, ["ls-tree", "HEAD", "--", path]);
        return listed.Succeeded &&
               listed.Output.StartsWith("160000 ", StringComparison.Ordinal);
    }

    // The file where a folder that a path in the repository is in should be, the nearest thing
    // above the path that is there at all. Null where that is a folder, as it mostly is.
    static string? FileAbove(string repo, string path)
    {
        var above = Path.GetDirectoryName(path);
        while (above != null &&
               above.Length > repo.Length &&
               Locations.IsWithin(above, repo))
        {
            if (File.Exists(above))
            {
                return above;
            }

            if (Directory.Exists(above))
            {
                return null;
            }

            above = Path.GetDirectoryName(above);
        }

        return null;
    }

    /// <summary>
    /// Puts <paramref name="changes"/> back as the last commit has them, and takes files git
    /// doesn't track away. The files as they were go to the Recycle Bin first, by the caller,
    /// so nothing is lost. Before the first commit, there is nothing to put back: what is staged
    /// is only unstaged.
    /// </summary>
    public static CodeCommands.RepoResult Restore(string repo, IReadOnlyList<Change> changes, bool hasCommits, Cancel cancel)
    {
        // Git knows nothing of a file it doesn't track, and would refuse the whole restore for
        // it: the Recycle Bin has already taken it.
        var tracked = changes
            .Where(_ => _.Kind != GitChange.Untracked)
            .SelectMany(_ => _.Paths())
            .ToList();
        if (tracked.Count == 0)
        {
            return new(repo, true, "");
        }

        var folder = Path.Combine(Path.GetTempPath(), "Lode", "Commits", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var pathsFile = PathsFile(folder, "paths", tracked);
            if (!hasCommits)
            {
                return CodeCommands.GitToItsEnd(
                    repo,
                    cancel,
                    "--literal-pathspecs",
                    "rm",
                    "--cached",
                    "--quiet",
                    "-r",
                    $"--pathspec-from-file={pathsFile}",
                    "--pathspec-file-nul");
            }

            return CodeCommands.GitToItsEnd(
                repo,
                cancel,
                "--literal-pathspecs",
                "restore",
                "--source=HEAD",
                "--staged",
                "--worktree",
                $"--pathspec-from-file={pathsFile}",
                "--pathspec-file-nul");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // A file whose lines all ended with a line feed alone has them end so still, once git has
    // taken lines out of it. Git writes the whole file again as core.autocrlf, or a text
    // attribute, has it, each line ending a carriage return and a line feed, and the diff, read
    // through the same, shows none of it. One with any Windows line ending is left as git
    // wrote it.
    static void KeepLineFeeds(string held, string path)
    {
        if (File.ReadAllBytes(held).AsSpan().Contains((byte) '\r'))
        {
            return;
        }

        var written = File.ReadAllBytes(path);
        if (!written.AsSpan().Contains((byte) '\r'))
        {
            return;
        }

        var kept = new List<byte>(written.Length);
        for (var index = 0; index < written.Length; index++)
        {
            if (written[index] == '\r' &&
                index + 1 < written.Length &&
                written[index + 1] == '\n')
            {
                continue;
            }

            kept.Add(written[index]);
        }

        File.WriteAllBytes(path, [.. kept]);
    }

    /// <summary>
    /// Discards some lines of a file's uncommitted change, as GitHub Desktop's Discard line and
    /// Discard hunk do: <paramref name="lines"/>, by their <see cref="DiffLine.Index"/> in the
    /// diff shown, whose <see cref="TextDiff.PatchHash"/> is <paramref name="patchHash"/>, an
    /// added line taken away and a deleted one put back. The diff is against the last commit,
    /// of the file on disk, so the patch of them, applied in reverse, applies there, and only
    /// there: what is staged stays as it is. The file as it is goes to the Recycle Bin first,
    /// with <paramref name="recycle"/>, as Discard sends whole files, and is put back to have
    /// the lines taken out of it, so it can be got back as it was. Nothing is discarded where
    /// the diff isn't the one shown any more, git can't take the lines out, or the file can't
    /// go to the Recycle Bin.
    /// </summary>
    public static async Task<CodeCommands.RepoResult> DiscardLines(DiffSource source, string patchHash, IReadOnlyCollection<int> lines, CodeCommands.Recycler recycle, Cancel cancel = default)
    {
        var repo = source.Repo;
        var name = source.File.Path;
        var path = Path.Combine(repo, name.Replace('/', Path.DirectorySeparatorChar));
        var folder = Path.Combine(Path.GetTempPath(), "Lode", "Commits", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var patchFile = Path.Combine(folder, "discard.patch");
            var held = Path.Combine(folder, "held");
            var notReady = await Task.Run(() => ReadyToDiscard(source, patchHash, lines, patchFile, held, cancel), cancel);
            if (notReady != null)
            {
                return notReady;
            }

            if (!await recycle([path]))
            {
                // Should it have gone all the same, it is put back as it was.
                if (!File.Exists(path))
                {
                    File.Copy(held, path);
                }

                return new(repo, false, $"{name} couldn't go to the Recycle Bin, so nothing was discarded.");
            }

            // Seen through once the file is in the Recycle Bin, cancelled or not: stopped there,
            // the file would be missing.
            return await Task.Run(
                () =>
                {
                    File.Copy(held, path);
                    var applied = CodeCommands.GitToItsEnd(repo, Cancel.None, "apply", "--reverse", "--unidiff-zero", "--whitespace=nowarn", patchFile);
                    var output = $"Moved {name} as it was to the Recycle Bin\n{applied.Output}".Trim();
                    if (applied.Succeeded)
                    {
                        KeepLineFeeds(held, path);
                    }
                    else
                    {
                        output += "\nSo nothing was discarded: the file is still as it was.";
                    }

                    return applied with
                    {
                        Output = output
                    };
                },
                Cancel.None);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, true);
            }
            catch (IOException)
            {
            }
        }
    }

    // Reads the diff again, byte for byte, as lines picked to commit are: still the one shown,
    // the patch of the lines is written as it was read, a character a byte, for the lines put
    // back to have the bytes they had, whatever the file's encoding, and git asked whether it
    // applies, before anything goes to the Recycle Bin. Then the file is copied as it is, to be
    // put back once it has gone there. Null when ready; otherwise why nothing was discarded.
    static CodeCommands.RepoResult? ReadyToDiscard(DiffSource source, string patchHash, IReadOnlyCollection<int> lines, string patchFile, string held, Cancel cancel)
    {
        var repo = source.Repo;
        var name = source.File.Path;
        if (GitFileDiff.ReadToCommit(source, patchHash, cancel) is not { } diff)
        {
            return new(repo, false, $"{name} changed since its diff was read, so nothing was discarded.");
        }

        if (LinePatch.Discard(diff, lines.ToHashSet()) is not { } patch)
        {
            return new(repo, false, "None of the lines was added or deleted, so nothing was discarded.");
        }

        File.WriteAllText(patchFile, patch, Encoding.Latin1);
        var check = CodeCommands.GitToItsEnd(repo, cancel, "apply", "--check", "--reverse", "--unidiff-zero", "--whitespace=nowarn", patchFile);
        if (!check.Succeeded)
        {
            return check with
            {
                Output = $"{check.Output}\nSo nothing was discarded.".Trim()
            };
        }

        File.Copy(Path.Combine(repo, name.Replace('/', Path.DirectorySeparatorChar)), held);
        return null;
    }

    /// <summary>
    /// Has git ignore <paramref name="path"/>, a file it doesn't track: a line for it alone, from
    /// the top of the repository, at the end of the .gitignore there.
    /// </summary>
    public static void Ignore(string repo, string path) =>
        AddIgnoreLine(repo, IgnoreLine(path));

    /// <summary>
    /// Puts <paramref name="line"/>, as <see cref="IgnoreLine"/>, <see cref="IgnoreExtensionLine"/>
    /// or <see cref="IgnoreFolderLine"/> write one, at the end of the .gitignore at the top of the
    /// repository, on a line of its own.
    /// </summary>
    public static void AddIgnoreLine(string repo, string line)
    {
        var file = Path.Combine(repo, ".gitignore");
        var existing = "";
        if (File.Exists(file))
        {
            existing = File.ReadAllText(file);
        }

        if (existing.Length > 0 &&
            !existing.EndsWith('\n'))
        {
            line = "\n" + line;
        }

        File.AppendAllText(file, line + "\n", new UTF8Encoding(false));
    }

    /// <summary>
    /// The .gitignore line matching <paramref name="path"/> alone: from the top, so a file of
    /// the same name elsewhere isn't ignored too, and what a pattern would read as wildcards, or
    /// a space git would trim from the end, escaped.
    /// </summary>
    internal static string IgnoreLine(string path) =>
        "/" + EscapeIgnored(path);

    /// <summary>
    /// The .gitignore line matching every file ending in <paramref name="extension"/>, wherever
    /// it is, as GitHub Desktop's Ignore all .log files writes it: *.log, escaped as
    /// <see cref="IgnoreLine"/> escapes.
    /// </summary>
    internal static string IgnoreExtensionLine(string extension) =>
        "*" + EscapeIgnored(extension);

    /// <summary>
    /// The .gitignore line matching the folder at <paramref name="folder"/>, and all in it: from
    /// the top, as <see cref="IgnoreLine"/>, so a folder of the same name elsewhere isn't ignored
    /// too, and a slash after, so only a folder is, not a file of that name.
    /// </summary>
    internal static string IgnoreFolderLine(string folder) =>
        IgnoreLine(folder + "/");

    // What a pattern would read as wildcards escaped, and a space git would trim from the end.
    static string EscapeIgnored(string text)
    {
        var line = new StringBuilder();
        foreach (var character in text)
        {
            if (character is '\\' or '*' or '?' or '[')
            {
                line.Append('\\');
            }

            line.Append(character);
        }

        // Git trims spaces after the last that isn't one, an escaped space counting as one, so
        // escaping the last keeps those before it too.
        if (line.Length > 0 &&
            line[^1] == ' ')
        {
            line.Insert(line.Length - 1, "\\");
        }

        return line.ToString();
    }

    /// <summary>
    /// The extension of the file at <paramref name="path"/>, from the last dot of its name, as
    /// GitHub Desktop takes it for Ignore all .log files: .gz for archive.tar.gz. None for a name
    /// whose only dot starts it, .env say, which names one file rather than a type, or ends it.
    /// </summary>
    internal static string? ExtensionOf(string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var dot = name.LastIndexOf('.');
        if (dot <= 0 ||
            dot == name.Length - 1)
        {
            return null;
        }

        return name[dot..];
    }

    /// <summary>
    /// The folders the file at <paramref name="path"/> is in, the nearest first, each from the
    /// top of the repository, as GitHub Desktop offers them to ignore: Source/Deep, then Source,
    /// for Source/Deep/new.txt. None for a file at the top.
    /// </summary>
    internal static List<string> FoldersOf(string path)
    {
        var folders = new List<string>();
        for (var slash = path.LastIndexOf('/'); slash > 0; slash = path.LastIndexOf('/', slash - 1))
        {
            folders.Add(path[..slash]);
        }

        return folders;
    }
}
