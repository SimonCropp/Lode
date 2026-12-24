/// <summary>
/// What git doesn't ignore in a repository, as Find in Files searches it: every file git tracks,
/// and every one it doesn't that no .gitignore, info/exclude or core.excludesFile leaves out,
/// as <c>git ls-files --cached --others --exclude-standard</c> lists them. A tracked file in an
/// ignored folder is in it, as git still tracks it. The folders that hold any of them are what
/// the walk goes into, so an ignored folder, node_modules or bin say, is never walked at all. A
/// repository nested in it, or a submodule, is listed as a folder of its own, which the walk
/// goes into and asks of its own files.
/// </summary>
sealed class GitScope
{
    // Looked up by a part of the full path, so asking makes no string for every file.
    HashSet<string>.AlternateLookup<CharSpan> files;
    HashSet<string>.AlternateLookup<CharSpan> folders;

    /// <summary>
    /// The repository's top folder.
    /// </summary>
    public string Top { get; }

    GitScope(string top, HashSet<string> files, HashSet<string> folders)
    {
        Top = top;
        this.files = files.GetAlternateLookup<CharSpan>();
        this.folders = folders.GetAlternateLookup<CharSpan>();
    }

    /// <summary>
    /// How many files it holds.
    /// </summary>
    public int Count => files.Set.Count;

    /// <summary>
    /// How many files it has room for.
    /// </summary>
    internal int Capacity => files.Set.Capacity;

    /// <summary>
    /// Whether the walk goes into a folder in the repository: one holding a file git doesn't
    /// ignore, or a repository of its own.
    /// </summary>
    public bool HasFolder(string fullPath)
    {
        var relative = Relative(fullPath);
        if (relative.IsEmpty)
        {
            return false;
        }

        return folders.Contains(relative) ||
               files.Contains(relative);
    }

    // Folders with nothing in them git lists, by whether git ignores them.
    readonly ConcurrentDictionary<string, bool> unlisted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether git doesn't ignore a folder in the repository: one <see cref="HasFolder"/> has,
    /// or one with nothing in it git lists, an empty one, or one holding only empty folders or
    /// files it ignores, that no pattern leaves out, as the repository's ignore files are read
    /// here. Where they can't be read here, it is taken as ignored.
    /// </summary>
    public bool AllowsFolder(string fullPath)
    {
        if (HasFolder(fullPath))
        {
            return true;
        }

        var relative = Relative(fullPath);
        if (relative.IsEmpty)
        {
            return false;
        }

        return unlisted.GetOrAdd(relative.ToString(), static (path, top) => !IsIgnored(top, path), Top);
    }

    static bool IsIgnored(string top, string relative)
    {
        try
        {
            using var repository = GitRepository.Open(top);
            if (repository == null)
            {
                return true;
            }

            var rules = new IgnoreRules(repository, top);
            var parts = relative.Split('\\');
            var folder = rules.Top();
            foreach (var part in parts[..^1])
            {
                folder = rules.Enter(folder, part);
            }

            return rules.IsIgnored(folder, parts[^1], true);
        }
        catch (Exception exception)
            when (exception is
                      GitFilesException or
                      IOException or
                      UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>
    /// Whether git doesn't ignore a file in the repository.
    /// </summary>
    public bool HasFile(string fullPath)
    {
        var relative = Relative(fullPath);
        if (relative.IsEmpty)
        {
            return false;
        }

        return files.Contains(relative);
    }

    // Where it is from the top, or nothing for anywhere else.
    CharSpan Relative(string fullPath)
    {
        if (fullPath.Length <= Top.Length + 1 ||
            !fullPath.StartsWith(Top, StringComparison.OrdinalIgnoreCase))
        {
            return default;
        }

        var start = Top.Length;
        if (Top[^1] != '\\')
        {
            if (fullPath[start] != '\\')
            {
                return default;
            }

            start++;
        }

        return fullPath.AsSpan(start);
    }

    /// <summary>
    /// Made from what <c>git ls-files -z</c> writes: paths from the top, with forward slashes,
    /// each ended by a nul. A repository nested in it, untracked, ends in a slash. Read as it
    /// comes, a path at a time, never as one string of all of it, which for a large repository
    /// was megabytes, on the large object heap, which isn't compacted, so stayed committed,
    /// empty, once it had been parsed.
    /// </summary>
    internal static GitScope Parse(string top, TextReader listed)
    {
        // Every path first, so the set of files is made once, as large as all it holds, rather
        // than grown as it fills: each time it grew it dropped what it held, which for a large
        // repository went to the large object heap too.
        var paths = ReadPaths(listed);
        var files = new HashSet<string>(paths.Count, StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var listedPath in paths)
        {
            var path = listedPath;
            if (path[^1] == '\\')
            {
                path = path[..^1];
                folders.Add(path);
            }
            else
            {
                files.Add(path);
            }

            for (var slash = path.LastIndexOf('\\'); slash > 0; slash = path.LastIndexOf('\\', slash - 1))
            {
                if (!folders.Add(path[..slash]))
                {
                    break;
                }
            }
        }

        return new(top.TrimEnd('\\'), files, folders);
    }

    // Each path listed, with backslashes, read a buffer at a time, and made a string once. One
    // the buffer ends inside of is carried into the next.
    static List<string> ReadPaths(TextReader listed)
    {
        var paths = new List<string>();
        var buffer = new char[8192];
        var carried = new StringBuilder();
        int read;
        while ((read = listed.Read(buffer, 0, buffer.Length)) > 0)
        {
            var rest = buffer.AsSpan(0, read);
            for (var nul = rest.IndexOf('\0'); nul >= 0; nul = rest.IndexOf('\0'))
            {
                Add(rest[..nul]);
                rest = rest[(nul + 1)..];
            }

            carried.Append(rest);
        }

        // The last, where git didn't end it with a nul.
        Add([]);
        return paths;

        void Add(CharSpan end)
        {
            string path;
            if (carried.Length == 0)
            {
                path = Backslashed(end);
            }
            else
            {
                path = carried.Append(end).Replace('/', '\\').ToString();
                carried.Clear();
            }

            if (path.Length > 0)
            {
                paths.Add(path);
            }
        }
    }

    static string Backslashed(CharSpan path) =>
        string.Create(path.Length, path, (target, source) => source.Replace(target, '/', '\\'));

    /// <summary>
    /// Lists it, by asking git. Null when git couldn't: it isn't installed, or won't take the
    /// repository, one owned by another user say.
    /// </summary>
    public static GitScope? List(string top, Cancel cancel)
    {
        try
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = top,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (var argument in (string[]) ["--no-optional-locks", "ls-files", "-z", "--cached", "--others", "--exclude-standard"])
            {
                startInfo.ArgumentList.Add(argument);
            }

            startInfo.Environment["GIT_TERMINAL_PROMPT"] = "0";
            startInfo.Environment["LC_ALL"] = "C";
            using var process = Process.Start(startInfo)!;
            using var stopping = cancel.Register(() => Stop(process));

            // Only what it lists: what it says on the side, a folder it couldn't open say,
            // would otherwise run into the last path.
            var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
            using var outputReader = process.StandardOutput;
            var scope = Parse(top, outputReader);
            process.WaitForExit();
            _ = error.Result;
            cancel.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
            {
                return null;
            }

            return scope;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception)
        {
            // Ended already.
        }
    }
}
