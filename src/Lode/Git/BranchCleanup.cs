/// <summary>
/// Clean up branches: the local branches of a repository, each weighed for whether it is done
/// with, by how long ago it was last committed to, whether its remote has it, and how far it is
/// from the default branch, then those picked deleted. Runs the git the user has installed, as
/// <see cref="GitBranches"/> does. The default branch, others kept for good, another remote's
/// default or git flow's develop say, as a branch's own Delete… won't delete them either, the
/// branch checked out, and one another worktree has checked out, which git won't delete, aren't
/// weighed.
/// </summary>
static class BranchCleanup
{
    /// <summary>
    /// A local branch, as it is weighed. <paramref name="Committed"/> is when its last commit was
    /// made. <paramref name="Upstream"/> is the remote branch it tracks, origin/feature say, there
    /// still or not, and <paramref name="Gone"/> whether it has gone from the remote, deleted
    /// there, as a pull request's branch is once merged. <paramref name="Unpushed"/> is how many
    /// of its commits the remote branch hasn't, while it is there. <paramref name="Default"/> is
    /// the default branch it is weighed against, main say, null where there is none.
    /// <paramref name="Ahead"/> is how many of its commits that hasn't, none where it, or
    /// origin's, has every one, and <paramref name="Files"/> how many files merging it in would
    /// change, none where what it changes is there already, squashed in say. Each is null where
    /// there is no default branch, or git couldn't say. <paramref name="Stashed"/> when changes
    /// left on it are stashed, waiting for it. <paramref name="OnlyRemote"/> when it is a remote
    /// branch no local branch tracks, origin/feature say, its name and its upstream both, which
    /// only deleting from the remote deletes.
    /// </summary>
    public sealed record Branch(
        string Repo,
        string Name,
        DateTimeOffset? Committed,
        string? Upstream,
        bool Gone,
        int Unpushed,
        string? Default,
        int? Ahead,
        int? Files,
        bool Stashed,
        bool OnlyRemote = false);

    /// <summary>
    /// A repository's branches to weigh, the longest since a commit first, or, where git failed,
    /// why there are none. <paramref name="Omitted"/> names the local branches left out: those
    /// kept for good, and those checked out. <paramref name="RemoteLeftOut"/> counts the remote
    /// branches no local branch tracks, where they weren't asked to be weighed.
    /// </summary>
    public sealed record Listing(string Repo, IReadOnlyList<Branch> Branches, string? Error = null, IReadOnlyList<string>? Omitted = null, int RemoteLeftOut = 0);

    /// <summary>
    /// Whether a branch looks done with, so the dialog's Tick suggested ticks it to be deleted,
    /// and why it does or doesn't, as the dialog says it.
    /// </summary>
    internal sealed record Suggestion(bool Delete, string Why);

    // The default branch the branches are weighed against: its name, main say; the ref how far
    // each is from it is counted against, and what merging each in would change, with that ref's
    // tree; and the local branch of it, where that is another ref, as a branch merged here is on
    // it before it is pushed.
    sealed record DefaultRefs(string Name, string Against, string Tree, string? Local);

    /// <summary>
    /// The repository's local branches to weigh, as git has them now, without going to the
    /// remote: those kept for good, as <see cref="GitBranches.Listing.IsKeptForGood"/> says, the
    /// default branch among them, the branch checked out, and one checked out in another
    /// worktree left out. Then the remote branches no local branch tracks, as git last fetched
    /// them, those kept for good left out, each <see cref="Branch.OnlyRemote"/>.
    /// </summary>
    /// <param name="weighRemote">Whether to weigh those remote branches. Not, they are only
    /// counted, in <see cref="Listing.RemoteLeftOut"/>: a remote can have hundreds no local branch
    /// tracks, others' say, each weighed by git run twice over, which, over a code folder, was
    /// most of the wait for an assistant that hadn't asked for them.</param>
    /// <param name="weighMerging">Whether to find what merging each into the default branch
    /// would change, <see cref="Branch.Files"/>, by git merge-tree for each one ahead of it. Not,
    /// it is left unknown: deleting needs only which there are, and found for each, it was most of
    /// the wait to delete one.</param>
    public static Listing Read(string repo, Cancel cancel, bool weighRemote = true, bool weighMerging = true)
    {
        var listing = GitBranches.Read(repo, cancel);
        if (listing.Error != null)
        {
            return new(repo, [], listing.Error);
        }

        // Those with long-lived names too, as git says which of them are kept for good: dev
        // where git flow is set up, master once its remote has deleted it.
        var all = listing.LongLived
            .Concat(listing.Recent)
            .Concat(listing.Other)
            .Where(_ => !listing.IsKeptForGood(_))
            .ToList();
        var locals = all
            .Where(_ => !_.Remote &&
                        _.Name != listing.Current &&
                        _.Worktree == null)
            .ToList();
        var remotes = all
            .Where(_ => _.Remote &&
                        _.Name.IndexOf('/') is > 0 and var slash &&
                        slash < _.Name.Length - 1)
            .ToList();
        if (locals.Count == 0 &&
            remotes.Count == 0)
        {
            return new(repo, []);
        }

        var defaultRefs = DefaultOf(repo, listing.Default, cancel);

        // Only those of origin, not upstream's of a fork, which are others', even where the
        // fork's main tracks upstream's. With no origin, those of the remote the default branch
        // is of.
        var ownRemote = "origin";
        if (remotes.Count > 0 &&
            !CodeCommands.GitOutput(repo, cancel, ["config", "--get", "remote.origin.url"]).Succeeded &&
            defaultRefs?.Against is { } against &&
            against.StartsWith("refs/remotes/", StringComparison.Ordinal))
        {
            ownRemote = RemoteOf(against["refs/remotes/".Length..]);
        }

        remotes = remotes
            .Where(_ => string.Equals(_.Name[.._.Name.IndexOf('/')], ownRemote, StringComparison.Ordinal))
            .ToList();
        var remoteLeftOut = 0;
        if (!weighRemote)
        {
            remoteLeftOut = remotes.Count;
            remotes = [];
        }

        List<string> patterns = ["refs/heads"];
        if (remotes.Count > 0)
        {
            patterns.Add("refs/remotes");
        }

        var refs = CodeCommands.GitOutput(repo, cancel, ["for-each-ref", $"--format={FormatFor(defaultRefs)}", .. patterns]);
        if (!refs.Succeeded)
        {
            return new(repo, [], refs.Error);
        }

        var counts = ParseRefs(refs.Output);
        var remoteCounts = ParseRefs(refs.Output, "refs/remotes/");
        var branches = new List<Branch>();
        foreach (var local in locals)
        {
            counts.TryGetValue(local.Name, out var count);
            branches.Add(Weigh(repo, local, count, defaultRefs, weighMerging, cancel));
        }

        foreach (var remote in remotes)
        {
            remoteCounts.TryGetValue(remote.Name, out var count);
            branches.Add(WeighRemote(repo, remote, count, defaultRefs, weighMerging, cancel));
        }

        var listed = branches
            .Select(_ => _.Name)
            .ToHashSet(StringComparer.Ordinal);
        var omitted = listing.LongLived
            .Concat(listing.Recent)
            .Concat(listing.Other)
            .Where(_ => !_.Remote &&
                        !listed.Contains(_.Name))
            .Select(_ => _.Name)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return new(
            repo,
            branches
                .OrderBy(_ => _.Committed ?? DateTimeOffset.MinValue)
                .ThenBy(_ => _.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
            Omitted: omitted,
            RemoteLeftOut: remoteLeftOut);
    }

    /// <summary>
    /// The branch checked out in <paramref name="repo"/>, which <see cref="Read"/> leaves out,
    /// weighed as it weighs the others: for a pull that found the branch it tracks gone from the
    /// remote, whether what it has is in the default branch already. Null where no branch is
    /// checked out, or git failed.
    /// </summary>
    internal static Branch? WeighCheckedOut(string repo, Cancel cancel)
    {
        var listing = GitBranches.Read(repo, cancel);
        if (listing.Error != null ||
            listing.Current is not { } current)
        {
            return null;
        }

        var local = listing.LongLived
            .Concat(listing.Recent)
            .Concat(listing.Other)
            .FirstOrDefault(_ => !_.Remote &&
                                 _.Name == current);
        if (local == null)
        {
            return null;
        }

        var defaultRefs = DefaultOf(repo, listing.Default, cancel);
        var refs = CodeCommands.GitOutput(repo, cancel, ["for-each-ref", $"--format={FormatFor(defaultRefs)}", $"refs/heads/{current}"]);
        if (!refs.Succeeded)
        {
            return null;
        }

        ParseRefs(refs.Output).TryGetValue(current, out var count);
        return Weigh(repo, local, count, defaultRefs, true, cancel);
    }

    // What for-each-ref is asked of each ref, as ParseRefs reads it: the ref, how it stands with
    // the remote branch it tracks, then, where there is a default branch, how far it is from that,
    // and from the local one, where that is another.
    static string FormatFor(DefaultRefs? defaultRefs)
    {
        var format = "%(refname)%00%(upstream:track,nobracket)";
        if (defaultRefs == null)
        {
            return format;
        }

        format += $"%00%(ahead-behind:{defaultRefs.Against})";
        if (defaultRefs.Local != null)
        {
            format += $"%00%(ahead-behind:{defaultRefs.Local})";
        }

        return format;
    }

    // What for-each-ref says of a local branch: how it stands with the remote branch it tracks,
    // "gone", "ahead 2" or "ahead 2, behind 1", empty in step; how many of its commits the default
    // branch hasn't; and how many of them the local default branch hasn't, where that is another.
    internal readonly record struct Counts(string? Track, int? Ahead, int? LocalAhead);

    /// <summary>
    /// The counts of each local branch, by name, from for-each-ref's lines: its ref, then how it
    /// stands with the branch it tracks, then, where asked, "ahead behind" against the default
    /// branch, and against the local one, each after a NUL. Those under
    /// <paramref name="prefix"/> only, local branches unless another is given, refs/remotes/ say,
    /// each by its name under it, origin/feature say.
    /// </summary>
    internal static Dictionary<string, Counts> ParseRefs(string output, string prefix = "refs/heads/")
    {
        var counts = new Dictionary<string, Counts>(StringComparer.Ordinal);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.TrimEnd('\r').Split('\0');
            if (fields.Length < 2 ||
                !fields[0].StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            counts[fields[0][prefix.Length..]] = new(
                fields[1],
                AheadOf(fields, 2),
                AheadOf(fields, 3));
        }

        return counts;
    }

    // The first of "ahead behind", in the field at index, where there is one.
    static int? AheadOf(string[] fields, int index)
    {
        if (index >= fields.Length)
        {
            return null;
        }

        var space = fields[index].IndexOf(' ');
        if (space > 0 &&
            int.TryParse(fields[index].AsSpan(0, space), CultureInfo.InvariantCulture, out var ahead))
        {
            return ahead;
        }

        return null;
    }

    /// <summary>
    /// How many commits a branch has that the remote branch it tracks hasn't, from how
    /// for-each-ref says it stands with it: "ahead 2" or "ahead 2, behind 1". None in step, behind,
    /// or gone.
    /// </summary>
    internal static int UnpushedOf(string track)
    {
        const string prefix = "ahead ";
        if (!track.StartsWith(prefix, StringComparison.Ordinal))
        {
            return 0;
        }

        var end = track.IndexOf(',');
        if (end < 0)
        {
            end = track.Length;
        }

        if (int.TryParse(track.AsSpan(prefix.Length, end - prefix.Length), CultureInfo.InvariantCulture, out var ahead))
        {
            return ahead;
        }

        return 0;
    }

    // Origin's default branch, where it is there, as a pull request merged is on it before it is
    // pulled, with the local one beside it, as a branch merged here is on it before it is pushed.
    // Otherwise the local one alone. Null with neither, nor any default branch, a repository made
    // by init with no main or master say.
    static DefaultRefs? DefaultOf(string repo, GitBranches.Branch? branch, Cancel cancel)
    {
        if (branch == null)
        {
            return null;
        }

        string? local = null;
        string? remote;
        if (branch.Remote)
        {
            remote = $"refs/remotes/{branch.Name}";
        }
        else
        {
            local = $"refs/heads/{branch.Name}";
            remote = null;
            if (branch.Upstream != null)
            {
                remote = $"refs/remotes/{branch.Upstream}";
            }
        }

        var name = GitBranches.LocalName(branch);
        if (remote != null &&
            TreeOf(repo, remote, cancel) is { } remoteTree)
        {
            return new(name, remote, remoteTree, local);
        }

        if (local != null &&
            TreeOf(repo, local, cancel) is { } localTree)
        {
            return new(name, local, localTree, null);
        }

        return null;
    }

    // The tree of the commit the ref is at. Null where there is no such ref, a remote branch
    // since deleted say.
    static string? TreeOf(string repo, string reference, Cancel cancel)
    {
        var tree = CodeCommands.GitOutput(repo, cancel, ["rev-parse", "--verify", "--quiet", $"{reference}^{{tree}}"]);
        if (tree.Succeeded)
        {
            return tree.Output.Trim();
        }

        return null;
    }

    // The branch as it is weighed: one the default branch, or the local one, has every commit of
    // is merged; for another, what merging it in would change is found as git would merge it,
    // without touching the folder.
    static Branch Weigh(string repo, GitBranches.Branch local, Counts counts, DefaultRefs? defaultRefs, bool weighMerging, Cancel cancel)
    {
        var unpushed = 0;
        if (local.Upstream != null)
        {
            unpushed = UnpushedOf(counts.Track ?? "");
        }

        var ahead = counts.Ahead;
        if (counts.LocalAhead == 0)
        {
            ahead = 0;
        }

        int? files = null;
        if (weighMerging &&
            defaultRefs != null &&
            ahead > 0)
        {
            files = FilesMergingWouldChange(repo, $"refs/heads/{local.Name}", defaultRefs, cancel);
        }

        return new(
            repo,
            local.Name,
            local.Committed,
            local.Upstream,
            local.Gone,
            unpushed,
            defaultRefs?.Name,
            ahead,
            files,
            local.Stashed);
    }

    // A remote branch no local branch tracks, as it is weighed: its name its upstream too, as
    // deleting it from the remote deletes that, merged where the default branch, or the local
    // one, has every commit, otherwise what merging it in would change found as for a local one.
    static Branch WeighRemote(string repo, GitBranches.Branch remote, Counts counts, DefaultRefs? defaultRefs, bool weighMerging, Cancel cancel)
    {
        var ahead = counts.Ahead;
        if (counts.LocalAhead == 0)
        {
            ahead = 0;
        }

        int? files = null;
        if (weighMerging &&
            defaultRefs != null &&
            ahead > 0)
        {
            files = FilesMergingWouldChange(repo, $"refs/remotes/{remote.Name}", defaultRefs, cancel);
        }

        return new(
            repo,
            remote.Name,
            remote.Committed,
            remote.Name,
            false,
            0,
            defaultRefs?.Name,
            ahead,
            files,
            false,
            OnlyRemote: true);
    }

    // How many files merging the branch into the default branch would change: none where what it
    // changes is there already, squashed or rebased in, or cherry-picked, so the merge would make
    // the same tree. Conflicts count, as the files they are in would change. Null where git can't
    // say.
    static int? FilesMergingWouldChange(string repo, string reference, DefaultRefs defaultRefs, Cancel cancel)
    {
        // The tree it would make, first, whether or not anything conflicts, which exits 1.
        var merged = CodeCommands.GitOutput(repo, cancel, ["merge-tree", "--write-tree", "--no-messages", defaultRefs.Against, reference]);
        if (merged.ExitCode is not (0 or 1))
        {
            return null;
        }

        var newline = merged.Output.IndexOf('\n');
        var tree = merged.Output;
        if (newline >= 0)
        {
            tree = tree[..newline];
        }

        tree = tree.Trim();
        if (tree == defaultRefs.Tree)
        {
            return 0;
        }

        var changed = CodeCommands.GitOutput(repo, cancel, ["diff-tree", "-r", "--name-only", "-z", defaultRefs.Tree, tree]);
        if (!changed.Succeeded)
        {
            return null;
        }

        return changed.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries).Length;
    }

    /// <summary>
    /// Whether <paramref name="branch"/> looks done with, and why, with branches stale once
    /// <paramref name="staleDays"/> have passed since their last commit, by <paramref name="now"/>.
    /// It does where nothing would be lost, or its remote let it go: merged into the default
    /// branch; what it changes in the default branch already, squashed in say; deleted from the
    /// remote, as a pull request's branch is once merged; or stale, and the remote has every
    /// commit, so it can be checked out again from there. Not one with changes left on it,
    /// stashed, which would wait for it in vain.
    /// </summary>
    internal static Suggestion Suggest(Branch branch, int staleDays, DateTimeOffset now)
    {
        if (branch.Stashed)
        {
            return new(false, "Has changes left on it, stashed");
        }

        if (branch.Ahead == 0)
        {
            return new(true, $"Merged into {branch.Default}");
        }

        if (branch.Files == 0)
        {
            return new(true, $"Its changes are already in {branch.Default}, likely squash-merged");
        }

        if (branch is {Gone: true, Upstream: { } gone})
        {
            return new(true, $"Deleted from {RemoteOf(gone)}");
        }

        var noCommits = $"No commits in {StaleText(staleDays)}";
        if (!IsStale(branch, staleDays, now))
        {
            return new(false, $"Committed to within {StaleText(staleDays)}");
        }

        // Stale, but deleting it deletes its commits for everyone, as no local branch has them
        if (branch is {OnlyRemote: true, Upstream: { } only})
        {
            return new(false, $"{noCommits}, but its commits are only on {RemoteOf(only)}");
        }

        if (branch.Upstream is not { } upstream)
        {
            return new(false, $"{noCommits}, but never published");
        }

        if (branch.Unpushed == 1)
        {
            return new(false, $"{noCommits}, but 1 commit isn't pushed");
        }

        if (branch.Unpushed > 1)
        {
            return new(false, $"{noCommits}, but {branch.Unpushed:N0} commits aren't pushed");
        }

        return new(true, $"{noCommits}, and {RemoteOf(upstream)} has every one");
    }

    /// <summary>
    /// Whether <paramref name="staleDays"/> have passed since the branch's last commit, by
    /// <paramref name="now"/>. Never for one whose last commit git didn't say when.
    /// </summary>
    internal static bool IsStale(Branch branch, int staleDays, DateTimeOffset now) =>
        branch.Committed is { } committed &&
        now - committed >= TimeSpan.FromDays(staleDays);

    /// <summary>
    /// Whether deleting the branch would leave commits of it on no other: the default branch
    /// hasn't them all, nor what they change, and the remote branch it tracks hasn't them all
    /// either, or has gone, or there is none, or it is that remote branch, no local one having
    /// them.
    /// </summary>
    internal static bool LosesCommits(Branch branch) =>
        branch.Ahead != 0 &&
        branch.Files != 0 &&
        (branch.OnlyRemote ||
         branch.Upstream == null ||
         branch.Gone ||
         branch.Unpushed > 0);

    // origin for origin/feature.
    static string RemoteOf(string upstream)
    {
        var slash = upstream.IndexOf('/');
        if (slash <= 0)
        {
            return upstream;
        }

        return upstream[..slash];
    }

    /// <summary>
    /// How long without a commit makes a branch stale, as the dialog offers it: in years, months
    /// or weeks where it is a whole number of them, as 365, 30 and 7 days, otherwise in days.
    /// </summary>
    internal static string StaleText(int days)
    {
        if (days >= 365 &&
            days % 365 == 0)
        {
            return Count(days / 365, "year");
        }

        if (days >= 30 &&
            days % 30 == 0)
        {
            return Count(days / 30, "month");
        }

        if (days >= 7 &&
            days % 7 == 0)
        {
            return Count(days / 7, "week");
        }

        return Count(days, "day");

        static string Count(int count, string unit)
        {
            if (count == 1)
            {
                return $"1 {unit}";
            }

            return $"{count} {unit}s";
        }
    }

    /// <summary>
    /// When the branch was last committed to, as long ago as the status bar's branches say it:
    /// "3 months ago". Unknown where git didn't say.
    /// </summary>
    internal static string LastCommit(Branch branch, DateTimeOffset now)
    {
        if (branch.Committed is not { } committed)
        {
            return "Unknown";
        }

        var ago = GitBranches.Ago(committed, now);
        if (ago == "just now")
        {
            return ago;
        }

        return $"{ago} ago";
    }

    /// <summary>
    /// How the branch stands with its remote: the remote branch it tracks, with how many commits
    /// that hasn't; that it was deleted from the remote; or, tracking none, that it was never
    /// published.
    /// </summary>
    internal static string RemoteText(Branch branch)
    {
        if (branch.OnlyRemote)
        {
            return "Remote only";
        }

        if (branch.Upstream is not { } upstream)
        {
            return "Not published";
        }

        if (branch.Gone)
        {
            return $"Deleted from {RemoteOf(upstream)}";
        }

        if (branch.Unpushed > 0)
        {
            return $"{upstream}, {branch.Unpushed:N0} not pushed";
        }

        return upstream;
    }

    /// <summary>
    /// How far the branch is from the default branch: merged; its changes merged, though not its
    /// commits, as when squashed in; or how many commits the default branch hasn't, and how many
    /// files merging them in would change.
    /// </summary>
    internal static string Difference(Branch branch)
    {
        if (branch.Default == null)
        {
            return "No default branch";
        }

        if (branch.Ahead is not { } ahead)
        {
            return "Unknown";
        }

        if (ahead == 0)
        {
            return "Merged";
        }

        if (branch.Files is not { } files)
        {
            return GitState.CountOf(ahead, "commit");
        }

        if (files == 0)
        {
            return "Changes merged";
        }

        return $"{GitState.CountOf(ahead, "commit")}, {GitState.CountOf(files, "file")}";
    }

    /// <summary>
    /// "1 branch", "12 branches".
    /// </summary>
    internal static string Branches(int count)
    {
        if (count == 1)
        {
            return "1 branch";
        }

        return $"{count:N0} branches";
    }

    // How many names go to one git branch -D, so a command line never grows past what Windows
    // takes, 32,767 characters, however many there are.
    const int namesAtOnce = 100;

    /// <summary>
    /// Deletes <paramref name="names"/>, local branches of <paramref name="repo"/>, whether merged
    /// or not, as GitHub Desktop deletes one. Git says the commit each was at, which is what gets
    /// it back. What they track on the remote is left there.
    /// </summary>
    public static CodeCommands.RepoResult Delete(string repo, IReadOnlyList<string> names, Cancel cancel)
    {
        var succeeded = true;
        var output = new List<string>();
        foreach (var chunk in names.Chunk(namesAtOnce))
        {
            var deleted = CodeCommands.GitToItsEnd(repo, cancel, ["branch", "-D", .. chunk]);
            succeeded &= deleted.Succeeded;
            output.Add(deleted.Output);
        }

        return new(repo, succeeded, string.Join('\n', output).Trim());
    }

    /// <summary>
    /// The remote branch deleting <paramref name="branch"/> from its remote too would delete,
    /// origin/feature say: the one it tracks, while the remote still has it, where that is the
    /// branch's own, of its name. Null where it tracks none, its remote has deleted it, or it
    /// tracks one kept for good, the default branch or another of the names such branches
    /// usually go by, main or develop say, which is never deleted from here, whatever tracks it.
    /// Null too where it tracks one of another name, as a branch made from another's remote
    /// branch does, git branch fix origin/release say: that is no branch of its own to go with
    /// it, deleted for everyone.
    /// </summary>
    internal static string? RemoteToDelete(Branch branch) =>
        RemoteToDelete(branch.Name, branch.Upstream, branch.Gone, branch.OnlyRemote, branch.Default);

    /// <summary>
    /// The remote branch a branch's own Delete… offers to delete from its remote too, as
    /// <see cref="RemoteToDelete(Branch)"/> says for Clean up branches, against the default
    /// branch of <paramref name="listing"/>. None for one only on a remote, which goes from there
    /// anyway.
    /// </summary>
    internal static string? RemoteToDelete(GitBranches.Listing listing, GitBranches.Branch branch)
    {
        if (branch.Remote)
        {
            return null;
        }

        string? defaultName = null;
        if (listing.Default != null)
        {
            defaultName = GitBranches.LocalName(listing.Default);
        }

        return RemoteToDelete(branch.Name, branch.Upstream, branch.Gone, onlyRemote: false, defaultName);
    }

    static string? RemoteToDelete(string branch, string? upstream, bool gone, bool onlyRemote, string? defaultName)
    {
        if (upstream == null ||
            gone)
        {
            return null;
        }

        var slash = upstream.IndexOf('/');
        if (slash <= 0 ||
            slash == upstream.Length - 1)
        {
            return null;
        }

        var name = upstream[(slash + 1)..];
        if (string.Equals(name, defaultName, StringComparison.OrdinalIgnoreCase) ||
            GitBranches.LongLivedNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        // One only on the remote is named as the remote branch it is.
        if (!onlyRemote &&
            !string.Equals(name, branch, StringComparison.Ordinal))
        {
            return null;
        }

        return upstream;
    }

    /// <summary>
    /// Deletes <paramref name="remoteBranches"/>, each a remote branch of
    /// <paramref name="repo"/>, origin/feature say, from its remote, those of each remote in one
    /// push. The commit each was at is said first, "origin/feature was at 1a2b3c4.", as git's
    /// push doesn't say it, and one only on the remote is nowhere else once deleted. Each goes
    /// only while its remote has it there still: see <see cref="GitBranches.DeleteFromRemote"/>.
    /// </summary>
    static CodeCommands.RepoResult DeleteOnRemotes(string repo, IReadOnlyList<string> remoteBranches, Cancel cancel)
    {
        const string remotes = "refs/remotes/";
        var succeeded = true;
        var output = new List<string>();
        var at = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var chunk in remoteBranches.Chunk(namesAtOnce))
        {
            var read = CodeCommands.GitOutput(repo, cancel, ["for-each-ref", "--format=%(refname)%00%(objectname)%00%(objectname:short)", .. chunk.Select(_ => $"{remotes}{_}")]);
            if (!read.Succeeded)
            {
                continue;
            }

            foreach (var line in read.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (line.Split('\0') is [var name, var commit, var abbreviated] &&
                    name.StartsWith(remotes, StringComparison.Ordinal))
                {
                    at[name[remotes.Length..]] = commit;
                    output.Add($"{name[remotes.Length..]} was at {abbreviated}.");
                }
            }
        }

        var byRemote = remoteBranches
            .GroupBy(_ => _[.._.IndexOf('/')], StringComparer.Ordinal);
        foreach (var remote in byRemote)
        {
            foreach (var chunk in remote.Chunk(namesAtOnce))
            {
                // Atomic, so all go or none do: otherwise, where one is refused, changed on the
                // remote since it was last fetched say, the rest go all the same, and deleting
                // each alone again below would say they had been deleted by someone else already.
                if (chunk.Length > 1)
                {
                    var deleted = CodeCommands.Git(
                        repo,
                        cancel,
                        network: true,
                        [
                            "push",
                            "--atomic",
                            .. chunk.Select(_ => GitBranches.Lease(NameOn(_), at.GetValueOrDefault(_))),
                            remote.Key,
                            "--delete",
                            .. chunk.Select(NameOn)
                        ]);
                    if (deleted.Succeeded)
                    {
                        output.Add(deleted.Output);
                        continue;
                    }
                }

                // Git deletes none of them where it refuses one, or where the remote can't take
                // them all at once, so each is deleted alone.
                foreach (var branch in chunk)
                {
                    succeeded &= DeleteOnRemote(repo, remote.Key, NameOn(branch), at.GetValueOrDefault(branch), output, cancel);
                }
            }
        }

        return new(repo, succeeded, string.Join('\n', output).Trim());
    }

    // origin/feature: feature, its name on its remote.
    static string NameOn(string remoteBranch) =>
        remoteBranch[(remoteBranch.IndexOf('/') + 1)..];

    // Whether git refused a delete as the branch isn't on the remote, deleted there by someone
    // else since the last fetch: "error: unable to delete 'spare': remote ref does not exist".
    static bool AlreadyGone(CodeCommands.RepoResult deleted) =>
        deleted.Output.Contains("remote ref does not exist", StringComparison.Ordinal);

    // One branch deleted from its remote, while the remote has it at the commit it was at when
    // last fetched. One already gone from it is as good as deleted, so only dropped from what is
    // known here of the remote, which a fetch that prunes would do.
    static bool DeleteOnRemote(string repo, string remote, string name, string? at, List<string> output, Cancel cancel)
    {
        var deleted = GitBranches.DeleteFromRemote(repo, remote, name, at, cancel);
        if (deleted.Succeeded ||
            !AlreadyGone(deleted))
        {
            output.Add(deleted.Output);
            return deleted.Succeeded;
        }

        CodeCommands.Git(repo, cancel, network: false, "branch", "--delete", "--remotes", $"{remote}/{name}");
        output.Add($"{remote}/{name} was already deleted from {remote}.");
        return true;
    }

    /// <summary>
    /// Deletes the branches picked, those of each repository in one go, several repositories at
    /// once, as <see cref="CodeCommands.ForEach"/> goes through them. With
    /// <paramref name="fromRemote"/>, each is deleted from its remote too, where
    /// <see cref="RemoteToDelete"/> says which, once deleted here: one git refused to delete
    /// here, checked out in another worktree since say, is left on its remote too.
    /// </summary>
    public static Task<List<CodeCommands.RepoResult>> Delete(IReadOnlyList<Branch> picked, bool fromRemote, IProgress<string>? progress, Cancel cancel)
    {
        var byRepo = picked
            .GroupBy(_ => _.Repo, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                _ => _.Key, IReadOnlyList<Branch> (_) => _.ToList(),
                StringComparer.OrdinalIgnoreCase);
        return CodeCommands.ForEach(
            [.. byRepo.Keys],
            progress,
            cancel,
            repo =>
            {
                var branches = byRepo[repo];

                // Those only on the remote have nothing here to delete, and go only from there
                var locals = branches
                    .Where(_ => !_.OnlyRemote)
                    .ToList();
                var local = Delete(repo, [.. locals.Select(_ => _.Name)], cancel);
                if (locals.Count == 0 &&
                    !fromRemote)
                {
                    return local;
                }

                var gone = Gone(repo, local, cancel);

                // The changes left on those deleted are no branch's now, kept in Stashed changes,
                // as a branch's own Delete keeps them.
                List<string> deleted = [.. locals.Where(gone).Select(_ => _.Name)];
                if (deleted.Count > 0)
                {
                    GitBranches.KeepChangesLeftOn(repo, deleted);
                }

                if (!fromRemote)
                {
                    return local;
                }

                List<string> remoteBranches =
                [
                    .. branches
                        .Where(gone)
                        .Select(RemoteToDelete)
                        .OfType<string>()
                ];
                if (remoteBranches.Count == 0)
                {
                    return local;
                }

                var remote = DeleteOnRemotes(repo, remoteBranches, cancel);
                return new(repo, local.Succeeded && remote.Succeeded, $"{local.Output}\n{remote.Output}".Trim());
            });
    }

    // Whether a branch picked has gone from here, so can go from its remote: all of them where
    // git deleted every one, and those only on the remote, which were never here. Otherwise
    // those git has no branch of any more, and none where it can't say.
    static Func<Branch, bool> Gone(string repo, CodeCommands.RepoResult local, Cancel cancel)
    {
        if (local.Succeeded)
        {
            return _ => true;
        }

        const string heads = "refs/heads/";
        var refs = CodeCommands.GitOutput(repo, cancel, ["for-each-ref", "--format=%(refname)", heads]);
        if (!refs.Succeeded)
        {
            return _ => _.OnlyRemote;
        }

        var left = refs.Output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(_ => _.StartsWith(heads, StringComparison.Ordinal))
            .Select(_ => _[heads.Length..])
            .ToHashSet(StringComparer.Ordinal);
        return _ => _.OnlyRemote ||
                    !left.Contains(_.Name);
    }

    /// <summary>
    /// How deleting went: how many branches were deleted, where none failed, and what git said
    /// in each repository, the commit each branch was at, with the repositories whose branches
    /// couldn't be read among those that failed, and how many of them were deleted from their
    /// remote too. It stays in the Actions panel, as a deleted branch's does, as that commit is
    /// nowhere else.
    /// </summary>
    public static ActionLog.Outcome Outcome(IReadOnlyList<CodeCommands.RepoResult> results, int deleted, int fromRemote = 0)
    {
        var outcome = CodeCommands.GitOutcome(results);
        if (outcome.Succeeded)
        {
            var summary = $"{Branches(deleted)} deleted";
            if (fromRemote > 0)
            {
                summary += $", {fromRemote:N0} from the remote too";
            }

            outcome = outcome with
            {
                Summary = summary
            };
        }

        return outcome with
        {
            Stays = true
        };
    }

    /// <summary>
    /// A repository whose branches couldn't be read, as a result that failed, saying why.
    /// </summary>
    public static CodeCommands.RepoResult Unread(Listing listing) =>
        new(listing.Repo, false, $"Couldn't read the branches:\n{listing.Error}");
}
