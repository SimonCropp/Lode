/// <summary>
/// How the window's model reads a folder without the window waiting on the disc: the read is run
/// off the main thread, and what it found is handed back on it, where the model is changed. A
/// test runs both where it stands, so a folder is listed by the time the call returns.
/// </summary>
sealed class Work(Action<Action> offMain, Action<Action> onMain)
{
    public static Work Inline { get; } = new(static _ => _(), static _ => _());

    public void Run<T>(Func<T> read, Action<T> done) =>
        offMain(() =>
        {
            var result = read();
            onMain(() => done(result));
        });

    public void OnMain(Action action) =>
        onMain(action);
}
