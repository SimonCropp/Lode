/// <summary>
/// Git and NuGet commands for the repositories in a folder under the code folder. Each git
/// command runs git itself, in each repository it finds in turn, so it does what the git the
/// user has installed does, with their config, credentials and SSH keys.
/// </summary>
static class CodeCommands
{
    /// <summary>
    /// The repositories a question is about, as it names them: "Lode", or "12 repositories"
    /// with the first few named.
    /// </summary>
    internal static string DescribeRepos(IReadOnlyList<string> repos)
    {
        if (repos.Count == 1)
        {
            return Path.GetFileName(repos[0]);
        }

        var names = repos.Take(8).Select(Path.GetFileName);
        var more = "";
        if (repos.Count > 8)
        {
            more = $", and {repos.Count - 8} more";
        }

        return $"{repos.Count} repositories ({string.Join(", ", names)}{more})";
    }

    public sealed record RepoResult(string Repo, bool Succeeded, string Output)
    {
        /// <summary>
        /// The branch whose push was refused, where that was as the one it tracks has commits it
        /// hasn't, which pulling, then pushing again, settles. Null for anything else.
        /// </summary>
        public string? Refused { get; init; }

        /// <summary>
        /// Where a pull found the branch the one checked out tracks gone from the remote, deleted
        /// there once merged say, so there was nothing to pull. Not succeeded, as git pull fails,
        /// but not counted as failed either, trying again changing nothing: see
        /// <see cref="GitPull"/>. Null for anything else.
        /// </summary>
        public GoneBranch? Gone { get; init; }

        /// <summary>
        /// Where a pull or merge would conflict, and was undone: what to run to do it again,
        /// and the files that would conflict, which a coding agent can be asked to settle. Null
        /// for anything else.
        /// </summary>
        public Conflict? Conflict { get; init; }

        /// <summary>
        /// Where a pull was to leave its conflicts to be settled in Changes, and did: what it is
        /// part way through, a merge or a rebase. Not succeeded, as nothing is pulled till they
        /// are settled, but not counted as failed either, that being what was asked for. Null for
        /// anything else.
        /// </summary>
        public string? Left { get; init; }
    }

    /// <summary>
    /// A pull or merge that would conflict, undone. <paramref name="Redo"/> is the git command
    /// that does it again, <paramref name="Unfinished"/> what it leaves part way, a merge or a
    /// rebase, and <paramref name="Files"/> those that would conflict.
    /// </summary>
    public sealed record Conflict(string Redo, string Unfinished, IReadOnlyList<string> Files)
    {
        /// <summary>
        /// The part of the repository's state it was bringing in: the commits behind, for a pull,
        /// or those behind upstream, for Sync fork, which are there to bring in still. Null for
        /// any other merge.
        /// </summary>
        public GitState.PartKind? Part { get; init; }

        /// <summary>
        /// The branch it was undone on, null when detached, and the commit it was put back at. It
        /// would conflict still while that branch is there: moved on since, it may not.
        /// </summary>
        public string? Branch { get; init; }

        /// <inheritdoc cref="Branch"/>
        public string? Commit { get; init; }

        /// <summary>
        /// Whether it is <paramref name="other"/> come upon again, nothing here having changed
        /// between them.
        /// </summary>
        public bool Again(Conflict other) =>
            Redo == other.Redo &&
            Part == other.Part &&
            Branch == other.Branch &&
            Commit == other.Commit &&
            Files.SequenceEqual(other.Files);
    }

    /// <summary>
    /// A branch a pull found the one it tracks gone from <paramref name="Remote"/>.
    /// <paramref name="Merged"/> where what it has is in the default branch already, merged or
    /// squashed in, so nothing is lost with it. <paramref name="Worktree"/> where it is checked
    /// out in a worktree added to the repository, rather than its main one.
    /// </summary>
    public sealed record GoneBranch(string Branch, string Remote, bool Merged, bool Worktree);

    /// <summary>
    /// The repositories a command acts on: the one the folder is in, at its top or anywhere
    /// below, otherwise every repository up to two levels below it.
    /// Only a repository up to <paramref name="codeFolder"/> counts as one the folder is in:
    /// one above it, such as a home folder kept in git, is not one of the code folder's.
    /// Without a code folder, only the folder itself.
    /// </summary>
    public static List<string> FindRepos(string folder, string? codeFolder = null)
    {
        if (RepoContaining(folder, codeFolder ?? folder) is { } repo)
        {
            return [repo];
        }

        var repos = new List<string>();
        Collect(folder, 2, repos);
        repos.Sort(StringComparer.OrdinalIgnoreCase);
        return repos;
    }

    /// <summary>
    /// The repositories of every one of <paramref name="folders"/>, each once.
    /// </summary>
    public static List<string> FindRepos(IReadOnlyList<string> folders, string? codeFolder = null)
    {
        if (folders is [var folder])
        {
            return FindRepos(folder, codeFolder);
        }

        var repos = folders
            .SelectMany(_ => FindRepos(_, codeFolder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        repos.Sort(StringComparer.OrdinalIgnoreCase);
        return repos;
    }

    static void Collect(string folder, int depth, List<string> repos)
    {
        if (depth == 0)
        {
            return;
        }

        IEnumerable<string> children;
        try
        {
            children = Directory.EnumerateDirectories(folder).ToList();
        }
        catch (Exception)
        {
            // An unreadable folder holds no repositories we can use.
            return;
        }

        foreach (var child in children)
        {
            if (IsRepo(child))
            {
                repos.Add(child);
                continue;
            }

            Collect(child, depth - 1, repos);
        }
    }

    /// <summary>
    /// The repository <paramref name="folder"/> is in: itself, or the nearest folder above it,
    /// no further up than <paramref name="top"/>, that is one. Null when there is none.
    /// </summary>
    internal static string? RepoContaining(string folder, string top)
    {
        for (var current = folder; current != null; current = Path.GetDirectoryName(current))
        {
            if (IsRepo(current))
            {
                return current;
            }

            if (Locations.Same(current, top))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the repository is on origin's default branch, main say, as clone recorded it.
    /// Read from the files git keeps, as git would take too long for a menu opening. False when
    /// that can't be told: detached, no origin, or a repository made by init and given an origin
    /// later, which has no default branch recorded.
    /// </summary>
    internal static bool OnDefaultBranch(string repo)
    {
        const string local = "ref: refs/heads/";
        try
        {
            if (GitDirectory(repo) is not { } git ||
                RecordedDefaultName(repo) is not { } defaultBranch)
            {
                return false;
            }

            var head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
            if (!head.StartsWith(local, StringComparison.Ordinal))
            {
                return false;
            }

            var current = head[local.Length..];
            return current == defaultBranch ||
                   current == StandingForDefault(repo, defaultBranch);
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

    /// <summary>
    /// The local branch that stands for origin's default branch where none has its name: one of
    /// a long-lived name still tracking it, master where origin has renamed its own main, as
    /// the branches list has it for the default. Null with a branch of the name, or none
    /// tracking it. Read from the files git keeps. Gone by the name alone, a repository on such
    /// a master was said not to be on the default branch, and switching to it made a main
    /// beside the master.
    /// </summary>
    internal static string? StandingForDefault(string repo, string defaultBranch)
    {
        using var repository = GitRepository.Open(repo);
        if (repository == null ||
            repository.Resolve($"refs/heads/{defaultBranch}") != null)
        {
            return null;
        }

        var merge = $"refs/heads/{defaultBranch}";
        foreach (var name in GitBranches.LongLivedNames)
        {
            if (repository.Config.Get($"branch.{name}.remote") == "origin" &&
                repository.Config.Get($"branch.{name}.merge") == merge &&
                repository.Resolve($"refs/heads/{name}") != null)
            {
                return name;
            }
        }

        return null;
    }

    /// <summary>
    /// The branch origin's HEAD names, main say, read from the file clone recorded it in, without
    /// running git, for the menus to name it. Null where that can't be told: no origin, or a
    /// repository made by init and given an origin later, which has none recorded.
    /// </summary>
    internal static string? RecordedDefaultName(string repo)
    {
        const string remote = "ref: " + originHead;
        try
        {
            if (GitDirectory(repo) is not { } git)
            {
                return null;
            }

            var origin = File.ReadAllText(Path.Combine(CommonDirectory(git), "refs", "remotes", "origin", "HEAD")).Trim();
            if (!origin.StartsWith(remote, StringComparison.Ordinal))
            {
                return null;
            }

            return origin[remote.Length..];
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    ArgumentException)
        {
            return null;
        }
    }

    // The .git folder, or, for a worktree or submodule, the folder its .git file names. A
    // worktree's names it in full, as git has it, with every link in the path followed: it is
    // given as the worktree is reached, so that a repository reached through a link and a
    // worktree of it share the one git folder by name too, for what takes turns on it, or
    // watches it. A submodule's is named from its own folder, so is as that is reached already.
    internal static string? GitDirectory(string repo)
    {
        var git = Path.Combine(repo, ".git");
        if (Directory.Exists(git))
        {
            return git;
        }

        const string prefix = "gitdir: ";
        var text = File.ReadAllText(git).Trim();
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var named = text[prefix.Length..];
        var folder = Path.GetFullPath(Path.Combine(repo, named));
        if (Path.IsPathFullyQualified(named))
        {
            return FolderLinks.To(repo).Reached(folder);
        }

        return folder;
    }

    // Where a worktree's branches and config are: the repository it was added to, as its
    // commondir says.
    internal static string CommonDirectory(string git)
    {
        var common = Path.Combine(git, "commondir");
        if (!File.Exists(common))
        {
            return git;
        }

        return Path.GetFullPath(Path.Combine(git, File.ReadAllText(common).Trim()));
    }

    // A .git folder, or a .git file as a worktree or submodule has.
    internal static bool IsRepo(string folder)
    {
        var git = Path.Combine(folder, ".git");
        return Directory.Exists(git) || File.Exists(git);
    }

    /// <summary>
    /// Brings in what the branch's own on origin has, as git pull does, merging or rebasing as
    /// the user's git config says. One that would conflict is undone, as Sync fork's merge is, so
    /// that none is left part way through a merge or a rebase; nor is one pulled into that is part
    /// way through one already. Cancelled, the fetch stops where it is, but a merge or rebase
    /// begun is left to its end: see <see cref="GitPull"/>. The other branches only behind what
    /// they track are fast-forwarded too: see <see cref="FastForwardOthers"/>.
    /// </summary>
    public static Task<List<RepoResult>> Pull(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => Pull(repo, cancel, "nothing was pulled"));

    /// <summary>
    /// As <see cref="Pull(IReadOnlyList{string}, IProgress{string}?, Cancel)"/>, but one that
    /// conflicts is left part way, for its conflicts to be settled in Changes: for the repository
    /// Changes shows, asked for there, where being left so is seen at once.
    /// </summary>
    public static Task<List<RepoResult>> PullToSettle(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => Pull(repo, cancel, "nothing was pulled", settling: true));

    // A pull git refused before it began, as where it would have to overwrite an uncommitted
    // change, changed nothing, and is left as git said it; one that stopped part way, at a
    // conflict, is undone. Run on a folder of repositories, one left part way would be found only
    // later, its Push refused till it was settled. Part way through a merge or a rebase of the
    // user's own already, which git would refuse to pull into, nothing is pulled: undoing the pull
    // would undo that too, its conflicts settled perhaps, waiting to be committed. Submodules the
    // pull moved on come along, once any undo is done: see GitSubmodules.KeepingInStep. With
    // <paramref name="settling"/>, one stopped by conflicts is left at them, though not one
    // stopped by anything else, which leaves nothing for Changes to settle.
    static RepoResult Pull(string repo, Cancel cancel, string notDone, bool settling = false)
    {
        if (Unfinished(repo) is { } before)
        {
            return new(repo, false, PartWay(before, notDone));
        }

        // Not while the background fetch is fetching it: see FetchTurn.
        using var turn = FetchTurn.Take(repo, cancel);
        var pull = GitSubmodules.KeepingInStep(
            repo,
            cancel,
            () =>
            {
                // Named before it begins: left part way through a rebase, no branch is checked
                // out to say what it tracks.
                string? named = null;
                if (settling)
                {
                    named = Pulling();
                }

                var pulled = GitPull.Run(repo, cancel);
                if (pulled.Succeeded ||
                    Unfinished(repo) is not { } unfinished)
                {
                    return pulled;
                }

                if (named != null &&
                    LeftToSettle(repo, named, unfinished) is { } left)
                {
                    return pulled with
                    {
                        Output = $"{pulled.Output}\n{left}".Trim(),
                        Left = unfinished
                    };
                }

                var (undone, conflict) = Undo(repo, unfinished, Pulling, notDone, "pull it yourself", "git pull", GitState.PartKind.Behind);
                return pulled with
                {
                    Output = $"{pulled.Output}\n{undone}".Trim(),
                    Conflict = conflict
                };
            });

        if (cancel.IsCancellationRequested ||
            FastForwardOthers(repo) is not { } others)
        {
            return pull;
        }

        return pull with
        {
            Output = $"{pull.Output}\n{others}".Trim()
        };

        string Pulling()
        {
            if (TrackedBranch(repo) is { } tracked)
            {
                return $"Pulling {tracked}";
            }

            return "Pulling";
        }
    }

    // What is said of a pull left at its conflicts, and how Changes settles them, as merging a
    // branch says it. Null with no file in conflict, stopped by something else.
    static string? LeftToSettle(string repo, string pulling, string unfinished)
    {
        var conflicted = ConflictedFiles(repo);
        if (conflicted.Length == 0)
        {
            return null;
        }

        var count = conflicted.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
        var then = "commit the merge";
        if (unfinished == "rebase")
        {
            then = "continue the rebase";
        }

        return $"{pulling} left {GitState.CountOf(count, "conflicted file")}, to settle in Changes: pick a side for each, or settle its markers in the editor, then {then}. Abort {unfinished} there puts the branch back.\nIn conflict:\n{conflicted}";
    }

    /// <summary>
    /// Fast-forwards each other local branch that is only behind the branch it tracks, as known
    /// after the pull's fetch, so a pull brings every branch up to date where nothing needs
    /// merging. A branch with commits of its own, one whose tracked branch is gone, and one
    /// checked out, here or in another worktree, whose files would be left behind, are left as
    /// they are. So is one a worktree is part way through rebasing, which git names no worktree
    /// as having checked out: see <see cref="BeingRebased"/>. Each is moved only from where it
    /// was, so one changed meanwhile is left too. Null where none was behind.
    /// </summary>
    internal static string? FastForwardOthers(string repo)
    {
        if (BeingRebased(repo) is not { } rebasing)
        {
            return null;
        }

        var read = GitOutput(
            repo,
            Cancel.None,
            [
                "for-each-ref",
                "--format=%(refname)%00%(objectname)%00%(upstream)%00%(upstream:short)%00%(upstream:trackshort)%00%(worktreepath)",
                "refs/heads",
                "refs/remotes"
            ]);
        if (!read.Succeeded)
        {
            return null;
        }

        var refs = read.Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(_ => _.TrimEnd('\r').Split('\0'))
            .Where(_ => _.Length == 6)
            .ToList();
        var commits = refs.ToDictionary(_ => _[0], _ => _[1], StringComparer.Ordinal);
        var moved = new List<string>();
        var failed = new List<string>();
        foreach (var fields in refs)
        {
            if (fields is not [var name, var commit, var upstream, var upstreamShort, "<", ""] ||
                !name.StartsWith("refs/heads/", StringComparison.Ordinal) ||
                rebasing.Contains(name) ||
                !commits.TryGetValue(upstream, out var to))
            {
                continue;
            }

            var branch = name["refs/heads/".Length..];
            var update = Git(repo, "update-ref", "-m", $"pull: fast-forward to {upstreamShort}", name, to, commit);
            if (update.Succeeded)
            {
                moved.Add(branch);
            }
            else
            {
                failed.Add($"Couldn't fast-forward {branch}: {update.Output}".Trim());
            }
        }

        if (moved.Count == 0 &&
            failed.Count == 0)
        {
            return null;
        }

        var lines = new List<string>();
        if (moved.Count > 0)
        {
            lines.Add($"Fast-forwarded too, being only behind what they track: {string.Join(", ", moved)}.");
        }

        lines.AddRange(failed);
        return string.Join('\n', lines);
    }

    /// <summary>
    /// The branches a worktree of the repository is part way through rebasing, by ref, as the
    /// files git keeps in each worktree's own git folder say: the branch the rebase began on,
    /// and those it moves along with it, with --update-refs. The worktree is on no branch
    /// meanwhile, so git names none as having them checked out, yet the rebase, done, puts each
    /// at what it made of where it began: moved meanwhile, what it was moved to is lost. Null
    /// where they can't be read.
    /// </summary>
    internal static HashSet<string>? BeingRebased(string repo)
    {
        const string heads = "refs/heads/";
        string[] files = [@"rebase-merge\head-name", @"rebase-apply\head-name", @"rebase-merge\update-refs"];
        var branches = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            if (GitDirectory(repo) is not { } git)
            {
                return null;
            }

            var common = CommonDirectory(git);
            List<string> folders = [common];
            var worktrees = Path.Combine(common, "worktrees");
            if (Directory.Exists(worktrees))
            {
                folders.AddRange(Directory.EnumerateDirectories(worktrees));
            }

            foreach (var folder in folders)
            {
                foreach (var file in files)
                {
                    var path = Path.Combine(folder, file);
                    if (!File.Exists(path))
                    {
                        continue;
                    }

                    // update-refs has each branch's ref on a line of its own, then where it was
                    // and where it goes
                    branches.UnionWith(
                        File.ReadLines(path)
                            .Select(_ => _.Trim())
                            .Where(_ => _.StartsWith(heads, StringComparison.Ordinal)));
                }
            }

            return branches;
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

    /// <summary>
    /// Learns what origin has now, its branches and their commits, changing nothing checked
    /// out: how far ahead and behind each branch is follows. In a fork, what upstream has too,
    /// as GitHub Desktop fetches it, so how far behind upstream the branch is follows as well.
    /// A branch deleted on origin, merged and deleted on its site say, goes from the branches
    /// here too, rather than staying as origin/x for ever.
    /// </summary>
    public static Task<List<RepoResult>> Fetch(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(
            repos,
            progress,
            cancel,
            repo => InTurn(repo, cancel, () => Git(repo, cancel, network: true, FetchArguments(repo))));

    static string[] FetchArguments(string repo)
    {
        if (IsFork(repo))
        {
            return ["fetch", "--prune", "--multiple", "origin", "upstream"];
        }

        return ["fetch", "--prune"];
    }

    /// <summary>
    /// A fetch nobody asked for, as <see cref="Fetch"/> does it, for the background fetch: git
    /// is never to ask anything, a password say, nor is the credential helper it asks, Git
    /// Credential Manager say, which would otherwise show its window to sign in. Where either
    /// would have to, the fetch fails, as nobody may be there to answer, and the user's own
    /// Fetch asks as git does.
    /// </summary>
    internal static RepoResult FetchQuietly(string repo, Cancel cancel) =>
        AskingNothing(repo, FetchArguments(repo), cancel);

    /// <summary>
    /// <paramref name="remote"/> alone fetched, as quietly as <see cref="FetchQuietly"/>, for
    /// switching branches, which fetches without being asked to. A branch deleted there goes
    /// from here too, as with <see cref="Fetch"/>. Stopped once it has gone on
    /// <paramref name="longest"/>, <see cref="FetchTurn.Longest"/> unless given, as the background
    /// fetch is, saying so: on a connection that stalled, a remote that stopped answering part
    /// way say, git waits for ever, and it had the repository's turn to fetch, and whatever
    /// waited on it, for as long.
    /// </summary>
    internal static RepoResult FetchRemoteQuietly(string repo, string remote, Cancel cancel, TimeSpan? longest = null)
    {
        using var tooLong = CancelSource.CreateLinkedTokenSource(cancel);
        tooLong.CancelAfter(longest ?? FetchTurn.Longest);
        var limit = tooLong.Token;
        var fetched = InTurn(repo, limit, () => AskingNothing(repo, ["fetch", "--prune", remote], limit));
        if (fetched.Succeeded ||
            cancel.IsCancellationRequested ||
            !limit.IsCancellationRequested)
        {
            return fetched;
        }

        // Stopped here, not cancelled by anyone, which is what git's run says of it.
        var said = fetched.Output;
        if (said.EndsWith(cancelled, StringComparison.Ordinal))
        {
            said = said[..^cancelled.Length];
        }

        return fetched with
        {
            Output = $"{said.TrimEnd()}\nStopped, as it had gone on too long: {remote} may have stopped answering.".Trim()
        };
    }

    static RepoResult AskingNothing(string repo, string[] fetch, Cancel cancel) =>
        Git(repo, cancel, network: true, null, ["-c", "credential.interactive=false", .. fetch], quietly);

    /// <summary>
    /// A fetch run in the repository's turn to fetch, as every fetch of Lode's is, but the
    /// background fetch's and Pull's, which take the turn themselves: see <see cref="FetchTurn"/>.
    /// </summary>
    internal static RepoResult InTurn(string repo, Cancel cancel, Func<RepoResult> fetch)
    {
        using var turn = FetchTurn.Take(repo, cancel);
        return fetch();
    }

    static Dictionary<string, string> quietly = new()
    {
        // Git Credential Manager's own switch, which credential.interactive is too, for one
        // that reads only this. Git itself reads credential.interactive from 2.47, and then
        // asks nothing, neither a program nor the terminal; an older git leaves it to the
        // helper, and is stopped asking by what follows.
        ["GCM_INTERACTIVE"] = "never",

        // Empty, so git asks no program for what it has no answer to, neither core.askPass's
        // nor SSH_ASKPASS's: it looks at this first, and takes it being empty as there being
        // none. GIT_TERMINAL_PROMPT, which every git has, stops the terminal's prompt.
        ["GIT_ASKPASS"] = ""
    };

    /// <summary>
    /// Whether the repository is a fork: one with an upstream remote, the repository it was made
    /// from, as GitHub Desktop sets one up. Read from its config, as git would take too long for
    /// a menu opening.
    /// </summary>
    internal static bool IsFork(string repo) =>
        RemoteSite.UpstreamUrl(repo) != null;

    /// <summary>
    /// Brings each fork up to date with the repository it was made from, as GitHub Desktop's
    /// Fetch origin, Update from upstream and Push origin do, one after another: learns what
    /// origin and upstream have, brings in what origin has that the branch hasn't, merges
    /// upstream's default branch into the branch checked out, then pushes the branch to origin,
    /// one tracking none to one of its own name there, which it tracks from then on, as Push does.
    /// A branch that has diverged from origin is left as it is, as is one whose merge would
    /// conflict: the merge is undone, so none is left part way through one. Nor is one merged
    /// into that is part way through a merge or a rebase already. Submodules upstream moved on
    /// come along: see <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static Task<List<RepoResult>> SyncFork(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => GitSubmodules.KeepingInStep(repo, cancel, () => SyncFork(repo, cancel)));

    static RepoResult SyncFork(string repo, Cancel cancel)
    {
        if (WhyNotMerge(repo, "nothing was merged or pushed") is { } why)
        {
            return new(repo, false, why);
        }

        // What git said at each step, as the result's output says it all.
        var said = new List<string>();
        var fetch = Said(InTurn(repo, cancel, () => Git(repo, cancel, network: true, "fetch", "--multiple", "origin", "upstream")));
        if (!fetch.Succeeded)
        {
            return fetch;
        }

        // Recorded where it had to be asked of upstream, as one added by hand has none, so the
        // state can count how far behind it the branch is from now on.
        var parent = RecordedDefaultBranch(repo, cancel, "upstream");
        if (parent == null)
        {
            var asked = DefaultBranch(repo, cancel, "upstream");
            if (!asked.Succeeded)
            {
                return Said(asked);
            }

            parent = asked.Output;
            Git(repo, "remote", "set-head", "upstream", parent);
        }

        if (CatchUpWithOrigin(repo, cancel) is { } caughtUp)
        {
            var result = Said(caughtUp);
            if (!result.Succeeded)
            {
                return result;
            }
        }

        // Merged by its full name: a tag upstream/main, as a repository can have, would be
        // taken for the short one, and merged in its place.
        var from = $"upstream/{parent}";
        var merge = Said(GitToItsEnd(repo, cancel, "merge", "--no-edit", $"refs/remotes/{from}"));
        if (!merge.Succeeded)
        {
            return Said(UndoMerge(repo, from, merge, part: GitState.PartKind.ForkBehind));
        }

        return Said(PushToOrigin(repo, cancel));

        RepoResult Said(RepoResult result)
        {
            said.Add(result.Output);
            return result with
            {
                Output = string.Join('\n', said).Trim()
            };
        }
    }

    // Brings in what the branch's own on origin has that it hasn't, as a fork synced on its
    // site, or pushed to from another machine, has: the push after would be refused otherwise.
    // Only a fast forward. Null with nothing to bring in, or nothing tracked. One that has
    // diverged fails, changing nothing, as there is no telling how it is to be settled.
    static RepoResult? CatchUpWithOrigin(string repo, Cancel cancel)
    {
        if (TrackedBranch(repo) is not { } tracked)
        {
            return null;
        }

        // "ahead<tab>behind".
        var counts = Git(repo, "rev-list", "--left-right", "--count", "HEAD...@{upstream}");
        var parts = counts.Output.Split('\t', StringSplitOptions.TrimEntries);
        if (!counts.Succeeded ||
            parts.Length != 2 ||
            !int.TryParse(parts[0], out var ahead) ||
            !int.TryParse(parts[1], out var behind) ||
            behind == 0)
        {
            return null;
        }

        if (ahead > 0)
        {
            return new(
                repo,
                false,
                $"The branch has diverged from {tracked}: {GitState.CountOf(ahead, "commit")} here aren't there, and {GitState.CountOf(behind, "commit")} there aren't here. Pull, then sync again. Nothing was merged or pushed.");
        }

        return GitToItsEnd(repo, cancel, "merge", "--ff-only", "@{upstream}");
    }

    // The branch the one checked out tracks, origin/main say, or null where it tracks none, or
    // none is checked out, as part way through a rebase.
    static string? TrackedBranch(string repo)
    {
        var tracked = Git(repo, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}");
        if (tracked is
            {
                Succeeded: true,
                Output.Length: > 0
            })
        {
            return tracked.Output;
        }

        return null;
    }

    // A merge that failed: refused before it began, uncommitted changes in the way say, which
    // changed nothing, or stopped part way, by a conflict, which is undone, the branch and its
    // files as they were before it. Without <paramref name="pushing"/>, a merge that was never to
    // be pushed, it says nothing of pushing, and what git said of one refused.
    // <paramref name="part"/> is the part of the state it was bringing in, where it was one.
    internal static RepoResult UndoMerge(string repo, string from, RepoResult merge, bool pushing = true, GitState.PartKind? part = null)
    {
        if (!Git(repo, "rev-parse", "--quiet", "--verify", "MERGE_HEAD").Succeeded)
        {
            if (!pushing)
            {
                return merge with
                {
                    Output = $"Couldn't merge {from}, so nothing was merged:\n{merge.Output}".Trim()
                };
            }

            return merge with
            {
                Output = $"Couldn't merge {from}, so nothing was merged or pushed."
            };
        }

        string? notPushed = null;
        if (pushing)
        {
            notPushed = "nothing was pushed";
        }

        var (undone, conflict) = Undo(repo, "merge", () => $"Merging {from}", notPushed, "merge it yourself", $"git merge {from}", part);
        return merge with
        {
            Succeeded = false,
            Output = undone,
            Conflict = conflict
        };
    }

    // A merge or a pull that stopped part way, at a conflict say, undone, the branch and its
    // files as they were before it. What it says starts with what was being done, asked once it
    // is undone, as part way through a rebase no branch is checked out to say what it tracks,
    // and what that leaves not done, where it leaves anything, and ends with the files that would
    // conflict. Undone, with files that would conflict, it is a Conflict too, which
    // <paramref name="redo"/> does again, with where that left the repository.
    static (string Said, Conflict? Conflict) Undo(string repo, string unfinished, Func<string> doing, string? notDone, string yourself, string redo, GitState.PartKind? part)
    {
        var conflicted = ConflictedFiles(repo);
        var abort = Git(repo, unfinished, "--abort");
        var undone = $"The {unfinished} was undone: {yourself}, settling the conflicts.";
        if (!abort.Succeeded)
        {
            undone = $"The {unfinished} couldn't be undone: settle the conflicts, or git {unfinished} --abort.\n{abort.Output}";
        }

        var action = doing();
        var so = "";
        if (notDone != null)
        {
            so = $", so {notDone}";
        }

        // Stopped other than by a conflict, as by a commit git couldn't make, there are no files
        // to name.
        if (conflicted.Length == 0)
        {
            return ($"{action} stopped part way{so}. {undone}", null);
        }

        Conflict? conflict = null;
        if (abort.Succeeded)
        {
            conflict = new(redo, unfinished, conflicted.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                Part = part,
                Branch = Said("symbolic-ref", "--quiet", "--short", "HEAD"),
                Commit = Said("rev-parse", "--quiet", "--verify", "HEAD")
            };
        }

        return ($"{action} would conflict{so}. {undone}\nIn conflict:\n{conflicted}", conflict);

        string? Said(params string[] arguments)
        {
            var said = Git(repo, arguments);
            if (said is
                {
                    Succeeded: true,
                    Output.Length: > 0
                })
            {
                return said.Output;
            }

            return null;
        }
    }

    /// <summary>
    /// Pushes the commits the branch has that the one it tracks hasn't, committing nothing.
    /// </summary>
    public static Task<List<RepoResult>> PushCommits(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => GitPush.Run(repo, cancel));

    /// <summary>
    /// Pulls, then pushes: a branch that has diverged from the one it tracks, which origin would
    /// refuse a push to until it has origin's commits too. A pull that fails pushes nothing, and
    /// one that would conflict is undone, as Pull's is.
    /// </summary>
    public static Task<List<RepoResult>> PullThenPush(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => PullThenPush(repo, cancel));

    static RepoResult PullThenPush(string repo, Cancel cancel)
    {
        var pull = Pull(repo, cancel, "nothing was pulled or pushed");
        if (!pull.Succeeded)
        {
            return pull;
        }

        var push = GitPush.Run(repo, cancel);
        return push with
        {
            Output = $"{pull.Output}\n{push.Output}".Trim()
        };
    }

    /// <summary>
    /// Pulls, then pushes, those <paramref name="refused"/>, a while after they were perhaps, the
    /// offer staying in the Actions panel: one with another branch checked out since is left, as
    /// that one is not what was to be pushed.
    /// </summary>
    internal static Task<List<RepoResult>> PullThenPush(IReadOnlyList<RepoResult> refused, IProgress<string>? progress = null, Cancel cancel = default)
    {
        var branches = refused.ToDictionary(_ => _.Repo, _ => _.Refused);
        return ForEach(
            [.. branches.Keys],
            progress,
            cancel,
            repo =>
            {
                var branch = branches[repo];
                var symbolic = Git(repo, "symbolic-ref", "--quiet", "--short", "HEAD");
                if (symbolic.Succeeded &&
                    symbolic.Output == branch)
                {
                    return PullThenPush(repo, cancel);
                }

                // Part way through a rebase, no branch is checked out, which a pull says.
                if (Unfinished(repo) is { } unfinished)
                {
                    return new(repo, false, PartWay(unfinished, "nothing was pulled or pushed"));
                }

                return new(repo, false, $"{branch}, whose push was refused, isn't checked out any more, so nothing was pulled or pushed.");
            });
    }

    /// <summary>
    /// Switches to origin's default branch, main say. A repository with anything uncommitted,
    /// staged or not, or a file git doesn't track, fails, listing them, and stays on its branch:
    /// switching would take them onto the default branch, or git would refuse part way.
    /// </summary>
    public static Task<List<RepoResult>> SwitchToDefaultBranch(IReadOnlyList<string> repos, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(
            repos,
            progress,
            cancel,
            repo =>
            {
                var status = Listed(repo, cancel, [.. NamedAsTheyAre, "status", "--porcelain"]);
                if (!status.Succeeded)
                {
                    return status;
                }

                if (status.Output.Length > 0)
                {
                    return status with
                    {
                        Succeeded = false,
                        Output = $"Uncommitted changes, so not switched:\n{status.Output}"
                    };
                }

                var branch = DefaultBranch(repo, cancel);
                if (!branch.Succeeded)
                {
                    return branch;
                }

                // A branch of another name that stands for it, master still tracking origin's
                // main, is the one switched to, rather than a main made beside it.
                var name = branch.Output;
                try
                {
                    name = StandingForDefault(repo, name) ?? name;
                }
                catch (Exception exception)
                    when (
                        exception is
                            GitFilesException or
                            IOException or
                            UnauthorizedAccessException or
                            ArgumentException)
                {
                }

                // Where there is no local branch of that name yet, git makes one tracking
                // origin's: told that origin's is the one, as in a fork upstream has a branch
                // of the name too, and git, finding it on two remotes, makes none.
                return GitSubmodules.KeepingInStep(repo, cancel, () => GitToItsEnd(repo, cancel, "-c", "checkout.defaultRemote=origin", "switch", name));
            });

    const string originHead = "refs/remotes/origin/";

    /// <summary>
    /// The branch origin's HEAD names, main say, as clone recorded it, without asking origin.
    /// Null without an origin, or in a repository made by init then given an origin, which has
    /// none recorded. Of <paramref name="remote"/> where given, upstream say, as GitHub Desktop
    /// records it for a fork's.
    /// </summary>
    internal static string? RecordedDefaultBranch(string repo, Cancel cancel, string remote = "origin")
    {
        var head = $"refs/remotes/{remote}/";
        var recorded = Git(repo, cancel, network: false, "symbolic-ref", "--quiet", head + "HEAD");
        if (recorded.Succeeded &&
            recorded.Output.StartsWith(head, StringComparison.Ordinal))
        {
            return recorded.Output[head.Length..];
        }

        return null;
    }

    // The branch origin's HEAD names, as the output of a result that succeeded: as clone
    // recorded it, or, in a repository made by init then given an origin, which has none
    // recorded, as origin says now. Fails, saying why, without an origin, or one with no HEAD.
    // Of another remote where given, upstream say.
    internal static RepoResult DefaultBranch(string repo, Cancel cancel, string name = "origin")
    {
        if (RecordedDefaultBranch(repo, cancel, name) is { } recorded)
        {
            return new(repo, true, recorded);
        }

        var remote = Git(repo, cancel, network: true, "ls-remote", "--symref", name, "HEAD");
        if (!remote.Succeeded)
        {
            return remote with
            {
                Output = $"Couldn't ask {name} for its default branch:\n{remote.Output}"
            };
        }

        // "ref: refs/heads/main<tab>HEAD", then the commit it is at.
        const string prefix = "ref: refs/heads/";
        const string suffix = "\tHEAD";
        foreach (var line in remote.Output.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal) &&
                line.EndsWith(suffix, StringComparison.Ordinal))
            {
                return remote with
                {
                    Output = line[prefix.Length..^suffix.Length]
                };
            }
        }

        return remote with
        {
            Succeeded = false,
            Output = $"No default branch: {name}'s HEAD names no branch."
        };
    }

    /// <summary>
    /// Tags <paramref name="commit"/> with <paramref name="name"/>, as History tags the commit
    /// picked, then pushes the tag to origin. A commit on the branch checked out that origin's
    /// hasn't got goes with the tag, with those before it, as the commit checked out goes with
    /// its tag, so the commit tagged is on origin's branch, not only under the tag. One on
    /// origin's already, or on another branch, or detached, has the tag go alone. One that has a
    /// tag of that name already fails, and keeps the tag it has.
    /// </summary>
    public static Task<List<RepoResult>> Tag(IReadOnlyList<string> repos, string name, string commit, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(repos, progress, cancel, repo => TagAndPush(repo, name, commit, null, cancel));

    /// <summary>
    /// Tags the commit each repository has checked out with <paramref name="name"/>, and pushes
    /// the tag to origin. With <paramref name="commitMessage"/>, what is uncommitted is committed
    /// first, as Push commits it, so it is in the tag. The branch's commits origin hasn't got go
    /// with the tag, in the one push, so the commit tagged is on origin's branch, not only under
    /// the tag: both go or neither does. A branch origin hasn't got at all goes too, tracking
    /// origin's from then on. Detached, the tag goes alone. A branch that has diverged from
    /// origin's, as of the last fetch, is left untagged, to be pulled first, and a push that
    /// fails takes the tag off again, so tagging once it is put right finds no tag in the way.
    /// A push stopped part way, cancelled, keeps the tag, as it may have reached origin. One
    /// that has a tag of that name already fails, and keeps the tag it has.
    /// </summary>
    public static Task<List<RepoResult>> Tag(IReadOnlyList<string> repos, string name, IProgress<string>? progress = null, Cancel cancel = default, string? commitMessage = null) =>
        ForEach(repos, progress, cancel, repo => TagAndPush(repo, name, "HEAD", commitMessage, cancel));

    // Tags commit, HEAD or the SHA History picked, and pushes the tag, with what of the branch
    // checked out origin's hasn't got, up to the commit: see BranchToPushWithTag. The tag is
    // annotated, its name its message, and signed where git's config says.
    static RepoResult TagAndPush(string repo, string name, string commit, string? commitMessage, Cancel cancel)
    {
        var committed = "";
        if (commitMessage != null &&
            HasChanges(repo))
        {
            // A branch diverged from origin's, or behind it, would be refused the tag once
            // committed in: said before the commit, which would be kept, pushed nowhere, with no
            // tag. Tag's dialog leaves such a one out already, but by what it read as it asked,
            // which a fetch since, while it was open, may have changed.
            if ((BranchToPushWithTag(repo, commit).Failed ?? RefusedOnceCommitted(repo)) is { } refused)
            {
                return refused;
            }

            var commitResult = CommitAll(repo, commitMessage, "nothing was committed, tagged or pushed", cancel);
            if (!commitResult.Succeeded)
            {
                return commitResult;
            }

            committed = commitResult.Output;
        }

        var (branchRef, newBranch, failed, branch, _) = BranchToPushWithTag(repo, commit);
        if (failed != null)
        {
            return failed with
            {
                Output = $"{committed}\n{failed.Output}".Trim()
            };
        }

        // Annotated, with its name for its message: a tag tag.gpgSign signs has to have one, and
        // with none given git would ask an editor for it, which nobody can use here.
        var tag = GitToItsEnd(repo, cancel, "tag", "-m", name, name, commit);
        if (!tag.Succeeded)
        {
            return tag with
            {
                Output = $"{committed}\n{tag.Output}".Trim()
            };
        }

        List<string> arguments = ["push", "origin", $"refs/tags/{name}"];
        if (branchRef != null)
        {
            arguments = ["push", "--atomic", "origin", branchRef, $"refs/tags/{name}"];
            if (newBranch)
            {
                arguments.Insert(1, "--set-upstream");
            }
        }

        var push = Git(repo, cancel, progress: null, [.. arguments], environment: null, out var exitCode);
        if (!push.Succeeded)
        {
            // Stopped part way, cancelled, the push may have reached origin all the same, which
            // was yet to say so: the tag is kept, and said to be, rather than taken off here
            // while origin has it. Not one git gave up by itself, as the cancel came or not,
            // which it ends with 1, origin having refused it, or 128, origin not reached say:
            // git says of that one that it didn't get there.
            if (cancel.IsCancellationRequested &&
                exitCode is not (null or 1 or 128))
            {
                return push with
                {
                    Output = $"{committed}\n{push.Output}\nThe tag was kept, as its push was stopped part way, so it may have reached origin. To tag again, delete it in History first, which deletes it from origin too.".Trim()
                };
            }

            // Not cancellable: a tag left behind would be in the way of tagging again.
            GitToItsEnd(repo, Cancel.None, "tag", "-d", name);
            return push with
            {
                Output = $"{committed}\n{push.Output}\nThe tag was taken off again, as it didn't reach origin.".Trim()
            };
        }

        // --set-upstream tracks only a branch pushed by name, HEAD among them, not a SHA. Not
        // cancellable: the branch is on origin now.
        if (newBranch &&
            commit != "HEAD")
        {
            GitToItsEnd(repo, Cancel.None, "config", $"branch.{branch}.remote", "origin");
            GitToItsEnd(repo, Cancel.None, "config", $"branch.{branch}.merge", $"refs/heads/{branch}");
        }

        return push with
        {
            Output = $"{committed}\nTagged {name}\n{push.Output}".Trim()
        };
    }

    /// <summary>
    /// What to push with a tag of <paramref name="commit"/>, so origin's branch has the commit
    /// too: the commit to the branch on origin the branch checked out tracks, where origin's
    /// hasn't got it, with <paramref name="Ahead"/> commits, it among them, that origin's hasn't
    /// got; or to a branch of the same name, for one tracking none, which is
    /// <paramref name="NewBranch"/>. Nothing, where origin's has the commit already, or detached,
    /// or tracking another remote, or for a commit not on the branch checked out, as History
    /// shows another branch's while comparing. Failed where it has diverged from origin's, which
    /// would refuse the push. <paramref name="Branch"/> is the branch checked out, where one is.
    /// </summary>
    internal readonly record struct WithTag(string? BranchRef, bool NewBranch, RepoResult? Failed, string? Branch = null, int Ahead = 0);

    internal static WithTag BranchToPushWithTag(string repo, string commit = "HEAD")
    {
        var symbolic = Git(repo, "symbolic-ref", "--quiet", "--short", "HEAD");
        if (!symbolic.Succeeded)
        {
            return default;
        }

        var branch = symbolic.Output.Trim();
        if (commit != "HEAD" &&
            !Git(repo, "merge-base", "--is-ancestor", commit, "HEAD").Succeeded)
        {
            return new(null, false, null, branch);
        }

        var remote = Git(repo, "config", "--get", $"branch.{branch}.remote");
        var merge = Git(repo, "config", "--get", $"branch.{branch}.merge");
        if (!remote.Succeeded ||
            !merge.Succeeded)
        {
            return new($"{commit}:refs/heads/{branch}", true, null, branch);
        }

        if (remote.Output.Trim() != "origin")
        {
            return new(null, false, null, branch);
        }

        // "ahead<tab>behind", as of the last fetch.
        var counts = Git(repo, "rev-list", "--left-right", "--count", $"{commit}...@{{upstream}}");
        var parts = counts.Output.Split('\t', StringSplitOptions.TrimEntries);
        if (!counts.Succeeded ||
            parts.Length != 2 ||
            !int.TryParse(parts[0], out var ahead) ||
            !int.TryParse(parts[1], out var behind))
        {
            // Origin's branch not fetched yet, or gone: pushed to, it is made again.
            return new($"{commit}:{merge.Output.Trim()}", false, null, branch);
        }

        if (ahead == 0)
        {
            return new(null, false, null, branch);
        }

        if (behind > 0)
        {
            return new(null, false, new(repo, false, $"{branch} and origin's have each got commits the other hasn't, so nothing was tagged or pushed. Pull first."), branch, ahead);
        }

        return new($"{commit}:{merge.Output.Trim()}", false, null, branch, ahead);
    }

    /// <summary>
    /// Why a tag couldn't follow a commit made now on the branch checked out, where it couldn't:
    /// the branch is behind the one on origin it tracks, as of the last fetch, so with a commit
    /// of its own each would have commits the other hasn't, and
    /// <see cref="BranchToPushWithTag"/> fail. Null where it could. For Tag to say so before
    /// what is uncommitted is committed: found out only afterwards, the commit was made, pushed
    /// nowhere, and nothing tagged.
    /// </summary>
    internal static RepoResult? RefusedOnceCommitted(string repo)
    {
        var symbolic = Git(repo, "symbolic-ref", "--quiet", "--short", "HEAD");
        if (!symbolic.Succeeded)
        {
            return null;
        }

        var branch = symbolic.Output.Trim();
        var remote = Git(repo, "config", "--get", $"branch.{branch}.remote");
        if (!remote.Succeeded ||
            remote.Output.Trim() != "origin")
        {
            return null;
        }

        var counted = Git(repo, "rev-list", "--count", "HEAD..@{upstream}");
        if (!counted.Succeeded ||
            !int.TryParse(counted.Output, out var behind) ||
            behind == 0)
        {
            return null;
        }

        return new(repo, false, $"{branch} is behind origin's, so a commit made first couldn't be pushed with the tag: nothing was committed, tagged or pushed. Pull first.");
    }

    /// <summary>
    /// What Push finds before it asks: whether any of the repositories has anything to commit,
    /// <paramref name="Changed"/>, for it to ask for a message only then, and what they have
    /// that git doesn't track, for the question to say.
    /// </summary>
    public sealed record ToCommit(bool Changed, Untracked Untracked);

    /// <summary>
    /// What Push finds in the repositories before it asks, as <see cref="ToCommit"/> has it.
    /// Each repository's at once, as git runs in each on its own: one after another, a code
    /// folder of a hundred took seconds, with nothing shown meanwhile. One GitCache knows, fresh,
    /// to have nothing to push isn't looked in, as it has nothing to commit, nor a new file.
    /// </summary>
    public static ToCommit FindToCommit(IReadOnlyList<string> repos)
    {
        var found = InParallel(
            repos
                .Where(_ => !KnownNothingToPush(_))
                .ToList(),
            _ => new Found(_, HasChanges(_), UntrackedIn(_)));
        var newFiles = found.Sum(_ => _.Untracked.Files);
        var inside = found
            .SelectMany(_ => _.Untracked.Repos.Select(name => Path.Combine(_.Repo, name.Replace('/', Path.DirectorySeparatorChar))))
            .ToList();
        return new(found.Any(_ => _.Changed), new(newFiles, inside));
    }

    sealed record Found(string Repo, bool Changed, (int Files, List<string> Repos) Untracked);

    /// <summary>
    /// Whether GitCache knows, fresh, that Push would have nothing to do in the repository: no
    /// change to commit, new files included, and no commit the branch it tracks hasn't got, as
    /// of the last fetch. Push neither looks in such a repository nor pushes it, as pushing is a
    /// round trip to origin for nothing; the menu leaves Push off where every one is such.
    /// </summary>
    internal static bool KnownNothingToPush(string repo) =>
        GitCache.TryGet(repo, out var state, out _, out var fresh) &&
        fresh &&
        state.NothingToPush;

    // Anything to commit: a change, staged or not, or a file git doesn't track nor ignores, as
    // Push adds them.
    static bool HasChanges(string repo)
    {
        var status = Listed(repo, "status", "--porcelain", "--ignore-submodules=dirty");
        return status is
        {
            Succeeded: true,
            Output.Length: > 0
        };
    }

    /// <summary>
    /// History's Revert commit: a new commit, on the branch checked out, undoing what
    /// <paramref name="commit"/> changed, with git's message for it. A merge is undone against
    /// its first parent, the branch it was merged into. The commit is not pushed. One that
    /// conflicts with what has changed since is given up, so the repository is left as it was,
    /// not part way through a revert. Submodules the commit moved go back with it: see
    /// <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static Task<List<RepoResult>> Revert(string repo, GitCommit commit, Cancel cancel = default) =>
        ForEach([repo], null, cancel, _ => GitSubmodules.KeepingInStep(_, cancel, () => RevertCommit(_, commit, cancel)));

    static RepoResult RevertCommit(string repo, GitCommit commit, Cancel cancel)
    {
        List<string> arguments = ["revert", "--no-edit"];
        if (commit.Parents.Count > 1)
        {
            arguments.AddRange(["-m", "1"]);
        }

        arguments.Add(commit.Sha);
        var revert = GitToItsEnd(repo, cancel, arguments.ToArray());
        if (revert.Succeeded)
        {
            return revert;
        }

        // Not cancellable: a revert left part way would be in the way of everything after.
        if (Git(repo, "rev-parse", "--quiet", "--verify", "REVERT_HEAD").Succeeded)
        {
            GitToItsEnd(repo, Cancel.None, "revert", "--abort");
            return revert with
            {
                Output = $"{revert.Output}\nThe revert conflicts with what has changed since, so it was given up, and nothing was committed.".Trim()
            };
        }

        return revert;
    }

    /// <summary>
    /// History's Undo commit, as GitHub Desktop's: <paramref name="commit"/>, the last on the
    /// branch, taken off it, its changes left uncommitted and unstaged, as git reset --mixed
    /// leaves them, and the files as they were, so what was uncommitted already stays. The first
    /// commit leaves the branch with none, its files staged. Nothing is done where the commit
    /// isn't the last any more, or has been pushed, or part way through a merge, which a reset
    /// would give up.
    /// </summary>
    public static Task<List<RepoResult>> UndoCommit(string repo, GitCommit commit, Cancel cancel = default) =>
        ForEach(
            [repo],
            null,
            cancel,
            _ =>
            {
                if (GitChanges.IsMerging(_))
                {
                    return new(_, false, "Nothing was undone: a merge, cherry pick or revert is part way. Commit it or give it up first.");
                }

                if (GitHistory.WhyNotRewrite(_, commit.Sha, cancel) is { } why)
                {
                    return new(_, false, $"Nothing was undone: {why}.");
                }

                // The branch moved, only if it is still at the commit, so a commit made since
                // isn't taken off with it.
                if (commit.Parents.Count == 0)
                {
                    return GitToItsEnd(_, cancel, "update-ref", "-m", "undo commit", "-d", "HEAD", commit.Sha);
                }

                var parent = commit.Parents[0];
                var moved = GitToItsEnd(_, cancel, "update-ref", "-m", $"reset: moving to {parent}", "HEAD", parent, commit.Sha);
                if (!moved.Succeeded)
                {
                    return moved;
                }

                // Not cancellable: with the branch moved, the index has to follow it, or the
                // commit's changes would show staged.
                return GitToItsEnd(_, Cancel.None, "reset", "-q");
            });

    /// <summary>
    /// Deletes the tag <paramref name="name"/> from each repository and from origin. Gone from
    /// one of them already, or never pushed, it goes from the other; in neither, it fails.
    /// </summary>
    public static Task<List<RepoResult>> DeleteTag(IReadOnlyList<string> repos, string name, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(
            repos,
            progress,
            cancel,
            repo =>
            {
                var local = GitToItsEnd(repo, cancel, "tag", "-d", name);
                var remote = Git(repo, cancel, network: true, "push", "origin", "--delete", $"refs/tags/{name}");

                // Git speaks English here, as Git asks it to, so what it says can be read. Origin
                // without the tag refuses, as GitHub does, or deletes it all the same with a
                // warning, as origin in a folder does.
                var notLocal = !local.Succeeded && local.Output.Contains("not found", StringComparison.Ordinal);
                var notRemote = remote.Succeeded switch
                {
                    true => remote.Output.Contains("non-existent ref", StringComparison.Ordinal),
                    false => remote.Output.Contains("remote ref does not exist", StringComparison.Ordinal)
                };
                var remoteDeleted = remote.Succeeded &&
                                    !notRemote;
                var succeeded = (local.Succeeded || notLocal) &&
                                (remoteDeleted || notRemote) &&
                                (local.Succeeded || remoteDeleted);
                return remote with
                {
                    Succeeded = succeeded,
                    Output = $"{local.Output}\n{remote.Output}".Trim()
                };
            });

    /// <summary>
    /// The commit message Push offers, for the changes too small to say more of.
    /// </summary>
    internal const string DefaultCommitMessage = "refs or cleanup";

    /// <summary>
    /// Commits every change with the message, new files included, as the Changes pane commits
    /// them, though not what git ignores, then pushes to origin. With no message, where nothing
    /// was uncommitted as it asked, it only pushes. A branch tracking none, as one made here
    /// does, goes to one of its own name on origin, which it tracks from then on. One GitCache
    /// knows, fresh as it comes to it, to have nothing to push is left as it is: see
    /// <see cref="KnownNothingToPush"/>.
    /// </summary>
    public static Task<List<RepoResult>> Push(IReadOnlyList<string> repos, string? message, IProgress<string>? progress = null, Cancel cancel = default) =>
        ForEach(
            repos,
            progress,
            cancel,
            repo =>
            {
                // Asked as it comes to it, not as the question was, so a change made while the
                // question waited is pushed.
                if (KnownNothingToPush(repo))
                {
                    return new(repo, true, nothingToPush);
                }

                if (message == null)
                {
                    return PushToOrigin(repo, cancel);
                }

                var commit = CommitAll(repo, message, "nothing was committed or pushed", cancel);
                if (!commit.Succeeded)
                {
                    return commit;
                }

                var push = PushToOrigin(repo, cancel);
                return push with
                {
                    Output = $"{commit.Output}\n{push.Output}".Trim()
                };
            });

    // What Push says of a repository it left, as git says it of one it pushed nothing from.
    const string nothingToPush = "Nothing to push: everything up-to-date";

    // Pushes the branch checked out to origin, as git push does, to the branch it tracks there.
    // One tracking none, as a branch made here does, Lode's own among them, goes to a branch of
    // its own name on origin, which it then tracks, as GitHub Desktop publishes one: git would
    // refuse it, having nowhere set to push to, as push.default=simple has it, unless
    // push.autoSetupRemote is set. Detached, there is no branch to push, which git says.
    static RepoResult PushToOrigin(string repo, Cancel cancel)
    {
        var symbolic = Git(repo, "symbolic-ref", "--quiet", "--short", "HEAD");
        if (!symbolic.Succeeded)
        {
            return Git(repo, cancel, network: true, "push", "origin");
        }

        var branch = symbolic.Output.Trim();
        if (Git(repo, "config", "--get", $"branch.{branch}.remote").Succeeded)
        {
            return GitPush.Run(repo, cancel, "origin");
        }

        var push = Git(repo, cancel, network: true, "push", "--set-upstream", "origin", $"HEAD:refs/heads/{branch}");
        if (!push.Succeeded)
        {
            return push;
        }

        return push with
        {
            Output = $"{push.Output}\nPublished {branch} to origin, as origin/{branch}, which it tracks from now on.".Trim()
        };
    }

    // Commits every change, new files included, as Push and Tag commit them: what went wrong,
    // ending with what was not done, or what the commit said. Nothing to commit is fine: there
    // may still be commits to push. A repository of its own inside, git doesn't track, a clone or
    // a worktree say, is left out, and said to be: git would add it as a link to its commit, a
    // warning all it says of it, and Push send a link to a commit origin hasn't got.
    static RepoResult CommitAll(string repo, string message, string notDone, Cancel cancel)
    {
        if (WhyNotChange(repo, notDone) is { } why)
        {
            return new(repo, false, why);
        }

        var inside = UntrackedIn(repo).Repos;
        var add = GitToItsEnd(repo, cancel, AddAll(inside));
        if (!add.Succeeded)
        {
            return add;
        }

        var commit = GitToItsEnd(repo, cancel, "commit", "-m", message);
        if (!commit.Succeeded &&
            !NothingToCommit(repo))
        {
            return commit;
        }

        var leftOut = inside.Select(_ => $"Left out {_}/, a repository of its own");
        return commit with
        {
            Succeeded = true,
            Output = string.Join('\n', [.. leftOut, commit.Output]).Trim()
        };
    }

    /// <summary>
    /// Git's add of every change, new files included, but for <paramref name="leaving"/>, the
    /// repositories inside as git names them, each left out by a pathspec of its own. Each is
    /// taken as it is named, not as a pattern, whose brackets would leave out more than it, and
    /// as a pathspec even where GIT_LITERAL_PATHSPECS is set, which would otherwise have git
    /// look for a file named ":(exclude,literal)tools".
    /// </summary>
    internal static string[] AddAll(IReadOnlyList<string> leaving)
    {
        if (leaving.Count == 0)
        {
            return ["add", "--all"];
        }

        return ["--no-literal-pathspecs", "add", "--all", "--", ".", .. leaving.Select(_ => $":(exclude,literal){_}")];
    }

    // Why Push is not to commit in a repository, nor Sync fork to merge, or null where they can,
    // ending with what was not done. With files still in conflict, from a pull say, Push would
    // commit them as they are, the markers in them, as the merge settled, and send that. With no
    // branch checked out, as part way through a rebase, or on a tag, either would make a commit
    // no branch has, which there is nowhere to send, and the next switch leaves behind.
    internal static string? WhyNotChange(string repo, string notDone)
    {
        var unmerged = Listed(repo, "ls-files", "--unmerged");
        if (unmerged is
            {
                Succeeded: true,
                Output.Length: > 0
            })
        {
            if (Unfinished(repo) is { } unfinished)
            {
                return $"Files in it are still in conflict, from a {unfinished} not finished, so {notDone}. {Settle(unfinished)}";
            }

            return $"Files in it are still in conflict, from a merge or a rebase not finished, so {notDone}.";
        }

        // One not a repository at all is for the commit to say.
        if (!Git(repo, "symbolic-ref", "--quiet", "HEAD").Succeeded &&
            Git(repo, "rev-parse", "--verify", "--quiet", "HEAD").Succeeded)
        {
            return $"No branch is checked out in it, so {notDone}.";
        }

        return null;
    }

    // Why Sync fork, or a merge, squash, rebase or update from the default branch, is not to
    // merge in a repository, or null where it can: as for a change, and where it is part way
    // through a merge or a rebase already, its conflicts settled perhaps, waiting to be
    // committed, which is said first, as part way through a rebase no branch is checked out. Git
    // would refuse to merge into it, and the merge then undone, as one that stopped part way is,
    // would undo the user's own with it. Push, which doesn't merge, commits such a merge, as
    // Commit merge would.
    internal static string? WhyNotMerge(string repo, string notDone)
    {
        if (Unfinished(repo) is { } unfinished)
        {
            return PartWay(unfinished, notDone);
        }

        return WhyNotChange(repo, notDone);
    }

    static string PartWay(string unfinished, string notDone) =>
        $"It is part way through a {unfinished}, so {notDone}. {Settle(unfinished)}";

    // What can be done about what it is part way through, for a refusal to end with. Changes
    // settles and commits a merge, a cherry-pick or a revert, or aborts it, but has no rebase to
    // go on with.
    static string Settle(string unfinished)
    {
        if (unfinished == "rebase")
        {
            return "Go on with it once its conflicts are settled, git rebase --continue, or give it up, git rebase --abort.";
        }

        return "Settle its conflicts in Changes and commit it, or abort it there.";
    }

    /// <summary>
    /// What git is part way through in the repository, as the command that started it is named,
    /// whose --abort undoes it: merge, rebase, cherry-pick or revert. Null where it is part way
    /// through none. Read from the files git keeps while it is, as the Changes pane reads them.
    /// </summary>
    internal static string? Unfinished(string repo)
    {
        try
        {
            if (GitDirectory(repo) is not { } git)
            {
                return null;
            }

            if (Directory.Exists(Path.Combine(git, "rebase-merge")) ||
                Directory.Exists(Path.Combine(git, "rebase-apply")))
            {
                return "rebase";
            }

            if (File.Exists(Path.Combine(git, "MERGE_HEAD")))
            {
                return "merge";
            }

            if (File.Exists(Path.Combine(git, "CHERRY_PICK_HEAD")))
            {
                return "cherry-pick";
            }

            if (File.Exists(Path.Combine(git, "REVERT_HEAD")))
            {
                return "revert";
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

    // Whether the commit had nothing to commit: everything added, nothing staged. Asked of git,
    // rather than read from what the commit said, which it words one way for a clean folder and
    // another for one with files it doesn't track, as a repository of its own inside is, add
    // being told to leave it out. Nor do changes inside a submodule count, which add leaves too.
    static bool NothingToCommit(string repo)
    {
        var status = Listed(repo, "status", "--porcelain", "--untracked-files=no", "--ignore-submodules=dirty");
        return status is
        {
            Succeeded: true,
            Output.Length: 0
        };
    }

    /// <summary>
    /// What the repositories have that git doesn't track yet, nor ignores, for Push's question to
    /// say: how many new files it adds, a folder of them counting each file in it, and the
    /// repositories of their own inside, by their full paths, which it leaves out.
    /// </summary>
    public sealed record Untracked(int NewFiles, IReadOnlyList<string> Repos);

    // What git doesn't track in the repository, nor ignores: how many files, and the
    // repositories of their own inside, as git names them, relative to it. Git lists one as a
    // folder, a slash after it, without looking in it, as it lists no other folder; it is one
    // where the folder holds a .git, a repository's folder or a worktree's file.
    static (int Files, List<string> Repos) UntrackedIn(string repo)
    {
        var result = GitOutput(repo, Cancel.None, ["ls-files", "--others", "--exclude-standard", "-z"]);
        if (!result.Succeeded)
        {
            return (0, []);
        }

        var files = 0;
        var repos = new List<string>();
        foreach (var entry in result.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = entry.TrimEnd('/');
            if (name.Length < entry.Length &&
                IsRepo(Path.Combine(repo, name.Replace('/', Path.DirectorySeparatorChar))))
            {
                repos.Add(name);
                continue;
            }

            files++;
        }

        return (files, repos);
    }

    /// <summary>
    /// What Discard works on in <paramref name="Repo"/>: the whole of it, with no
    /// <paramref name="Folders"/>, or only those folders inside it, by their full paths.
    /// </summary>
    public sealed record Discarding(string Repo, IReadOnlyList<string> Folders);

    /// <summary>
    /// What Discard of <paramref name="folders"/> works on, each repository once. A folder below
    /// the top of a repository is that folder alone, as Purge purges it alone; a repository's own
    /// folder is the whole of it, and a folder holding repositories, the code folder say, the
    /// whole of each, found as Push finds them. A folder inside another picked, or in a
    /// repository picked whole, is discarded with that.
    /// </summary>
    public static List<Discarding> DiscardTargets(IReadOnlyList<string> folders, string? codeFolder = null)
    {
        var whole = new List<string>();
        var inside = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            if (RepoContaining(folder, codeFolder ?? folder) is { } repo &&
                !Locations.Same(repo, folder))
            {
                if (!inside.TryGetValue(repo, out var picked))
                {
                    picked = [];
                    inside[repo] = picked;
                }

                picked.Add(folder);
                continue;
            }

            whole.AddRange(FindRepos(folder, codeFolder));
        }

        var targets = whole
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(_ => new Discarding(_, []))
            .ToList();
        targets.AddRange(
            inside
                .Where(_ => !whole.Contains(_.Key, StringComparer.OrdinalIgnoreCase))
                .Select(_ => new Discarding(_.Key, Outermost(_.Value))));
        targets.Sort((first, second) => StringComparer.OrdinalIgnoreCase.Compare(first.Repo, second.Repo));
        return targets;
    }

    /// <summary>
    /// Moves the files to the Recycle Bin in one go, giving whether they all went.
    /// </summary>
    public delegate Task<bool> Recycler(IReadOnlyList<string> paths);

    /// <summary>
    /// Throws away every uncommitted change in what each of <paramref name="targets"/> covers,
    /// staged or not, and deletes what git doesn't track, folders included, though not what it
    /// ignores, that being Purge's, nor a repository of its own inside. The files as they are go
    /// to the Recycle Bin first, with <paramref name="recycle"/>, as the Changes pane's Discard
    /// sends them, so each can be got back: those to be put back as the last commit has them, and
    /// those to be deleted. Where they can't all go, nothing is discarded. A whole repository with
    /// nothing committed yet goes back to empty.
    /// </summary>
    public static async Task<List<RepoResult>> Discard(IReadOnlyList<Discarding> targets, Recycler recycle, IProgress<string>? progress = null, Cancel cancel = default)
    {
        var byRepo = targets.ToDictionary(_ => _.Repo, StringComparer.OrdinalIgnoreCase);
        var repos = targets
            .Select(_ => _.Repo)
            .ToList();

        // Found once asked, so a change made while the question waited goes to the Recycle Bin
        // too. Each repository's at once, as git runs in each on its own.
        var found = await Task.Run(
            () => InParallel(
                repos,
                _ => FindDiscarding(byRepo[_], cancel),
                done =>
                {
                    if (repos.Count > 1)
                    {
                        progress?.Report($"Looked in {done} of {repos.Count}");
                    }
                },
                cancel),
            cancel);
        cancel.ThrowIfCancellationRequested();

        var paths = found
            .SelectMany(_ => _.OnDisk)
            .ToList();
        if (paths.Count > 0)
        {
            progress?.Report($"Moving {GitState.CountOf(paths.Count, "file")} to the {Locations.Bin}");
            if (!await recycle(paths))
            {
                return found
                    .Select(_ => new RepoResult(_.Target.Repo, false, $"Not all the files could go to the {Locations.Bin}, so nothing was discarded. Those that went are there, to restore."))
                    .ToList();
            }
        }

        // Seen through once the files are in the Recycle Bin, cancelled or not: stopped there,
        // a file changed would be missing, not put back as the last commit has it.
        var byFound = found.ToDictionary(_ => _.Target.Repo, StringComparer.OrdinalIgnoreCase);
        return await ForEach(
            found
                .Select(_ => _.Target.Repo)
                .ToList(),
            progress,
            Cancel.None,
            _ => DiscardIn(byFound[_]));
    }

    // What Discard found in a repository: the changes in what it covers, as the Changes pane
    // reads them, null where git couldn't read them, and the files as they are on disk among
    // them, which go to the Recycle Bin. A repository of its own inside is listed as a folder,
    // which git clean leaves, so isn't among them, nor is a file deleted already.
    sealed record Discardable(Discarding Target, GitChanges? Changes, IReadOnlyList<Change> Covered, IReadOnlyList<string> OnDisk);

    static Discardable FindDiscarding(Discarding target, Cancel cancel)
    {
        if (GitChanges.Read(target.Repo, cancel) is not { } changes)
        {
            return new(target, null, [], []);
        }

        var covered = changes.Files
            .Where(_ => target.Folders.Count == 0 ||
                        _.Paths().Any(path => target.Folders.Any(folder => Locations.IsWithin(FullPath(target.Repo, path), folder))))
            .ToList();
        // As the Changes pane's Discard finds them: where a rename was from too, which putting it
        // back writes over, and each once, as two rows can share a path.
        var onDisk = GitChanges.OnDisk(target.Repo, covered);
        return new(target, changes, covered, onDisk);
    }

    static string FullPath(string repo, string path) =>
        Path.Combine(repo, path.Replace('/', Path.DirectorySeparatorChar));

    static RepoResult DiscardIn(Discardable found)
    {
        var repo = found.Target.Repo;
        if (found.Changes is not { } changes)
        {
            return new(repo, false, "Git couldn't read its changes, so nothing was discarded.");
        }

        List<string> output = [];
        if (found.OnDisk.Count > 0)
        {
            output.Add($"Moved {GitState.CountOf(found.OnDisk.Count, "file")} as they were to the {Locations.Bin}");
        }

        if (found.Target.Folders.Count == 0)
        {
            // Rather than restore, which puts back only what is not staged, leaving staged
            // changes for the next Push to commit. It ends a merge part way too.
            var reset = GitToItsEnd(repo, Cancel.None, "reset", "--hard");
            output.Add(reset.Output);
            if (!reset.Succeeded)
            {
                return new(repo, false, Lines(output));
            }

            var clean = Git(repo, [.. NamedAsTheyAre, "clean", "-f", "-d"]);
            output.Add(clean.Output);
            return new(repo, clean.Succeeded, Lines(output));
        }

        // Only the files found in the folders are put back, staged changes too, as the Changes
        // pane puts them back: reset has no way to stop at a folder.
        var restore = GitChanges.Restore(repo, found.Covered, changes.HasCommits, Cancel.None);
        output.Add(restore.Output);
        if (!restore.Succeeded)
        {
            return new(repo, false, Lines(output));
        }

        // Run in each folder, clean goes no further than it, and leaves the folder itself, as
        // Purge does. One whose every file was new is gone by now, as git leaves no empty
        // folder when it puts them back: nothing is left in it to clean, and git can't be
        // started in it.
        foreach (var folder in found.Target.Folders)
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            var clean = Git(folder, [.. NamedAsTheyAre, "clean", "-f", "-d"]);
            output.Add(clean.Output);
            if (!clean.Succeeded)
            {
                return new(repo, false, Lines(output));
            }
        }

        return new(repo, true, Lines(output));
    }

    static string Lines(IEnumerable<string> lines) =>
        string.Join('\n', lines.Where(_ => _.Length > 0));

    // Several repositories at once, each its own working tree, so a code folder's worth of
    // pulls is not one wait on the network after another. A repository and its worktrees, though,
    // take turns, as git in two of them at once would race to write the refs they share, a
    // fetch's origin/main say, one failing to lock it: see SharingRepository. With more than
    // one, reports how many are done. With one, the entry's folder already says. Cancelled, it
    // starts no more of them, and gives those it went through, in the order they were given.
    internal static Task<List<RepoResult>> ForEach(IReadOnlyList<string> repos, IProgress<string>? progress, Cancel cancel, Func<string, RepoResult> action) =>
        Task.Run(
            () =>
            {
                var finished = 0;
                return InParallel(
                        SharingRepository(repos),
                        group =>
                        {
                            var results = new List<(int Index, RepoResult Result)>();
                            foreach (var index in group)
                            {
                                if (cancel.IsCancellationRequested)
                                {
                                    break;
                                }

                                results.Add((index, action(repos[index])));
                                var done = Interlocked.Increment(ref finished);
                                if (repos.Count > 1)
                                {
                                    progress?.Report($"{done} of {repos.Count} done");
                                }
                            }

                            return results;
                        },
                        cancel: cancel)
                    .SelectMany(_ => _)
                    .OrderBy(_ => _.Index)
                    .Select(_ => _.Result)
                    .ToList();
            },
            cancel);

    /// <summary>
    /// The positions of <paramref name="repos"/>, in groups that share one repository on disk,
    /// its objects, refs and config: a repository and its worktrees, as Checkout in new worktree
    /// puts Repo-feature beside Repo. The groups are in the order the first of each is, and each
    /// in the order given. One whose git directory can't be read is a group of its own.
    /// </summary>
    internal static List<List<int>> SharingRepository(IReadOnlyList<string> repos) =>
        Enumerable.Range(0, repos.Count)
            .GroupBy(_ => SharedDirectory(repos[_]) ?? repos[_], StringComparer.OrdinalIgnoreCase)
            .Select(_ => _.ToList())
            .ToList();

    /// <summary>
    /// The git directory a repository shares with its worktrees, where its objects and refs are:
    /// its own .git folder, or, for a worktree, the one its .git file leads to, as its commondir
    /// says. As a full path, which spells out an 8.3 name, RUNNER~1 say, as git does in what it
    /// writes in a worktree's .git file. Null where it can't be read.
    /// </summary>
    internal static string? SharedDirectory(string repo)
    {
        try
        {
            if (GitDirectory(repo) is not { } git)
            {
                return null;
            }

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(CommonDirectory(git)));
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// How many repositories git is run in at once.
    /// </summary>
    internal const int AtOnce = 6;

    /// <summary>
    /// <paramref name="action"/> for each item, <see cref="AtOnce"/> at a time, giving what each
    /// gave in the order the items are, and <paramref name="done"/> how many are done as each
    /// is. Cancelled, it starts no more, and gives only those it started.
    /// </summary>
    internal static List<T> InParallel<TItem, T>(IReadOnlyList<TItem> items, Func<TItem, T> action, Action<int>? done = null, Cancel cancel = default)
        where T : class
    {
        var results = new T?[items.Count];
        var finished = 0;
        Parallel.For(
            0,
            items.Count,
            new()
            {
                MaxDegreeOfParallelism = AtOnce
            },
            (index, state) =>
            {
                if (cancel.IsCancellationRequested)
                {
                    state.Stop();
                    return;
                }

                results[index] = action(items[index]);
                done?.Invoke(Interlocked.Increment(ref finished));
            });
        return [.. results.OfType<T>()];
    }

    internal static RepoResult Git(string repo, params string[] arguments) =>
        Git(repo, Cancel.None, network: false, arguments);

    /// <param name="cancel">Stops git, and whatever it started, ssh say, where it is: for one
    /// that changes the repository, <see cref="GitToItsEnd"/>.</param>
    /// <param name="network">Whether git may go to a remote, over ssh perhaps, as the caller
    /// says it of the command. It changes nothing of how git is run: every git, going to a remote
    /// or not, is told not to wait on ssh, as what it runs, a smudge filter say, can go to one.</param>
    internal static RepoResult Git(string repo, Cancel cancel, bool network, params string[] arguments) =>
        Git(repo, cancel, network, null, arguments);

    /// <summary>
    /// Git changing the repository where it is, a commit, a switch or a reset say, or the merge
    /// or rebase of a pull: not started once cancelled, but, once started, left to finish.
    /// Stopped part way it leaves the index locked, so that no git works there until the lock is
    /// deleted by hand, and the files half changed, or a rebase part way. What it gives is what
    /// git did, cancelled meanwhile or not: it is the step after that isn't started. A git that
    /// does both, going to a remote then changing the repository, as git pull does, is run in its
    /// two parts, so that the one that can wait on the network can be stopped.
    /// </summary>
    internal static RepoResult GitToItsEnd(string repo, Cancel cancel, params string[] arguments) =>
        GitToItsEnd(repo, cancel, null, arguments);

    /// <param name="environment">Variables git is run with, GIT_INDEX_FILE say, for a commit
    /// made from an index of its own.</param>
    internal static RepoResult GitToItsEnd(string repo, Cancel cancel, IReadOnlyDictionary<string, string>? environment, params string[] arguments)
    {
        if (cancel.IsCancellationRequested)
        {
            return new(repo, false, cancelled);
        }

        return Git(repo, Cancel.None, network: false, null, arguments, environment);
    }

    /// <param name="progress">Each line git writes as it goes, clone's "Receiving objects:  45%"
    /// with --progress say, as it writes it.</param>
    internal static RepoResult Git(string repo, Cancel cancel, bool network, Action<string>? progress, string[] arguments, IReadOnlyDictionary<string, string>? environment = null) =>
        Git(repo, cancel, progress, arguments, environment, out _);

    /// <param name="exitCode">What git ended with, 1 from a push origin refused say, for a
    /// caller to tell git ending by itself from git stopped where it was. Null where it was
    /// never started, cancelled before it could be say.</param>
    static RepoResult Git(string repo, Cancel cancel, Action<string>? progress, string[] arguments, IReadOnlyDictionary<string, string>? environment, out int? exitCode)
    {
        exitCode = null;
        if (cancel.IsCancellationRequested)
        {
            return new(repo, false, cancelled);
        }

        try
        {
            var startInfo = StartInfo(repo, arguments, environment);
            using var process = Process.Start(startInfo)!;
            using var stopping = cancel.Register(() => Stop(process));
            // Cancel.None, not the token: cancelled, git is stopped, which ends its output, and
            // what it said till then goes in the details. Given the token, reading would throw
            // instead, and the details would say only that a task was cancelled.
            Task<string> error;
            if (progress == null)
            {
                error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
            }
            else
            {
                var errorReader = process.StandardError;
                error = Task.Run(
                    () =>
                    {
                        using (errorReader)
                        {
                            return ReadReporting(errorReader, progress);
                        }
                    },
                    Cancel.None);
            }

            using var outputReader = process.StandardOutput;
            var output = outputReader.ReadToEnd();
            process.WaitForExit();
            exitCode = process.ExitCode;

            // A git that ended well did what it was asked, though the cancel came as it ended,
            // too late to stop it, so it isn't said to have failed: a push that had reached
            // origin was, and had its tag taken off here, as one that never got there has.
            if (cancel.IsCancellationRequested &&
                process.ExitCode != 0)
            {
                return new(repo, false, $"{output}\n{error.Result}\n{cancelled}".Trim());
            }

            return new(repo, process.ExitCode == 0, $"{output}\n{error.Result}".Trim());
        }
        catch (Exception exception)
        {
            return new(repo, false, exception.Message);
        }
    }

    const string cancelled = "Cancelled";

    // How every git is started: in a hidden window, its output read as UTF-8, as git writes file
    // names whatever the console's code page.
    static ProcessStartInfo StartInfo(string repo, IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        var startInfo = BareStartInfo(repo, arguments);

        // Every git, not only one going to a remote: what git runs can go to one too, an LFS
        // smudge filter fetching the files a switch, a reset, a merge or a rebase checks out,
        // say, from a repository cloned over ssh, which waited on a passphrase nobody could
        // answer, and couldn't be cancelled.
        if (NoSshCommandSet(repo, startInfo))
        {
            startInfo.Environment["GIT_SSH_COMMAND"] = "ssh -o BatchMode=yes";
        }

        if (environment != null)
        {
            foreach (var (name, value) in environment)
            {
                startInfo.Environment[name] = value;
            }
        }

        return startInfo;
    }

    // As every git is started, but for its ssh command, which is for StartInfo to decide.
    static ProcessStartInfo BareStartInfo(string repo, IEnumerable<string> arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = repo,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // Nobody can answer a prompt in a hidden window; fail instead of waiting forever.
        // That stops git's own, and BatchMode stops ssh's: for a key's passphrase, with no
        // agent holding it, or a host whose key is not known yet.
        startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";

        // Nor can anybody use an editor started in one, which git starts for a message it isn't
        // given, a tag's that tag.gpgSign signs say, or for the list of commits an interactive
        // rebase works through, as pull.rebase=interactive has it: git would wait on it for ever,
        // unseen, and one left to its end, as a tag is, couldn't even be cancelled. False fails
        // at once, git saying why. A caller's own, in the environment it gives, is kept.
        startInfo.Environment["GIT_EDITOR"] = "false";
        startInfo.Environment["GIT_SEQUENCE_EDITOR"] = "false";

        // In English, whatever the user's language: Purge reads clean's "Would remove" lines.
        // File names still come as UTF-8.
        startInfo.Environment["LC_ALL"] = "C";
        return startInfo;
    }

    /// <summary>
    /// What git lists, the changes of a status or the files of ls-files, and nothing it warns
    /// of on its error stream, for whoever asks whether there is anything: a setting it no
    /// longer likes, or a folder it can't open, is no change and no file in conflict. Failed,
    /// what it said of why.
    /// </summary>
    internal static RepoResult Listed(string repo, Cancel cancel, params string[] arguments)
    {
        var read = GitOutput(repo, cancel, arguments);
        if (!read.Succeeded)
        {
            return new(repo, false, read.Error.Trim());
        }

        return new(repo, true, read.Output.Trim());
    }

    internal static RepoResult Listed(string repo, params string[] arguments) =>
        Listed(repo, Cancel.None, arguments);

    /// <summary>
    /// What git wrote to its output, kept apart from what it wrote to its error stream, for a
    /// command whose output is parsed: a warning there would read as more of the output.
    /// </summary>
    /// <param name="ExitCode">What git ended with: 1 from diff --no-index when the files differ,
    /// which is what it was asked to find out rather than a failure.</param>
    /// <param name="TooLong">Whether git wrote more than was to be read of it, so was stopped,
    /// nothing of what it wrote kept.</param>
    internal sealed record GitRead(bool Succeeded, string Output, string Error, int ExitCode = 0, bool TooLong = false);

    /// <summary>
    /// Runs git reading its output alone, as <see cref="GitRead"/> has it. <paramref name="input"/>,
    /// when given, is written to git, as git credential fill reads what it is asked for.
    /// <paramref name="encoding"/>, when given, is what the output is read as, in place of UTF-8:
    /// Latin-1, say, for each byte as the character of the same number. <paramref name="environment"/>,
    /// when given, is set for git beside what every git Lode runs has. <paramref name="most"/> is
    /// the most of its output read, in characters, or in bytes given an encoding: git writing
    /// more is stopped, as <see cref="GitRead.TooLong"/> says.
    /// </summary>
    internal static GitRead GitOutput(string repo, Cancel cancel, string[] arguments, string? input = null, Encoding? encoding = null, IReadOnlyDictionary<string, string>? environment = null, int most = int.MaxValue)
    {
        if (cancel.IsCancellationRequested)
        {
            return new(false, "", cancelled);
        }

        try
        {
            var startInfo = StartInfo(repo, arguments, environment);
            if (input != null)
            {
                startInfo.RedirectStandardInput = true;
                startInfo.StandardInputEncoding = new UTF8Encoding(false);
            }

            using var process = Process.Start(startInfo)!;
            using var stopping = cancel.Register(() => Stop(process));
            var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);

            // Written while what git writes is read, not before: given a long list to answer a
            // line at a time, branches to merge say, git stops reading once what it has written
            // fills its pipe, and so would the writing here, each waiting on the other for good.
            var written = Task.CompletedTask;
            if (input != null)
            {
                var writer = process.StandardInput;
                written = Task.Run(() => Write(writer, input), Cancel.None);
            }

            using var outputReader = process.StandardOutput;
            if (ReadAtMost(outputReader, encoding, most) is not { } output)
            {
                Stop(process);
                process.WaitForExit();
                written.Wait(Cancel.None);
                return new(false, "", error.Result.Trim(), process.ExitCode, TooLong: true);
            }

            process.WaitForExit();
            written.Wait(Cancel.None);
            if (cancel.IsCancellationRequested)
            {
                return new(false, output, cancelled, process.ExitCode);
            }

            return new(process.ExitCode == 0, output, error.Result.Trim(), process.ExitCode);
        }
        catch (Exception exception)
        {
            return new(false, "", exception.Message);
        }
    }

    // What git is to read, written to it, then closed, which tells it there is no more. A git
    // that ended before reading it all, giving up at a line it couldn't do or stopped, has closed
    // its end: what it wrote until then is still read, and it says why by how it ended.
    static void Write(StreamWriter writer, string input)
    {
        try
        {
            using (writer)
            {
                writer.Write(input);
            }
        }
        catch (Exception exception)
            when (exception is IOException or ObjectDisposedException)
        {
        }
    }

    // What git wrote, read as encoding says, or UTF-8. Null once it is more than most characters,
    // or bytes given an encoding, read no further than that: a diff of a file of 200 MB, read
    // whole, took 800 MB, the reader's copies and the string made of them, to say it was too big
    // to show.
    static string? ReadAtMost(StreamReader reader, Encoding? encoding, int most)
    {
        if (encoding != null)
        {
            // Decoded from the bytes rather than by the reader, which would take bytes at the
            // start that look like a byte order mark to say what the rest are, and drop them.
            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = reader.BaseStream.Read(buffer)) > 0)
            {
                if (bytes.Length + read > most)
                {
                    return null;
                }

                bytes.Write(buffer, 0, read);
            }

            return encoding.GetString(bytes.GetBuffer(), 0, (int) bytes.Length);
        }

        if (most == int.MaxValue)
        {
            return reader.ReadToEnd();
        }

        var text = new StringBuilder();
        var chunk = new char[8192];
        int count;
        while ((count = reader.Read(chunk)) > 0)
        {
            if (text.Length + count > most)
            {
                return null;
            }

            text.Append(chunk, 0, count);
        }

        return text.ToString();
    }

    /// <summary>
    /// The files in conflict, one a line, as diff --name-only lists them: its output alone, as
    /// what it warns of on its error stream, a file whose line endings git would change say, is
    /// no file in conflict. Each is named as it is, as <see cref="NamedAsTheyAre"/> has it,
    /// for what is said of them, and for an AI app asked to settle them to find.
    /// </summary>
    internal static string ConflictedFiles(string repo) =>
        GitOutput(repo, Cancel.None, [.. NamedAsTheyAre, "diff", "--name-only", "--diff-filter=U"]).Output.Trim();

    /// <summary>
    /// What git is given, before a command whose list of files is shown, to name each as it is.
    /// Left to itself, it writes a name with letters beyond ASCII in quotes, each of its bytes
    /// in octal, "\303\251t\303\251.txt" for été.txt.
    /// </summary>
    internal static readonly string[] NamedAsTheyAre = ["-c", "core.quotePath=false"];

    /// <summary>
    /// Runs git writing what it outputs, byte for byte, to <paramref name="path"/>: a file as a
    /// commit had it, which may not be text. False when git failed, or was cancelled.
    /// </summary>
    internal static bool GitToFile(string repo, string path, Cancel cancel, params string[] arguments)
    {
        if (cancel.IsCancellationRequested)
        {
            return false;
        }

        try
        {
            var startInfo = StartInfo(repo, arguments);
            using var process = Process.Start(startInfo)!;
            using var stopping = cancel.Register(() => Stop(process));
            var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
            using var outputReader = process.StandardOutput;
            using (var file = File.Create(path))
            {
                outputReader.BaseStream.CopyTo(file);
            }

            process.WaitForExit();
            _ = error.Result;
            return process.ExitCode == 0 &&
                   !cancel.IsCancellationRequested;
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    Win32Exception or
                    InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// What git wrote, as a terminal would show it, giving <paramref name="progress"/> each line
    /// as it comes. Git ends a line with a carriage return to write the next over it, so such a
    /// line is gone once the next one starts. A line from origin may end with what clears the
    /// rest of a terminal's line, which goes too.
    /// </summary>
    internal static string ReadReporting(TextReader reader, Action<string> progress)
    {
        var output = new StringBuilder();
        var line = new StringBuilder();
        var overwrite = false;
        var buffer = new char[1024];
        int read;
        while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
        {
            foreach (var character in buffer.AsSpan(0, read))
            {
                switch (character)
                {
                    case '\r':
                        Report();
                        overwrite = true;
                        break;
                    case '\n':
                        // After a carriage return, \r\n: the line is reported already.
                        if (!overwrite)
                        {
                            Report();
                        }

                        output.Append(Clean()).Append('\n');
                        line.Clear();
                        overwrite = false;
                        break;
                    default:
                        if (overwrite)
                        {
                            line.Clear();
                            overwrite = false;
                        }

                        line.Append(character);
                        break;
                }
            }
        }

        // The last line, as the terminal would be left showing it.
        if (line.Length > 0)
        {
            if (!overwrite)
            {
                Report();
            }

            output.Append(Clean());
        }

        return output.ToString();

        string Clean() =>
            line.ToString().Replace("\e[K", "").Trim();

        void Report()
        {
            var clean = Clean();
            if (clean.Length > 0)
            {
                progress(clean);
            }
        }
    }

    // The user's own ssh, set in the environment Lode was started with or in git's config, is
    // left as it is: it may be one that asks some other way.
    static bool NoSshCommandSet(string folder, ProcessStartInfo startInfo)
    {
        if (startInfo.Environment.ContainsKey("GIT_SSH_COMMAND") ||
            startInfo.Environment.ContainsKey("GIT_SSH"))
        {
            return false;
        }

        return string.IsNullOrEmpty(SshCommandOf(folder));
    }

    // What git run in a folder was last found to have for core.sshCommand, the files that said
    // so as they were then, and how many times it has been read.
    sealed record SshCommand(string? Command, IReadOnlyList<FileStamp> Files, int Reads);

    // A file or folder as it was: whether it was there, and, for a file, when it was last
    // written and how long it was.
    readonly record struct FileStamp(string Path, bool Exists, DateTime Written, long Length)
    {
        public static FileStamp Of(string path)
        {
            var info = new FileInfo(path);
            if (info.Exists)
            {
                return new(path, true, info.LastWriteTimeUtc, info.Length);
            }

            return new(path, Directory.Exists(path), default, -1);
        }

        public bool Unchanged =>
            Of(Path) == this;
    }

    static Lock sshGate = new();
    static Dictionary<string, SshCommand> sshCommands = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// core.sshCommand, as git run in <paramref name="folder"/> would read it: null where it isn't
    /// set. Read in process, as Lode reads a repository's config for its state, rather than by
    /// another git before every git, and kept until a file it was read from changes, an include
    /// among them, or the branch checked out, which an include can be on the condition of. Where
    /// it can't be read as git would read it, an include on a condition only git can tell say, it
    /// is asked of git, and kept the same way.
    /// </summary>
    internal static string? SshCommandOf(string folder)
    {
        SshCommand? known;
        lock (sshGate)
        {
            sshCommands.TryGetValue(folder, out known);
        }

        if (known is
            {
                Files.Count: > 0
            } &&
            known.Files.All(_ => _.Unchanged))
        {
            return known.Command;
        }

        var (command, files) = ReadSshCommand(folder);
        lock (sshGate)
        {
            var reads = sshCommands.GetValueOrDefault(folder)?.Reads ?? 0;
            sshCommands[folder] = new(command, files, reads + 1);
        }

        return command;
    }

    /// <summary>
    /// How many times core.sshCommand has been read for git run in <paramref name="folder"/>:
    /// once, however many gits are run there, until its config changes.
    /// </summary>
    internal static int SshCommandReads(string folder)
    {
        lock (sshGate)
        {
            return sshCommands.GetValueOrDefault(folder)?.Reads ?? 0;
        }
    }

    // What core.sshCommand is, and the files that say, with HEAD, whose branch an include can
    // be on the condition of, or, in no repository, where one would be made, by a clone say.
    // None where the config can't be read at all, which git would refuse too: then it is asked
    // of git every time.
    static (string? Command, List<FileStamp> Files) ReadSshCommand(string folder)
    {
        List<string> watched = [];
        try
        {
            string? git = null;
            string? common = null;
            string? branch = null;
            if (RepoContaining(folder, Path.GetPathRoot(folder) ?? folder) is { } repo &&
                GitDirectory(repo) is { } found)
            {
                git = found;
                common = CommonDirectory(found);
                var head = Path.Combine(found, "HEAD");
                watched.Add(head);
                const string local = "ref: refs/heads/";
                var text = File.ReadAllText(head).Trim();
                if (text.StartsWith(local, StringComparison.Ordinal))
                {
                    branch = text[local.Length..];
                }
            }
            else
            {
                watched.Add(Path.Combine(folder, ".git"));
            }

            var config = GitConfig.Read(git, common, branch);
            watched.AddRange(config.Files);
            if (!config.Uncertain)
            {
                return (config.Get("core.sshcommand"), watched.Select(FileStamp.Of).ToList());
            }
        }
        catch (Exception exception)
            when (
                exception is
                    GitFilesException or
                    IOException or
                    UnauthorizedAccessException or
                    ArgumentException)
        {
            watched.Clear();
        }

        return (AskSshCommand(folder), watched.Select(FileStamp.Of).ToList());
    }

    // Asked of git, started without asking what its own ssh command is, which is what is being
    // found out.
    static string? AskSshCommand(string folder)
    {
        try
        {
            var startInfo = BareStartInfo(folder, ["config", "--get", "core.sshCommand"]);
            using var process = Process.Start(startInfo)!;
            var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
            using var outputReader = process.StandardOutput;
            var output = outputReader.ReadToEnd();
            process.WaitForExit();
            _ = error.Result;
            if (process.ExitCode != 0)
            {
                return null;
            }

            return output.Trim();
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    InvalidOperationException or
                    IOException)
        {
            return null;
        }
    }

    static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception)
            when (
                exception is
                    InvalidOperationException or
                    Win32Exception or
                    AggregateException)
        {
            // Ended by itself meanwhile, or, with AggregateException, one of those it started
            // couldn't be ended, another's by now say: this runs as a cancellation is
            // signalled, where what it let out was thrown at whoever cancelled.
        }
    }

    /// <summary>
    /// What happened: a line saying how many repositories it worked for, then what git said in
    /// each, failures first. With none, <paramref name="none"/>: no forks, say, for Sync fork.
    /// Where pushes were refused for commits to be pulled first, it says so, and offers to pull
    /// those, then push them. Where a pull found the branch tracked gone from the remote, there
    /// was nothing to pull, which isn't counted as failed, but is said, after the failures, the
    /// entry staying till cleared; and of those merged in worktrees, it offers to delete the
    /// worktrees. Where a pull or merge would conflict, it offers to have the AI app Options picks
    /// do it again and settle the conflicts, or to copy the prompt for one.
    /// </summary>
    public static ActionLog.Outcome GitOutcome(IReadOnlyList<RepoResult> results, string none = "No git repositories")
    {
        if (results.Count == 0)
        {
            return new(true, none, "");
        }

        var failed = results.Count(_ => _ is
        {
            Succeeded: false,
            Gone: null,
            Left: null
        });
        var gone = results.Count(_ => _.Gone != null);
        string summary;
        if (gone > 0)
        {
            summary = GoneSummary(results.Count, failed, gone);
        }
        else if (results is [{Left: not null}])
        {
            summary = "To settle in Changes";
        }
        else if (failed == 0)
        {
            summary = results.Count == 1 ? "Done" : $"{results.Count} repositories done";
        }
        else
        {
            summary = ConflictSummary(results.Count, failed, results.Count(_ => _.Conflict != null));
        }

        // Each offered beside the others, the most pressing first: a run on a folder can have a
        // push refused in one repository and a pull that would conflict in another.
        var nexts = new List<ActionLog.Next>();
        ActionLog.Next? resolve = null;
        var refused = results
            .Where(_ => _.Refused != null)
            .ToList();
        var mergedWorktrees = results
            .Where(_ => _.Gone is
            {
                Merged: true,
                Worktree: true
            })
            .ToList();
        var conflicts = results
            .Where(_ => _.Conflict != null)
            .ToList();
        if (refused.Count > 0)
        {
            summary = RefusedSummary(results.Count, failed, refused.Count);
            nexts.Add(new("Pull, then push", () => PullThenPushRefused(refused)));
        }

        if (conflicts.Count > 0)
        {
            resolve = ResolveWithAi(conflicts);
            nexts.Add(resolve);
        }

        if (mergedWorktrees.Count > 0)
        {
            nexts.Add(new(mergedWorktrees.Count == 1 ? "Delete merged worktree" : "Delete merged worktrees", () => DeleteMergedWorktrees(mergedWorktrees)));
        }

        var details = new StringBuilder();
        foreach (var result in results.OrderBy(Rank))
        {
            if (details.Length > 0)
            {
                details.AppendLine();
            }

            details.AppendLine($"{Path.GetFileName(result.Repo)}: {StateOf(result)}");
            foreach (var line in result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                details.AppendLine($"  {line}");
            }
        }

        return new(failed == 0, summary, details.ToString().TrimEnd())
        {
            Nexts = nexts,
            Conflicts = conflicts,
            Resolve = resolve,
            Stays = gone > 0
        };

        // Failures first, then those with nothing to pull, then those done.
        static int Rank(RepoResult result)
        {
            if (result.Gone != null)
            {
                return 1;
            }

            if (result.Succeeded)
            {
                return 2;
            }

            return 0;
        }

        static string StateOf(RepoResult result)
        {
            if (result.Gone != null)
            {
                return "nothing to pull";
            }

            if (result.Left != null)
            {
                return "to settle";
            }

            if (result.Succeeded)
            {
                return "done";
            }

            return "FAILED";
        }
    }

    // That there was nothing to pull for some, the branch they track gone, beside how many of
    // the rest failed, or that there was nothing to pull for the one.
    static string GoneSummary(int repos, int failed, int gone)
    {
        if (repos == 1)
        {
            return "Nothing to pull: branch gone";
        }

        if (failed == 0)
        {
            return $"{gone} of {repos} with nothing to pull: branch gone";
        }

        return $"{failed} of {repos} failed, {gone} with nothing to pull: branch gone";
    }

    // That a pull or merge would conflict, rather than only that it failed, which of several is
    // some of them, or all that failed.
    static string ConflictSummary(int repos, int failed, int conflicted)
    {
        if (conflicted == 0)
        {
            return $"{failed} of {repos} failed";
        }

        if (repos == 1)
        {
            return "Would conflict";
        }

        if (failed == conflicted)
        {
            return $"{conflicted} of {repos} would conflict";
        }

        return $"{failed} of {repos} failed, {conflicted} would conflict";
    }

    // That there are commits to pull first, rather than only that it failed, which of several is
    // some of them, or all that failed.
    static string RefusedSummary(int repos, int failed, int refused)
    {
        if (repos == 1)
        {
            return "Refused: pull first";
        }

        if (failed == refused)
        {
            return $"{refused} of {repos} refused: pull first";
        }

        return $"{failed} of {repos} failed, {refused} to pull first";
    }

    // Hands one prompt, naming every conflicted repository, to the AI app Options picks, or
    // copies it where it picks none, or none is found. The button says how many of several.
    static ActionLog.Next ResolveWithAi(IReadOnlyList<RepoResult> conflicts)
    {
        var assistant = Assistants.Chosen();
        var conflicted = conflicts
            .Select(_ => (_.Repo, _.Conflict!))
            .ToList();
        return new(
            Assistants.ButtonText(assistant, conflicts.Count, "resolve"),
            () => Assistants.Hand(assistant, ResolveFolder(conflicted.Select(_ => _.Repo).ToList()), ResolvePrompt(conflicted)));
    }

    /// <summary>
    /// The folder a session resolving <paramref name="repos"/> starts in: the one repository, or
    /// the deepest folder holding all of several, the one pulled say. On different drives, with
    /// nothing in common, the first: the prompt names each wherever it starts.
    /// </summary>
    internal static string ResolveFolder(IReadOnlyList<string> repos)
    {
        var common = repos[0].TrimEnd(Path.DirectorySeparatorChar);
        foreach (var repo in repos.Skip(1))
        {
            while (!IsWithin(repo, common))
            {
                var parent = Path.GetDirectoryName(common);
                if (parent == null)
                {
                    return repos[0];
                }

                common = parent.TrimEnd(Path.DirectorySeparatorChar);
            }
        }

        // A drive's root, trimmed, is "C:", which is the drive's current folder, not its root.
        return common.EndsWith(Path.VolumeSeparatorChar) ? common + Path.DirectorySeparatorChar : common;

        static bool IsWithin(string path, string folder) =>
            path.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What an AI app is asked of several pulls or merges that would conflict, in one prompt: in
    /// each repository in turn, to do it again, settle each file, and finish the merge or rebase,
    /// pushing nothing. One alone is asked as <see cref="ResolvePrompt(string, Conflict)"/>.
    /// </summary>
    internal static string ResolvePrompt(IReadOnlyList<(string Repo, Conflict Conflict)> conflicts)
    {
        if (conflicts.Count == 1)
        {
            return ResolvePrompt(conflicts[0].Repo, conflicts[0].Conflict);
        }

        var builder = new StringBuilder("In each of these git repositories, a pull or merge conflicts, so it was undone:\n");
        foreach (var (repo, conflict) in conflicts)
        {
            builder.Append($"- {repo}: run `{conflict.Redo}` again, then resolve the conflicts in {string.Join(", ", conflict.Files)}, and {Finish(conflict)}.\n");
        }

        builder.Append("Work through them one repository at a time, keeping the intent of both sides. Where a resolution is not clear, ask me rather than guessing. Do not push.");
        return builder.ToString();
    }

    static string Finish(Conflict conflict) =>
        conflict.Unfinished == "rebase" ? "continue the rebase till it is done" : "commit the merge";

    /// <summary>
    /// What an AI app is asked of a pull or merge that would conflict: to do it again, which was
    /// undone, settle each file, and finish the merge or rebase, pushing nothing. The repository
    /// is named, as Cursor's link can't say which folder to start in.
    /// </summary>
    internal static string ResolvePrompt(string repo, Conflict conflict) =>
        $"In the git repository {repo}, running `{conflict.Redo}` conflicts, so it was undone. " +
        $"Run `{conflict.Redo}` again, then resolve the conflicts in {string.Join(", ", conflict.Files)}, " +
        $"keeping the intent of both sides, and {Finish(conflict)}. " +
        "Where a resolution is not clear, ask me rather than guessing. Do not push.";

    static void PullThenPushRefused(IReadOnlyList<RepoResult> refused)
    {
        var repos = refused
            .Select(_ => _.Repo)
            .ToList();
        _ = ActionLog.Run(
            "Git pull and push",
            repos,
            async (progress, cancel) =>
            {
                var results = await PullThenPush(refused, progress, cancel);
                // Before the entry ends, as GitStatusActions marks them.
                GitCache.MarkStale(repos);
                return GitOutcome(results);
            });
    }

    static void DeleteMergedWorktrees(IReadOnlyList<RepoResult> merged)
    {
        var worktrees = merged
            .Select(_ => _.Repo)
            .ToList();

        // Read while the worktrees are there to say which repository they are of.
        var mains = worktrees
            .Select(GitWorktrees.MainFolder)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _ = ActionLog.Run(
            "Git delete worktrees",
            worktrees,
            async (progress, cancel) =>
            {
                var results = await DeleteMergedWorktrees(merged, progress, cancel);
                // Before the entry ends, as GitStatusActions marks them.
                GitCache.MarkStale(mains);
                return GitOutcome(results);
            });
    }

    /// <summary>
    /// Deletes the worktrees a pull found on a branch gone from the remote, and merged, a while
    /// after perhaps, the offer staying in the Actions panel: one with another branch checked
    /// out since is left. Each as Delete worktree deletes one, its branch kept, but never made
    /// to: git refuses one with changes not committed, or files it doesn't track, and says so.
    /// </summary>
    internal static Task<List<RepoResult>> DeleteMergedWorktrees(IReadOnlyList<RepoResult> merged, IProgress<string>? progress = null, Cancel cancel = default)
    {
        var branches = merged
            .Where(_ => _.Gone != null)
            .ToDictionary(_ => _.Repo, _ => _.Gone!.Branch);
        return ForEach(
            [.. branches.Keys],
            progress,
            cancel,
            worktree =>
            {
                var branch = branches[worktree];
                var symbolic = Git(worktree, "symbolic-ref", "--quiet", "--short", "HEAD");
                if (!symbolic.Succeeded ||
                    symbolic.Output != branch)
                {
                    return new(worktree, false, $"{branch} isn't checked out in it any more, so it wasn't deleted.");
                }

                var removed = GitWorktrees.Remove(GitWorktrees.MainFolder(worktree), worktree, force: false, cancel);
                if (!removed.Succeeded)
                {
                    return removed with
                    {
                        Repo = worktree
                    };
                }

                return new(worktree, true, $"Deleted, its branch, {branch}, kept, for Clean up branches.");
            });
    }

    // Only one update at a time. Two over the same files, as a folder and a repository in it
    // are, would race to write them, and two builds of a solution fight over its obj folder.
    // Purge NuGet cache waits its turn too, as it deletes the packages an update restores.
    internal static SemaphoreSlim NugetGate = new(1, 1);

    /// <summary>
    /// Updates the NuGet packages and dotnet tools of every solution in the folder, with
    /// PackageUpdateLib. Only solutions using central package management are updated. With
    /// build, each solution is built after its update.
    /// </summary>
    public static Task<ActionLog.Outcome> UpdateNugets(string folder, IProgress<string>? progress = null, bool build = false) =>
        UpdateNugets([folder], progress, build);

    /// <summary>
    /// Updates every one of <paramref name="folders"/> in turn, as one update, as
    /// <see cref="EachNugetFolder"/> goes through them, leaving the repositories
    /// <paramref name="excluded"/> in them as they are.
    /// </summary>
    public static Task<ActionLog.Outcome> UpdateNugets(IReadOnlyList<string> folders, IProgress<string>? progress = null, bool build = false, IReadOnlyList<string>? excluded = null) =>
        RunNugets(folders, excluded, progress, (target, forward) => target.Update(build, forward));

    /// <summary>
    /// What updating every one of <paramref name="folders"/> would change, written to none of
    /// them, each change saying when the version it moves to was published, then what would be
    /// skipped or fail, for Preview NuGet updates to pick from. As <see cref="EachNugetFolder"/>
    /// goes through them.
    /// </summary>
    public static Task<NugetRun> PreviewNugets(IReadOnlyList<string> folders, IProgress<string>? progress = null, IReadOnlyList<string>? excluded = null) =>
        EachNugetFolder(folders, excluded, progress, (target, forward) => target.Preview(forward));

    /// <summary>
    /// Makes the changes <paramref name="picked"/> from what <see cref="PreviewNugets"/> found in
    /// the same folders, each to the version it found, and nothing else: one moved on by hand
    /// since is left as it is. With build, each solution is built after its update.
    /// </summary>
    public static Task<ActionLog.Outcome> ApplyNugets(IReadOnlyList<string> folders, IReadOnlyList<PackageChange> picked, IProgress<string>? progress = null, bool build = false, IReadOnlyList<string>? excluded = null) =>
        RunNugets(folders, excluded, progress, (target, forward) => target.Apply(picked, build, forward));

    // What running over the folders did, as an outcome. One folder alone that can't be run over
    // fails the whole of it.
    static async Task<ActionLog.Outcome> RunNugets(IReadOnlyList<string> folders, IReadOnlyList<string>? excluded, IProgress<string>? progress, Func<NugetTarget, IProgress<UpdateProgress>?, Task<UpdateResult>> run)
    {
        NugetRun result;
        try
        {
            result = await EachNugetFolder(folders, excluded, progress, run);
        }
        catch (Exception exception)
        {
            return new(false, "Failed", exception.Message);
        }

        return NugetOutcome(result.Folder, result.Changes, result.Problems);
    }

    /// <summary>
    /// What PackageUpdateLib changed, or would change, in one or more folders, and what it met,
    /// with the folder its files are shown relative to: the one folder, or that holding them all.
    /// </summary>
    internal sealed record NugetRun(string Folder, IReadOnlyList<PackageChange> Changes, IReadOnlyList<UpdateProblem> Problems);

    // Runs run over every one of the folders in turn, as one, under NugetGate. One inside another
    // is left out, as running over that one runs over it too. One alone is run over as targeted,
    // a fork or worktree included, and what it throws is thrown. Of several, each is told it is one
    // of several, so a fork or a worktree added to a repository among them is skipped, as being one
    // of several is not targeting it, and one that throws is a problem, the rest still being run over.
    // One holding any of excluded is run over around them, as several are: see NugetTarget.
    static async Task<NugetRun> EachNugetFolder(IReadOnlyList<string> folders, IReadOnlyList<string>? excluded, IProgress<string>? progress, Func<NugetTarget, IProgress<UpdateProgress>?, Task<UpdateResult>> run)
    {
        excluded ??= [];
        folders = Outermost(folders, excluded);
        var changes = new List<PackageChange>();
        var problems = new List<UpdateProblem>();
        await NugetGate.WaitAsync();
        try
        {
            var targets = await Task.Run(() => NugetTarget.For(folders, excluded));
            for (var index = 0; index < targets.Count; index++)
            {
                var target = targets[index];
                var prefix = "";
                if (targets.Count > 1)
                {
                    prefix = $"{index + 1} of {targets.Count}: ";
                }

                var forward = ForwardProgress(progress, prefix);
                try
                {
                    var result = await Task.Run(() => run(target, forward));
                    changes.AddRange(result.Changes.Where(_ => !target.Excludes(_)));
                    problems.AddRange(result.Problems.Where(_ => !target.Excludes(_.File)));
                }
                catch (Exception exception) when (target.Found)
                {
                    problems.Add(new(UpdateProblemKind.Failed, target.Folder, exception.Message));
                }
            }
        }
        finally
        {
            NugetGate.Release();
        }

        if (folders.Count > 1)
        {
            return new(CommonFolder(folders), changes, problems);
        }

        return new(folders[0], changes, problems);
    }

    static IProgress<UpdateProgress>? ForwardProgress(IProgress<string>? progress, string prefix)
    {
        if (progress == null)
        {
            return null;
        }

        return new Forward<UpdateProgress>(_ => progress.Report(prefix + NugetProgress(_)));
    }

    /// <summary>
    /// The folders, each once, without any inside another of them, but where one of
    /// <paramref name="excluded"/>, which going through the other leaves out, holds it.
    /// </summary>
    internal static List<string> Outermost(IReadOnlyList<string> folders, IReadOnlyList<string>? excluded = null)
    {
        return folders
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(folder => !folders.Any(other => IsInside(folder, other) &&
                                                   !LeftOut(folder, other)))
            .ToList();

        bool LeftOut(string folder, string other) =>
            excluded != null &&
            excluded.Any(_ => IsInside(_, other) &&
                              Locations.IsWithin(folder, _));

        static bool IsInside(string folder, string other) =>
            !Locations.Same(other, folder) &&
            Locations.IsWithin(folder, other);
    }

    /// <summary>
    /// The folder holding every one of <paramref name="folders"/>, which an update of them
    /// shows its files relative to, so each starts with the name of the folder it is in.
    /// </summary>
    internal static string CommonFolder(IReadOnlyList<string> folders)
    {
        var common = Path.GetDirectoryName(folders[0]);
        while (common != null &&
               !folders.All(_ => Locations.IsWithin(_, common)))
        {
            common = Path.GetDirectoryName(common);
        }

        return common ?? Path.GetPathRoot(folders[0])!;
    }

    /// <summary>
    /// Where an update has got to, for the panel: the solution or tool manifest, then the
    /// package, which changes fastest and so is last only when there is room.
    /// </summary>
    internal static string NugetProgress(UpdateProgress progress)
    {
        var file = Path.GetFileName(progress.File);
        if (progress.FileCount > 1)
        {
            file = $"{file} ({progress.FileNumber} of {progress.FileCount})";
        }

        if (progress.Package == null)
        {
            return file;
        }

        return $"{file}: {progress.Package}, {progress.PackageNumber} of {progress.PackageCount}";
    }

    // Passes reports straight on, on the thread that made them. Progress<T> would post each to
    // the thread it was made on, which ActionLog's progress does already.
    sealed class Forward<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) =>
            report(value);
    }

    /// <summary>
    /// What an update did, as an outcome: each package it changed, under the file it changed it
    /// in, then anything it skipped or failed at, then each known vulnerability in a version a
    /// package was left at. Vulnerabilities are counted apart from problems, since a pinned
    /// package can report one on every update. A solution or tool manifest it could not update
    /// is a failure. Files are relative to the folder.
    /// </summary>
    internal static ActionLog.Outcome NugetOutcome(string folder, IReadOnlyList<PackageChange> changes, IReadOnlyList<UpdateProblem> problems)
    {
        var vulnerabilities = problems
            .Where(_ => _.Kind == UpdateProblemKind.Vulnerable)
            .ToList();
        var otherProblems = problems
            .Where(_ => _.Kind != UpdateProblemKind.Vulnerable)
            .ToList();

        var summary = changes.Count switch
        {
            0 => "Nothing to update",
            1 => "1 package updated",
            _ => $"{changes.Count} packages updated"
        };
        if (otherProblems.Count > 0)
        {
            summary += otherProblems.Count == 1 ? ", 1 problem" : $", {otherProblems.Count} problems";
        }

        if (vulnerabilities.Count > 0)
        {
            summary += vulnerabilities.Count == 1 ? ", 1 vulnerability" : $", {vulnerabilities.Count} vulnerabilities";
        }

        var details = new StringBuilder();
        foreach (var file in changes.GroupBy(_ => _.File, StringComparer.OrdinalIgnoreCase))
        {
            details.AppendLine(Path.GetRelativePath(folder, file.Key));
            foreach (var change in file)
            {
                details.AppendLine($"  {Describe(change)}");
            }
        }

        AppendProblems(details, folder, otherProblems);
        AppendProblems(details, folder, vulnerabilities);

        var succeeded = !problems.Any(_ => _.IsFailure);
        return new(succeeded, summary, details.ToString().TrimEnd());
    }

    // Each as its file then its message, set off from what is above by a blank line
    static void AppendProblems(StringBuilder details, string folder, List<UpdateProblem> problems)
    {
        if (problems.Count == 0)
        {
            return;
        }

        if (details.Length > 0)
        {
            details.AppendLine();
        }

        foreach (var problem in problems)
        {
            details.AppendLine($"{Path.GetRelativePath(folder, problem.File)}: {problem.Message}");
        }
    }

    // The file is the line above, so only what changed in it.
    static string Describe(PackageChange change)
    {
        if (change.Kind == PackageChangeKind.Migration)
        {
            return $"{change.Package} {change.From} -> {change.Alternative} {change.To}";
        }

        if (change.Kind == PackageChangeKind.VersionOverride)
        {
            return $"{change.Package} VersionOverride: {change.From} -> {change.To}";
        }

        return $"{change.Package}: {change.From} -> {change.To}";
    }
}
