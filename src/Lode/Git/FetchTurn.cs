/// <summary>
/// A repository's turn to fetch, which Pull, Fetch and the background fetch each take for as
/// long as theirs runs, a repository and its worktrees having one between them. Two fetches
/// at once race to write the refs they share and FETCH_HEAD: a Pull begun as a background fetch
/// was still going failed with "cannot lock ref 'refs/remotes/origin/main'", or found what it
/// was to merge in FETCH_HEAD twice, and refused to rebase onto, or fast-forward to, "multiple
/// branches". The background fetch looks at what the Actions panel has running only as it
/// ticks, and nothing looked the other way.
/// </summary>
static class FetchTurn
{
    static ConcurrentDictionary<string, SemaphoreSlim> turns = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Waits for the repository's turn, and holds it until disposed. Cancelled as it waits, it
    /// holds nothing, and what follows, a git run given the same token, ends as cancelled.
    /// </summary>
    internal static Held Take(string repo, Cancel cancel)
    {
        var turn = turns.GetOrAdd(CodeCommands.SharedDirectory(repo) ?? repo, _ => new(1, 1));
        try
        {
            turn.Wait(cancel);
        }
        catch (OperationCanceledException)
        {
            return new(null);
        }

        return new(turn);
    }

    internal sealed class Held(SemaphoreSlim? turn) : IDisposable
    {
        public void Dispose() =>
            turn?.Release();
    }
}
