/// <summary>
/// A full collection once the server has had no call running for <see cref="Quiet"/>, compacting
/// and giving what it frees back to Windows, as GC.Collect's Aggressive mode does for a process
/// going idle. A call reads every repository in the code folder, allocating tens of MB, and the
/// server then waits for the next, for minutes or the whole session: nothing allocated while it
/// waits would start a collection, so the garbage, and the memory the collector keeps for more
/// like it, stayed: 70 to 80 MB of the server's own after list_repositories, where it starts at
/// 14, and 23 once collected.
/// Not straight after each call, as an assistant often makes several in a row, each reading the
/// code folder again; nor while one runs, as list_stale_branches can take 15 seconds.
/// </summary>
sealed class IdleCollection : IDisposable
{
    public static TimeSpan Quiet { get; } = TimeSpan.FromSeconds(5);

    Action collect;
    ITimer timer;
    Lock gate = new();
    int running;

    public IdleCollection(TimeProvider time, Action? collect = null)
    {
        this.collect = collect ?? Collect;
        timer = time.CreateTimer(_ => Elapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// A call has begun: no collection until it, and any other running, is done.
    /// </summary>
    public void Started()
    {
        lock (gate)
        {
            running++;
            timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// A call is done: the last of those running has the collection made once
    /// <see cref="Quiet"/> has passed with none begun.
    /// </summary>
    public void Finished()
    {
        lock (gate)
        {
            running--;
            if (running == 0)
            {
                timer.Change(Quiet, Timeout.InfiniteTimeSpan);
            }
        }
    }

    // Not where a call began just as the time was up, which has the next wait start once it,
    // and any other running, is done.
    void Elapsed()
    {
        lock (gate)
        {
            if (running > 0)
            {
                return;
            }
        }

        collect();
    }

    static void Collect() =>
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);

    public void Dispose() =>
        timer.Dispose();
}
