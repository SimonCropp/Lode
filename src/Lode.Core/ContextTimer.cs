/// <summary>
/// A timer that ticks on the thread it was started on, through that thread's synchronization
/// context, as a head's own timer does, with no toolkit named: so what is used only on the UI
/// thread can keep time in Core. Started on a thread with no context, where nothing pumps, it
/// never ticks, as a head's own wouldn't there either.
/// </summary>
sealed class ContextTimer : IDisposable
{
    Timer timer;
    TimeSpan interval;
    SynchronizationContext? context;

    // Read and written on the thread it is started on, but for the pool's look before it posts.
    volatile bool running;

    public ContextTimer(TimeSpan interval)
    {
        this.interval = interval;
        timer = new(_ => Elapsed(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Raised each interval while it runs, on the thread it was started on.
    /// </summary>
    public event Action? Tick;

    /// <summary>
    /// Starts it ticking, an interval from now. Nothing where it already is.
    /// </summary>
    public void Start()
    {
        if (running)
        {
            return;
        }

        context = SynchronizationContext.Current;
        running = true;
        timer.Change(interval, interval);
    }

    public void Stop()
    {
        running = false;
        timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    // On the pool. A context whose thread has gone, a window's closed with its thread, refuses
    // what is posted to it, and nothing is there to tick for.
    void Elapsed()
    {
        if (!running ||
            context is not { } target)
        {
            return;
        }

        try
        {
            target.Post(_ => Raise(), null);
        }
        catch (Exception)
        {
            Stop();
        }
    }

    // Stopped between the interval ending and its turn here, it doesn't tick.
    void Raise()
    {
        if (running)
        {
            Tick?.Invoke();
        }
    }

    public void Dispose() =>
        timer.Dispose();
}
