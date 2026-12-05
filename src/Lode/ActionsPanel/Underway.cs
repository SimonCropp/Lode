/// <summary>
/// The commands clicked that are still underway, each with the folders it acts on: from the
/// click, through what is read and asked before it starts, till its entry in the Actions panel
/// has ended, or nothing was picked. Clicked again meanwhile, a button clicked twice quickly say,
/// the same command for the same folders does nothing, rather than asking again, or running git a
/// second time as the first runs, which fails. Used only on the UI thread.
/// </summary>
static class Underway
{
    static List<(string Command, IReadOnlyList<string> Folders)> started = [];

    /// <summary>
    /// Starts <paramref name="command"/>, the action's id say, for <paramref name="folders"/>, as
    /// <paramref name="start"/> does, its task ending as the command has, unless it is underway
    /// for them already.
    /// </summary>
    public static async void Start(string command, IReadOnlyList<string> folders, Func<Task> start)
    {
        if (IsUnderway(command, folders))
        {
            return;
        }

        var underway = (command, folders);
        started.Add(underway);
        try
        {
            await start();
        }
        finally
        {
            started.Remove(underway);
        }
    }

    // The same folders, in the same order, as a click again has them.
    static bool IsUnderway(string command, IReadOnlyList<string> folders) =>
        started.Any(_ => _.Command == command &&
                         _.Folders.Count == folders.Count &&
                         _.Folders.Zip(folders).All(pair => Locations.Same(pair.First, pair.Second)));
}
