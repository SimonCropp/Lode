/// <summary>
/// The branches of a repository, for the status bar's drop-up, and switching between them as
/// GitHub Desktop does: changes left on a branch are stashed, and put back on coming back to it
/// from the drop-up. Runs the git the user has installed, as <see cref="CodeCommands"/> does.
/// </summary>
static class GitBranches
{
    /// <summary>
    /// A branch to switch to: a local one, feature say, or one only on a remote, origin/feature,
    /// that no local branch tracks, or that is origin's default branch, where no local branch
    /// is the default. <paramref name="Committed"/> is when its last commit was made.
    /// <paramref name="Stashed"/> when changes left on it are stashed, waiting for it.
    /// <paramref name="Upstream"/> is the remote branch a local one tracks, origin/feature say.
    /// <paramref name="Worktree"/> is the folder of another worktree of the repository that has
    /// it checked out, where one has: git won't check a branch out in two at once, so switching
    /// to it goes there instead, as GitHub Desktop does. <paramref name="Gone"/> when the remote
    /// branch a local one tracks has gone from the remote, deleted there, as a pull request's
    /// branch is once merged.
    /// </summary>
    public sealed record Branch(string Name, bool Remote, DateTimeOffset? Committed, bool Stashed, string? Upstream = null, string? Worktree = null, bool Gone = false);

    /// <summary>
    /// The branches, grouped as GitHub Desktop groups them, with those named as long-lived ones
    /// after the default: origin's default branch, the others named in
    /// <see cref="LongLivedNames"/>, in that order, each local before origin's, those switched
    /// to most recently, newest first, then the rest, local before remote, by name. Each branch
    /// is in one group only. <paramref name="Current"/> is the branch checked out, null when
    /// detached. <paramref name="Error"/> says why there are none, when git failed.
    /// </summary>
    public sealed record Listing(string? Current, Branch? Default, IReadOnlyList<Branch> LongLived, IReadOnlyList<Branch> Recent, IReadOnlyList<Branch> Other, string? Error = null)
    {
        public bool IsEmpty => Default == null &&
                               LongLived.Count == 0 &&
                               Recent.Count == 0 &&
                               Other.Count == 0;

        /// <summary>
        /// Every branch, in the order the groups list them.
        /// </summary>
        public IEnumerable<Branch> All
        {
            get
            {
                if (Default != null)
                {
                    yield return Default;
                }

                foreach (var branch in LongLived.Concat(Recent).Concat(Other))
                {
                    yield return branch;
                }
            }
        }

        /// <summary>
        /// The names of the branches kept for good, of any case, as git says them (see
        /// <see cref="KeptForGood"/>): those named as such branches usually are, where nothing
        /// says otherwise.
        /// </summary>
        public IReadOnlySet<string> KeptNames { get; init; } = KeptForGood([], "");

        /// <summary>
        /// Whether <paramref name="branch"/> is kept for good, so is never deleted from here,
        /// however merged or quiet, by its Delete… or by Clean up branches: the default branch;
        /// a local branch of a name kept for good, unless its remote has deleted it, as master
        /// is once renamed main there; and a remote branch of such a name, or of the default
        /// branch's, origin/develop or upstream's main say.
        /// </summary>
        public bool IsKeptForGood(Branch branch)
        {
            if (branch == Default)
            {
                return true;
            }

            if (!branch.Remote)
            {
                return !branch.Gone &&
                       KeptNames.Contains(branch.Name);
            }

            var name = LocalName(branch);
            return KeptNames.Contains(name) ||
                   Default != null &&
                   string.Equals(name, LocalName(Default), StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// How many recently switched to branches are listed, as GitHub Desktop has.
    /// </summary>
    internal const int RecentCount = 5;

    /// <summary>
    /// The names of the branches long-lived by convention, git-flow's develop among them, listed
    /// after the default branch and before those switched to recently, in this order: in a
    /// repository whose default is develop, master is the branch most often merged into.
    /// </summary>
    internal static readonly string[] LongLivedNames = ["main", "master", "develop", "development", "dev", "trunk"];

    // Ahead of the branch's name in the message of the stash its changes are left in. A colon
    // can't be in a branch's name, so no branch's name ends another's marker.
    internal const string StashMarker = "Lode:";

    // How a stash is marked once putting it back has clashed: no longer one to put back.
    internal const string ClashedMarker = "Lode clashed:";

    // How a stash is marked that git made for a switch but couldn't finish, whose changes
    // couldn't all be put back in the folder: not left on the branch, so not one to put back.
    // The changes left on a branch since deleted were marked so too, until they had a mark of
    // their own, and those kept then still are.
    internal const string KeptMarker = "Lode kept:";

    // How the stash of the changes left on a branch is marked once the branch is deleted: no
    // branch's, so not one to put back on a branch made later with the same name.
    internal const string DeletedMarker = "Lode deleted:";

    /// <summary>
    /// The repository's branches, as git has them now, without going to origin: the list is
    /// shown as it opens.
    /// </summary>
    public static Listing Read(string repo, Cancel cancel)
    {
        var refs = CodeCommands.Git(
            repo,
            cancel,
            network: false,
            "for-each-ref",
            "--format=%(HEAD)%00%(refname)%00%(upstream)%00%(committerdate:unix)%00%(worktreepath)%00%(symref)",
            "refs/heads",
            "refs/remotes");
        if (!refs.Succeeded)
        {
            return new(null, null, [], [], [], refs.Output);
        }

        // A repository with no commits yet has no reflog, one never stashed in no stashes, and
        // one git flow isn't set up in no config of it, and git fails for each: then there are
        // none. No signature is checked for the reflog, as log.showSignature would have gpg run
        // for each of its entries whose commit is signed, and write what it said among them.
        var reflog = CodeCommands.Git(repo, cancel, network: false, "log", "-g", "--no-show-signature", "--format=%gs", "-n", "1000", "HEAD", "--");
        var stashes = CodeCommands.Git(repo, cancel, network: false, "stash", "list", "--format=%gs");
        var gitFlow = CodeCommands.Git(repo, cancel, network: false, "config", "--get-regexp", @"^gitflow\.branch\.");
        return Parse(
            refs.Output,
            CodeCommands.RecordedDefaultBranch(repo, cancel),
            OutputIfSucceeded(reflog),
            OutputIfSucceeded(stashes),
            OutputIfSucceeded(gitFlow),
            FolderLinks.To(repo));
    }

    static string OutputIfSucceeded(CodeCommands.RepoResult result)
    {
        if (result.Succeeded)
        {
            return result.Output;
        }

        return "";
    }

    /// <summary>
    /// The branches, from what git said:
    /// <paramref name="refs"/>, a line for each branch, local and remote, from for-each-ref,
    /// "*" for the one checked out, its ref, its upstream, its last commit's time, the folder of
    /// the worktree that has it checked out, this one or another, empty for none, and, for a
    /// remote's HEAD, the ref of the branch it names, each after a NUL;
    /// <paramref name="recordedDefault"/>, the branch origin's HEAD names, as clone recorded it;
    /// <paramref name="reflog"/>, HEAD's reflog subjects, newest first;
    /// <paramref name="stashes"/>, the stashes' subjects;
    /// and <paramref name="gitFlow"/>, git config's lines of git flow's branches. A worktree's
    /// folder, which git has with every link in its path followed, is given as it is reached
    /// through <paramref name="links"/>, those on the way to the repository.
    /// </summary>
    internal static Listing Parse(string refs, string? recordedDefault, string reflog, string stashes, string gitFlow = "", FolderLinks? links = null)
    {
        const string localPrefix = "refs/heads/";
        const string remotePrefix = "refs/remotes/";
        string? current = null;
        var locals = new List<(string Name, DateTimeOffset? Committed, string? Upstream, string? Worktree)>();
        var remotes = new List<(string Name, DateTimeOffset? Committed)>();
        var tracked = new HashSet<string>(StringComparer.Ordinal);
        var remoteDefaults = new List<string>();
        foreach (var line in refs.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('\0');
            if (fields.Length < 4)
            {
                continue;
            }

            var refName = fields[1];
            var committed = Committed(fields[3]);
            if (refName.StartsWith(localPrefix, StringComparison.Ordinal))
            {
                var name = refName[localPrefix.Length..];

                // Checked out in a worktree that isn't this one.
                string? worktree = null;
                if (fields[0] == "*")
                {
                    current = name;
                }
                else if (fields.Length > 4 &&
                         fields[4].Length > 0)
                {
                    worktree = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fields[4]));
                    if (links != null)
                    {
                        worktree = links.Reached(worktree);
                    }
                }

                string? upstream = null;
                if (fields[2].StartsWith(remotePrefix, StringComparison.Ordinal))
                {
                    upstream = fields[2][remotePrefix.Length..];
                    tracked.Add(upstream);
                }

                locals.Add((name, committed, upstream, worktree));
                continue;
            }

            if (!refName.StartsWith(remotePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            // origin/HEAD only names origin's default branch, which is listed itself, and kept
            // for good.
            if (refName.EndsWith("/HEAD", StringComparison.Ordinal))
            {
                if (fields.Length > 5 &&
                    DefaultNamed(refName, fields[5]) is { } named)
                {
                    remoteDefaults.Add(named);
                }

                continue;
            }

            remotes.Add((refName[remotePrefix.Length..], committed));
        }

        var stashed = StashedBranches(stashes);
        var localNames = locals.Select(_ => _.Name).ToHashSet(StringComparer.Ordinal);
        var remoteNames = remotes.Select(_ => _.Name).ToHashSet(StringComparer.Ordinal);

        // One tracking a remote branch git no longer has has seen it deleted from the remote.
        var localBranches = locals
            .Select(_ => new Branch(
                _.Name,
                false,
                _.Committed,
                stashed.Contains(_.Name),
                _.Upstream,
                _.Worktree,
                _.Upstream != null && !remoteNames.Contains(_.Upstream)))
            .ToList();
        var defaultBranch = LocalDefaultOf(localBranches, recordedDefault);

        // Origin's default branch is the default where no local branch is, origin's main with
        // no main made here yet.
        string? originDefault = null;
        if (defaultBranch == null &&
            recordedDefault != null)
        {
            originDefault = $"origin/{recordedDefault}";
        }

        // A remote branch a local one tracks is that branch, so is listed once, as the local one.
        // But for origin's default branch where it is the default: a branch made from it, a fix
        // say, tracks it too, and, left out for that, there was no default branch at all.
        var branches = localBranches
            .Concat(
                remotes
                    .Where(_ => _.Name == originDefault ||
                                !tracked.Contains(_.Name))
                    .Select(_ => new Branch(_.Name, true, _.Committed, false)))
            .ToList();

        defaultBranch ??= branches.FirstOrDefault(_ => _.Remote &&
                                                       _.Name == originDefault);
        var longLived = LongLivedOf(branches, defaultBranch);
        var recent = new List<Branch>();
        foreach (var name in SwitchedTo(reflog))
        {
            if (recent.Count == RecentCount)
            {
                break;
            }

            // A detached HEAD's commit, or a branch since deleted, is no branch to switch to. A
            // local branch with a long-lived name is the default or long-lived, so listed already.
            if (!localNames.Contains(name) ||
                name == defaultBranch?.Name ||
                LongLivedNames.Contains(name))
            {
                continue;
            }

            recent.Add(branches.First(_ => !_.Remote && _.Name == name));
        }

        var other = branches
            .Where(_ => _ != defaultBranch &&
                        !longLived.Contains(_) &&
                        !recent.Contains(_))
            .ToList();
        return new(current, defaultBranch, longLived, recent, other)
        {
            KeptNames = KeptForGood(remoteDefaults, gitFlow)
        };
    }

    // The branch a remote's HEAD names, its default: develop, for refs/remotes/origin/HEAD naming
    // refs/remotes/origin/develop. Null where it names none of its remote's.
    static string? DefaultNamed(string head, string named)
    {
        // refs/remotes/origin/ of refs/remotes/origin/HEAD, which the branch it names starts with
        var remote = head[..^"HEAD".Length];
        if (named.Length > remote.Length &&
            named.StartsWith(remote, StringComparison.Ordinal))
        {
            return named[remote.Length..];
        }

        return null;
    }

    /// <summary>
    /// The names of the branches kept for good, so never deleted from here, however merged or
    /// quiet: <paramref name="remoteDefaults"/>, the default branch of each remote, upstream's of
    /// a fork say, beside origin's; and those git flow keeps, from <paramref name="gitFlow"/>,
    /// git config's lines of its branches, git flow AVH's "gitflow.branch.develop develop", or
    /// git-flow-next's "gitflow.branch.develop.type base". Where git flow keeps none, as it isn't
    /// set up, those named as such branches usually are, <see cref="LongLivedNames"/>, as one is
    /// kept beside another, master in a repository whose default is develop say.
    /// </summary>
    internal static HashSet<string> KeptForGood(IEnumerable<string> remoteDefaults, string gitFlow)
    {
        var kept = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        const string branchPrefix = "gitflow.branch.";
        const string typeSuffix = ".type";
        foreach (var line in gitFlow.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var space = line.IndexOf(' ');
            if (space < 0 ||
                !line.StartsWith(branchPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var key = line[branchPrefix.Length..space];
            var value = line[(space + 1)..].Trim();
            if (key.EndsWith(typeSuffix, StringComparison.OrdinalIgnoreCase))
            {
                // git-flow-next: the branch is named in the key, base where it is kept, topic
                // where it is a kind of branch, feature say
                if (value.Equals("base", StringComparison.OrdinalIgnoreCase))
                {
                    kept.Add(key[..^typeSuffix.Length]);
                }
            }
            else if (!key.Contains('.') &&
                     value.Length > 0)
            {
                // git flow AVH: master or develop, the branch named by the value
                kept.Add(value);
            }
        }

        if (kept.Count == 0)
        {
            kept.UnionWith(LongLivedNames);
        }

        kept.UnionWith(remoteDefaults);
        return kept;
    }

    // The branches named in LongLivedNames, other than the default, in that order, the local
    // branch of a name before origin's. Origin's is there only where no local branch tracks it,
    // so is listed where there is no local branch of its name, or one tracking something else.
    static List<Branch> LongLivedOf(List<Branch> branches, Branch? defaultBranch)
    {
        var longLived = new List<Branch>();
        foreach (var name in LongLivedNames)
        {
            var onOrigin = $"origin/{name}";
            var local = branches.Where(_ => !_.Remote && _.Name == name);
            var remote = branches.Where(_ => _.Remote && _.Name == onOrigin);
            longLived.AddRange(local.Concat(remote).Where(_ => _ != defaultBranch));
        }

        return longLived;
    }

    static DateTimeOffset? Committed(string seconds)
    {
        if (long.TryParse(seconds, out var unix))
        {
            return DateTimeOffset.FromUnixTimeSeconds(unix);
        }

        return null;
    }

    // The local branch that is the default. With origin's default branch recorded, as clone
    // records it: the local branch of that name, otherwise one of a long-lived name that tracks
    // it, master still, where origin has renamed its own main. With no branch of the name, and
    // origin's left out as master tracks it, there was no default branch at all. Not any branch
    // that tracks it: one made from it, by git switch -c fix origin/main say, tracks it too, and
    // is no default branch. Recorded nowhere, a repository made by init say, main or master,
    // whichever there is. Null with none, where origin's own is the default, if one is recorded.
    static Branch? LocalDefaultOf(List<Branch> locals, string? recordedDefault)
    {
        if (recordedDefault == null)
        {
            foreach (var name in (string[]) ["main", "master"])
            {
                if (locals.FirstOrDefault(_ => _.Name == name) is { } branch)
                {
                    return branch;
                }
            }

            return null;
        }

        if (locals.FirstOrDefault(_ => _.Name == recordedDefault) is { } named)
        {
            return named;
        }

        var onOrigin = $"origin/{recordedDefault}";
        foreach (var name in LongLivedNames)
        {
            if (locals.FirstOrDefault(_ => _.Name == name && _.Upstream == onOrigin) is { } tracking)
            {
                return tracking;
            }
        }

        return null;
    }

    // The branches HEAD was switched to, newest first, each once, from the reflog's subjects:
    // "checkout: moving from main to feature", which git switch writes too.
    static IEnumerable<string> SwitchedTo(string reflog)
    {
        const string prefix = "checkout: moving from ";
        const string to = " to ";
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in reflog.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var index = line.LastIndexOf(to, StringComparison.Ordinal);
            if (index < prefix.Length)
            {
                continue;
            }

            var name = line[(index + to.Length)..];
            if (seen.Add(name))
            {
                yield return name;
            }
        }
    }

    // The branches with changes left on them in a stash, from the stashes' subjects: git starts
    // each with the branch it was made on, "On main: Lode:main".
    static HashSet<string> StashedBranches(string stashes)
    {
        var branches = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in stashes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (MarkedBranch(line) is { } branch)
            {
                branches.Add(branch);
            }
        }

        return branches;
    }

    static string? MarkedBranch(string subject)
    {
        const string separator = ": " + StashMarker;
        var index = subject.IndexOf(separator, StringComparison.Ordinal);
        if (index < 0)
        {
            return null;
        }

        return subject[(index + separator.Length)..];
    }

    /// <summary>
    /// Switches to <paramref name="target"/>. With <paramref name="leave"/>, what is uncommitted
    /// on <paramref name="current"/>, untracked files included, is stashed first, to be put back
    /// on coming back to it; should the switch then fail, it is put back at once. Otherwise it
    /// comes along, unless git would have to overwrite it, when git refuses and nothing changes.
    /// A remote branch gets a local branch of its name, tracking it. Arriving on a branch with
    /// changes left on it, they are put back, if nothing else is uncommitted there.
    /// </summary>
    public static CodeCommands.RepoResult Switch(string repo, string? current, Branch target, bool leave, Cancel cancel)
    {
        if (!leave ||
            current == null)
        {
            return Arrive(repo, LocalName(target), SwitchTo(repo, target, cancel), cancel);
        }

        // Stash says it saved nothing, and succeeds, when there was nothing to save after all:
        // then there is nothing to put back either, and popping would take some other stash.
        var before = StashTip(repo);
        var stash = CodeCommands.GitToItsEnd(
            repo,
            cancel,
            "stash",
            "push",
            "--include-untracked",
            "-m",
            StashMarker + current);
        var tip = StashTip(repo);
        var stashed = tip != before;
        if (!stash.Succeeded)
        {
            var failed = stash with
            {
                Output = $"Couldn't stash the changes, so not switched:\n{stash.Output}"
            };

            // Git keeps the stash before it clears what it stashed from the folder, and has
            // kept it though the clearing then failed, on a file another program has open say.
            if (stashed &&
                tip != null)
            {
                return Unstash(repo, tip, current, failed);
            }

            return failed;
        }

        var switched = SwitchTo(repo, target, cancel);
        if (switched.Succeeded)
        {
            return Arrive(repo, LocalName(target), switched, cancel);
        }

        if (!stashed)
        {
            return switched;
        }

        return PutBack(repo, tip, switched);
    }

    /// <summary>
    /// A fetch of one remote, for switching branches: which remote, and what git said.
    /// </summary>
    public sealed record RemoteFetch(string Remote, CodeCommands.RepoResult Result);

    /// <summary>
    /// Switches as <see cref="Switch"/> does, having first fetched the remote
    /// <paramref name="target"/> is on, quietly, unless <paramref name="fetched"/> is of that
    /// remote already: so a branch only on the remote gets its local branch at the commit the
    /// remote has now, and how far behind the remote a local one is counts from now. Should the
    /// fetch fail, offline say, or as it would have to ask for a sign-in, it switches all the
    /// same, and says why what the remote has is as of its last fetch. As much should the fetch
    /// still be going once <paramref name="patience"/> has passed, <see cref="FetchTurn.Patience"/>
    /// unless given: see <see cref="FetchInTime"/>.
    /// </summary>
    public static CodeCommands.RepoResult FetchAndSwitch(string repo, string? current, Branch target, bool leave, RemoteFetch? fetched, Cancel cancel, TimeSpan? patience = null)
    {
        if (RemoteOf(target) is not { } remote)
        {
            return Switch(repo, current, target, leave, cancel);
        }

        if (fetched?.Remote != remote)
        {
            fetched = FetchInTime(repo, remote, patience ?? FetchTurn.Patience, cancel);
        }

        // Cancelled while fetching, nothing is switched, and the switch says so.
        var switched = Switch(repo, current, target, leave, cancel);
        if (fetched.Result.Succeeded ||
            cancel.IsCancellationRequested)
        {
            return switched;
        }

        var note = $"Couldn't fetch {remote}:";
        if (switched.Succeeded)
        {
            note = $"Couldn't fetch {remote} first, so what {remote} has is as of its last fetch:";
        }

        return switched with
        {
            Output = $"{note}\n{fetched.Result.Output}\n{switched.Output}".Trim()
        };
    }

    /// <summary>
    /// <see cref="FetchAndSwitch"/> once <paramref name="fetching"/>, the fetch the status bar's
    /// branches started as they opened, has ended, so the same remote isn't fetched twice, nor
    /// two fetches run at once, which would race to write the same refs. A local branch tracking
    /// nothing has nothing to fetch, so doesn't wait for it. That fetch is waited for only
    /// <paramref name="patience"/>, <see cref="FetchTurn.Patience"/> unless given: git can wait
    /// for ever on a connection that stalled, and the switch waited with it. Still going by
    /// then, it switches all the same, fetching nothing beside it, and says so.
    /// </summary>
    public static async Task<CodeCommands.RepoResult> SwitchOnceFetched(string repo, string? current, Branch target, bool leave, Task<RemoteFetch?> fetching, Cancel cancel, TimeSpan? patience = null)
    {
        var wait = patience ?? FetchTurn.Patience;
        RemoteFetch? fetched = null;
        if (RemoteOf(target) is { } remote)
        {
            try
            {
                fetched = await fetching.WaitAsync(wait, cancel);
            }
            catch (TimeoutException)
            {
                // Whichever remote is still being fetched, the branch's isn't fetched beside it.
                fetched = StillFetching(repo, remote, wait);
            }
        }

        return await Task.Run(() => FetchAndSwitch(repo, current, target, leave, fetched, cancel, wait), cancel);
    }

    /// <summary>
    /// <paramref name="remote"/> fetched, quietly, for a switch, which waits for it only
    /// <paramref name="patience"/>: git can wait for ever on a connection that stalled, and the
    /// switch, each repository's of Git switch branch… say, waited with it. Still going by then,
    /// the fetch is left to go on, until it ends or is stopped as having gone on too long, and
    /// what is given is a fetch that failed, saying so. Cancelled meanwhile, as much, and the
    /// switch that follows isn't made.
    /// </summary>
    static RemoteFetch FetchInTime(string repo, string remote, TimeSpan patience, Cancel cancel)
    {
        var fetching = Task.Run(() => FetchRemote(repo, remote, cancel), Cancel.None);
        try
        {
            if (fetching.Wait(patience, cancel))
            {
                return fetching.Result;
            }
        }
        catch (OperationCanceledException)
        {
            // The fetch, given the same cancellation, is stopped where it is.
        }

        return StillFetching(repo, remote, patience);
    }

    // What stands for a fetch of the remote that a switch has waited on long enough: one that
    // failed, saying it was still going, so the switch says why what the remote has is as of its
    // last fetch.
    static RemoteFetch StillFetching(string repo, string remote, TimeSpan waited) =>
        new(remote, new(repo, false, $"{remote} was still being fetched after {GitState.CountOf((int) waited.TotalSeconds, "second")}, so it wasn't waited for."));

    /// <summary>
    /// For the status bar's branches as they open: once <paramref name="listing"/> is read, the
    /// remote the branch checked out tracks, otherwise origin, fetched, quietly, so the branches,
    /// and when each was last committed to, can be shown again as that remote has them now.
    /// Null where there is no such remote, or the branches couldn't be read. The fetch is stopped
    /// once it has gone on <paramref name="longest"/>, <see cref="FetchTurn.Longest"/> unless
    /// given: nothing else stops it, and one that stalled had the repository's turn to fetch
    /// for good, which the background fetch waited on.
    /// </summary>
    public static async Task<RemoteFetch?> FetchAsOpened(string repo, Task<Listing> listing, TimeSpan? longest = null)
    {
        var read = await listing;
        if (read.Error != null ||
            RemoteToFetch(repo, read) is not { } remote)
        {
            return null;
        }

        return await Task.Run(() => FetchRemote(repo, remote, Cancel.None, longest));
    }

    // The remote the branch checked out tracks, otherwise origin. With neither, a repository made
    // by init and never pushed say, there is nothing to fetch.
    static string? RemoteToFetch(string repo, Listing listing)
    {
        var current = listing.All.FirstOrDefault(_ => !_.Remote &&
                                                      _.Name == listing.Current);
        if (current != null &&
            RemoteOf(current) is { } remote)
        {
            return remote;
        }

        if (RemoteSite.HasRemote(repo, "origin"))
        {
            return "origin";
        }

        return null;
    }

    /// <summary>
    /// The branches read again once <paramref name="fetching"/>, the fetch they started as they
    /// opened, has brought something. Null where it brought nothing, or failed.
    /// </summary>
    public static async Task<Listing?> ReadOnceFetched(string repo, Task<RemoteFetch?> fetching)
    {
        if (!Brought(await fetching))
        {
            return null;
        }

        return await Task.Run(() => Read(repo, Cancel.None));
    }

    /// <summary>
    /// Whether a fetch brought anything: git says what, each branch it updated or deleted, and
    /// says nothing when nothing changed.
    /// </summary>
    public static bool Brought(RemoteFetch? fetched) =>
        fetched is
        {
            Result:
            {
                Succeeded: true,
                Output.Length: > 0
            }
        };

    static RemoteFetch FetchRemote(string repo, string remote, Cancel cancel, TimeSpan? longest = null) =>
        new(remote, CodeCommands.FetchRemoteQuietly(repo, remote, cancel, longest));

    /// <summary>
    /// The remote <paramref name="branch"/> is on: origin for origin/feature, and for a local
    /// branch tracking that. Null for a local branch tracking nothing, which no fetch changes.
    /// </summary>
    internal static string? RemoteOf(Branch branch)
    {
        var onRemote = branch.Upstream;
        if (branch.Remote)
        {
            onRemote = branch.Name;
        }

        if (onRemote == null)
        {
            return null;
        }

        var slash = onRemote.IndexOf('/');
        if (slash <= 0)
        {
            return null;
        }

        return onRemote[..slash];
    }

    // Puts back what was stashed for a switch that then wasn't made, saying so, or that it is
    // still stashed. Even cancelled: the changes would otherwise be left hidden in a stash.
    static CodeCommands.RepoResult PutBack(string repo, string? stash, CodeCommands.RepoResult failed)
    {
        CodeCommands.RepoResult restored;
        if (stash == null)
        {
            restored = CodeCommands.Git(repo, Cancel.None, network: false, "stash", "pop");
        }
        else
        {
            restored = Pop(repo, stash, Cancel.None);
        }

        if (restored.Succeeded)
        {
            return failed with
            {
                Output = $"{failed.Output}\nThe changes were put back."
            };
        }

        return failed with
        {
            Output = $"{failed.Output}\nThe changes couldn't be put back, so are still stashed:\n{restored.Output}"
        };
    }

    // A stash git made for a switch, then couldn't finish. Git keeps the stash, then clears what
    // it stashed from the folder, the files it doesn't track first, then those it does, put back
    // as the last commit has them, and stops at the first it can't, one another program has open
    // say. So some of the changes are only in the stash, and the rest still in the folder, which
    // the stash can't be popped over. Left marked as the branch's, it would be put back on coming
    // back to the branch later, onto whatever is there by then, though the branch was never left.
    // Dropped as it is, what the folder lost would go with it. So what the folder lost is put
    // back from the stash, the index first, then the files git tracks, then those it doesn't,
    // each only where it differs, so a file another program has open, still as it was, isn't
    // touched. With the folder as it was, the stash, a copy of it now, is dropped. Should
    // something not go back, the stash is kept, under a name nothing puts back, for Stashed
    // changes to restore once whatever stopped it has gone. The stash is given as its commit,
    // which, unlike its name, a stash made meanwhile in another worktree doesn't move along.
    internal static CodeCommands.RepoResult Unstash(string repo, string stash, string branch, CodeCommands.RepoResult failed)
    {
        var index = $"{stash}^2";

        // Git makes the commit of the files it doesn't track only when there are some.
        var untracked = $"{stash}^3";
        if (!CodeCommands.Git(repo, "rev-parse", "--verify", "--quiet", untracked).Succeeded)
        {
            untracked = null;
        }

        // Even cancelled since: the changes would otherwise be left part in the folder, part in
        // the stash.
        var errors = new List<string>();
        Restore(repo, index, "--staged", Differing(repo, "--cached", index), errors);
        Restore(repo, stash, "--worktree", Differing(repo, stash), errors);
        if (untracked != null)
        {
            Restore(repo, untracked, "--worktree", Missing(repo, untracked), errors);
        }

        var name = GitStashes.NameOf(repo, stash);
        if (Holds(repo, stash, index, untracked))
        {
            if (name == null ||
                CodeCommands.Git(repo, "stash", "drop", name).Succeeded)
            {
                return failed with
                {
                    Output = $"{failed.Output}\nNothing is left stashed: the changes are here, as they were."
                };
            }

            return failed with
            {
                Output = $"{failed.Output}\nThe changes are here, as they were, but git couldn't drop the stash it made of them, {name}."
            };
        }

        var kept = $"the commit {stash}";
        if (name != null)
        {
            kept = StoreAs(repo, name, stash, $"On {branch}: {KeptMarker}{branch}");
        }

        return failed with
        {
            Output = $"{failed.Output}\nThe changes couldn't all be put back, so they are still stashed, in {kept}:\n{string.Join('\n', errors)}".TrimEnd()
        };
    }

    // Whether the folder has all the stash has: the index as git stashed it, the files git
    // tracks as they were, and every file it doesn't.
    static bool Holds(string repo, string stash, string index, string? untracked) =>
        Differing(repo, "--cached", index) is [] &&
        Differing(repo, stash) is [] &&
        (untracked == null ||
         Missing(repo, untracked) is []);

    // The paths where what is here differs from what is in the commit: the index, with --cached,
    // otherwise the files git tracks. Null where git can't tell. Renames aren't looked for, as
    // only where a file went would be named, not where it went from.
    static List<string>? Differing(string repo, params string[] against)
    {
        var listed = CodeCommands.GitOutput(repo, Cancel.None, ["diff", "--no-renames", "--name-only", "-z", .. against, "--"]);
        if (!listed.Succeeded)
        {
            return null;
        }

        return [.. listed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries)];
    }

    // The files the stash has that git doesn't track, in its third commit, that aren't in the
    // folder now. Null where git can't list them.
    static List<string>? Missing(string repo, string untracked)
    {
        var listed = CodeCommands.GitOutput(repo, Cancel.None, ["ls-tree", "-r", "-z", "--name-only", "--full-tree", untracked]);
        if (!listed.Succeeded)
        {
            return null;
        }

        return listed.Output
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(_ => !File.Exists(Path.Combine(repo, _.Replace('/', Path.DirectorySeparatorChar))))
            .ToList();
    }

    // Puts the paths back as source has them, in the index alone with --staged, in the folder
    // alone with --worktree: from a list, as a command line holds only so many, and literal, so a
    // name like [x].txt isn't taken as a pattern. What git says goes in errors, should it fail.
    static void Restore(string repo, string source, string where, List<string>? paths, List<string> errors)
    {
        if (paths is not {Count: > 0})
        {
            return;
        }

        var restored = CodeCommands.GitOutput(
            repo,
            Cancel.None,
            ["--literal-pathspecs", "restore", $"--source={source}", where, "--pathspec-from-file=-", "--pathspec-file-nul"],
            string.Concat(paths.Select(_ => $"{_}\0")));
        if (!restored.Succeeded)
        {
            errors.Add(restored.Error);
        }
    }

    // The commit the newest stash is, or null with none.
    static string? StashTip(string repo)
    {
        var tip = CodeCommands.Git(repo, "rev-parse", "--verify", "--quiet", "refs/stash");
        if (tip.Succeeded)
        {
            return tip.Output;
        }

        return null;
    }

    // Submodules come along to the commits the branch has for them: see
    // GitSubmodules.KeepingInStep.
    static CodeCommands.RepoResult SwitchTo(string repo, Branch target, Cancel cancel)
    {
        if (target.Remote)
        {
            return GitSubmodules.KeepingInStep(repo, cancel, () => CodeCommands.GitToItsEnd(repo, cancel, "switch", "--track", target.Name));
        }

        return GitSubmodules.KeepingInStep(repo, cancel, () => CodeCommands.GitToItsEnd(repo, cancel, "switch", target.Name));
    }

    // The local branch switching to a branch leaves checked out: origin/feature's is feature.
    internal static string LocalName(Branch branch)
    {
        if (!branch.Remote)
        {
            return branch.Name;
        }

        var slash = branch.Name.IndexOf('/');
        return branch.Name[(slash + 1)..];
    }

    // Puts back the changes left on the branch arrived on, the newest stash of them, when
    // nothing else is uncommitted there, which they could clash with. Not put back, they are
    // still stashed, and it says so.
    static CodeCommands.RepoResult Arrive(string repo, string branch, CodeCommands.RepoResult switched, Cancel cancel)
    {
        if (!switched.Succeeded)
        {
            return switched;
        }

        var stashes = CodeCommands.Git(repo, cancel, network: false, "stash", "list", "--format=%gd%x00%gs%x00%H");
        if (!stashes.Succeeded)
        {
            return switched;
        }

        string? stash = null;
        var commit = "";
        foreach (var line in stashes.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('\0');
            if (fields.Length == 3 &&
                MarkedBranch(fields[1]) == branch)
            {
                stash = fields[0];
                commit = fields[2];
                break;
            }
        }

        if (stash == null)
        {
            return switched;
        }

        var status = CodeCommands.Listed(repo, cancel, "status", "--porcelain");
        if (!status.Succeeded ||
            status.Output.Length > 0)
        {
            return switched with
            {
                Output = $"{switched.Output}\nThe changes left on {branch} are still stashed, in {stash}, as there are changes here already."
            };
        }

        var popped = Pop(repo, commit, cancel);
        if (popped.Succeeded)
        {
            return switched with
            {
                Output = $"{switched.Output}\nPut back the changes left on {branch}.\n{popped.Output}".Trim()
            };
        }

        var kept = KeepAside(repo, GitStashes.NameOf(repo, commit) ?? stash, branch);
        return popped with
        {
            Output = $"{switched.Output}\nSwitched to {branch}, but the changes left on it couldn't all be put back, so they are still stashed, in {kept}:\n{popped.Output}"
        };
    }

    /// <summary>
    /// Puts back the stash that is <paramref name="commit"/>, and drops it, as git stash pop
    /// does, which keeps it where it clashed: by its commit, not its place among the stashes,
    /// stash@{0} say, which a stash made meanwhile in another worktree of the repository moves
    /// along, as they share the stashes. Popped by its place, it was the other worktree's
    /// changes that came back here, and this one's that were left hidden.
    /// </summary>
    internal static CodeCommands.RepoResult Pop(string repo, string commit, Cancel cancel)
    {
        var applied = CodeCommands.GitToItsEnd(repo, cancel, "stash", "apply", commit);
        if (!applied.Succeeded)
        {
            return applied;
        }

        // Its name as it is now, asked only once its changes are back.
        if (GitStashes.NameOf(repo, commit) is not { } name)
        {
            return applied;
        }

        var dropped = CodeCommands.Git(repo, Cancel.None, network: false, "stash", "drop", name);
        return applied with
        {
            Output = $"{applied.Output}\n{dropped.Output}".Trim()
        };
    }

    // A stash that clashed with what the branch has now is put back as far as git could, the
    // clashes marked in the files, and git keeps it. Still marked as the branch's, it would be
    // put back again on the next coming back here, once the clashes were settled and committed,
    // to clash all over again, and every time after. So it is kept under a name nothing puts
    // back: the same stash, stored again. One git refused outright, the folder as it was, keeps
    // its mark, to be put back another time. Gives where it is kept, as git names it.
    static string KeepAside(string repo, string stash, string branch)
    {
        var status = CodeCommands.Listed(repo, "status", "--porcelain");
        if (status is not
            {
                Succeeded: true,
                Output.Length: > 0
            })
        {
            return stash;
        }

        var commit = CodeCommands.Git(repo, "rev-parse", "--verify", "--quiet", stash);
        if (!commit.Succeeded)
        {
            return stash;
        }

        return StoreAs(repo, stash, commit.Output, $"On {branch}: {ClashedMarker}{branch}");
    }

    // The stash named, its commit, stored again under message: the same stash, its changes as
    // they were, now under a name nothing puts back. Gives where it is kept, as git names it.
    static string StoreAs(string repo, string name, string commit, string message)
    {
        if (!CodeCommands.Git(repo, "stash", "drop", name).Succeeded)
        {
            return name;
        }

        var stored = CodeCommands.Git(repo, "stash", "store", "-m", message, commit);
        if (stored.Succeeded)
        {
            return "stash@{0}";
        }

        // No longer among the stashes, but still in the repository, by its commit.
        return $"the commit {commit}";
    }

    /// <summary>
    /// Makes a branch called <paramref name="name"/> at the commit checked out, and switches to
    /// it. What is uncommitted comes along: it is the same commit. Or, for History's Create
    /// branch from commit, at <paramref name="at"/>, a commit's sha: what is uncommitted comes
    /// along unless git would have to overwrite it, when nothing is made. Submodules come along
    /// to the commits it has for them: see <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static CodeCommands.RepoResult Create(string repo, string name, Cancel cancel, string? at = null)
    {
        if (at == null)
        {
            return CodeCommands.GitToItsEnd(repo, cancel, "switch", "-c", name);
        }

        return GitSubmodules.KeepingInStep(repo, cancel, () => CodeCommands.GitToItsEnd(repo, cancel, "switch", "-c", name, at));
    }

    /// <summary>
    /// History's Checkout commit: <paramref name="sha"/> checked out on no branch, the branch
    /// left where it was. What is uncommitted comes along unless git would have to overwrite it,
    /// when nothing is checked out. Submodules come along to the commits it has for them: see
    /// <see cref="GitSubmodules.KeepingInStep"/>.
    /// </summary>
    public static CodeCommands.RepoResult CheckoutCommit(string repo, string sha, Cancel cancel) =>
        GitSubmodules.KeepingInStep(repo, cancel, () => CodeCommands.GitToItsEnd(repo, cancel, "switch", "--detach", sha));

    /// <summary>
    /// Renames the local branch <paramref name="name"/> to <paramref name="newName"/>. The branch
    /// it tracks on origin keeps its name.
    /// </summary>
    public static CodeCommands.RepoResult Rename(string repo, string name, string newName, Cancel cancel)
    {
        // Only the case changing is the same name to a file system that ignores case, Windows',
        // so git would say a branch of that name exists already, unless forced.
        var move = "-m";
        if (string.Equals(name, newName, StringComparison.OrdinalIgnoreCase))
        {
            move = "-M";
        }

        var renamed = CodeCommands.GitToItsEnd(repo, cancel, "branch", move, name, newName);
        if (renamed.Succeeded)
        {
            // The changes left on it go with it, to be put back on coming back to it.
            Remark(repo, [name], _ => $"On {newName}: {StashMarker}{newName}");
        }

        return renamed;
    }

    /// <summary>
    /// Keeps the changes left on each of <paramref name="deleted"/>, branches git has deleted, in
    /// Stashed changes, as no branch's: kept for a branch by its name, a branch made later with
    /// the same name had them put back on it, on first coming to it. Marked as what they are,
    /// <see cref="DeletedMarker"/>, for Stashed changes to say: marked as those a switch couldn't
    /// stash, they were said to be those.
    /// </summary>
    internal static void KeepChangesLeftOn(string repo, IReadOnlyCollection<string> deleted) =>
        Remark(repo, deleted, _ => $"On {_}: {DeletedMarker}{_}");

    // The changes left on each of branches, kept for it by its name in their stash's message,
    // stored again under another, as message has it for the branch: the branch's new name,
    // renamed, as they stayed for a branch there no longer was, never put back; or, deleted, as
    // no branch's, as a branch made later with the same name had them put back on it.
    static void Remark(string repo, IReadOnlyCollection<string> branches, Func<string, string> message)
    {
        var stashes = CodeCommands.Git(repo, Cancel.None, network: false, "stash", "list", "--format=%H%x00%gs");
        if (!stashes.Succeeded)
        {
            return;
        }

        foreach (var line in stashes.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split('\0');
            if (fields.Length == 2 &&
                MarkedBranch(fields[1]) is { } branch &&
                branches.Contains(branch, StringComparer.Ordinal) &&
                GitStashes.NameOf(repo, fields[0]) is { } name)
            {
                StoreAs(repo, name, fields[0], message(branch));
            }
        }
    }

    /// <summary>
    /// Deletes <paramref name="branch"/>, as GitHub Desktop does: a local one whether merged or
    /// not, saying the commit it was at, so it can be got back, and, with
    /// <paramref name="alsoOnRemote"/>, the branch it tracks too; one only on a remote, from the
    /// remote. The branch checked out is switched off first, to <paramref name="switchTo"/>.
    /// </summary>
    public static CodeCommands.RepoResult Delete(string repo, Branch branch, bool alsoOnRemote, Branch? switchTo, Cancel cancel)
    {
        if (branch.Remote)
        {
            return DeleteOnRemote(repo, branch.Name, cancel);
        }

        var switched = "";
        if (switchTo != null)
        {
            var result = SwitchTo(repo, switchTo, cancel);
            if (!result.Succeeded)
            {
                return result with
                {
                    Output = $"Couldn't switch off {branch.Name}, so it wasn't deleted:\n{result.Output}"
                };
            }

            switched = result.Output;
        }

        var deleted = CodeCommands.GitToItsEnd(repo, cancel, "branch", "-D", branch.Name);
        if (deleted.Succeeded)
        {
            // The changes left on it are no branch's now, kept in Stashed changes.
            KeepChangesLeftOn(repo, [branch.Name]);
        }

        if (!deleted.Succeeded ||
            !alsoOnRemote ||
            branch.Upstream == null)
        {
            return deleted with
            {
                Output = $"{switched}\n{deleted.Output}".Trim()
            };
        }

        var remote = DeleteOnRemote(repo, branch.Upstream, cancel);
        return remote with
        {
            Output = $"{switched}\n{deleted.Output}\n{remote.Output}".Trim()
        };
    }

    // origin/feature: feature, deleted from origin, while origin has it where it was when last
    // fetched.
    static CodeCommands.RepoResult DeleteOnRemote(string repo, string remoteBranch, Cancel cancel)
    {
        var slash = remoteBranch.IndexOf('/');
        string? at = null;
        var read = CodeCommands.GitOutput(repo, cancel, ["rev-parse", "--verify", "--quiet", $"refs/remotes/{remoteBranch}"]);
        if (read.Succeeded)
        {
            at = read.Output.Trim();
        }

        return DeleteFromRemote(repo, remoteBranch[..slash], remoteBranch[(slash + 1)..], at, cancel);
    }

    /// <summary>
    /// Deletes the branch <paramref name="name"/> from <paramref name="remote"/>, only while the
    /// remote has it at <paramref name="at"/>, the commit it was at when last fetched, as
    /// <see cref="Lease"/> has git do it. One pushed to since, by someone else say, is left there,
    /// saying so: deleted, the commits pushed would have gone with it, never seen here, and not
    /// in the commit said to have been deleted.
    /// </summary>
    internal static CodeCommands.RepoResult DeleteFromRemote(string repo, string remote, string name, string? at, Cancel cancel)
    {
        var deleted = CodeCommands.Git(repo, cancel, network: true, "push", Lease(name, at), remote, "--delete", name);
        if (!ChangedSinceFetched(deleted))
        {
            return deleted;
        }

        return deleted with
        {
            Output = $"{deleted.Output}\n{remote}/{name} has changed on {remote} since it was last fetched, so it wasn't deleted: fetch, and look at it again.".Trim()
        };
    }

    /// <summary>
    /// What has git push delete the branch <paramref name="name"/> from its remote only where the
    /// remote has it at <paramref name="at"/>, the commit it was at when last fetched, rather than
    /// wherever it is now. Null, where that isn't known, deletes it nowhere.
    /// </summary>
    internal static string Lease(string name, string? at) =>
        $"--force-with-lease=refs/heads/{name}:{at}";

    // Whether git refused to delete a branch from its remote as the remote has it somewhere other
    // than where it was when last fetched: "! [rejected] (delete) -> feature (stale info)".
    static bool ChangedSinceFetched(CodeCommands.RepoResult pushed) =>
        pushed.Output.Contains("(stale info)", StringComparison.Ordinal);

    /// <summary>
    /// Checks <paramref name="branch"/> out in a new worktree at <paramref name="folder"/>: a
    /// folder of its own, sharing the repository, so the branch can be worked on beside the one
    /// checked out here. A remote branch gets a local branch of its name, tracking it.
    /// </summary>
    public static CodeCommands.RepoResult AddWorktree(string repo, Branch branch, string folder, Cancel cancel)
    {
        if (branch.Remote)
        {
            return CodeCommands.GitToItsEnd(repo, cancel, "worktree", "add", "-b", LocalName(branch), "--", folder, branch.Name);
        }

        return CodeCommands.GitToItsEnd(repo, cancel, "worktree", "add", "--", folder, branch.Name);
    }

    /// <summary>
    /// Where a worktree of <paramref name="branch"/> goes unless told otherwise, as GitHub
    /// Desktop names it: beside the repository's main worktree, its name and the branch's,
    /// Lode-feature say, from the main worktree or any other.
    /// </summary>
    internal static string WorktreeFolder(string repo, Branch branch) =>
        GitWorktrees.FolderFor(GitWorktrees.MainFolder(repo), LocalName(branch));

    /// <summary>
    /// How long ago <paramref name="when"/> was, as GitHub Desktop says it: "15 hours".
    /// </summary>
    internal static string Ago(DateTimeOffset when, DateTimeOffset now)
    {
        var span = now - when;
        if (span < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (span < TimeSpan.FromHours(1))
        {
            return $"{(int) span.TotalMinutes} min";
        }

        if (span < TimeSpan.FromDays(1))
        {
            return Count((int) span.TotalHours, "hour");
        }

        var days = (int) span.TotalDays;
        if (days < 30)
        {
            return Count(days, "day");
        }

        if (days < 365)
        {
            return Count(days / 30, "month");
        }

        return Count(days / 365, "year");

        static string Count(int count, string unit)
        {
            if (count == 1)
            {
                return $"1 {unit}";
            }

            return $"{count} {unit}s";
        }
    }
}
