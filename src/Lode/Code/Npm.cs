/// <summary>
/// Runs npm, or the package manager a repository's lockfile says it uses (pnpm, yarn or bun),
/// for Update npm packages and Purge npm cache. Found on the PATH as Windows has it now, so a
/// Lode started before Node.js was installed finds it, then where Node.js's installer puts it.
/// </summary>
static class Npm
{
    /// <summary>
    /// The program to start for the package manager, npm.cmd say, or null where it isn't
    /// installed. A .exe is taken before a .cmd, as Windows would. Tests replace it, so they
    /// don't need Node.js installed.
    /// </summary>
    internal static Func<string, string?> Find = FindOnPath;

    static string? FindOnPath(string program)
    {
        foreach (var folder in SearchFolders())
        {
            foreach (var extension in new[]
                     {
                         ".exe",
                         ".cmd"
                     })
            {
                var path = Path.Combine(folder, program + extension);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    static List<string> SearchFolders()
    {
        var folders = SearchPath.Folders();
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "nodejs"));
        folders.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"));
        return folders.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// What says the package manager isn't installed, for the Actions panel.
    /// </summary>
    public static string NotInstalled(string program)
    {
        if (program == "npm")
        {
            return "npm isn't installed. Install Node.js from https://nodejs.org.";
        }

        return $"{program} isn't installed.";
    }

    /// <summary>
    /// Starts <paramref name="program"/> in <paramref name="folder"/>, the PATH as
    /// <see cref="Find"/> searches it, so the scripts npm and its packages run find node. Its
    /// input is closed, so it can't wait on a question nobody would see.
    /// </summary>
    public static ProcessStartInfo StartInfo(string program, string folder, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo(program)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["PATH"] = string.Join(';', SearchFolders());
        return startInfo;
    }

    /// <summary>
    /// Runs the package manager, giving the code it exited with and what it wrote. Tests replace
    /// it, so they install nothing and leave the machine's cache alone.
    /// </summary>
    internal static Func<ProcessStartInfo, (int ExitCode, string Output)> Run = RunProcess;

    static (int ExitCode, string Output) RunProcess(ProcessStartInfo startInfo)
    {
        using var process = Process.Start(startInfo)!;
        process.StandardInput.Close();
        // Each stream closed once read, which disposing the process doesn't do: see Redirected.
        var error = Redirected.ReadToEndClosing(process.StandardError);
        using var outputReader = process.StandardOutput;
        var output = outputReader.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, $"{output}\n{error.Result}".Trim());
    }
}
