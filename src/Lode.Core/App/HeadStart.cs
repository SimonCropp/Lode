/// <summary>
/// Starts the head, with the launch's own arguments, in the folder the launch was made in, which
/// its relative paths are from.
/// </summary>
static class HeadStart
{
    /// <param name="wait">For a launch that reports, a switch: the launcher stays till the head
    /// has, and ends as it did, so a script that asked sees how it went. A launch that opens
    /// folders leaves the head running and goes.</param>
    /// <returns>What the launch ends with.</returns>
    public static int Run(string head, IReadOnlyList<string> arguments, bool wait)
    {
        if (OperatingSystem.IsWindows())
        {
            return RunOnWindows(head, arguments, wait);
        }

        using var shell = Process.Start(UnixStart(head, arguments));
        shell?.WaitForExit(5000);
        return 0;
    }

    [SupportedOSPlatform("windows")]
    static int RunOnWindows(string head, IReadOnlyList<string> arguments, bool wait)
    {
        var started = HeadCopy.Prepare(head);
        var shim = ToolUpdate.ShimFor(AppContext.BaseDirectory);
        if (wait)
        {
            // What the head reports goes to the terminal the launch was typed in. Neither it nor
            // this launcher has a console of its own, and the one it asks to share is its
            // parent's, which is this.
            AttachConsole(AttachParentProcess);
            using var reporting = Process.Start(WindowsStart(started, arguments, shim, null))!;
            reporting.WaitForExit();
            return reporting.ExitCode;
        }

        StartAndLeave(started, arguments, shim);
        return 0;
    }

    /// <summary>
    /// Starts Lode again on Windows, for a head about to end, once it has let go of the single
    /// instance: the Lode started would otherwise hand itself over to it. By the tool's shim, as
    /// an update does, so that it is the version installed, or for a build's output, which has
    /// none, as itself. With nothing to open, so with the tabs saved. Throws what starting it
    /// does.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static void Again() =>
        StartAndLeave(ToolUpdate.ForThisCopy()?.Shim ?? Environment.ProcessPath!, [], null);

    [SupportedOSPlatform("windows")]
    static void StartAndLeave(string program, IReadOnlyList<string> arguments, string? shim)
    {
        using var nothing = File.OpenNullHandle();
        using var process = Process.Start(WindowsStart(program, arguments, shim, nothing))!;

        // Windows lets the program the user just used bring a window to the front, and that is
        // this one, about to go: the one started, which has the window, is let do so in its
        // place.
        AllowSetForegroundWindow(process.Id);
    }

    /// <summary>
    /// The head as Windows starts it. One left running is given none of this launcher's handles,
    /// and the null device for its standard ones: left to the defaults it kept them for as long
    /// as it ran, and a script that started Lode and read what it wrote waited on a pipe a Lode
    /// in the tray still held. One waited on, to report, is given them, to report to.
    /// </summary>
    /// <param name="shim">The tool's shim, for a launcher that is an installed tool's, which the
    /// head is told (<see cref="ToolUpdate.ShimVariable"/>): run from a copy, it could not
    /// otherwise tell what to update, nor what starts Lode again.</param>
    /// <param name="nothing">The null device, for a head left running.</param>
    [SupportedOSPlatform("windows")]
    internal static ProcessStartInfo WindowsStart(string started, IReadOnlyList<string> arguments, string? shim, SafeFileHandle? nothing)
    {
        var info = new ProcessStartInfo(started)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.CurrentDirectory
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (shim != null)
        {
            info.Environment[ToolUpdate.ShimVariable] = shim;
        }

        if (nothing != null)
        {
            info.InheritedHandles = [];
            info.StandardInputHandle = nothing;
            info.StandardOutputHandle = nothing;
            info.StandardErrorHandle = nothing;
        }

        return info;
    }

    /// <summary>
    /// The head as a shell starts it on macOS: nohup and the redirects detach it from the shell,
    /// which exits at once, and from the terminal the launch was typed in, which closing would
    /// otherwise end it. The head's path is the script's <c>$0</c>, and the arguments its
    /// <c>$@</c>, rather than text spliced into it: spliced, a path with a quote, a dollar or a
    /// backtick in it ended the quoting and ran the rest as shell. As BuildMonitor starts its own.
    /// </summary>
    internal static ProcessStartInfo UnixStart(string head, IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo("/bin/sh")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Environment.CurrentDirectory
        };
        info.ArgumentList.Add("-c");
        info.ArgumentList.Add("nohup \"$0\" \"$@\" </dev/null >/dev/null 2>&1 &");
        info.ArgumentList.Add(head);
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }
}
