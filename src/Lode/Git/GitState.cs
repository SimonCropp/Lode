/// <summary>
/// Where a repository's working tree is: the branch it is on, or the commit when detached, how
/// many commits it is ahead of and behind the branch it tracks, as last fetched, its most recent
/// tag, and the paths that have changes not yet committed, staged or not, files git doesn't
/// track included.
/// <paramref name="Branch"/> is null when detached; <paramref name="Commit"/> is null before the
/// first commit. <paramref name="Files"/> are in order of their paths.
/// </summary>
sealed record GitState(string? Branch, string? Commit, int Ahead, int Behind, IReadOnlyList<GitFile> Files)
{
    /// <summary>
    /// Reads a repository's state. Null when it can't be read: not a repository git will take,
    /// say, or git not installed.
    /// </summary>
    public delegate GitState? Reader(string repo, Cancel cancel);

    public int Changes => Files.Count;

    /// <summary>
    /// The branch this one tracks, as git status names it: origin/main say, the remote's name
    /// and then the branch's there, or a branch of the repository's own by its name alone. Null
    /// where it tracks none.
    /// </summary>
    public string? UpstreamName { get; init; }

    /// <summary>
    /// Whether the branch tracks one, on origin say, which <see cref="Ahead"/> and
    /// <see cref="Behind"/> count against. Without one, both are 0.
    /// </summary>
    public bool Upstream => UpstreamName != null;

    /// <summary>
    /// Whether the branch tracked is gone, as git status -sb says [gone]: deleted on origin
    /// once merged, say, and pruned since. Git names it still, but there is nothing to count
    /// <see cref="Ahead"/> and <see cref="Behind"/> against, so both are 0. Before the first
    /// commit there is nothing to count from either, which git takes as gone too.
    /// </summary>
    public bool UpstreamGone { get; init; }

    /// <summary>
    /// Whether the branch checked out is yet to be published: it has commits, tracks no branch,
    /// none set at all, as a branch made here has, and there is an origin to publish it to. Push
    /// publishes such a branch to one of its own name on origin, which it tracks from then on.
    /// </summary>
    public bool Unpublished { get; init; }

    /// <summary>
    /// The branch's name on origin, where it tracks one there that is there still, as of the
    /// last fetch: origin's feature/x for origin/feature/x, whatever the branch is called here.
    /// Null where it tracks none, one gone, a branch of the repository's own, or one of another
    /// remote, upstream's in a fork say, none of which is on origin as it is.
    /// </summary>
    public string? OriginBranch
    {
        get
        {
            const string prefix = "origin/";
            if (UpstreamGone ||
                UpstreamName is null ||
                !UpstreamName.StartsWith(prefix, StringComparison.Ordinal) ||
                UpstreamName.Length == prefix.Length)
            {
                return null;
            }

            return UpstreamName[prefix.Length..];
        }
    }

    /// <summary>
    /// In a fork, how many commits the repository it was made from has, on its default branch,
    /// that the commit checked out hasn't, as of the last fetch: what Sync fork would bring in.
    /// The fork's upstream remote is that repository, its HEAD the default branch, as GitHub
    /// Desktop records it. 0 for a repository that isn't a fork, or whose upstream has no HEAD
    /// recorded.
    /// </summary>
    public int ForkBehind { get; init; }

    /// <summary>
    /// The most recent tag the commit checked out has in its history, as git describe --tags
    /// finds it: the fewest commits back, annotated or not, and the commit's own where it has
    /// one. Null where there is none, as before the first commit.
    /// </summary>
    public string? Tag { get; init; }

    /// <summary>
    /// The repository's version: the nearest tag back that names one, without its v, as
    /// <see cref="RepoVersion"/> reads it. The tag's own where it names one. Null where none does.
    /// </summary>
    public string? Version { get; init; }

    /// <summary>
    /// How many worktrees the repository is one of, itself and the main one counted, as git
    /// worktree list lists them, a missing one among them: 1 where none has been added. The
    /// status bar shows them where there is more than one, as GitHub Desktop shows its worktree
    /// list. Not one of the parts, which the Git column says too.
    /// </summary>
    public int Worktrees { get; init; } = 1;

    /// <summary>
    /// Whether Git push would have nothing to do: no change, staged or not, for it to commit,
    /// new files included, which it adds, and no commit the branch it tracks hasn't got. Never
    /// without a branch tracked, as the push could be what makes it; nor with the one tracked
    /// gone, there to count no commits against, where every commit is one it hasn't got: the
    /// first in a clone of an empty repository, or one on a branch deleted on origin.
    /// </summary>
    public bool NothingToPush =>
        Upstream &&
        (!UpstreamGone || Commit == null) &&
        Ahead == 0 &&
        Files.Count == 0;

    // The same files too, not just the same list.
    public bool Equals(GitState? other) =>
        other != null &&
        Branch == other.Branch &&
        UpstreamName == other.UpstreamName &&
        UpstreamGone == other.UpstreamGone &&
        Unpublished == other.Unpublished &&
        Commit == other.Commit &&
        Ahead == other.Ahead &&
        Behind == other.Behind &&
        ForkBehind == other.ForkBehind &&
        Tag == other.Tag &&
        Version == other.Version &&
        Worktrees == other.Worktrees &&
        Files.SequenceEqual(other.Files);

    public override int GetHashCode() =>
        HashCode.Combine(Branch, Commit, Ahead, Behind, ForkBehind, Tag, Version, Files.Count);

    /// <summary>
    /// The files in order of their paths, as each reader finds them in an order of its own.
    /// </summary>
    internal static List<GitFile> InOrder(IEnumerable<GitFile> files) =>
        files
            .OrderBy(_ => _.Path, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// What a part of <see cref="Describe"/> says: the branch, or the commit when detached, that
    /// there are no commits yet, and what is to commit, publish, push and pull, and, in a fork, to
    /// bring in from the repository it was made from. The status bar acts on each when clicked.
    /// </summary>
    public enum PartKind
    {
        Branch,
        NoCommits,
        Changes,
        Unpublished,
        Ahead,
        Behind,
        ForkBehind
    }

    public sealed record Part(PartKind Kind, string Text);

    /// <summary>
    /// The parts of the state, in the order <see cref="Describe"/> has them, each only when there
    /// is any.
    /// </summary>
    public List<Part> Parts()
    {
        var parts = new List<Part>();
        if (Branch == null)
        {
            // Only a commit can be checked out detached.
            parts.Add(new(PartKind.Branch, $"Detached at {Commit![..7]}"));
        }
        else
        {
            parts.Add(new(PartKind.Branch, Branch));
        }

        if (Commit == null)
        {
            parts.Add(new(PartKind.NoCommits, "no commits yet"));
        }

        if (Changes > 0)
        {
            parts.Add(new(PartKind.Changes, CountOf(Changes, "change")));
        }

        if (Unpublished)
        {
            parts.Add(new(PartKind.Unpublished, "not published"));
        }

        if (Ahead > 0)
        {
            parts.Add(new(PartKind.Ahead, $"{Ahead} ahead"));
        }

        if (Behind > 0)
        {
            parts.Add(new(PartKind.Behind, $"{Behind} behind"));
        }

        if (ForkBehind > 0)
        {
            parts.Add(new(PartKind.ForkBehind, $"{ForkBehind} behind upstream"));
        }

        return parts;
    }

    /// <summary>
    /// The state as the status bar and the Git column show it: the branch, then what is to commit,
    /// push and pull, and to bring in from upstream, each only when there is any.
    /// </summary>
    public string Describe() =>
        string.Join(" · ", Parts().Select(_ => _.Text));

    internal static string CountOf(int count, string noun)
    {
        if (count == 1)
        {
            return $"1 {noun}";
        }

        return $"{count:N0} {noun}s";
    }

    /// <summary>
    /// Asks the git the user has installed, with their config, in one run of git status, one of
    /// git describe for the tag, one more for the version where the tag doesn't name one, and, in a fork, one more, counting how far behind upstream it is.
    /// </summary>
    public static GitState? FromGit(string repo, Cancel cancel)
    {
        // Git can name no branch, nor commit, of a repository git clone is still fetching, whose
        // HEAD names refs/heads/.invalid till then: there is nothing to show of it yet.
        if (Status(repo, cancel) is not { } state ||
            state is {Branch: "(unknown)", Commit: null})
        {
            return null;
        }

        state = state with
        {
            Worktrees = GitWorktrees.Count(repo)
        };
        if (state.Commit == null)
        {
            return state;
        }

        if (state is {Branch: { } branch, Upstream: false})
        {
            state = state with
            {
                Unpublished = IsUnpublished(
                    _ => CodeCommands.GitOutput(repo, cancel, ["--no-optional-locks", "config", "--get", _]) is {Succeeded: true, Output.Length: > 0},
                    branch)
            };
        }

        var tag = TagFromGit(repo, cancel, []);
        state = state with
        {
            Tag = tag,
            Version = VersionFromGit(repo, cancel, tag)
        };
        if (!CodeCommands.IsFork(repo))
        {
            return state;
        }

        // Fails without a HEAD recorded for upstream, which counts as nothing behind it.
        var count = CodeCommands.GitOutput(repo, cancel, ["--no-optional-locks", "rev-list", "--count", "HEAD..refs/remotes/upstream/HEAD"]);
        if (!count.Succeeded ||
            !int.TryParse(count.Output.Trim(), out var behind))
        {
            return state;
        }

        return state with
        {
            ForkBehind = behind
        };
    }

    /// <summary>
    /// Whether <paramref name="branch"/>, tracking none it can count against, is one Push would
    /// publish: one with no remote set, where the repository has an origin. One with a remote set
    /// but nothing it fetches, Push pushes as git would, so it isn't.
    /// </summary>
    internal static bool IsUnpublished(Func<string, bool> isSet, string branch) =>
        !isSet($"branch.{branch}.remote") &&
        isSet("remote.origin.url");

    // The most recent tag the commit checked out has in its history, as git describe --tags
    // --abbrev=0 gives it: the tag alone, without how far on the commit is. Null where it has
    // none, for which describe fails. Some 55 ms, most of it git starting, however long the
    // history.
    // Only those matching patterns, where there are any.
    static string? TagFromGit(string repo, Cancel cancel, string[] patterns)
    {
        List<string> arguments = ["--no-optional-locks", "describe", "--tags", "--abbrev=0"];
        foreach (var pattern in patterns)
        {
            arguments.Add("--match");
            arguments.Add(pattern);
        }

        var describe = CodeCommands.GitOutput(repo, cancel, [.. arguments]);
        var tag = describe.Output.Trim();
        if (!describe.Succeeded ||
            tag.Length == 0)
        {
            return null;
        }

        return tag;
    }

    // The tag's own, where it names a version: being the nearest of all, it is the nearest of
    // those that do. Otherwise describe again, among those alone.
    static string? VersionFromGit(string repo, Cancel cancel, string? tag)
    {
        if (tag == null)
        {
            return null;
        }

        if (RepoVersion.IsVersion(tag))
        {
            return RepoVersion.Of(tag);
        }

        return RepoVersion.Of(TagFromGit(repo, cancel, RepoVersion.Patterns));
    }

    static GitState? Status(string repo, Cancel cancel)
    {
        // Status otherwise takes the index's lock to write back what it learned of the files,
        // and the user's own git commit, run meanwhile, would fail on that lock. Submodules count
        // only when they are at another commit: what is uncommitted inside one is its own. Each
        // entry ends in a NUL, and no path is quoted.
        var result = CodeCommands.Git(
            repo,
            cancel,
            network: false,
            "--no-optional-locks",
            "status",
            "--porcelain=v2",
            "--branch",
            "--ignore-submodules=dirty",
            "-z");
        if (!result.Succeeded)
        {
            return null;
        }

        return Parse(result.Output);
    }

    /// <summary>
    /// What git status --porcelain=v2 --branch -z said: headers starting "# branch.", then an
    /// entry for each path that has changed, "1" for one changed, "2" renamed or copied, with
    /// where it was as the next entry, "u" unmerged and "?" one git doesn't track, a folder of
    /// them being one, ending in a slash. Each ends in a NUL. After the last, a line break and
    /// whatever git warned of, which CodeCommands.Git adds.
    /// </summary>
    internal static GitState Parse(string output)
    {
        string? commit = null;
        string? branch = null;
        var ahead = 0;
        var behind = 0;
        string? upstream = null;
        var counted = false;
        var files = new List<GitFile>();

        // Each entry where it is in the output, so the only strings made are those kept: a
        // repository with many changes has as many entries.
        var text = output.AsSpan();
        var entries = text.Split('\0');
        while (entries.MoveNext())
        {
            var entry = text[entries.Current];
            if (entry.StartsWith("# branch.oid ", StringComparison.Ordinal))
            {
                var oid = entry["# branch.oid ".Length..];
                if (oid is not "(initial)")
                {
                    commit = oid.ToString();
                }

                continue;
            }

            if (entry.StartsWith("# branch.head ", StringComparison.Ordinal))
            {
                var head = entry["# branch.head ".Length..];
                if (head is not "(detached)")
                {
                    branch = head.ToString();
                }

                continue;
            }

            // Printed whether the branch tracked is there or has gone.
            if (entry.StartsWith("# branch.upstream ", StringComparison.Ordinal))
            {
                upstream = entry["# branch.upstream ".Length..].ToString();
                continue;
            }

            // "+2 -1": ahead, then behind. Missing without an upstream, or one that has gone.
            if (entry.StartsWith("# branch.ab ", StringComparison.Ordinal))
            {
                counted = true;
                var counts = entry["# branch.ab ".Length..];
                var space = counts.IndexOf(' ');
                if (space >= 0 &&
                    counts.LastIndexOf(' ') == space)
                {
                    _ = int.TryParse(counts[..space].TrimStart('+'), out ahead);
                    _ = int.TryParse(counts[(space + 1)..].TrimStart('-'), out behind);
                }

                continue;
            }

            // "1 XY sub mH mI mW hH hI path", X what is staged, Y what isn't, "." for nothing.
            if (entry.StartsWith("1 ", StringComparison.Ordinal))
            {
                files.Add(new(PathAfter(entry, 8), ChangeOf(entry[2], entry[3])));
                continue;
            }

            // As "1", then how alike before the path, and where it was as the next entry.
            if (entry.StartsWith("2 ", StringComparison.Ordinal))
            {
                files.Add(new(PathAfter(entry, 9), ChangeOf(entry[2], entry[3])));
                entries.MoveNext();
                continue;
            }

            if (entry.StartsWith("u ", StringComparison.Ordinal))
            {
                files.Add(new(PathAfter(entry, 10), GitChange.Conflicted));
                continue;
            }

            if (entry.StartsWith("? ", StringComparison.Ordinal))
            {
                files.Add(new(entry[2..].TrimEnd('/').ToString(), GitChange.Untracked));
            }
        }

        return new(branch, commit, ahead, behind, InOrder(files))
        {
            UpstreamName = upstream,
            UpstreamGone = upstream != null && !counted
        };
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

    // What isn't staged says most of a file, as it is what is on disk.
    internal static GitChange ChangeOf(char staged, char unstaged)
    {
        if (unstaged == 'D')
        {
            return GitChange.Deleted;
        }

        if (unstaged != '.')
        {
            return GitChange.Modified;
        }

        return staged switch
        {
            'A' => GitChange.Added,
            'R' or 'C' => GitChange.Renamed,
            'D' => GitChange.Deleted,
            _ => GitChange.Staged
        };
    }
}

/// <summary>
/// A path that has changed, from the top of the repository, with forward slashes. A folder git
/// doesn't track, and so nothing in it, is one, without the slash git ends it with.
/// </summary>
sealed record GitFile(string Path, GitChange Change);

/// <summary>
/// What has happened to a path, as the Git column says it. Modified has changes not yet staged,
/// whatever is staged as well; the rest have only staged changes, but for Untracked, which git
/// doesn't track, and Conflicted, which a merge left to be resolved.
/// </summary>
enum GitChange
{
    Modified,
    Staged,
    Added,
    Renamed,
    Deleted,
    Untracked,
    Conflicted
}
