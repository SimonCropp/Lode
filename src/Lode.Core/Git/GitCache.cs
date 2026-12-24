/// <summary>
/// What was last read of each repository's git state, kept until something in it changes, as
/// TortoiseGit's cache keeps it: a folder listing repositories, gone into again, shows them as
/// they were without reading them again. The code folder is watched, everything in it, and
/// nothing else on its drive is heard of. While it is, Windows lets nobody rename or move a
/// folder the code folder is in, so it is let go of once it is the code folder no longer: see
/// <see cref="LetGo"/>. A change in a repository, to its files or in .git, makes it stale, and
/// once its changes have stopped for a moment the views showing it read it again. Where the
/// folder can't be watched, on a share say, or not there, nothing is kept fresh, so each is read
/// every time, as before.
/// What git writes for itself, that no state shows, is no change: see <see cref="IsNoise"/>.
/// And a repository whose changes go on, a build's output say, while reading it finds nothing
/// new, is read less and less often until they stop: see <see cref="Known"/>.
/// </summary>
static class GitCache
{
    /// <summary>
    /// What is known of one repository, and when it is next to be read. Times are in
    /// milliseconds, as Environment.TickCount64 counts them, and are given, so what it does as
    /// time passes can be tested without waiting. GitCache uses each under its gate.
    /// </summary>
    internal sealed class Known(int changes = 0)
    {
        public GitState? State { get; private set; }
        public RemoteSite? Site { get; private set; }

        /// <summary>
        /// How many changes have been seen in it.
        /// </summary>
        public int Changes { get; private set; } = changes;

        // How many had been when what is kept was read: fresh while they are the same.
        int readAt = -1;

        // When the changes its views are yet to be told of began, and when the last one came.
        long since;
        long last;

        // How long it is held for, not read, after a read that found nothing new, and until when
        // it is. Twice as long each time, as then its changes are ones no state shows, a build's
        // output say, and each read is of every file in it.
        long hold;
        long heldUntil;

        /// <summary>
        /// Whether its views are yet to be told of changes in it.
        /// </summary>
        public bool Changing { get; private set; }

        /// <summary>
        /// Whether what its views are yet to be told of may have changed its history, or what
        /// points into it: see <see cref="HistoryStale"/>.
        /// </summary>
        public bool HistoryChanging { get; private set; }

        /// <summary>
        /// The folders in it that have been looked at for whether git ignores them, and how
        /// many times what was learned of them has been forgotten: see <see cref="folders"/>.
        /// </summary>
        public List<string> Learned { get; } = [];

        public int Forgotten { get; set; }

        /// <summary>
        /// Whether what is kept needs no reading: nothing has changed since it was read, or it
        /// is held.
        /// </summary>
        public bool Fresh(long now) =>
            State != null &&
            (Changes == readAt || now < HeldUntil);

        // Held only while its changes go on. Once they have stopped a while it is read, however
        // much longer it was held for, so what it comes to rest as is soon shown.
        long HeldUntil =>
            Math.Min(heldUntil, last + longestSettle);

        /// <summary>
        /// When its views are to be told of its changes: once they have stopped for a moment, or
        /// have gone on a while, but not while it is held.
        /// </summary>
        public long Due =>
            Math.Max(
                Math.Min(last + (long) Settle.TotalMilliseconds, since + longestSettle),
                HeldUntil);

        /// <summary>
        /// A change in it. <paramref name="inGit"/> for one in .git, other than
        /// <see cref="IsNoise"/>: a commit, a stage or a pull, which are what a state is made
        /// of, so it is held no longer. <paramref name="ofHistory"/> for one that may have
        /// changed its history too: see <see cref="HistoryStale"/>.
        /// </summary>
        public void Changed(long now, bool inGit, bool ofHistory = false)
        {
            Changes++;
            if (ofHistory)
            {
                HistoryChanging = true;
            }

            // Stopped a while, its changes begin afresh: these may be nothing like the last.
            var begun = now - last >= longestSettle;
            if (begun)
            {
                hold = 0;
            }

            // Held no longer, what changed while it was is read with this, once this settles.
            var freed = heldUntil != 0 &&
                        (begun || inGit);
            if (freed)
            {
                heldUntil = 0;
            }

            if (begun ||
                freed ||
                !Changing)
            {
                since = now;
            }

            Changing = true;
            last = now;
        }

        /// <summary>
        /// Its views have been told of its changes.
        /// </summary>
        public void Told()
        {
            Changing = false;
            HistoryChanging = false;
        }

        /// <summary>
        /// To be read whatever has been seen of it: Refresh, or anything may have changed.
        /// </summary>
        public void Ask()
        {
            Changes++;
            hold = 0;
            heldUntil = 0;
        }

        /// <summary>
        /// Anything may have changed in it, the watch having lost track: its views are told as
        /// they are of a change of git's own, once that has settled, and it is held no more.
        /// </summary>
        public void AnyChanged(long now)
        {
            hold = 0;
            Changed(now, inGit: true, ofHistory: true);
        }

        /// <summary>
        /// What a read of it found, begun when <paramref name="changesBefore"/> changes had been
        /// seen.
        /// </summary>
        public void Read(GitState state, RemoteSite? site, int changesBefore, long now)
        {
            // Only a read of changes not read before says anything of them: not a second view
            // reading the same, nor the one read told of twice.
            if (changesBefore != readAt)
            {
                if (State == state &&
                    Site == site)
                {
                    hold = Math.Clamp(hold * 2, longestSettle, longestHold);
                    heldUntil = now + hold;
                }
                else
                {
                    hold = 0;
                    heldUntil = 0;
                }
            }

            State = state;
            Site = site;
            readAt = changesBefore;
        }
    }

    static Lock gate = new();
    static Dictionary<string, Known> known = new(StringComparer.OrdinalIgnoreCase);

    // The git folder of each worktree and submodule known, which is in the .git of another
    // repository, with whether it shares that one's branches, as a worktree does. And for each
    // git folder shared, the worktrees sharing it.
    static Dictionary<string, (string Repo, bool Shares)> gitFolders = new(StringComparer.OrdinalIgnoreCase);
    static Dictionary<string, List<string>> sharing = new(StringComparer.OrdinalIgnoreCase);

    // The other way about: the git folder of each repository known whose .git is a file saying
    // where it is, a worktree's, a submodule's or one cloned with --separate-git-dir, with the
    // folder whose branches and config it shares, which is its own where it shares none.
    static Dictionary<string, (string Git, string Common)> ownGitFolders = new(StringComparer.OrdinalIgnoreCase);

    // The watch on each code folder: one, but for tests, which have many. Null for one that
    // can't be watched, on a share say, or not there when it was first shown.
    static Dictionary<string, FolderWatcher?> watchers = new(StringComparer.OrdinalIgnoreCase);

    // Whether a watch that failed, its folder deleted say, is being started again.
    static bool reviving;

    // The repositories changing, until the views are told of each: see Known.Due. The timer is
    // set for the first of them due, and when that is, which is never while none is.
    static Dictionary<string, Known> changing = new(StringComparer.OrdinalIgnoreCase);
    static System.Threading.Timer? settling;
    static long settlingAt = long.MaxValue;

    /// <summary>
    /// How long a repository's changes must stop for before it is read again: a commit, a pull
    /// or a build changes many files, one after another, and an editor or an agent saves one
    /// file after another, a moment apart.
    /// </summary>
    internal static TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(1);

    // Nor longer than this, however long the changes go on, a build say. In milliseconds.
    const long longestSettle = 3_000;

    // The longest a repository is held for, its changes going on and nothing new found.
    const long longestHold = 60_000;

    /// <summary>
    /// Raised on a background thread with the repositories that have gone stale, for the views
    /// showing them to read them again, each on its own thread.
    /// </summary>
    public static event Action<IReadOnlyCollection<string>>? Stale;

    /// <summary>
    /// Raised after <see cref="Stale"/>, on the same thread, with those of the repositories
    /// whose history may have changed, or what points into it, for History to read their commits
    /// again: a change in .git other than to the index, as a commit, a checkout, a branch or a tag
    /// made, or a fetch writes there, or to the .mailmap, which authors are named by. Not a file
    /// saved, nor one staged, which change no commit: told of those, History read every commit
    /// listed, every tag and the commits not pushed again after every save.
    /// </summary>
    public static event Action<IReadOnlyCollection<string>>? HistoryStale;

    /// <summary>
    /// Whether changes in <paramref name="folder"/>, the code folder, are being heard, so what
    /// is cached of its repositories stays fresh until one comes.
    /// </summary>
    public static bool IsWatching(string? folder)
    {
        if (folder == null)
        {
            return false;
        }

        lock (gate)
        {
            return watchers.GetValueOrDefault(folder) is
            {
                IsWatching: true
            };
        }
    }

    /// <summary>
    /// Whether changes to <paramref name="repo"/> are heard, its files and its git folder, so
    /// that <see cref="Stale"/> says when it changes. Not one outside the code folder, nor a
    /// worktree whose git folder is, though the code folder is watched.
    /// </summary>
    public static bool Hears(string repo)
    {
        lock (gate)
        {
            return HeardAll(repo);
        }
    }

    // Whether changes to what is at the path are being heard. Under the gate.
    static bool Heard(CharSpan path)
    {
        foreach (var (folder, watcher) in watchers)
        {
            if (Locations.IsWithin(path, folder))
            {
                return watcher is
                {
                    IsWatching: true
                };
            }
        }

        return false;
    }

    // Whether changes to the repository are heard: to its files, and in its git folder, and the
    // one whose branches it shares, where a commit, a stage, a checkout or a fetch writes, and
    // nothing of its files changes. A worktree's git folder, or one cloned with
    // --separate-git-dir, can be outside the code folder, where nothing hears it, or not in a
    // .git, as a bare repository's worktrees have it, where what is heard isn't taken as a
    // change in a git folder. Such a repository is never fresh, so it is read every time, as
    // where the code folder isn't watched. Under the gate.
    static bool HeardAll(string repo) =>
        Heard(repo) &&
        (!ownGitFolders.TryGetValue(repo, out var own) ||
         (HeardAsGit(own.Git) && HeardAsGit(own.Common)));

    // Under the gate.
    static bool HeardAsGit(string folder) =>
        Heard(folder) &&
        InGit(folder + Path.DirectorySeparatorChar, out _);

    /// <summary>
    /// Watches <paramref name="folder"/>, the code folder, unless it is watched already. One
    /// whose watch failed, the folder deleted and made again say, is watched again.
    /// </summary>
    public static void Watch(string folder)
    {
        lock (gate)
        {
            if (watchers.TryGetValue(folder, out var existing))
            {
                // Starting a watch can wait on the drive, and this is a window's thread.
                if (existing is
                    {
                        IsWatching: false
                    } &&
                    !reviving)
                {
                    reviving = true;
                    Task.Run(() => Revive(folder, existing));
                }

                return;
            }

            watchers[folder] = null;
            MarkStaleIn(folder);
            var root = Path.GetPathRoot(folder);
            if (root is null or "" ||
                Locations.IsRemote(root))
            {
                return;
            }
        }

        FolderWatcher? started = null;
        try
        {
            started = new(
                folder,
                NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                () => AllChanged(folder),
                subfolders: true,
                changedAt: ChangedAt);
        }
        catch (Exception)
        {
            // Not watched, so each repository is read every time.
        }

        lock (gate)
        {
            if (watchers.TryGetValue(folder, out var existing) &&
                existing == null)
            {
                watchers[folder] = started;
                return;
            }
        }

        started?.Dispose();
    }

    // Anything may have changed while it wasn't watched, and what was read then would count as
    // fresh from here on.
    static void Revive(string folder, FolderWatcher failed)
    {
        failed.Revive();
        lock (gate)
        {
            reviving = false;
            if (failed.IsWatching)
            {
                MarkStaleIn(folder);
            }
        }
    }

    /// <summary>
    /// Stops watching <paramref name="folder"/>, which is the code folder no longer: Options
    /// has another, or none. Nothing of Lode's then stops a folder it is in being renamed or
    /// moved.
    /// </summary>
    public static void LetGo(string folder)
    {
        FolderWatcher? watcher;
        lock (gate)
        {
            if (!watchers.Remove(folder, out watcher))
            {
                return;
            }

            MarkStaleIn(folder);
        }

        watcher?.Dispose();
    }

    /// <summary>
    /// The state last read of <paramref name="repo"/>, and whether it is still fresh: nothing in
    /// the repository has changed since, as far as the watch has heard, or what has is its
    /// output still being built. Never fresh where the watch doesn't hear all of it, its git
    /// folder say: see <see cref="HeardAll"/>. False when none has been.
    /// </summary>
    public static bool TryGet(string repo, out GitState state, out RemoteSite? site, out bool fresh)
    {
        lock (gate)
        {
            if (!known.TryGetValue(repo, out var entry) ||
                entry.State == null)
            {
                state = null!;
                site = null;
                fresh = false;
                return false;
            }

            state = entry.State;
            site = entry.Site;
            fresh = entry.Fresh(Environment.TickCount64) &&
                    HeardAll(repo);
            return true;
        }
    }

    /// <summary>
    /// How many changes have been seen in <paramref name="repo"/>, asked as a read of it starts,
    /// for <see cref="Store"/> to tell whether one came while it was read. Its changes are heard
    /// from then on.
    /// </summary>
    public static int Changes(string repo)
    {
        lock (gate)
        {
            if (known.TryGetValue(repo, out var entry))
            {
                return entry.Changes;
            }
        }

        // Read outside the gate, which every change on the drive waits on.
        var own = OwnGitFolder(repo);
        lock (gate)
        {
            if (!known.TryGetValue(repo, out var entry))
            {
                entry = new();
                known[repo] = entry;
                Follow(repo, own);
                TakeOver(repo);
            }

            return entry.Changes;
        }
    }

    // A repository newly known is its own, though it is in another, a clone in a folder that one
    // ignores say: what that one learned of folders in it, before it was known, is forgotten, as
    // what git ignores there is this one's. Kept, a change at its top, to its README or its own
    // .gitignore, was dropped as in a folder the other ignores, and it never went stale. Under
    // the gate.
    static void TakeOver(string repo)
    {
        foreach (var entry in known.Values)
        {
            if (entry.Learned.Any(_ => Locations.IsWithin(_, repo)))
            {
                Forget(entry);
            }
        }
    }

    // Whether the folder, in the repository, is in a repository known nested in it, or is one,
    // which what is in it is of. Under the gate.
    static bool InNested(string repo, string folder)
    {
        var repos = known.GetAlternateLookup<CharSpan>();
        for (var current = folder.AsSpan(); current.Length > repo.Length; current = Path.GetDirectoryName(current))
        {
            if (repos.ContainsKey(current))
            {
                return true;
            }
        }

        return false;
    }

    // Where the git folder of a worktree or a submodule is, which is not in it but in the .git
    // of the repository it is of, as its .git file says, and the folder whose branches and
    // config it shares, when it shares one: a worktree does, a submodule has its own. Null for
    // a repository with a .git folder of its own, or one whose .git can't be read.
    static (string Git, string Common)? OwnGitFolder(string repo)
    {
        try
        {
            if (Directory.Exists(Path.Combine(repo, ".git")) ||
                CodeCommands.GitDirectory(repo) is not { } git)
            {
                return null;
            }

            return (git, CodeCommands.CommonDirectory(git));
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

    // Under the gate.
    static void Follow(string repo, (string Git, string Common)? own)
    {
        if (own is not var (git, common))
        {
            return;
        }

        ownGitFolders[repo] = (git, common);
        var shares = !Locations.Same(git, common);
        gitFolders[git] = (repo, shares);
        if (!shares)
        {
            return;
        }

        if (!sharing.TryGetValue(common, out var repos))
        {
            repos = [];
            sharing[common] = repos;
        }

        if (!repos.Contains(repo, StringComparer.OrdinalIgnoreCase))
        {
            repos.Add(repo);
        }
    }

    // A read of a repository under way, begun when so many changes had been seen in it, for
    // whoever asked. Done once it has been read.
    sealed class Reading(int changes, Cancel cancel)
    {
        public int Changes => changes;
        public Cancel Cancel => cancel;
        public TaskCompletionSource<(GitState? State, RemoteSite? Site)> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // The folders looked at for whether git ignores them, with whether it does, and so whether
    // a change in one is no change to its repository: a build's output, nearly always. Learned
    // of a folder the first time something changes in it, off this thread, as it is asked of
    // the repository. Forgotten, for a repository, when what git ignores in it may be other
    // than it was: see Forget.
    static Dictionary<string, bool> folders = new(StringComparer.OrdinalIgnoreCase);

    // The folders yet to be looked at, each with its repository, and whether they are being.
    static Dictionary<string, string> toLearn = new(StringComparer.OrdinalIgnoreCase);
    static bool learning;

    /// <summary>
    /// Asks which of a repository's folders git ignores. Tests swap it.
    /// </summary>
    internal static Func<string, IReadOnlyCollection<string>, Dictionary<string, bool>> AskIgnored = InProcessState.Ignored;

    /// <summary>
    /// Whether git ignores <paramref name="folder"/>, so that changes in it are dropped. Null
    /// until it has been looked at.
    /// </summary>
    internal static bool? Ignored(string folder)
    {
        lock (gate)
        {
            if (folders.TryGetValue(folder, out var ignored))
            {
                return ignored;
            }

            return null;
        }
    }

    // What git ignores in the repository may be other than it was: a .gitignore changed, or its
    // exclude file or config, or its index, as a file added in an ignored folder is one git
    // tracks from then on. Or it is to be read whatever. Under the gate.
    static void Forget(Known entry)
    {
        foreach (var folder in entry.Learned)
        {
            folders.Remove(folder);
        }

        entry.Learned.Clear();
        entry.Forgotten++;
    }

    static bool ChangesWhatIsIgnored(CharSpan insideGit) =>
        insideGit.Equals("index", StringComparison.OrdinalIgnoreCase) ||
        insideGit.Equals("config", StringComparison.OrdinalIgnoreCase) ||
        insideGit.Equals(@"info\exclude", StringComparison.OrdinalIgnoreCase);

    // Under the gate. The folder is looked at once, however many changes come in it meanwhile.
    static void Learn(string repo, string folder)
    {
        if (!toLearn.TryAdd(folder, repo) ||
            learning)
        {
            return;
        }

        learning = true;
        Task.Run(Learn);
    }

    static void Learn()
    {
        while (true)
        {
            List<IGrouping<string, string>> asked;
            var forgotten = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            lock (gate)
            {
                if (toLearn.Count == 0)
                {
                    learning = false;
                    return;
                }

                asked = toLearn
                    .GroupBy(_ => _.Value, _ => _.Key, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                toLearn.Clear();
                foreach (var group in asked)
                {
                    if (known.TryGetValue(group.Key, out var entry))
                    {
                        forgotten[group.Key] = entry.Forgotten;
                    }
                }
            }

            foreach (var group in asked)
            {
                if (!forgotten.TryGetValue(group.Key, out var before))
                {
                    continue;
                }

                var found = AskIgnored(group.Key, group.ToList());
                lock (gate)
                {
                    // Forgotten meanwhile, what was found is of how it was.
                    if (!known.TryGetValue(group.Key, out var entry) ||
                        entry.Forgotten != before)
                    {
                        continue;
                    }

                    foreach (var (folder, ignored) in found)
                    {
                        // Nested in one known since it was asked, it is that one's: see
                        // TakeOver.
                        if (InNested(group.Key, folder))
                        {
                            continue;
                        }

                        if (folders.TryAdd(folder, ignored))
                        {
                            entry.Learned.Add(folder);
                        }
                    }
                }
            }
        }
    }

    // The read of each repository under way, the latest begun where there are two.
    static Dictionary<string, Reading> reading = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// How long a read waits for one let go of to stop before reading beside it.
    /// </summary>
    internal static TimeSpan LetGoPatience = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Reads <paramref name="repo"/> with <paramref name="read"/>, or waits for a read of it
    /// already under way and gives what that finds: two views showing the one repository, the
    /// code folder in two windows say, are both told of a change in it, and read it once
    /// between them. Not one begun before the last change seen, which may have missed it, nor
    /// one whose view let go of it, which may have stopped short: then it is read again. With
    /// what was found, how many changes had been seen as the read began, for
    /// <see cref="Store"/>. Nothing found when <paramref name="cancel"/> is cancelled while
    /// waiting, as a read stopped finds nothing.
    /// </summary>
    public static (GitState? State, RemoteSite? Site, int Changes) Read(string repo, Cancel cancel, Func<(GitState? State, RemoteSite? Site)> read)
    {
        Reading? waitedFor = null;
        while (true)
        {
            var changes = Changes(repo);
            Reading? mine = null;
            Reading? letGo = null;
            Reading? theirs;
            lock (gate)
            {
                if (reading.TryGetValue(repo, out theirs) &&
                    theirs.Cancel.IsCancellationRequested &&
                    theirs != waitedFor &&
                    !theirs.Done.Task.IsCompleted)
                {
                    letGo = theirs;
                }
                else if (theirs == null ||
                         theirs.Changes != changes ||
                         theirs.Cancel.IsCancellationRequested)
                {
                    mine = new(changes, cancel);
                    reading[repo] = mine;
                }
            }

            // One let go of stops where it is, at the file it is hashing say, and keeps what it
            // had found unchanged for the next. It is given that long to, rather than read
            // beside: begun at once, this one hashed the same files as it, having nothing of
            // its to go by. Not for ever, as one that never stops would hold every read after.
            if (letGo != null)
            {
                try
                {
                    letGo.Done.Task.Wait(LetGoPatience, cancel);
                }
                catch (OperationCanceledException)
                {
                    return (null, null, changes);
                }
                catch (AggregateException)
                {
                }

                waitedFor = letGo;
                continue;
            }

            if (mine != null)
            {
                return ReadAs(repo, mine, read);
            }

            try
            {
                theirs!.Done.Task.Wait(cancel);
            }
            catch (OperationCanceledException)
            {
                return (null, null, changes);
            }
            catch (AggregateException)
            {
                // It failed for whoever was reading. Read again, to fail, or not, for this one.
                continue;
            }

            if (theirs.Cancel.IsCancellationRequested)
            {
                continue;
            }

            var found = theirs.Done.Task.Result;
            return (found.State, found.Site, changes);
        }
    }

    static (GitState? State, RemoteSite? Site, int Changes) ReadAs(string repo, Reading mine, Func<(GitState? State, RemoteSite? Site)> read)
    {
        try
        {
            var found = read();
            mine.Done.SetResult(found);
            return (found.State, found.Site, mine.Changes);
        }
        catch (Exception exception)
        {
            mine.Done.SetException(exception);
            throw;
        }
        finally
        {
            lock (gate)
            {
                if (reading.TryGetValue(repo, out var latest) &&
                    latest == mine)
                {
                    reading.Remove(repo);
                }
            }
        }
    }

    /// <summary>
    /// What a read of <paramref name="repo"/> found, which is fresh unless something changed in it
    /// while it was read. Null for one that isn't a repository git will take.
    /// </summary>
    public static void Store(string repo, GitState? state, RemoteSite? site, int changesBefore)
    {
        lock (gate)
        {
            if (state == null)
            {
                // What was learned of it goes with it: known no longer, no change to its
                // .gitignore is heard, so kept, a folder unignored meanwhile was taken for
                // ignored, and changes in it dropped, until Lode started again.
                Remove(repo);
                return;
            }

            if (!known.TryGetValue(repo, out var entry))
            {
                entry = new(changesBefore);
                known[repo] = entry;
                TakeOver(repo);
            }

            // Begun before it was known no longer, gone and back since: what it found is of what
            // was there then, and kept as of more changes than are counted afresh, it would be
            // taken for fresh once as many more had been.
            if (changesBefore > entry.Changes)
            {
                return;
            }

            entry.Read(state, site, changesBefore, Environment.TickCount64);
        }
    }

    // What Find in Files last listed of each repository git doesn't ignore, kept while nothing in
    // it has changed, as the watch hears, nor what it ignores: the entry and its counts as they
    // were when it was listed.
    static Dictionary<string, (GitScope Scope, Known Entry, int Changes, int Forgotten)> searchable = new(StringComparer.OrdinalIgnoreCase);

    // How many keep what Find in Files lists, as KeepSearchable has it: a strip open in a window,
    // or a folder's filter searching its subfolders.
    static int searchableKeepers;

    /// <summary>
    /// Keeps what Find in Files lists, as <see cref="Searchable"/> has it, till what this gives
    /// is disposed: while the strip is open in a window, or a folder's filter searches its
    /// subfolders, as a search starts again from there as what is looked for is typed. Once
    /// nothing keeps it, it is let go of: a path for every file of every repository searched,
    /// 30 MB of them for the code folder searched once, held for as long as Lode ran. A search
    /// running on meanwhile keeps nothing it lists after.
    /// </summary>
    public static IDisposable KeepSearchable()
    {
        lock (gate)
        {
            searchableKeepers++;
        }

        return new SearchableKeeper();
    }

    /// <summary>
    /// Whether anything keeps what Find in Files lists.
    /// </summary>
    internal static bool SearchableKept
    {
        get
        {
            lock (gate)
            {
                return searchableKeepers > 0;
            }
        }
    }

    sealed class SearchableKeeper : IDisposable
    {
        bool disposed;

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                searchableKeepers--;
                if (searchableKeepers == 0)
                {
                    searchable.Clear();
                }
            }
        }
    }

    /// <summary>
    /// What git doesn't ignore in <paramref name="repo"/>, for Find in Files: listed by
    /// <paramref name="list"/>, and kept, in the code folder, while <see cref="KeepSearchable"/>
    /// keeps it, until something changes in the repository, so searching it again, as what is
    /// looked for is typed say, doesn't start git every time. Anywhere else nothing hears its
    /// changes, so it is listed every time. Null when it couldn't be listed.
    /// </summary>
    public static GitScope? Searchable(string repo, Func<GitScope?> list)
    {
        // Listing starts git, so never under the gate, which the UI thread and the watch wait
        // on: held for it, several repositories listed at once took turns, and the window
        // waited on git with them.
        bool keep;
        lock (gate)
        {
            keep = searchableKeepers > 0 &&
                   Heard(repo);
            if (!keep)
            {
                searchable.Remove(repo);
            }
        }

        if (!keep)
        {
            return list();
        }

        // Counted from now on, if no view has read it yet.
        var changes = Changes(repo);
        Known? entry;
        int forgotten;
        lock (gate)
        {
            known.TryGetValue(repo, out entry);
        }

        if (entry == null)
        {
            return list();
        }

        lock (gate)
        {

            forgotten = entry.Forgotten;
            if (searchable.TryGetValue(repo, out var kept) &&
                kept.Entry == entry &&
                kept.Changes == changes &&
                kept.Forgotten == forgotten)
            {
                return kept.Scope;
            }
        }

        var scope = list();
        if (scope == null)
        {
            return null;
        }

        lock (gate)
        {
            // As of the changes heard by the time it was listed, not before: listing changes
            // .git\refs itself, which counts as a change, and kept as of before it, it would be
            // listed every time. One made to the files while it was listed may be missed, till
            // the next change, or Refresh. Nor kept once nothing keeps it, Find in Files closed
            // while it was listed.
            if (searchableKeepers > 0 &&
                known.TryGetValue(repo, out var now) &&
                now == entry &&
                entry.Forgotten == forgotten)
            {
                searchable[repo] = (scope, entry, entry.Changes, forgotten);
            }
        }

        return scope;
    }

    /// <summary>
    /// Lets go of what Find in Files listed, for it to be listed again: Refresh on its results.
    /// </summary>
    public static void ForgetSearchable()
    {
        lock (gate)
        {
            searchable.Clear();
        }
    }

    /// <summary>
    /// Makes the repositories stale, for Refresh, which reads them again whatever the watch says.
    /// </summary>
    public static void MarkStale(IEnumerable<string> repos)
    {
        lock (gate)
        {
            foreach (var repo in repos)
            {
                if (known.TryGetValue(repo, out var entry))
                {
                    entry.Ask();
                    Forget(entry);
                }
            }
        }
    }

    const string gitFolder = @"\.git\";

    /// <summary>
    /// Whether a change at <paramref name="path"/> is one git makes for itself, which no state
    /// shows, and so is no reason to read the repository again. Objects, which count only once a
    /// branch or the index names them, and that is a change of its own. The log of where each
    /// branch has been. A lock, taken to write the file it is beside. And what git's fsmonitor
    /// daemon makes and deletes for every status it answers, Lode's own among them: counted,
    /// each read of such a repository would be the reason for the next.
    /// </summary>
    internal static bool IsNoise(CharSpan path) =>
        InGit(path, out var inside) &&
        IsNoiseInGit(inside);

    static bool IsNoiseInGit(CharSpan inside) =>
        Locations.IsWithin(inside, "objects") ||
        Locations.IsWithin(inside, "logs") ||
        Locations.IsWithin(inside, "fsmonitor--daemon") ||
        inside.EndsWith(".lock", StringComparison.OrdinalIgnoreCase);

    // A .git folder told of as changed, not made, deleted or renamed: only its time, which moves
    // whenever something in it comes or goes, and that is told of on its own, the index or HEAD
    // written, or a lock taken and let go of for a read, which is noise. Counted, each read that
    // took a lock was the reason for the next. A worktree's or a submodule's .git is a file,
    // saying where its git folder is, and its changing is a change.
    static bool IsGitFoldersTime(string path, WatcherChangeTypes change) =>
        change == WatcherChangeTypes.Changed &&
        path.EndsWith(@"\.git", StringComparison.OrdinalIgnoreCase) &&
        Directory.Exists(path);

    // Whether the path is in a .git folder, and where in it. A worktree's and a submodule's own
    // are in the .git of the repository they are of.
    static bool InGit(CharSpan path, out CharSpan inside)
    {
        var at = path.IndexOf(gitFolder, StringComparison.OrdinalIgnoreCase);
        if (at < 0)
        {
            inside = default;
            return false;
        }

        inside = path[(at + gitFolder.Length)..];
        return true;
    }

    // On a background thread, for everything changed in the code folder, so as little as it can
    // be. Stale at once, so a view going to it reads it; the views showing it are told once its
    // changes stop.
    internal static void ChangedAt(string path, WatcherChangeTypes change = WatcherChangeTypes.Changed)
    {
        if (IsGitFoldersTime(path, change))
        {
            return;
        }

        lock (gate)
        {
            // Nothing is made for a change, not a string for each folder above it either: there
            // is one for everything a build writes.
            string? codeFolder = null;
            foreach (var folder in watchers.Keys)
            {
                if (Locations.IsWithin(path, folder))
                {
                    codeFolder = folder;
                    break;
                }
            }

            if (codeFolder == null)
            {
                return;
            }

            var inGit = InGit(path, out var inside);
            if (inGit &&
                IsNoiseInGit(inside))
            {
                return;
            }

            // The innermost repository it is in: one nested in another is its own. In a .git, it
            // may be in the git folder of a worktree or a submodule, which is then the one
            // changed, or be a branch or the config that worktrees share with what they are of.
            // Itself deleted or moved, what was read of it is let go of: see Gone.
            var now = Environment.TickCount64;
            var gone = change is WatcherChangeTypes.Deleted or WatcherChangeTypes.Renamed;
            if (inGit &&
                change != WatcherChangeTypes.Changed &&
                IsWorktreesOwn(inside))
            {
                MarkWorktreesOf(path.AsSpan(0, path.Length - inside.Length - 1), now);
            }

            var repos = known.GetAlternateLookup<CharSpan>();
            var gits = gitFolders.GetAlternateLookup<CharSpan>();
            var shared = sharing.GetAlternateLookup<CharSpan>();
            var looked = folders.GetAlternateLookup<CharSpan>();

            // In a folder git ignores, or one itself, a build's output say, it is no change to
            // the repository: nothing is stale, and nothing read. The folder it is in looked
            // at and not ignored, none above that is either, so they aren't asked after. What is
            // learned of a folder is the innermost repository known's, so none nested further in
            // is passed over: see TakeOver.
            var above = !inGit &&
                        folders.Count > 0;
            var folderLooked = false;
            if (above)
            {
                if (looked.TryGetValue(path, out var itself) &&
                    itself)
                {
                    return;
                }

                if (looked.TryGetValue(Path.GetDirectoryName(path.AsSpan()), out var folderIgnored))
                {
                    if (folderIgnored)
                    {
                        return;
                    }

                    folderLooked = true;
                    above = false;
                }
            }

            for (var current = path.AsSpan(); !current.IsEmpty && Locations.IsWithin(current, codeFolder); current = Path.GetDirectoryName(current))
            {
                if (inGit &&
                    gits.TryGetValue(current, out var own))
                {
                    // Its own objects and logs are as much noise as any.
                    if (IsNoiseInGit(Beneath(path, current)))
                    {
                        return;
                    }

                    if (ChangesWhatIsIgnored(Beneath(path, current)) &&
                        known.TryGetValue(own.Repo, out var its))
                    {
                        Forget(its);
                    }

                    Mark(own.Repo, inGit, ChangesHistory(Beneath(path, current)), now);
                    if (gone &&
                        current.Length == path.Length)
                    {
                        Gone(path);
                    }

                    // A worktree's index and HEAD are its own alone. A submodule's HEAD is also
                    // the commit the repository it is in has it at, so that is changed too.
                    if (own.Shares)
                    {
                        return;
                    }

                    continue;
                }

                if (inGit &&
                    shared.TryGetValue(current, out var worktrees) &&
                    IsShared(Beneath(path, current)))
                {
                    foreach (var worktree in worktrees)
                    {
                        Mark(worktree, inGit, ofHistory: true, now);
                    }
                }

                // Further down in a folder git ignores. A repository nested in such a folder is
                // found first, being further in.
                if (!repos.TryGetValue(current, out var repo, out var entry))
                {
                    if (above &&
                        looked.TryGetValue(current, out var ignored) &&
                        ignored)
                    {
                        return;
                    }

                    continue;
                }

                bool ofHistory;
                if (inGit)
                {
                    if (ChangesWhatIsIgnored(inside))
                    {
                        Forget(entry);
                    }

                    ofHistory = ChangesHistory(inside);
                }
                else
                {
                    LearnOf(path, repo, entry, folderLooked);
                    ofHistory = IsMailmap(path, repo);
                }

                Mark(repo, entry, inGit, ofHistory, now);
                if (gone &&
                    current.Length == path.Length)
                {
                    Gone(path);
                }

                // In its own .git, and not its index, it may have moved the commit it is at, which
                // a repository this one is in has it at.
                if (inGit &&
                    ofHistory &&
                    Locations.IsWithin(Beneath(path, current), ".git"))
                {
                    MarkEnclosing(current, codeFolder, now);
                }

                return;
            }

            // In no repository known, it may be a folder they are in.
            if (gone)
            {
                Gone(path);
            }
        }
    }

    // What was at path is gone, deleted or moved away, or another is moved there: each
    // repository known there, or in it, is known no longer, nor is each worktree or submodule
    // whose git folder was there, which git won't take now. Kept, what was read of each, its
    // changed files with it, stayed for as long as Lode ran, as did every worktree added and
    // removed. Its views are told first, as of any change, and one there again is read afresh.
    // What the in-process reader found of their files goes too. Under the gate.
    static void Gone(string path)
    {
        KnownContent.Gone(path);
        IndexFile.Gone(path);
        InProcessState.Gone(path);
        List<string>? repos = null;
        foreach (var repo in known.Keys)
        {
            if (Locations.IsWithin(repo, path))
            {
                (repos ??= []).Add(repo);
            }
        }

        foreach (var (repo, own) in ownGitFolders)
        {
            if (Locations.IsWithin(own.Git, path))
            {
                (repos ??= []).Add(repo);
            }
        }

        if (repos == null)
        {
            return;
        }

        foreach (var repo in repos)
        {
            Remove(repo);
        }
    }

    // All that is kept of a repository: what was read of it and learned of its folders, what
    // Find in Files listed of it, and where its git folder is, if not in it. Under the gate.
    static void Remove(string repo)
    {
        if (known.Remove(repo, out var entry))
        {
            Forget(entry);
        }

        searchable.Remove(repo);
        if (!ownGitFolders.Remove(repo, out var own))
        {
            return;
        }

        if (gitFolders.TryGetValue(own.Git, out var its) &&
            string.Equals(its.Repo, repo, StringComparison.OrdinalIgnoreCase))
        {
            gitFolders.Remove(own.Git);
        }

        if (!sharing.TryGetValue(own.Common, out var worktrees))
        {
            return;
        }

        worktrees.RemoveAll(_ => string.Equals(_, repo, StringComparison.OrdinalIgnoreCase));
        if (worktrees.Count == 0)
        {
            sharing.Remove(own.Common);
        }
    }

    // A change to the repository's files, counted as one. A .gitignore changes what is ignored.
    // The folder of anything else is looked at, unless it has been, so that if git ignores it
    // the next change in it isn't counted. Under the gate.
    static void LearnOf(string path, string repo, Known entry, bool folderLooked)
    {
        if (Path.GetFileName(path.AsSpan()).Equals(".gitignore", StringComparison.OrdinalIgnoreCase))
        {
            Forget(entry);
            return;
        }

        if (folderLooked)
        {
            return;
        }

        var folder = Path.GetDirectoryName(path.AsSpan());
        if (folder.Length <= repo.Length ||
            folders.GetAlternateLookup<CharSpan>().ContainsKey(folder))
        {
            return;
        }

        Learn(repo, folder.ToString());
    }

    // What of path is beneath folder, which it is in.
    static CharSpan Beneath(CharSpan path, CharSpan folder)
    {
        if (path.Length <= folder.Length)
        {
            return default;
        }

        return path[folder.Length..].TrimStart(Path.DirectorySeparatorChar);
    }

    // Whether inside, a path in a .git, is a worktree's own git folder itself, in its worktrees
    // folder: worktrees\feature, not what is in it. Made, deleted or renamed, it is a worktree
    // added, removed or moved, which every worktree of the repository counts.
    static bool IsWorktreesOwn(CharSpan inside)
    {
        const string worktrees = @"worktrees\";
        return inside.Length > worktrees.Length &&
               inside.StartsWith(worktrees, StringComparison.OrdinalIgnoreCase) &&
               inside[worktrees.Length..].IndexOf(Path.DirectorySeparatorChar) < 0;
    }

    // A worktree added to or removed from the repository whose .git is git, or moved: the
    // repository and every worktree of it known count one more or one fewer. Their history is
    // as it was. Under the gate.
    static void MarkWorktreesOf(CharSpan git, long now)
    {
        if (Path.GetDirectoryName(git) is { IsEmpty: false } main)
        {
            Mark(main.ToString(), inGit: true, ofHistory: false, now);
        }

        if (sharing.GetAlternateLookup<CharSpan>().TryGetValue(git, out var worktrees))
        {
            foreach (var worktree in worktrees)
            {
                Mark(worktree, inGit: true, ofHistory: false, now);
            }
        }
    }

    // A repository in another, nested, with a .git folder of its own, has had its HEAD or a branch
    // written, or something else in its .git that may move the commit it is at. The repository
    // it is in, the nearest known, has it at a commit where it is a submodule of it, cloned by an
    // older git or added as it was, so that one is changed too, as it is by a submodule whose git
    // folder is in its .git. Left unchanged, it went on showing the nested one as it had been
    // until something of its own changed. Its history is as it was. Whether it has the nested
    // one at a commit at all isn't known here, so one that doesn't, with a clone in a folder it
    // ignores say, is read again too, once for all that changes until they stop, as for any
    // change. Under the gate.
    static void MarkEnclosing(CharSpan nested, string codeFolder, long now)
    {
        var repos = known.GetAlternateLookup<CharSpan>();
        for (var current = Path.GetDirectoryName(nested); !current.IsEmpty && Locations.IsWithin(current, codeFolder); current = Path.GetDirectoryName(current))
        {
            if (repos.TryGetValue(current, out var repo, out var entry))
            {
                Mark(repo, entry, inGit: true, ofHistory: false, now);
                return;
            }
        }
    }

    // Whether what changed in a git folder is what its worktrees have of it too: the branches,
    // so what each is ahead of and behind, and the config. Not its index or HEAD, which each
    // has its own of.
    static bool IsShared(CharSpan inside) =>
        Locations.IsWithin(inside, "refs") ||
        inside.Equals("packed-refs", StringComparison.OrdinalIgnoreCase) ||
        inside.Equals("config", StringComparison.OrdinalIgnoreCase);

    // Whether a change in a repository's .git, at inside, may change its history, or what points
    // into it: anything but its index, which a file staged changes, and the git folders of its
    // worktrees and submodules, whose HEAD and index are theirs.
    static bool ChangesHistory(CharSpan inside) =>
        !inside.Equals("index", StringComparison.OrdinalIgnoreCase) &&
        !Locations.IsWithin(inside, "worktrees") &&
        !Locations.IsWithin(inside, "modules");

    // The .mailmap at the top of the repository, which History names authors by.
    static bool IsMailmap(string path, string repo) =>
        Path.GetFileName(path.AsSpan()).Equals(".mailmap", StringComparison.OrdinalIgnoreCase) &&
        Path.GetDirectoryName(path.AsSpan()).Equals(repo, StringComparison.OrdinalIgnoreCase);

    // Under the gate.
    static void Mark(string repo, bool inGit, bool ofHistory, long now)
    {
        if (known.TryGetValue(repo, out var entry))
        {
            Mark(repo, entry, inGit, ofHistory, now);
        }
    }

    // Under the gate.
    static void Mark(string repo, Known entry, bool inGit, bool ofHistory, long now)
    {
        entry.Changed(now, inGit, ofHistory);
        changing[repo] = entry;

        // Left as it is set when that is soon enough, as it nearly always is: it then finds
        // this one not yet due, and waits on.
        if (entry.Due < settlingAt)
        {
            SettleAt(entry.Due, now);
        }
    }

    // Under the gate.
    static void SettleAt(long due, long now)
    {
        settlingAt = due;
        settling ??= new(_ => Settled());
        settling.Change(Math.Max(due - now, 0), Timeout.Infinite);
    }

    // The timer's: tells of the repositories due, and waits for the next of the rest.
    static void Settled()
    {
        var stale = new List<string>();
        var historyStale = new List<string>();
        lock (gate)
        {
            var now = Environment.TickCount64;
            var next = long.MaxValue;
            foreach (var (repo, entry) in changing)
            {
                if (entry.Due > now)
                {
                    next = Math.Min(next, entry.Due);
                    continue;
                }

                if (entry.HistoryChanging)
                {
                    historyStale.Add(repo);
                }

                entry.Told();
                stale.Add(repo);
            }

            foreach (var repo in stale)
            {
                changing.Remove(repo);
            }

            settlingAt = long.MaxValue;
            if (next != long.MaxValue)
            {
                SettleAt(next, now);
            }
        }

        Raise(stale, historyStale);
    }

    // Too many changes at once in a code folder to keep track of, or its watch failed or was
    // let go of and is back: anything in it may have changed. Every repository in it is stale
    // at once, and the views are told as they are of any change, once it has settled: too many
    // changes come again and again while whatever is making them goes on, and each telling is a
    // read of all that are shown.
    // Every repository known, wherever it is, given no folder: what is kept of each turns on
    // something outside it that changed, the servers that are GitHub Enterprise say.
    internal static void AllChanged(string? folder)
    {
        lock (gate)
        {
            var now = Environment.TickCount64;
            var first = long.MaxValue;
            foreach (var (repo, entry) in known)
            {
                if (folder != null &&
                    !Locations.IsWithin(repo, folder))
                {
                    continue;
                }

                entry.AnyChanged(now);
                Forget(entry);
                changing[repo] = entry;
                first = Math.Min(first, entry.Due);
            }

            if (first < settlingAt)
            {
                SettleAt(first, now);
            }
        }
    }

    // The repositories in a code folder are to be read whatever has been seen of them: its
    // watch is new, back, or gone. Under the gate.
    static void MarkStaleIn(string folder)
    {
        foreach (var (repo, entry) in known)
        {
            if (!Locations.IsWithin(repo, folder))
            {
                continue;
            }

            entry.Ask();
            Forget(entry);
        }
    }

    static void Raise(List<string> stale, List<string> historyStale)
    {
        if (stale.Count == 0)
        {
            return;
        }

        Stale?.Invoke(stale);
        if (historyStale.Count > 0)
        {
            HistoryStale?.Invoke(historyStale);
        }
    }

    /// <summary>
    /// Whether anything is kept of <paramref name="repo"/>: what was read of it, or where its git
    /// folder is, or that it shares that folder's branches. For tests.
    /// </summary>
    internal static bool Keeps(string repo)
    {
        lock (gate)
        {
            return known.ContainsKey(repo) ||
                   ownGitFolders.ContainsKey(repo) ||
                   gitFolders.Values.Any(_ => string.Equals(_.Repo, repo, StringComparison.OrdinalIgnoreCase)) ||
                   sharing.Values.Any(_ => _.Contains(repo, StringComparer.OrdinalIgnoreCase));
        }
    }

    /// <summary>
    /// Forgets every repository and stops watching, for tests.
    /// </summary>
    internal static void Reset()
    {
        lock (gate)
        {
            known.Clear();
            gitFolders.Clear();
            sharing.Clear();
            ownGitFolders.Clear();
            reading.Clear();
            folders.Clear();
            toLearn.Clear();
            changing.Clear();
            foreach (var watcher in watchers.Values)
            {
                watcher?.Dispose();
            }

            watchers.Clear();
        }
    }
}
