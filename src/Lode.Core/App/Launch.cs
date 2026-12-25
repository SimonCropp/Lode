/// <summary>
/// What a launch can settle without a window of its own, which the launcher asks before it
/// starts a head, and a head started by itself, a build's say, asks again.
/// </summary>
static class Launch
{
    // Whether the launch was only folders and files to open, and the copy running took them.
    // Anything else, a link on Windows, which may ask, or a switch, which reports, is for a
    // launch with its windows set up, as is one that finds no copy running, or can't reach it.
    // On a Mac a link is handed over with the folders: the Lode running is the one that asks.
    public static bool HandedOff(CommandLine commandLine)
    {
        if (commandLine.Kind != CommandKind.Open ||
            commandLine.ForExplorer.Count > 0)
        {
            return false;
        }

        if (commandLine.Links.Count > 0 &&
            OperatingSystem.IsWindows())
        {
            return false;
        }

        using var instance = new SingleInstance();
        return !instance.IsFirst &&
               instance.TryHandOff([.. commandLine.FullPaths(), .. commandLine.Links]);
    }

    // A launch while Lode updates, run from the store the update is replacing, is started again
    // once the update is done, with the Lode it starts running to take its folders, and goes at
    // once: running, it would hold the store open. A switch, which reports, runs as it is. Should
    // the shell that waits not start, the launch carries on as it would have.
    /// <param name="update">The update of this copy, or null for a build's output, which none
    /// replaces.</param>
    /// <param name="instance">The name of the running Lode's mutex, which this launch would hand
    /// its folders to.</param>
    [SupportedOSPlatform("windows")]
    internal static bool PutOffForUpdate(CommandLine commandLine, string[] arguments, ToolUpdate? update, string instance)
    {
        if (commandLine.Kind != CommandKind.Open ||
            update == null ||
            !update.IsRunning())
        {
            return false;
        }

        try
        {
            update.Defer(arguments, Environment.CurrentDirectory, instance);
            return true;
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    InvalidOperationException)
        {
            return false;
        }
    }
}
