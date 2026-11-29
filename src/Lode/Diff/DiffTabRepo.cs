/// <summary>
/// Reads the state of the repository the Diff tab's diff is of, while that tab shows: no folder's
/// tab is showing then, and one that isn't reads nothing, so a push, a commit or a fetch would
/// leave what the panes and the status bar say of the repository as it was before.
/// </summary>
sealed class DiffTabRepo : IDisposable
{
    Action<string, GitState?, RemoteSite?> show;
    CancelSource cancel = new();
    string? repo;
    bool reading;
    bool readAgain;
    bool disposed;

    /// <param name="show">Shows the state of a repository, and the site its origin is on, null
    /// where they couldn't be read.</param>
    public DiffTabRepo(Action<string, GitState?, RemoteSite?> show) =>
        this.show = show;

    /// <summary>
    /// The reading of the state under way. Completes once it is shown.
    /// </summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The repository of the diff showing in the Diff tab, or null while that tab isn't showing,
    /// or nobody can see the window, when nothing is read. Read as it starts to show.
    /// </summary>
    public void Follow(string? repo)
    {
        if (ChangesPane.SameRepo(this.repo, repo))
        {
            return;
        }

        this.repo = repo;
        Read();
    }

    /// <summary>
    /// Shows what was last read of the repository, by this or by a folder's tab, and reads it
    /// again if that is no longer known to be so.
    /// </summary>
    public void Read()
    {
        if (repo is not { } current)
        {
            return;
        }

        if (GitCache.TryGet(current, out var state, out var site, out var fresh))
        {
            show(current, state, site);
            if (fresh)
            {
                return;
            }
        }
        else
        {
            show(current, null, null);
        }

        if (reading)
        {
            readAgain = true;
            return;
        }

        reading = true;
        Reading = ReadState(current);
    }

    // Kept for the folders' tabs even where the Diff tab has gone meanwhile, but shown only
    // while it is on the repository still. However it ends, failed too, it is no longer under
    // way, and what was asked for meanwhile is read.
    async Task ReadState(string asked)
    {
        var token = cancel.Token;
        var reader = FolderView.ReadGit;
        try
        {
            var found = await Task.Run(
                () => GitCache.Read(asked, token, () => (reader(asked, token), RemoteSite.OfRepo(asked))),
                token);

            // Let go of, the read may have stopped short, which is nothing to keep.
            if (token.IsCancellationRequested)
            {
                return;
            }

            GitCache.Store(asked, found.State, found.Site, found.Changes);
            if (ChangesPane.SameRepo(repo, asked))
            {
                show(asked, found.State, found.Site);
            }
        }
        catch (OperationCanceledException)
        {
            // Let go of before it started: the window closed.
        }
        finally
        {
            reading = false;
            if (readAgain)
            {
                readAgain = false;
                Read();
            }
        }
    }

    // A window can be disposed more than once.
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        repo = null;
        cancel.Cancel();
        cancel.Dispose();
    }
}
