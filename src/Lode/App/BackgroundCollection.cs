/// <summary>
/// A full collection once Lode has been behind other apps' windows for <see cref="After"/>,
/// compacting and giving what it frees back to Windows, and again each <see cref="After"/> it
/// stays there that <see cref="Enough"/> has been allocated since the last. Reading a
/// repository leaves memory the collector keeps for more like it, and once the reading is done
/// nothing allocates enough to start a collection, so it stays for as long as Lode is left: a
/// window on aspnetcore, 17,846 files, settled at 35 MB, and was 20 once collected; on the code
/// folder, 60 repositories, 40 MB and 23. Not while Lode is in front, where it soon reads again,
/// and the collection's pause, some 20 ms, could be felt. A window gone to the tray has one
/// sooner: see <see cref="MainForm.ReleaseMemory"/>.
/// </summary>
sealed class BackgroundCollection : IDisposable
{
    public static TimeSpan After { get; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How much is to have been allocated since the last full collection for another: as much as
    /// reading a repository of 10,000 files again does, sdk's 12,178 allocating 9 MB, while
    /// Lode's own 589 allocate 0.2.
    /// </summary>
    public const long Enough = 8 * 1024 * 1024;

    // GC.GetTotalAllocatedBytes as of the last full collection, made here or by the tray.
    static long allocatedAtLast;

    Func<long> allocatedSince;
    Action collect;
    ITimer timer;
    Lock gate = new();
    bool behind;

    public BackgroundCollection(TimeProvider time, Func<long>? allocatedSince = null, Action? collect = null)
    {
        this.allocatedSince = allocatedSince ?? AllocatedSinceLast;
        this.collect = collect ?? Collect;
        timer = time.CreateTimer(_ => Elapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Lode has come to the front, or gone behind another app's window, as Windows tells each of
    /// its windows: the wait starts with the first told, and ends once Lode is back.
    /// </summary>
    public void Activated(bool front)
    {
        lock (gate)
        {
            if (front)
            {
                behind = false;
                timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                return;
            }

            if (behind)
            {
                return;
            }

            behind = true;
            timer.Change(After, After);
        }
    }

    // Not where Lode came back just as the time was up.
    void Elapsed()
    {
        lock (gate)
        {
            if (!behind)
            {
                return;
            }
        }

        if (allocatedSince() < Enough)
        {
            return;
        }

        collect();
    }

    /// <summary>
    /// A full collection, compacting and giving what it frees back to Windows, as GC.Collect's
    /// Aggressive mode does for a process going idle.
    /// </summary>
    public static void Collect()
    {
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        Volatile.Write(ref allocatedAtLast, GC.GetTotalAllocatedBytes());
    }

    static long AllocatedSinceLast() =>
        GC.GetTotalAllocatedBytes() - Volatile.Read(ref allocatedAtLast);

    public void Dispose() =>
        timer.Dispose();
}
