/// <summary>
/// Update npm packages: raises each dependency in every package.json in a folder to the newest
/// version on the npm registry, keeping its ^ or ~, then installs, so the lockfile follows. As
/// Update NuGets takes only solutions using central package management, only packages with a
/// lockfile are updated, their own or their workspace's: npm's package-lock.json, or pnpm's,
/// yarn's or bun's, whichever is then run to install. With build, each is built afterwards, by
/// its build script.
/// </summary>
static partial class NpmUpdate
{
    /// <summary>A dependency raised, its range before and after, in the package.json it is in.</summary>
    public sealed record Change(string File, string Package, string From, string To);

    /// <summary>
    /// What couldn't be done, in the file it was about. One that isn't a failure, a package the
    /// registry hasn't got say, only says so.
    /// </summary>
    public sealed record Problem(string File, string Message, bool IsFailure);

    /// <summary>A dependency in a package.json, and where its range is: bytes, inside the quotes.</summary>
    internal sealed record Dependency(string Name, string Range, int Start, int Length);

    internal sealed record PackageFile(string? Name, List<Dependency> Dependencies);

    // Only one at a time: two over the same files, as a folder and a repository in it are, would
    // race to write them. Purge npm cache waits its turn too, as it deletes what install fetches.
    internal static SemaphoreSlim Gate = new(1, 1);

    // Not peerDependencies: a range there says what a package works with, for its users to meet,
    // not what to install.
    static string[] sections = ["dependencies", "devDependencies", "optionalDependencies"];

    // Never looked in for a package.json: what install and builds make, and a dot folder's, .git's
    // say.
    static string[] skipped = ["node_modules", "bin", "obj"];

    // The lockfile says which package manager a package uses. One moved to pnpm, yarn or bun may
    // still have its package-lock.json, so that is last.
    static (string Lockfile, string Program)[] managers =
    [
        ("pnpm-lock.yaml", "pnpm"),
        ("yarn.lock", "yarn"),
        ("bun.lock", "bun"),
        ("bun.lockb", "bun"),
        ("package-lock.json", "npm")
    ];

    // Ranges raised: a version, with ^ or ~ before it or neither. Others, >=1.0 <2, 1.x, *,
    // workspace:, file:, git URLs and npm: aliases, are left as they are.
    // How a package.json is read, its build script and its dependencies alike: comments skipped,
    // a trailing comma allowed.
    static JsonReaderOptions readerOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    [GeneratedRegex(@"^(?<prefix>[\^~]?)(?<version>\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)$")]
    private static partial Regex SimpleRange();

    /// <summary>
    /// Updates the packages in the folder, but those in the folders <paramref name="excluded"/>,
    /// asking registry.npmjs.org for their newest versions.
    /// </summary>
    public static async Task<ActionLog.Outcome> Update(string folder, IProgress<string>? progress = null, bool build = false, IReadOnlyList<string>? excluded = null)
    {
        await Gate.WaitAsync();
        try
        {
            using var client = NpmRegistry.Client();
            var (changes, problems) = await Task.Run(() => Update(folder, build, progress, _ => NpmRegistry.LatestVersion(client, _), excluded));
            return Outcome(folder, changes, problems);
        }
        catch (Exception exception)
        {
            return new(false, "Failed", exception.Message);
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>
    /// Updates every one of <paramref name="folders"/> in turn, as one update, as Update NuGets
    /// does: one inside another is left out, as updating that one updates it too, and a fork or a
    /// worktree added to a repository among them is skipped, as being one of several is not
    /// targeting it, as is one found in them (see <see cref="PackageFiles"/>). One selected alone
    /// is updated, by the single folder overload. The repositories <paramref name="excluded"/>
    /// found in the folders are left as they are, but not one that is among them.
    /// </summary>
    public static async Task<ActionLog.Outcome> Update(IReadOnlyList<string> folders, IProgress<string>? progress = null, bool build = false, IReadOnlyList<string>? excluded = null)
    {
        folders = CodeCommands.Outermost(folders, excluded);
        if (folders is [var only])
        {
            return await Update(only, progress, build, excluded);
        }

        var changes = new List<Change>();
        var problems = new List<Problem>();
        await Gate.WaitAsync();
        try
        {
            using var client = NpmRegistry.Client();
            for (var index = 0; index < folders.Count; index++)
            {
                var folder = folders[index];
                if (IsForkOrWorktree(folder))
                {
                    continue;
                }

                var prefix = $"{index + 1} of {folders.Count}: ";
                IProgress<string>? folderProgress = null;
                if (progress != null)
                {
                    folderProgress = new Forward(_ => progress.Report(prefix + _));
                }

                try
                {
                    var result = await Task.Run(() => Update(folder, build, folderProgress, _ => NpmRegistry.LatestVersion(client, _), excluded));
                    changes.AddRange(result.Changes);
                    problems.AddRange(result.Problems);
                }
                catch (Exception exception)
                {
                    problems.Add(new(folder, exception.Message, true));
                }
            }
        }
        finally
        {
            Gate.Release();
        }

        return Outcome(CodeCommands.CommonFolder(folders), changes, problems);
    }

    /// <param name="latest">The newest version of a package, or null where the registry has no
    /// such package. Given in tests.</param>
    internal static async Task<(List<Change> Changes, List<Problem> Problems)> Update(string folder, bool build, IProgress<string>? progress, Func<string, Task<string?>> latest, IReadOnlyList<string>? excluded = null)
    {
        var changes = new List<Change>();
        var problems = new List<Problem>();

        var packages = new List<(string File, string Root, byte[] Json, PackageFile Package)>();
        foreach (var file in PackageFiles(folder, excluded ?? []))
        {
            if (Root(Path.GetDirectoryName(file)!, folder) is not { } root)
            {
                continue;
            }

            try
            {
                var json = await File.ReadAllBytesAsync(file);
                packages.Add((file, root, json, Parse(json)));
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                problems.Add(new(file, exception.Message, true));
            }
        }

        // The packages here, a workspace's say, depend on each other by name, never on the
        // registry's of that name.
        var local = packages
            .Select(_ => _.Package.Name)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        // Each package asked about once, however many depend on it, and the first file that does
        // named should asking fail.
        var asking = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (file, _, _, package) in packages)
        {
            foreach (var dependency in package.Dependencies)
            {
                if (!local.Contains(dependency.Name) &&
                    SimpleRange().IsMatch(dependency.Range))
                {
                    asking.TryAdd(dependency.Name, file);
                }
            }
        }

        var newest = await Newest(asking, latest, progress, problems);

        var roots = new List<string>();
        foreach (var (file, root, json, package) in packages)
        {
            if (!roots.Contains(root, StringComparer.OrdinalIgnoreCase))
            {
                roots.Add(root);
            }

            var edits = new List<(Dependency Dependency, string Range)>();
            foreach (var dependency in package.Dependencies)
            {
                if (local.Contains(dependency.Name) ||
                    !newest.TryGetValue(dependency.Name, out var version) ||
                    Raised(dependency.Range, version) is not { } range)
                {
                    continue;
                }

                edits.Add((dependency, range));
            }

            if (edits.Count == 0)
            {
                continue;
            }

            try
            {
                await File.WriteAllBytesAsync(file, Apply(json, edits));
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
                problems.Add(new(file, exception.Message, true));
                continue;
            }

            changes.AddRange(edits.Select(_ => new Change(file, _.Dependency.Name, _.Dependency.Range, _.Range)));
        }

        // Install where anything changed, so the lockfile follows. A build needs what it builds
        // with installed, so with build every package is installed, changed or not.
        var changedRoots = packages
            .Where(_ => changes.Any(change => change.File == _.File))
            .Select(_ => _.Root)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            if (!build &&
                !changedRoots.Contains(root))
            {
                continue;
            }

            var program = Program(root);
            if (!Step(folder, root, program, InstallArguments(program), progress, problems))
            {
                continue;
            }

            if (build &&
                HasBuildScript(root))
            {
                Step(folder, root, program, ["run", "build"], progress, problems);
            }
        }

        return (changes, problems);
    }

    static string[] InstallArguments(string program)
    {
        // Nor the funding and audit notices, which would bury what install did.
        if (program == "npm")
        {
            return ["install", "--no-audit", "--no-fund"];
        }

        return ["install"];
    }

    /// <summary>
    /// The newest version of each package, asked eight at a time. One the registry hasn't got,
    /// as one published to a company's own isn't, is left as it is, saying so.
    /// </summary>
    static async Task<Dictionary<string, string>> Newest(Dictionary<string, string> asking, Func<string, Task<string?>> latest, IProgress<string>? progress, List<Problem> problems)
    {
        var newest = new Dictionary<string, string>(StringComparer.Ordinal);
        var failed = new List<(string Name, Problem Problem)>();
        var asked = 0;
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = 8
        };
        await Parallel.ForEachAsync(
            asking,
            options,
            async (pair, _) =>
            {
                var (name, file) = pair;
                Problem? problem = null;
                try
                {
                    var version = await latest(name);
                    if (version == null)
                    {
                        problem = new(file, $"{name}: not on registry.npmjs.org, so left as it is", false);
                    }
                    else
                    {
                        lock (newest)
                        {
                            newest[name] = version;
                        }
                    }
                }
                catch (Exception exception)
                    when (exception is HttpRequestException or TaskCanceledException or JsonException)
                {
                    problem = new(file, $"{name}: couldn't ask registry.npmjs.org: {exception.Message}", true);
                }

                lock (failed)
                {
                    if (problem != null)
                    {
                        failed.Add((name, problem));
                    }

                    asked++;
                    progress?.Report($"Asking the npm registry: {asked} of {asking.Count}");
                }
            });

        // In the order of the packages, rather than of the answers.
        problems.AddRange(failed.OrderBy(_ => _.Name, StringComparer.Ordinal).Select(_ => _.Problem));
        return newest;
    }

    /// <summary>
    /// Runs the package manager in <paramref name="root"/>, saying so, and what it said should it
    /// fail.
    /// </summary>
    static bool Step(string folder, string root, string program, string[] arguments, IProgress<string>? progress, List<Problem> problems)
    {
        var file = Path.Combine(root, "package.json");
        var command = $"{program} {string.Join(' ', arguments.Where(_ => !_.StartsWith("--")))}";
        progress?.Report($"{Where(folder, root)}: {command}");
        if (Npm.Find(program) is not { } path)
        {
            problems.Add(new(file, Npm.NotInstalled(program), true));
            return false;
        }

        try
        {
            var (exitCode, output) = Npm.Run(Npm.StartInfo(path, root, arguments));
            if (exitCode == 0)
            {
                return true;
            }

            problems.Add(new(file, $"{command} failed:\n{Tail(output)}", true));
            return false;
        }
        catch (Exception exception)
            when (exception is Win32Exception or IOException)
        {
            problems.Add(new(file, $"{command} failed: {exception.Message}", true));
            return false;
        }
    }

    static string Where(string folder, string root)
    {
        var relative = Path.GetRelativePath(folder, root);
        if (relative == ".")
        {
            return Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        }

        return relative;
    }

    // The end of what it wrote, where the error is, rather than all of an install's.
    static string Tail(string output)
    {
        var lines = output.Split('\n');
        if (lines.Length <= 20)
        {
            return output;
        }

        return string.Join('\n', lines[^20..]);
    }

    /// <summary>
    /// Every package.json in the folder, but in node_modules, build output, or a dot folder, in
    /// order. A folder that is a link, a junction say, isn't followed, as its packages are
    /// somewhere else. Nor is a fork or a worktree added to a repository found in it, as Update
    /// NuGets skips them: a fork's packages are for its upstream to update, and a worktree is a
    /// second checkout of a repository, on a branch part way through, so updating it repeats the
    /// update of the repository and leaves the changes on that branch. Nor is one of
    /// <paramref name="excluded"/>, a repository excluded from package updates. The folder itself
    /// is looked in whatever it is, as it was picked.
    /// </summary>
    static List<string> PackageFiles(string folder, IReadOnlyList<string> excluded)
    {
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(folder);
        while (pending.TryPop(out var directory))
        {
            var file = Path.Combine(directory, "package.json");
            if (File.Exists(file))
            {
                files.Add(file);
            }

            try
            {
                foreach (var child in new DirectoryInfo(directory).EnumerateDirectories())
                {
                    if (child.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                        child.Name.StartsWith('.') ||
                        skipped.Contains(child.Name, StringComparer.OrdinalIgnoreCase) ||
                        excluded.Any(_ => Locations.Same(_, child.FullName)) ||
                        IsForkOrWorktree(child.FullName))
                    {
                        continue;
                    }

                    pending.Push(child.FullName);
                }
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException)
            {
            }
        }

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    // A repository with an upstream, or a worktree added to one, which an update skips unless it
    // is the folder picked alone. A submodule, whose .git points into .git/modules, is no
    // worktree, so is updated, unless it is a fork itself.
    static bool IsForkOrWorktree(string folder) =>
        CodeCommands.IsRepo(folder) &&
        (CodeCommands.IsFork(folder) ||
         GitWorktrees.IsAdded(folder));

    /// <summary>
    /// The folder with the lockfile a package installs by: its own, or for one a workspace takes
    /// in, the workspace's, looked for up as far as the repository goes, or as far as
    /// <paramref name="folder"/>, the one updated, where it is in no repository. Null for a
    /// package with none. A lockfile above a package is not its own unless the workspace there
    /// takes it in: any lockfile above was taken, so a test's fixture in a repository with one at
    /// its top had its versions raised, and in no repository one was looked for on up to the top
    /// of the drive.
    /// </summary>
    internal static string? Root(string directory, string folder)
    {
        if (HasLockfile(directory))
        {
            return directory;
        }

        var top = folder;
        for (var current = directory; current != null; current = Path.GetDirectoryName(current))
        {
            if (CodeCommands.IsRepo(current))
            {
                top = current;
                break;
            }
        }

        var above = directory;
        while (!Locations.Same(above, top) &&
               Path.GetDirectoryName(above) is { } parent)
        {
            above = parent;
            if (HasLockfile(above) &&
                TakesIn(above, directory))
            {
                return above;
            }
        }

        return null;
    }

    static bool HasLockfile(string directory) =>
        managers.Any(_ => File.Exists(Path.Combine(directory, _.Lockfile)));

    /// <summary>
    /// Whether the workspace in <paramref name="root"/> takes in the package in
    /// <paramref name="directory"/>, as its package manager would: by the packages its
    /// pnpm-workspace.yaml lists for pnpm, which reads nothing else, and by the workspaces of its
    /// package.json for npm, yarn and bun. Each is a path from the workspace, or a pattern for
    /// one, * for a folder and ** for any number of them, and one after a ! is left out.
    /// </summary>
    static bool TakesIn(string root, string directory)
    {
        var patterns = Workspaces(root);
        if (Program(root) == "pnpm")
        {
            patterns = PnpmPackages(root);
        }

        // Matched as the package manager finds the packages: by the package.json in each.
        var file = Path.GetRelativePath(root, directory).Replace('\\', '/') + "/package.json";
        var taken = false;
        foreach (var pattern in patterns)
        {
            var path = pattern.Trim().Replace('\\', '/');
            var leftOut = path.StartsWith('!');
            if (leftOut)
            {
                path = path[1..];
            }

            while (path.StartsWith("./", StringComparison.Ordinal))
            {
                path = path[2..];
            }

            path = path.TrimEnd('/');
            if (path.Length == 0 ||
                !Alternatives(path).Any(_ => Wildmatch.Match(_ + "/package.json", file, Wildmatch.PathName | Wildmatch.CaseFold)))
            {
                continue;
            }

            if (leftOut)
            {
                return false;
            }

            taken = true;
        }

        return taken;
    }

    // A pattern with {a,b} in it, as each pattern that is: packages/{app,lib} is packages/app and
    // packages/lib.
    static IEnumerable<string> Alternatives(string pattern)
    {
        var open = pattern.IndexOf('{');
        var close = -1;
        if (open >= 0)
        {
            close = pattern.IndexOf('}', open);
        }

        if (close < 0)
        {
            return [pattern];
        }

        return pattern[(open + 1)..close]
            .Split(',')
            .SelectMany(_ => Alternatives(pattern[..open] + _ + pattern[(close + 1)..]));
    }

    // The workspaces of the package.json in the folder: a list of them, or, as yarn also has it,
    // an object with the list as its packages. None where it has none, or can't be read.
    static List<string> Workspaces(string root)
    {
        var patterns = new List<string>();
        try
        {
            using var document = Document(root);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty("workspaces", out var workspaces))
            {
                return patterns;
            }

            if (workspaces.ValueKind == JsonValueKind.Object &&
                workspaces.TryGetProperty("packages", out var packages))
            {
                workspaces = packages;
            }

            if (workspaces.ValueKind != JsonValueKind.Array)
            {
                return patterns;
            }

            foreach (var workspace in workspaces.EnumerateArray())
            {
                if (workspace.ValueKind == JsonValueKind.String)
                {
                    patterns.Add(workspace.GetString()!);
                }
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
        }

        return patterns;
    }

    // One of the packages a pnpm-workspace.yaml lists, after its dash: in quotes of either kind,
    // or as it is, and before any comment.
    [GeneratedRegex("""^\s*(?:'(?<path>[^']*)'|"(?<path>[^"]*)"|(?<path>[^\s'"#].*?))(?:\s+#.*)?\s*$""")]
    private static partial Regex YamlItem();

    // Each of them listed between [ and ] instead, where a comma ends one that isn't in quotes.
    [GeneratedRegex("""'(?<path>[^']*)'|"(?<path>[^"]*)"|(?<path>[^\s,'"\[\]][^,\[\]]*)""")]
    private static partial Regex YamlListed();

    // The packages the pnpm-workspace.yaml in the folder lists, under packages: one a line, each
    // after a dash, or between [ and ]. None where it lists none, or there is no such file, as
    // pnpm then installs for the package beside its lockfile alone.
    static List<string> PnpmPackages(string root)
    {
        var patterns = new List<string>();
        string[] lines;
        try
        {
            lines = File.ReadAllLines(Path.Combine(root, "pnpm-workspace.yaml"));
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            return patterns;
        }

        const string key = "packages:";
        var listing = false;
        for (var at = 0; at < lines.Length; at++)
        {
            var text = lines[at].Trim();
            if (text.Length == 0 ||
                text.StartsWith('#'))
            {
                continue;
            }

            if (!listing)
            {
                // A key of the file's own, so at the start of its line.
                if (!lines[at].StartsWith(key, StringComparison.Ordinal))
                {
                    continue;
                }

                listing = true;
                text = text[key.Length..].TrimStart();
                if (!text.StartsWith('['))
                {
                    continue;
                }
            }

            if (text.StartsWith('['))
            {
                // As far as the ], on this line or one after.
                while (!text.Contains(']') &&
                       ++at < lines.Length)
                {
                    text += lines[at];
                }

                patterns.AddRange(YamlListed().Matches(text).Select(_ => _.Groups["path"].Value.Trim()));
                break;
            }

            // The next key ends the list.
            if (!text.StartsWith('-'))
            {
                break;
            }

            patterns.Add(YamlItem().Match(text[1..]).Groups["path"].Value);
        }

        return patterns;
    }

    /// <summary>
    /// The package manager the lockfile in <paramref name="root"/> is for.
    /// </summary>
    internal static string Program(string root)
    {
        foreach (var (lockfile, program) in managers)
        {
            if (File.Exists(Path.Combine(root, lockfile)))
            {
                return program;
            }
        }

        return "npm";
    }

    // The package.json in the folder, read as its dependencies are.
    static JsonDocument Document(string root)
    {
        // A stream, as parsing one skips a BOM, where parsing bytes throws on one.
        using var stream = File.OpenRead(Path.Combine(root, "package.json"));
        return JsonDocument.Parse(
            stream,
            new()
            {
                CommentHandling = readerOptions.CommentHandling,
                AllowTrailingCommas = readerOptions.AllowTrailingCommas
            });
    }

    internal static bool HasBuildScript(string root)
    {
        try
        {
            using var document = Document(root);
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("scripts", out var scripts) &&
                   scripts.ValueKind == JsonValueKind.Object &&
                   scripts.TryGetProperty("build", out _);
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// The package's name, and its dependencies, each with where its range is in the file, so it
    /// can be changed there and nothing else in the file with it.
    /// </summary>
    internal static PackageFile Parse(byte[] json)
    {
        var offset = 0;
        if (json.AsSpan().StartsWith("﻿"u8))
        {
            offset = 3;
        }

        var reader = new Utf8JsonReader(json.AsSpan(offset), readerOptions);
        string? name = null;
        string? section = null;
        string? property = null;
        var dependencies = new List<Dependency>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                if (reader.CurrentDepth == 1)
                {
                    section = reader.GetString();
                }

                property = reader.GetString();
                continue;
            }

            if (reader.TokenType == JsonTokenType.String &&
                property != null)
            {
                if (reader.CurrentDepth == 1 &&
                    section == "name")
                {
                    name = reader.GetString();
                }
                else if (reader.CurrentDepth == 2 &&
                         sections.Contains(section) &&
                         !reader.ValueIsEscaped)
                {
                    // TokenStartIndex is the opening quote.
                    dependencies.Add(new(property, reader.GetString()!, offset + (int) reader.TokenStartIndex + 1, reader.ValueSpan.Length));
                }
            }

            property = null;
        }

        return new(name, dependencies);
    }

    /// <summary>
    /// The range raised to <paramref name="latest"/>, keeping its ^ or ~, or null where it is
    /// newer already, or not a range that is raised.
    /// </summary>
    internal static string? Raised(string range, string latest)
    {
        var match = SimpleRange().Match(range);
        if (!match.Success ||
            !NuGetVersion.TryParse(match.Groups["version"].Value, out var current) ||
            !NuGetVersion.TryParse(latest, out var newest) ||
            newest <= current)
        {
            return null;
        }

        return match.Groups["prefix"].Value + latest;
    }

    static byte[] Apply(byte[] json, List<(Dependency Dependency, string Range)> edits)
    {
        using var output = new MemoryStream(json.Length + 64);
        var position = 0;
        foreach (var (dependency, range) in edits.OrderBy(_ => _.Dependency.Start))
        {
            output.Write(json, position, dependency.Start - position);
            output.Write(Encoding.UTF8.GetBytes(range));
            position = dependency.Start + dependency.Length;
        }

        output.Write(json, position, json.Length - position);
        return output.ToArray();
    }

    /// <summary>
    /// What an update did, as Update NuGets says it: each package raised, under the file it was
    /// raised in, then anything it couldn't do. Files are relative to the folder.
    /// </summary>
    internal static ActionLog.Outcome Outcome(string folder, IReadOnlyList<Change> changes, IReadOnlyList<Problem> problems)
    {
        var summary = changes.Count switch
        {
            0 => "Nothing to update",
            1 => "1 package updated",
            _ => $"{changes.Count} packages updated"
        };
        if (problems.Count == 1)
        {
            summary += ", 1 problem";
        }
        else if (problems.Count > 1)
        {
            summary += $", {problems.Count} problems";
        }

        var details = new StringBuilder();
        foreach (var file in changes.GroupBy(_ => _.File, StringComparer.OrdinalIgnoreCase))
        {
            details.AppendLine(Path.GetRelativePath(folder, file.Key));
            foreach (var change in file)
            {
                details.AppendLine($"  {change.Package}: {change.From} -> {change.To}");
            }
        }

        if (problems.Count > 0)
        {
            if (details.Length > 0)
            {
                details.AppendLine();
            }

            foreach (var problem in problems)
            {
                details.AppendLine($"{Path.GetRelativePath(folder, problem.File)}: {problem.Message}");
            }
        }

        var succeeded = !problems.Any(_ => _.IsFailure);
        return new(succeeded, summary, details.ToString().TrimEnd());
    }

    // Passes reports straight on, on the thread that made them, as Update NuGets' do.
    sealed class Forward(Action<string> report) : IProgress<string>
    {
        public void Report(string value) =>
            report(value);
    }
}
