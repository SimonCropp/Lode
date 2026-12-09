/// <summary>
/// Purge NuGet cache: clears NuGet's caches on this machine, as
/// <c>dotnet nuget locals all --clear</c> does. That is the packages restore has fetched, the
/// HTTP cache, and the temp and plugins caches. The next restore fetches what it needs again.
/// </summary>
static class NuGetCache
{
    /// <summary>
    /// Where restore puts the packages it fetches, as NuGet's settings have it, for the Actions
    /// panel to name: the biggest of the caches, and the one people know.
    /// </summary>
    public static string PackagesFolder()
    {
        try
        {
            return NuGet.Configuration.SettingsUtility.GetGlobalPackagesFolder(NuGet.Configuration.Settings.LoadDefaultSettings(Path.GetTempPath()));
        }
        catch (Exception)
        {
            // NuGet's own default, for a config it can't read, which the purge then fails on.
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        }
    }

    /// <summary>
    /// Clears the caches, once no update is running, which would be restoring from them. It can't
    /// be stopped: stopped part way, a package's folder could be left with some of its files
    /// gone, which restore would still take as complete.
    /// </summary>
    /// <param name="end">The MSBuild and compiler processes to end first, which hold packages
    /// open: only once the update is done, as ending them would fail its restore.</param>
    public static async Task<ActionLog.Outcome> Purge(IProgress<string>? progress = null, IReadOnlyList<BuildProcesses.Running>? end = null)
    {
        var gate = CodeCommands.NugetGate;
        if (!await gate.WaitAsync(0))
        {
            progress?.Report("Waiting for Update NuGets to finish");
            await gate.WaitAsync();
        }

        try
        {
            var startInfo = StartInfo();
            var folders = Folders();
            if (end is { Count: > 0 })
            {
                progress?.Report($"Ending {BuildProcesses.Describe(end)}");
            }

            var (before, exitCode, output, after) = await Task.Run(
                () =>
                {
                    if (end is { Count: > 0 })
                    {
                        BuildProcesses.End(end);
                    }

                    var before = CacheSize.Of(folders);
                    var (exitCode, output) = Run(startInfo);
                    return (before, exitCode, output, CacheSize.Of(folders));
                });
            return Outcome(exitCode, output, before, after);
        }
        catch (Exception exception)
        {
            return new(false, "Failed", exception.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// The folders <c>dotnet nuget locals all --clear</c> clears, measured to say how much it
    /// freed. Tests replace it, so they measure folders of their own.
    /// </summary>
    internal static Func<IReadOnlyList<string>> Folders = CacheFolders;

    static IReadOnlyList<string> CacheFolders()
    {
        List<string> folders = [PackagesFolder()];
        try
        {
            folders.Add(NuGet.Configuration.SettingsUtility.GetHttpCacheFolder());
            folders.Add(NuGet.Configuration.SettingsUtility.GetPluginsCacheFolder());
            folders.Add(NuGet.Common.NuGetEnvironment.GetFolderPath(NuGet.Common.NuGetFolderPath.Temp));
        }
        catch (Exception)
        {
            // Not measured, so not counted in what was freed.
        }

        return folders;
    }

    /// <summary>
    /// Runs dotnet, giving the code it exited with and what it wrote. Tests replace it, so they
    /// leave the machine's caches alone.
    /// </summary>
    internal static Func<ProcessStartInfo, (int ExitCode, string Output)> Run = RunProcess;

    static (int ExitCode, string Output) RunProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo)!;
        // Each stream closed once read, which disposing the process doesn't do: see Redirected.
        var error = Redirected.ReadToEndClosing(process.StandardError);
        using var outputReader = process.StandardOutput;
        var output = outputReader.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, $"{output}\n{error.Result}".Trim());
    }

    /// <summary>
    /// The dotnet running Lode, rather than whichever is first on the PATH, which for a Lode
    /// started at login, or by Explorer, may have none. Run in the temp folder, as the folder Lode
    /// was started in could hold a NuGet.config that puts the caches somewhere else.
    /// </summary>
    internal static ProcessStartInfo StartInfo() =>
        new(ToolUpdate.RunningDotnet())
        {
            ArgumentList =
            {
                "nuget",
                "locals",
                "all",
                "--clear"
            },
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

    /// <summary>
    /// What dotnet said, as the Actions panel shows it: each cache it cleared, or what it
    /// couldn't delete, a package a build or Visual Studio has open say. The summary says how
    /// much was freed.
    /// </summary>
    internal static ActionLog.Outcome Outcome(int exitCode, string output, long before, long after)
    {
        if (exitCode == 0)
        {
            return new(true, CacheSize.Cleared(before, after), output);
        }

        return new(false, "Failed", output);
    }
}
