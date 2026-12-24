/// <summary>
/// How the window's model reads a folder without the window waiting on the disc: the read is run
/// off the main thread, and what it found is handed back on it, where the model is changed. A
/// test runs both where it stands, so a folder is listed by the time the call returns.
/// </summary>
sealed class Work(Action<Action> offMain, Action<Action> onMain)
{
    public static Work Inline { get; } = new(static _ => _(), static _ => _());

    /// <param name="ended">
    /// Called on the main thread once the read is over, after <paramref name="done"/>, and
    /// where the read threw, which done is never called for: what waits for a read to be over
    /// before it starts another would otherwise wait for good.
    /// </param>
    public void Run<T>(Func<T> read, Action<T> done, Action ended) =>
        offMain(() =>
        {
            try
            {
                var result = read();
                onMain(() => done(result));
            }
            finally
            {
                onMain(ended);
            }
        });

    public void OnMain(Action action) =>
        onMain(action);
}
