/// <summary>
/// What is being got ready to commit in each repository while Lode runs: the files left
/// unticked, the lines picked of the files only partly to go in, and the summary, description and
/// co-authors typed. Shared by the Changes pane and the diff, wherever it shows, so lines picked in the one
/// show in the other, and going to another repository and back loses none of it.
/// </summary>
static class CommitDrafts
{
    internal sealed class Draft
    {
        public HashSet<string> Unticked { get; } = new(StringComparer.Ordinal);

        // The files whose tick was set, or lines picked: that stays, whatever is staged. The rest
        // are ticked as Keep has them.
        HashSet<string> decided = new(StringComparer.Ordinal);

        /// <summary>
        /// The lines picked of each file only some of whose lines go in.
        /// </summary>
        public Dictionary<string, LinePicks> Picks { get; } = new(StringComparer.Ordinal);

        public string Summary { get; set; } = "";
        public string Description { get; set; } = "";

        /// <summary>
        /// The co-authors typed, each Name &lt;email&gt;, apart by commas.
        /// </summary>
        public string CoAuthors { get; set; } = "";

        /// <summary>
        /// The commit being amended, the last on the branch, which the commit goes in place of;
        /// null for a new commit.
        /// </summary>
        public string? Amending { get; set; }

        /// <summary>
        /// The summary and description a merge under way filled in, git's message for it, to
        /// be taken out again where they are still that once the merge is over, aborted or
        /// finished elsewhere. Null with none filled in.
        /// </summary>
        public (string Summary, string Description)? MergeFilled { get; set; }

        /// <summary>
        /// True for a file to go in whole, false for one left out, null for one only some of
        /// whose lines go in.
        /// </summary>
        public bool? TickOf(string path)
        {
            if (Unticked.Contains(path))
            {
                return false;
            }

            if (Picks.ContainsKey(path))
            {
                return null;
            }

            return true;
        }

        /// <summary>
        /// Ticks a file whole, or leaves it out, forgetting any lines picked of it.
        /// </summary>
        public void SetTick(string path, bool tick)
        {
            Decide(path);
            Picks.Remove(path);
            if (tick)
            {
                Unticked.Remove(path);
                return;
            }

            Unticked.Add(path);
        }

        /// <summary>
        /// Has a file's tick stay as it is, whatever is staged from here on.
        /// </summary>
        public void Decide(string path) =>
            decided.Add(path);

        /// <summary>
        /// Has a file's tick follow what is staged again, whatever it was set to, with any lines
        /// picked of it forgotten.
        /// </summary>
        public void Follow(string path)
        {
            decided.Remove(path);
            Picks.Remove(path);
        }

        /// <summary>
        /// Forgets the files no longer changed, and ticks those whose tick nobody has set: with
        /// anything staged, in a terminal say, only what is, as that is what git commit would
        /// take; with nothing staged all of them, or, with <paramref name="startUnticked"/>,
        /// none. Gives the files whose tick that changed.
        /// </summary>
        public IReadOnlySet<string> Keep(IReadOnlyList<Change> changed, bool startUnticked)
        {
            var before = Unticked.ToHashSet(StringComparer.Ordinal);
            var paths = changed
                .Select(_ => _.Path)
                .ToHashSet(StringComparer.Ordinal);
            decided.IntersectWith(paths);
            Unticked.IntersectWith(paths);
            foreach (var path in Picks.Keys.Where(_ => !paths.Contains(_)).ToList())
            {
                Picks.Remove(path);
            }

            // By path, as a file taken out of git and still on disk is two rows of the one path.
            var staged = changed
                .Where(_ => _.Staged)
                .Select(_ => _.Path)
                .ToHashSet(StringComparer.Ordinal);
            foreach (var path in paths.Where(_ => !decided.Contains(_)))
            {
                var tick = !startUnticked;
                if (staged.Count > 0)
                {
                    tick = staged.Contains(path);
                }

                if (tick)
                {
                    Unticked.Remove(path);
                }
                else
                {
                    Unticked.Add(path);
                }
            }

            before.IntersectWith(paths);
            before.SymmetricExceptWith(Unticked);
            return before;
        }
    }

    static Dictionary<string, Draft> drafts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The draft of <paramref name="repo"/>, made the first time it is asked for. Outside a
    /// repository, one kept nowhere.
    /// </summary>
    public static Draft Of(string? repo)
    {
        if (repo == null)
        {
            return new();
        }

        if (!drafts.TryGetValue(repo, out var found))
        {
            found = new();
            drafts[repo] = found;
        }

        return found;
    }

    /// <summary>
    /// What is typed for the commit in a repository was set, its summary, description and
    /// co-authors: typed, taken from a commit to amend or make again, or cleared as it went in.
    /// For the Changes pane of every window on the repository to show it, as the one draft is
    /// all of theirs.
    /// </summary>
    public static event Action<string>? MessageChanged;

    /// <summary>
    /// Notes what is typed for the commit in <paramref name="repo"/>, and tells whatever shows it.
    /// </summary>
    public static void SetMessage(string repo, string summary, string description, string coAuthors)
    {
        var draft = Of(repo);
        draft.Summary = summary;
        draft.Description = description;
        draft.CoAuthors = coAuthors;
        MessageChanged?.Invoke(repo);
    }

    /// <summary>
    /// What is uncommitted in <paramref name="repo"/> was read: see <see cref="Draft.Keep"/>.
    /// Tells what shows the files whose ticks that changed.
    /// </summary>
    public static void Keep(string repo, IReadOnlyList<Change> changed, bool startUnticked)
    {
        var moved = Of(repo).Keep(changed, startUnticked);
        if (moved.Count > 0)
        {
            PicksChanged?.Invoke(repo, moved);
        }
    }

    /// <summary>
    /// The files at <paramref name="paths"/> are about to be committed, and stay ticked until
    /// they are. The commit tells git of the new ones, which one refused, by a hook say, leaves
    /// staged: taken for all that was meant, the next try would leave the rest out.
    /// </summary>
    public static void Committing(string repo, IEnumerable<string> paths)
    {
        var draft = Of(repo);
        foreach (var path in paths)
        {
            draft.Decide(path);
        }
    }

    /// <summary>
    /// The files at <paramref name="paths"/> are about to be staged, or taken back out of what
    /// is, as asked for in Lode: their ticks are what that leaves them, once it is read.
    /// </summary>
    public static void Follow(string repo, IEnumerable<string> paths)
    {
        var draft = Of(repo);
        foreach (var path in paths)
        {
            draft.Follow(path);
        }
    }

    /// <summary>
    /// The lines picked of files changed, by their repository and paths, for whatever shows their
    /// ticks or their lines to draw them again: told once for the files ticked or unticked
    /// together. Told once a file, each telling had the Changes pane count the ticked files
    /// again, which, for 20,000, was hundreds of millions of lookups.
    /// </summary>
    public static event Action<string, IReadOnlySet<string>>? PicksChanged;

    static void Raise(string repo, string path) =>
        PicksChanged?.Invoke(
            repo,
            new HashSet<string>(StringComparer.Ordinal)
            {
                path
            });

    /// <summary>
    /// The lines picked of the file at <paramref name="path"/>, whose diff is
    /// <paramref name="diff"/>: every line of one ticked whole, none of one left out, and those
    /// picked of one partly ticked, unless its diff has changed since, when it is ticked whole
    /// again, as which lines were picked can't be told any more.
    /// </summary>
    public static LinePicks PicksOf(string repo, string path, TextDiff diff)
    {
        var draft = Of(repo);
        if (draft.Picks.TryGetValue(path, out var picks) &&
            picks.PatchHash != diff.PatchHash)
        {
            draft.Picks.Remove(path);
            Raise(repo, path);
        }

        return PicksToShow(repo, path, diff);
    }

    /// <summary>
    /// As <see cref="PicksOf"/>, for what shows <paramref name="diff"/> on being told the picks
    /// changed, which may not be the diff the file has now: the same file shown in another
    /// window, which read it since and had lines of it picked, say. Lines picked of another
    /// diff are kept, and this one shown ticked whole. Forgotten here, as lines picked of a diff
    /// changed since, each pick made in the other window was undone as it was made.
    /// </summary>
    public static LinePicks PicksToShow(string repo, string path, TextDiff diff)
    {
        var draft = Of(repo);
        var all = LinePicks.All(diff);
        if (draft.Picks.TryGetValue(path, out var picks))
        {
            if (picks.PatchHash == diff.PatchHash)
            {
                return picks;
            }

            return all;
        }

        if (draft.Unticked.Contains(path))
        {
            return all.With(LinePicks.Pickable(diff), false);
        }

        return all;
    }

    /// <summary>
    /// Notes the lines picked of a file: every line ticks it whole, none leaves it out.
    /// </summary>
    public static void SetPicks(string repo, string path, LinePicks picks)
    {
        KeepPicks(repo, path, picks);
        Raise(repo, path);
    }

    /// <summary>
    /// Notes the lines picked of a file's diff that nothing shows yet, read again once lines of
    /// it were discarded, without telling what shows the file: it finds them once it reads that
    /// diff, as it does next, where it would take them now for lines picked of a diff that has
    /// changed since the one it shows, and forget them.
    /// </summary>
    public static void KeepPicks(string repo, string path, LinePicks picks)
    {
        var draft = Of(repo);
        switch (picks.State)
        {
            case true:
                draft.SetTick(path, true);
                break;
            case false:
                draft.SetTick(path, false);
                break;
            default:
                draft.Decide(path);
                draft.Picks[path] = picks;
                draft.Unticked.Remove(path);
                break;
        }
    }

    /// <summary>
    /// Ticks the files at <paramref name="paths"/> whole, or leaves them out, forgetting any
    /// lines picked of them, and tells what shows them, once.
    /// </summary>
    public static void SetTicks(string repo, IEnumerable<string> paths, bool tick)
    {
        var draft = Of(repo);
        var changed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            draft.SetTick(path, tick);
            changed.Add(path);
        }

        if (changed.Count > 0)
        {
            PicksChanged?.Invoke(repo, changed);
        }
    }

    /// <summary>
    /// Ticks the file whole again, its lines picked lost: its diff changed after they were picked.
    /// </summary>
    public static void ForgetPicks(string repo, string path)
    {
        if (Of(repo).Picks.Remove(path))
        {
            Raise(repo, path);
        }
    }
}
