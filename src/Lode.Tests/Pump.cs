/// <summary>
/// Tests have no message loop. This stands in for one while waiting on the app's background
/// work: it dispatches window messages (timers, posted callbacks) and yields so awaited
/// continuations can run.
/// </summary>
static partial class Pump
{
    // As often as Windows' timer ticks, which is every millisecond once asked to, for as long as
    // the process runs. Otherwise it ticks 64 times a second, and a wait of 15 ms, which takes
    // two, was most of what most waits took.
    const int poll = 1;

    static Pump() =>
        timeBeginPeriod(poll);

    [LibraryImport("winmm.dll")]
    private static partial int timeBeginPeriod(int milliseconds);

    public static async Task Until(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string description = "")
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Timed out waiting for: {description}");
            }

            Application.DoEvents();
            await Task.Delay(poll);
        }

        Application.DoEvents();
    }

    /// <summary>
    /// Dispatches messages for a while, for checking that something has not happened by the
    /// time it would have.
    /// </summary>
    public static async Task For(TimeSpan duration)
    {
        var end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            Application.DoEvents();
            await Task.Delay(poll);
        }

        Application.DoEvents();
    }

    /// <summary>
    /// Until no Shift, Ctrl or Alt reads as held, before a key is sent that WinForms adds them to.
    /// The test thread can read the real keyboard's: a key held in another window while the tests
    /// run would otherwise go with it, Escape becoming Ctrl+Escape.
    /// </summary>
    public static Task NoModifiersHeld() =>
        Until(() => Control.ModifierKeys == Keys.None);

    /// <summary>
    /// Until the tree shows every folder it was reading: those it expanded, or went through to
    /// select one.
    /// </summary>
    public static async Task Loaded(FolderTree tree)
    {
        await Until(() => tree.Loading.IsCompleted);
        await tree.Loading;
    }

    /// <summary>
    /// Until the list shows the folder, and all that a search of its subfolders found.
    /// </summary>
    public static async Task Loaded(FolderView view)
    {
        await Until(() => view.Loading.IsCompleted && view.Searching.IsCompleted);

        // Surfaces a failed load as the failure, rather than as an oddly empty list later.
        await view.Loading;
        await view.Searching;
    }
}
