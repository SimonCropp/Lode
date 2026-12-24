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
    /// How long a fetch the user asked for waits its turn before it goes ahead without it. The
    /// background fetch has no end of its own, and one stalled, on a connection that dropped as
    /// the machine slept say, would otherwise hold every Pull of the repository after it,
    /// each waiting with nothing said, for as long as it hung.
    /// </summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Waits for the repository's turn, and holds it until disposed. Cancelled as it waits, it
    /// holds nothing, and what follows, a git run given the same token, ends as cancelled. Nor
    /// does it hold anything having waited <paramref name="patience"/>, <see cref="Patience"/>
    /// unless given, and what follows runs beside whatever has the turn, as it did before there
    /// were turns.
    /// </summary>
    internal static Held Take(string repo, Cancel cancel, TimeSpan? patience = null)
    {
        var turn = turns.GetOrAdd(CodeCommands.SharedDirectory(repo) ?? repo, _ => new(1, 1));
        try
        {
            if (!turn.Wait(patience ?? Patience, cancel))
            {
                return new(null);
            }
        }
        catch (OperationCanceledException)
        {
            return new(null);
        }

        return new(turn);
    }

    internal sealed class Held(SemaphoreSlim? turn) : IDisposable
    {
        /// <summary>
        /// Whether the turn was got, rather than given up on.
        /// </summary>
        public bool Has => turn != null;

        public void Dispose() =>
            turn?.Release();
    }
}
