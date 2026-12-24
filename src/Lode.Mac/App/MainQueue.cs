/// <summary>
/// What other threads have for the main thread to do, run by the loop the window is drawn from,
/// a turn at a time. It is the main thread's synchronization context, so an await started there
/// comes back there, and Core's own code, which posts to whichever context it was started on,
/// reaches the window's thread without knowing whose loop it is.
/// </summary>
sealed class MainQueue : SynchronizationContext
{
    ConcurrentQueue<(SendOrPostCallback Callback, object? State)> posted = new();
    int thread = Environment.CurrentManagedThreadId;

    public override void Post(SendOrPostCallback callback, object? state) =>
        posted.Enqueue((callback, state));

    public void Post(Action action) =>
        Post(static state => ((Action) state!)(), action);

    // Run where it stands on the main thread, where waiting for the loop would wait for itself.
    public override void Send(SendOrPostCallback callback, object? state)
    {
        if (Environment.CurrentManagedThreadId == thread)
        {
            callback(state);
            return;
        }

        using var done = new ManualResetEventSlim();
        Post(
            _ =>
            {
                try
                {
                    callback(state);
                }
                finally
                {
                    done.Set();
                }
            },
            null);
        done.Wait();
    }

    public override SynchronizationContext CreateCopy() =>
        this;

    /// <summary>
    /// Runs what has been posted. No more than was waiting when it was called, so work that
    /// posts more work leaves the loop its turn to draw.
    /// </summary>
    public void Drain()
    {
        for (var waiting = posted.Count; waiting > 0 && posted.TryDequeue(out var work); waiting--)
        {
            work.Callback(work.State);
        }
    }
}
