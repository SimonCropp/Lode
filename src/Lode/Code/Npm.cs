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
        if (IsScript(program) &&
            folder.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return OnShare(program, folder, arguments);
        }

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

    // npm.cmd, pnpm.cmd and yarn.cmd, which Windows runs with cmd.
    static bool IsScript(string program) =>
        program.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
        program.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

    // A script, for a folder on a share, \\server\share\repo or one of WSL's: cmd can't have
    // such a folder as the one it is in, and, started in one, says so and runs the script in
    // C:\Windows instead. It is started in a folder it can be in, and goes to the share by
    // pushd, which gives it a drive letter for as long as the script runs. The folder, the
    // script and its arguments reach it as variables, each named in quotes, so whatever they
    // hold, an ampersand or a percent sign, is no part of the command.
    static ProcessStartInfo OnShare(string program, string folder, string[] arguments)
    {
        var command = new StringBuilder("pushd \"%LODE_NPM_FOLDER%\" && call \"%LODE_NPM_PROGRAM%\"");
        var startInfo = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            WorkingDirectory = Environment.SystemDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            Environment =
            {
                ["LODE_NPM_FOLDER"] = folder,
                ["LODE_NPM_PROGRAM"] = program
            }
        };
        for (var index = 0; index < arguments.Length; index++)
        {
            var name = $"LODE_NPM_ARGUMENT_{index}";
            startInfo.Environment[name] = arguments[index];
            command.Append($" \"%{name}%\"");
        }

        // /s takes the quotes around the whole off, and leaves those inside as they are.
        startInfo.Arguments = $"/d /s /c \"{command}\"";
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
        var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
        using var outputReader = process.StandardOutput;
        var output = outputReader.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, $"{output}\n{error.Result}".Trim());
    }
}
