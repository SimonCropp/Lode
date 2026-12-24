/// <summary>
/// MSBuild, and the compiler server, kept running after a build for the next: they hold the
/// build tasks and analyzers of the packages they loaded open, which Purge NuGet cache then
/// can't delete.
/// </summary>
static class BuildProcesses
{
    /// <param name="Name">What it is, as the purge asks about it: MSBuild say, though dotnet
    /// runs it.</param>
    public sealed record Running(int Id, DateTime Started, string Name);

    // Run by themselves on .NET Framework, as Visual Studio's builds do.
    static string[] executables = ["MSBuild", "MSBuildTaskHost", "VBCSCompiler"];

    /// <summary>
    /// Those running now, Lode aside. Tests replace it, so they find none of this machine's.
    /// </summary>
    internal static Func<IReadOnlyList<Running>> Find = FindRunning;

    static IReadOnlyList<Running> FindRunning()
    {
        var found = new List<Running>();
        foreach (var name in executables)
        {
            foreach (var process in Process.GetProcessesByName(name))
            {
                Add(process, name);
            }
        }

        foreach (var process in Process.GetProcessesByName("dotnet"))
        {
            Add(process, ServerIn(CommandLine(process.Id)));
        }

        return found;

        void Add(Process process, string? name)
        {
            using (process)
            {
                if (name == null ||
                    process.Id == Environment.ProcessId)
                {
                    return;
                }

                try
                {
                    found.Add(new(process.Id, process.StartTime, name));
                }
                catch (Exception exception)
                    when (
                        exception is
                            InvalidOperationException or
                            Win32Exception)
                {
                    // Ended meanwhile, or another user's, which can't be ended anyway.
                }
            }
        }
    }

    /// <summary>
    /// What a process is to a build, by the name of its program and, for a dotnet, what it runs.
    /// Null for one that is neither MSBuild nor the compiler server.
    /// </summary>
    internal static string? ServerOf(string processName, int processId)
    {
        foreach (var name in executables)
        {
            if (string.Equals(name, processName, StringComparison.OrdinalIgnoreCase))
            {
                return name;
            }
        }

        if (string.Equals(processName, "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return ServerIn(CommandLine(processId));
        }

        return null;
    }

    /// <summary>
    /// Which server a dotnet runs, from its command line: <c>dotnet MSBuild.dll -nodemode:1</c>
    /// for a node a build left, <c>dotnet exec VBCSCompiler.dll</c> for the compiler server. Null
    /// for anything else, an app or a build still going say.
    /// </summary>
    internal static string? ServerIn(string? commandLine)
    {
        if (commandLine == null)
        {
            return null;
        }

        if (commandLine.Contains("MSBuild.dll", StringComparison.OrdinalIgnoreCase))
        {
            return "MSBuild";
        }

        if (commandLine.Contains("VBCSCompiler.dll", StringComparison.OrdinalIgnoreCase))
        {
            return "VBCSCompiler";
        }

        return null;
    }

    /// <summary>
    /// A process's command line, or null where it can't be read, another user's say.
    /// </summary>
    internal static string? CommandLine(int processId)
    {
        if (OperatingSystem.IsWindows())
        {
            return WindowsCommandLine(processId);
        }

        if (OperatingSystem.IsLinux())
        {
            return LinuxCommandLine(processId);
        }

        return ListedCommandLine(processId);
    }

    // Its arguments as the kernel keeps them, each ended by a NUL.
    static string? LinuxCommandLine(int processId)
    {
        try
        {
            var arguments = File.ReadAllText($"/proc/{processId}/cmdline");
            if (arguments.Length == 0)
            {
                return null;
            }

            return arguments.TrimEnd('\0').Replace('\0', ' ');
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// As ps lists it, on macOS, which has no file to read it from: what it has is a sysctl
    /// whose answer is laid out differently from one release to the next, and ps is what reads
    /// that on every one of them.
    /// </summary>
    static string? ListedCommandLine(int processId)
    {
        try
        {
            using var process = Process.Start(
                new ProcessStartInfo("/bin/ps", ["-o", "args=", "-p", processId.ToString(CultureInfo.InvariantCulture)])
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
            if (process == null)
            {
                return null;
            }

            // Nothing is read of what it says went wrong, which is at most a line, so never
            // enough to hold it up.
            var listed = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            if (listed.Length == 0)
            {
                return null;
            }

            return listed;
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    IOException or
                    InvalidOperationException)
        {
            return null;
        }
    }

    [SupportedOSPlatform("windows")]
    static string? WindowsCommandLine(int processId)
    {
        using var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
        if (handle.IsInvalid)
        {
            return null;
        }

        NtQueryInformationProcess(handle, ProcessCommandLineInformation, [], 0, out var length);
        if (length <= 0)
        {
            return null;
        }

        var information = new byte[length];
        if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, information, length, out _) != 0)
        {
            return null;
        }

        // A UNICODE_STRING: its length in bytes, then where its characters are, which is straight
        // after it.
        var bytes = BinaryPrimitives.ReadUInt16LittleEndian(information);
        var start = 2 * IntPtr.Size;
        return Encoding.Unicode.GetString(information, start, Math.Min(bytes, length - start));
    }

    /// <summary>
    /// What is running, as the question about ending them names it: MSBuild (3), VBCSCompiler.
    /// </summary>
    public static string Describe(IReadOnlyList<Running> running) =>
        string.Join(
            ", ",
            running
                .GroupBy(_ => _.Name)
                .OrderBy(_ => _.Key, StringComparer.OrdinalIgnoreCase)
                .Select(Describe));

    static string Describe(IGrouping<string, Running> group)
    {
        var count = group.Count();
        if (count == 1)
        {
            return group.Key;
        }

        return $"{group.Key} ({count})";
    }

    /// <summary>
    /// Ends them, waiting for each to be gone, so that what it held open is let go. One that has
    /// ended meanwhile, or whose id is now another's, is left alone. Tests replace it, so they
    /// end nothing.
    /// </summary>
    internal static Action<IReadOnlyList<Running>> End = EndRunning;

    static void EndRunning(IReadOnlyList<Running> running)
    {
        foreach (var each in running)
        {
            try
            {
                using var process = Process.GetProcessById(each.Id);
                if (process.StartTime != each.Started)
                {
                    continue;
                }

                process.Kill();
                process.WaitForExit(TimeSpan.FromSeconds(10));
            }
            catch (Exception exception)
                when (
                    exception is
                        ArgumentException or
                        InvalidOperationException or
                        Win32Exception)
            {
                // Ended meanwhile, or not ours to end.
            }
        }
    }
}
