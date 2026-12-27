/// <summary>
/// Starting Lode through the app it has made of itself on a Mac (<see cref="AppBundle"/>), so
/// that however it is started, by lode in a terminal or from the Dock, the Lode running is the
/// app's: the one macOS hands folders and links to, and shows in the Dock under its icon.
/// </summary>
static class AppStart
{
    /// <summary>
    /// How long a shell waits for Lode to exit before going on anyway, as an update's does.
    /// </summary>
    const int waitSeconds = 30;

    /// <summary>
    /// Starts the app in place of the head, where Lode has made one, first making it a copy of
    /// this head where it is one of another, the tool having been updated since. False where
    /// there is no app, or it could not be made current or started: the head is then started as
    /// it would have been.
    /// </summary>
    public static bool ThroughApp(string headProgram, CommandLine commandLine)
    {
        IEnumerable<string> schemes = [];
        if (Settings.ReadQuietly(Settings.DefaultPath) is { } settings)
        {
            schemes = settings.LinksTaken.Keys;
        }

        return ThroughApp(
            AppBundle.ForUser(),
            headProgram,
            commandLine,
            schemes,
            MacToolUpdate.ShimFor(AppContext.BaseDirectory),
            Started);
    }

    internal static bool ThroughApp(
        AppBundle bundle,
        string headProgram,
        CommandLine commandLine,
        IEnumerable<string> schemes,
        string? shim,
        Func<ProcessStartInfo, bool> start)
    {
        if (!bundle.IsLodes ||
            Path.GetDirectoryName(headProgram) is not { } head)
        {
            return false;
        }

        if (bundle.Refresh(head, AppBundle.Setup.ForThisProcess(schemes, shim)) != null)
        {
            return false;
        }

        // Full paths: the app is started in no folder of this launch's, which a relative one
        // is from.
        return start(Open(bundle.Location, [.. commandLine.FullPaths(), .. commandLine.Links]));
    }

    /// <summary>
    /// macOS's open, for the app, with what it is to open as the arguments of its program. A
    /// new one of it, -n: this is come to with no Lode to hand anything to, and open would
    /// otherwise only bring forward one still on its way out, as the Lode that started this to
    /// take its place is.
    /// </summary>
    internal static ProcessStartInfo Open(string bundle, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo("/usr/bin/open")
        {
            UseShellExecute = false,
            ArgumentList =
            {
                "-n",
                "-a",
                bundle
            }
        };
        if (arguments.Count > 0)
        {
            info.ArgumentList.Add("--args");
        }

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }

    static bool Started(ProcessStartInfo info)
    {
        try
        {
            using var process = Process.Start(info);
            if (process == null)
            {
                return false;
            }

            // open goes once macOS has the app starting, and says whether it could.
            return process.WaitForExit(10000) &&
                   process.ExitCode == 0;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Whether the app this process is the program of is a copy of a head that has gone, the
    /// tool having been updated, or removed, since: and the tool is still there to start Lode
    /// with, which makes the app a copy of the head it now has.
    /// </summary>
    public static bool IsSuperseded(AppBundle running, string? shim) =>
        shim != null &&
        File.Exists(shim) &&
        running.SourceHead() is { } source &&
        !Directory.Exists(source);

    /// <summary>
    /// A shell, with no terminal, that waits for this process to go and then runs
    /// <paramref name="then"/>: what can only be done to the app once the Lode running from it
    /// has exited.
    /// </summary>
    public static ProcessStartInfo AfterExit(int processId, string then) =>
        new("/bin/sh")
        {
            ArgumentList =
            {
                "-c",
                $"trap '' HUP; waited=0; while kill -0 {processId} 2>/dev/null && [ $waited -lt {waitSeconds * 10} ]; do sleep 0.1; waited=$((waited + 1)); done; {then}"
            },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetTempPath()
        };

    /// <summary>
    /// Starts the app: for the Lode that has just made it, to be the app's from then on.
    /// </summary>
    public static string OpenCommand(string bundle) =>
        $"/usr/bin/open -n -a {MacToolUpdate.Quote(bundle)}";

    /// <summary>
    /// Starts a program, the tool's command say, with nothing of the shell's left open for it.
    /// </summary>
    public static string StartCommand(string program) =>
        $"nohup {MacToolUpdate.Quote(program)} >/dev/null 2>&1 </dev/null &";

    /// <summary>
    /// Deletes the app, which the Lode running from it can't do to itself, and starts Lode
    /// again by the tool's command, where the tool is still there.
    /// </summary>
    public static string RemoveCommand(string bundle, string? shim)
    {
        // Never anything but an app's folder, whatever it is handed.
        if (!bundle.EndsWith(".app", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Not an app: {bundle}", nameof(bundle));
        }

        var remove = $"rm -rf {MacToolUpdate.Quote(bundle)}";
        if (shim == null)
        {
            return remove;
        }

        return $"{remove}; {StartCommand(shim)}";
    }
}
