/// <summary>
/// Fetches the repositories open in tabs every so often, in the background, as GitHub Desktop
/// does about hourly, so how far ahead and behind origin each branch is, which the status bar
/// and the Git column count as of the last fetch, stays close to what origin has. Quietly:
/// nothing in the Actions panel, no dialog when it fails, and never a prompt, git's own or a
/// credential helper's, for nobody asked for it, and nobody may be there to answer. A
/// repository is fetched once <see cref="Settings.FetchMinutes"/> have passed since it was last
/// fetched, by anything, as git's FETCH_HEAD says, or last tried here; never two at once, a
/// repository and its worktree being one, nor while the Actions panel runs anything on it, nor
/// as a Pull or Fetch begun since fetches it, each waiting its turn: see <see cref="FetchTurn"/>.
/// Only in the code folder, as all of Lode's git is.
/// </summary>
sealed class BackgroundFetch : IDisposable
{
    Settings settings;
    Func<IReadOnlyList<string>> openFolders;
    TimeProvider time;
    Func<IReadOnlyList<string>> busy;
    Action<IReadOnlyList<string>> fetched;
    Func<string, Cancel, CodeCommands.RepoResult> fetch;
    TimeSpan longest;

    /// <summary>
    /// The longest a background fetch goes on before it is stopped, the wait for its turn
    /// included: one on a connection that stalled, which git can wait on for ever, kept the
    /// repository from being fetched again for as long as it hung, as did one waiting on a turn
    /// never let go of. Long enough for any fetch getting somewhere, and the user's own Fetch
    /// and Pull wait for none this long: see <see cref="FetchTurn.Patience"/>. As long as any
    /// fetch nobody asked for goes on: see <see cref="FetchTurn.Longest"/>.
    /// </summary>
    internal static readonly TimeSpan Longest = FetchTurn.Longest;

    // Whether it is time is looked at every minute: the interval is counted from each
    // repository's own last fetch, not from Lode starting. On the thread it is started on, as a
    // head's own timer ticks, whichever head it is.
    ContextTimer timer = new(TimeSpan.FromMinutes(1));

    Lock gate = new();

    // Those being fetched, by the git directory they share with their worktrees, and when each
    // was last tried, so one that fails, offline say, waits the interval before it is tried again.
    HashSet<string> fetching = new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string, DateTimeOffset> tried = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// For the running app, whichever head it is: the repositories the folders the head has
    /// showing are in, fetched as <see cref="CodeCommands.FetchQuietly"/> does, skipping those
    /// an action in the Actions panel is running on. What is showing is the head's to say, in
    /// <paramref name="openFolders"/>, and each fetched is the head's to read again, in
    /// <paramref name="fetched"/>.
    /// </summary>
    public BackgroundFetch(Settings settings, Func<IReadOnlyList<string>> openFolders, Action<IReadOnlyList<string>> fetched) :
        this(settings, openFolders, TimeProvider.System, RunningFolders, fetched, CodeCommands.FetchQuietly)
    {
    }

    /// <param name="openFolders">The folders open, each standing for the repository it is in,
    /// asked on the UI thread.</param>
    /// <param name="busy">The folders Lode's own actions are running on, asked on the UI thread.</param>
    /// <param name="fetched">Each repository fetched, given on the thread that ticked once its
    /// fetch has ended, whether or not it went well.</param>
    /// <param name="fetch">Fetches a repository, on a thread of its own, stopped as its
    /// cancellation says, once it has gone on <paramref name="longest"/>.</param>
    /// <param name="longest">How long a fetch goes on, from when it begins to wait its turn,
    /// before it is stopped: <see cref="Longest"/> unless a test says.</param>
    internal BackgroundFetch(
        Settings settings,
        Func<IReadOnlyList<string>> openFolders,
        TimeProvider time,
        Func<IReadOnlyList<string>> busy,
        Action<IReadOnlyList<string>> fetched,
        Func<string, Cancel, CodeCommands.RepoResult> fetch,
        TimeSpan? longest = null)
    {
        this.settings = settings;
        this.openFolders = openFolders;
        this.time = time;
        this.busy = busy;
        this.fetched = fetched;
        this.fetch = fetch;
        this.longest = longest ?? Longest;
        timer.Tick += () => _ = Tick();
    }

    /// <summary>
    /// Starts looking every minute for repositories due to be fetched. On the UI thread.
    /// </summary>
    public void Start() =>
        timer.Start();

    /// <summary>
    /// How long a repository goes between fetches: <see cref="Settings.FetchMinutes"/>, no less
    /// than five minutes, nor more than a day, as Options has it.
    /// </summary>
    internal static TimeSpan Interval(Settings settings) =>
        TimeSpan.FromMinutes(Math.Clamp(settings.FetchMinutes, MinimumMinutes, MaximumMinutes));

    internal const int MinimumMinutes = 5;
    internal const int MaximumMinutes = 1440;

    /// <summary>
    /// Fetches each repository open that is due, unless it is off, or there is no code folder:
    /// what is open, and what Lode is running on, are asked here, on the UI thread, and the rest,
    /// which goes to the disk, is done on others. Completes once those it started have ended.
    /// </summary>
    internal Task Tick()
    {
        if (!settings.FetchInBackground ||
            settings.CodeDirectory is not { } codeFolder)
        {
            return Task.CompletedTask;
        }

        var folders = openFolders();
        if (folders.Count == 0)
        {
            return Task.CompletedTask;
        }

        var running = busy();
        var now = time.GetUtcNow();
        var interval = Interval(settings);
        var context = SynchronizationContext.Current;
        return Task.Run(() => FetchDue(folders, codeFolder, running, now, interval, context));
    }

    void FetchDue(IReadOnlyList<string> folders, string codeFolder, IReadOnlyList<string> running, DateTimeOffset now, TimeSpan interval, SynchronizationContext? context)
    {
        // Read before the turn is taken, as reading them goes to the disk.
        var runningShared = running
            .Select(CodeCommands.SharedDirectory)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var candidates = folders
            .Where(_ => !Locations.IsThisPC(_) &&
                        Locations.IsWithin(_, codeFolder))
            .Select(_ => CodeCommands.RepoContaining(_, codeFolder))
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(_ => !running.Any(folder => Overlap(_, folder)))
            .Select(_ => (Repo: _, Shared: CodeCommands.SharedDirectory(_) ?? _, Fetched: LastFetched(_)))
            .Where(_ => !runningShared.Contains(_.Shared))
            .ToList();

        var due = new List<(string Repo, string Shared)>();
        lock (gate)
        {
            foreach (var (repo, shared, lastFetched) in candidates)
            {
                if (fetching.Contains(shared))
                {
                    continue;
                }

                var last = lastFetched;
                if (tried.TryGetValue(shared, out var lastTried) &&
                    (last == null || lastTried > last))
                {
                    last = lastTried;
                }

                if (last != null &&
                    now - last < interval)
                {
                    continue;
                }

                fetching.Add(shared);
                tried[shared] = now;
                due.Add((repo, shared));
            }
        }

        if (due.Count == 0)
        {
            return;
        }

        CodeCommands.InParallel(
            due,
            _ =>
            {
                try
                {
                    // Counted from before it waits its turn: whatever has the turn may never
                    // let go of it, a fetch of the status bar's branches that stalled say, and
                    // the wait, with no end of its own, held this for as long, the repository
                    // fetched in the background no more.
                    using var tooLong = new CancelSource(longest);

                    // A Pull or Fetch begun since the tick asked what was running has its turn
                    // first: see FetchTurn. Not got in time, nothing is fetched beside whatever
                    // has it, and the repository is tried again once due.
                    using var turn = FetchTurn.Take(_.Repo, tooLong.Token, Timeout.InfiniteTimeSpan);
                    if (!turn.Has)
                    {
                        return new CodeCommands.RepoResult(_.Repo, false, "Another fetch of it was still going.");
                    }

                    return fetch(_.Repo, tooLong.Token);
                }
                finally
                {
                    Ended(_.Repo, _.Shared, context);
                }
            });
    }

    // A repository's fetch ended, gone well or not: it can be fetched again once due, and is read
    // again. Each as its own fetch ends, rather than all once the last has: one that hung held
    // the rest, which were neither fetched again nor read again for as long as it hung.
    void Ended(string repo, string shared, SynchronizationContext? context)
    {
        lock (gate)
        {
            fetching.Remove(shared);
        }

        if (context == null)
        {
            fetched([repo]);
            return;
        }

        context.Post(_ => fetched([repo]), null);
    }

    // A folder an action runs on that is the repository, in it, or holds it.
    static bool Overlap(string repo, string folder) =>
        Locations.IsWithin(repo, folder) ||
        Locations.IsWithin(folder, repo);

    /// <summary>
    /// When the repository was last fetched, by Lode or git anywhere else, a terminal's fetch or
    /// pull say, as GitHub Desktop tells it: when git last wrote FETCH_HEAD, which every fetch
    /// does, in the worktree's own git directory or the one it shares. Null where it never has
    /// been, or that can't be read.
    /// </summary>
    internal static DateTimeOffset? LastFetched(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return null;
            }

            DateTimeOffset? last = null;
            foreach (var directory in new[] {git, CodeCommands.CommonDirectory(git)})
            {
                var head = new FileInfo(Path.Combine(directory, "FETCH_HEAD"));
                if (!head.Exists)
                {
                    continue;
                }

                DateTimeOffset written = head.LastWriteTimeUtc;
                if (last == null ||
                    written > last)
                {
                    last = written;
                }
            }

            return last;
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
    /// What the Actions panel has running, as each folder it acts on.
    /// </summary>
    internal static List<string> RunningFolders() =>
        ActionLog.Entries
            .Where(_ => _.State == ActionLog.State.Running)
            .SelectMany(_ => _.Folders)
            .ToList();

    public void Dispose() =>
        timer.Dispose();
}
