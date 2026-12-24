/// <summary>
/// Git purge: deletes every file and folder git doesn't track, ignored ones included (bin, obj,
/// node_modules and the like), as git clean -xdf would, leaving repositories nested inside
/// alone, and what Options keeps. Asked, it says whether they go to the Recycle Bin or are
/// deleted outright; Options says which is offered first.
/// </summary>
static class GitPurge
{
    /// <summary>
    /// Something to delete: <paramref name="Name"/> as git shows it, relative to the folder
    /// purged, with a slash after a folder, and its full <paramref name="Path"/>.
    /// </summary>
    public sealed record Entry(string Name, string Path);

    /// <summary>
    /// What git found to delete in a folder, or, as <paramref name="Error"/>, why it couldn't look.
    /// <paramref name="Main"/> is the main worktree of the repository the folder is a worktree
    /// added to, for the question to name it under, or null where it isn't one.
    /// </summary>
    public sealed record Found(string Folder, IReadOnlyList<Entry> Entries, string? Error, string? Main = null);

    /// <summary>
    /// A path that wasn't deleted, and why.
    /// </summary>
    public sealed record Failure(string Path, string Reason);

    /// <summary>
    /// Deletes the paths, reporting how far it has got, and says which it couldn't.
    /// </summary>
    public delegate Task<IReadOnlyList<Failure>> Remover(IReadOnlyList<string> paths, IProgress<string>? progress);

    /// <summary>
    /// What the question was answered: not to purge, or where what was found goes.
    /// </summary>
    public enum Answer
    {
        Cancel,
        RecycleBin,
        Permanently
    }

    /// <summary>
    /// The folders a purge works on: <paramref name="folder"/> alone when it is in a repository,
    /// at its top or anywhere below; otherwise every repository under it, however deep. Only
    /// repositories up to <paramref name="codeFolder"/> count: one above it, such as a home
    /// folder kept in git, would make everything in the code folder untracked.
    /// </summary>
    public static List<string> Folders(string folder, string codeFolder)
    {
        if (CodeCommands.RepoContaining(folder, codeFolder) != null)
        {
            return [folder];
        }

        var repos = new List<string>();
        Collect(folder, repos);
        repos.Sort(StringComparer.OrdinalIgnoreCase);
        return repos;
    }

    /// <summary>
    /// The folders a purge of every one of <paramref name="folders"/> works on, each once,
    /// without any that purging another already covers.
    /// </summary>
    public static List<string> Folders(IReadOnlyList<string> folders, string codeFolder)
    {
        if (folders is [var folder])
        {
            return Folders(folder, codeFolder);
        }

        var all = folders
            .SelectMany(_ => Folders(_, codeFolder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var result = all
            .Where(inner => !all.Any(outer => Covers(outer, inner)))
            .ToList();
        result.Sort(StringComparer.OrdinalIgnoreCase);
        return result;
    }

    // Purging outer purges inner too when inner is inside it with no repository between them,
    // since a purge leaves nested repositories alone. Two purges of the same files would each
    // find, and try to delete, what the other had.
    static bool Covers(string outer, string inner)
    {
        if (Locations.Same(outer, inner) ||
            !Locations.IsWithin(inner, outer))
        {
            return false;
        }

        for (var current = inner; !Locations.Same(current, outer); current = Path.GetDirectoryName(current)!)
        {
            if (CodeCommands.IsRepo(current))
            {
                return false;
            }
        }

        return true;
    }

    // Links aren't followed, so a junction back up the tree can't send the walk round forever.
    static EnumerationOptions folderOptions = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true
    };

    static void Collect(string folder, List<string> repos)
    {
        List<string> children;
        try
        {
            children = Directory.EnumerateDirectories(folder, "*", folderOptions).ToList();
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    SecurityException)
        {
            // An unreadable folder holds no repositories we can use.
            return;
        }

        foreach (var child in children)
        {
            if (CodeCommands.IsRepo(child))
            {
                repos.Add(child);
                continue;
            }

            Collect(child, repos);
        }
    }

    /// <summary>
    /// What git clean -xd would delete from the folder: every file and folder git doesn't track,
    /// ignored ones included, but no repository nested inside, nor what matches a pattern of
    /// <paramref name="keep"/>, as .gitignore has them. A folder holding nothing tracked is one
    /// entry, unless it holds something kept, when what else it holds is listed instead.
    /// </summary>
    public static Found Find(string folder, IReadOnlyList<string>? keep = null)
    {
        // With -x git uses none of the ignore rules but those it is given, and leaves what they
        // match: a folder whole, or a file in a folder it would otherwise delete whole, the rest
        // of which it then deletes around it.
        List<string> arguments = ["-c", "core.quotepath=off", "clean", "-xdn"];
        foreach (var pattern in keep ?? [])
        {
            arguments.Add($"--exclude={pattern}");
        }

        var result = CodeCommands.Git(folder, [.. arguments]);
        if (!result.Succeeded)
        {
            return new(folder, [], result.Output);
        }

        return new(folder, Parse(folder, result.Output), null, AddedTo(folder));
    }

    // The main worktree of the repository the folder is a worktree added to, from the files git
    // keeps, or null where it isn't one: a repository's own folder, or a folder inside one.
    static string? AddedTo(string folder)
    {
        var main = GitWorktrees.MainFolder(folder);
        if (GitWorktrees.SameFolder(main, folder))
        {
            return null;
        }

        return main;
    }

    /// <summary>
    /// git clean's dry run, run in <paramref name="folder"/>: a "Would remove" line for each
    /// entry, relative to the folder. Run in a folder git ignores, the entries start "./", after
    /// a line saying it won't remove the folder itself. With core.quotepath off, git quotes a
    /// name only for a quote, backslash or control character, none of which Windows allows.
    /// </summary>
    internal static List<Entry> Parse(string folder, string output)
    {
        const string prefix = "Would remove ";
        var entries = new List<Entry>();

        // Each line where it is in the output, so the only strings made are the names.
        var text = output.AsSpan();
        foreach (var range in text.Split('\n'))
        {
            var line = text[range];
            if (!line.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            var rest = line[prefix.Length..].TrimEnd('\r');
            if (rest.StartsWith("./", StringComparison.Ordinal))
            {
                rest = rest[2..];
            }

            var name = rest.ToString();
            var path = Path.GetFullPath(Path.Combine(folder, name.TrimEnd('/')));

            // Never anything but what is in the folder.
            if (Locations.Same(path, folder) ||
                !Locations.IsWithin(path, folder))
            {
                continue;
            }

            entries.Add(new(name, path));
        }

        return entries;
    }

    /// <summary>
    /// Purges <paramref name="folders"/>. <paramref name="owner"/> is the window the shell's
    /// progress dialog belongs to. Once what will go is known, <paramref name="confirm"/>, if
    /// given, is asked, with <see cref="Question"/>: nothing goes if it cancels, and what it picks
    /// says whether it goes to the Recycle Bin or outright. Not asked, it goes outright when
    /// <paramref name="permanent"/>. What matches a pattern of <paramref name="keep"/>, as Options
    /// has them, is left.
    /// </summary>
    public static Task<ActionLog.Outcome> Run(IReadOnlyList<string> folders, bool permanent, IntPtr owner, IProgress<string>? progress = null, Func<string, Answer>? confirm = null, IReadOnlyList<string>? keep = null) =>
        Run(folders, Remove(owner), permanent, progress, confirm, keep);

    static Func<bool, Remover> Remove(IntPtr owner) =>
        permanent =>
        {
            if (permanent)
            {
                return Outright;
            }

            return ToRecycleBin(owner);
        };

    /// <summary>
    /// Finds what git doesn't track in each folder, asks, then deletes all of it in one go with
    /// what <paramref name="remove"/> gives for outright, or for the Recycle Bin.
    /// </summary>
    internal static async Task<ActionLog.Outcome> Run(IReadOnlyList<string> folders, Func<bool, Remover> remove, bool permanent, IProgress<string>? progress = null, Func<string, Answer>? confirm = null, IReadOnlyList<string>? keep = null)
    {
        // Several folders looked in at once, as git runs in each on its own.
        var found = await Task.Run(() => CodeCommands.InParallel(
            folders,
            _ => Find(_, keep),
            done =>
            {
                if (folders.Count > 1)
                {
                    progress?.Report($"Looked in {done} of {folders.Count}");
                }
            }));

        var paths = found
            .SelectMany(_ => _.Entries)
            .Select(_ => _.Path)
            .ToList();
        if (paths.Count > 0 &&
            confirm != null)
        {
            progress?.Report($"Measuring {Items(paths.Count)}");
            var size = await Task.Run(() => paths.Sum(Size));
            var answer = confirm(Question(found, size, keep));
            if (answer == Answer.Cancel)
            {
                return new(false, "Cancelled", "");
            }

            permanent = answer == Answer.Permanently;
        }

        IReadOnlyList<Failure> failures = [];
        if (paths.Count > 0)
        {
            failures = await remove(permanent)(paths, progress);
        }

        return Outcome(found, failures, permanent);
    }

    // How many entries the question lists before saying how many more there are.
    const int listed = 10;

    // Folders builds and package managers make, and make again: what is in one, or is one, is
    // named after the rest.
    static HashSet<string> buildOutput =
    [
        with(StringComparer.OrdinalIgnoreCase),
        "bin",
        "obj",
        "node_modules",
        "packages",
        "dist",
        "build",
        "out",
        "target",
        "artifacts",
        "TestResults",
        "coverage",
        "__pycache__",
        ".gradle",
        ".next"
    ];

    static bool IsBuildOutput(string name) =>
        name
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Any(buildOutput.Contains);

    /// <summary>
    /// What a purge asks, once its dry run has found what will go: how many items, how big, the
    /// first of them by name, what is kept, and the folders git couldn't look in. Its buttons say
    /// where they go.
    /// Git lists them by name, so bin and obj folders by the dozen can come before a file someone
    /// wants, a .env Options doesn't keep, say, which is then never named: what isn't build output
    /// is named first.
    /// Worktrees are named under their repository, as <see cref="Places"/> names them.
    /// </summary>
    internal static string Question(IReadOnlyList<Found> found, long size, IReadOnlyList<string>? keep = null)
    {
        var withEntries = found.Where(_ => _.Entries.Count > 0).ToList();
        var labels = Labels(withEntries);
        var entries = withEntries
            .SelectMany(_ => _.Entries.Select(entry => (_.Folder, entry.Name)))
            .OrderBy(_ => IsBuildOutput(_.Name))
            .ToList();
        var question = new StringBuilder();
        question.AppendLine($"Delete {Items(entries.Count)}, {Formatting.Size(size)}, that git doesn't track, ignored ones included, in {Places(withEntries, labels)}?");
        question.AppendLine();
        foreach (var (folder, name) in entries.Take(listed))
        {
            if (withEntries.Count > 1)
            {
                question.AppendLine($"    {labels[folder]}/{name}");
                continue;
            }

            question.AppendLine($"    {name}");
        }

        if (entries.Count > listed)
        {
            question.AppendLine($"    and {entries.Count - listed:N0} more");
        }

        if (keep is { Count: > 0 })
        {
            question.AppendLine();
            question.AppendLine($"Kept, as set in Options: {string.Join(' ', keep)}");
        }

        var errors = found.Count(_ => _.Error != null);
        if (errors > 0)
        {
            question.AppendLine();
            question.AppendLine($"Git couldn't look in {Count(errors, "folder")}, which stays as it is.");
        }

        return question.ToString().TrimEnd();
    }

    /// <summary>
    /// Where what will go is: one folder by its name; several as the repositories among them, as
    /// <see cref="CodeMenu.Describe"/> names them, then each repository's worktrees by what
    /// <see cref="Labels"/> calls them: 2 repositories (Lode, Verify) and 6 worktrees of OfficeIMO
    /// (excel-read, svg-fonts, …), or OfficeIMO and 6 of its worktrees (excel-read, …), rather
    /// than each worktree as a repository of its own, by a folder name that says its
    /// repository's name again.
    /// </summary>
    static string Places(IReadOnlyList<Found> found, Dictionary<string, string> labels)
    {
        if (found is [var only])
        {
            return Path.GetFileName(only.Folder);
        }

        var repos = found
            .Where(_ => _.Main == null)
            .Select(_ => _.Folder)
            .ToList();
        var worktrees = found
            .Where(_ => _.Main != null)
            .GroupBy(_ => _.Main!, StringComparer.OrdinalIgnoreCase)
            .Select(_ => (Main: _.Key, Labels: _.Select(_ => labels[_.Folder]).ToList()))
            .ToList();

        if (repos is [var repo] &&
            worktrees is [var own] &&
            GitWorktrees.SameFolder(repo, own.Main))
        {
            return $"{Path.GetFileName(repo)} and {own.Labels.Count:N0} of its worktrees ({Named(own.Labels)})";
        }

        var parts = new List<string>();
        if (repos.Count > 0)
        {
            parts.Add(CodeMenu.Describe(repos));
        }

        parts.AddRange(worktrees.Select(_ => $"{Count(_.Labels.Count, "worktree")} of {Path.GetFileName(_.Main)} ({Named(_.Labels)})"));
        if (parts is [var part])
        {
            return part;
        }

        return $"{string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
    }

    // The first 8, as CodeMenu.Describe names repositories, then how many more.
    static string Named(IReadOnlyList<string> names)
    {
        var named = string.Join(", ", names.Take(8));
        if (names.Count > 8)
        {
            return $"{named}, and {names.Count - 8} more";
        }

        return named;
    }

    /// <summary>
    /// What each folder is called in the question: its name, but a worktree named as Lode names
    /// one, for its repository and its branch, OfficeIMO-excel-read say, by the branch alone,
    /// excel-read, the question naming its repository already. Two that would be called the
    /// same, a branch of each of two repositories, or a repository and another's branch of its
    /// name, keep their folders' names.
    /// </summary>
    static Dictionary<string, string> Labels(IReadOnlyList<Found> found)
    {
        var labels = found.ToDictionary(
            _ => _.Folder,
            Label,
            StringComparer.OrdinalIgnoreCase);
        var shared = labels.Values
            .CountBy(_ => _, StringComparer.OrdinalIgnoreCase)
            .Where(_ => _.Value > 1)
            .Select(_ => _.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in found)
        {
            if (shared.Contains(labels[folder.Folder]))
            {
                labels[folder.Folder] = Path.GetFileName(folder.Folder);
            }
        }

        return labels;
    }

    static string Label(Found found)
    {
        var name = Path.GetFileName(found.Folder);
        if (found.Main == null)
        {
            return name;
        }

        var prefix = $"{Path.GetFileName(found.Main)}-";
        if (name.Length > prefix.Length &&
            name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return name[prefix.Length..];
        }

        return name;
    }

    // How much a file, or all a folder holds, takes up. Links aren't followed, as they are
    // deleted as links.
    static long Size(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                return new DirectoryInfo(path)
                    .EnumerateFiles("*", sizeOptions)
                    .Sum(_ => _.Length);
            }

            if (File.Exists(path))
            {
                return new FileInfo(path).Length;
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    SecurityException)
        {
            // Unreadable, so not counted.
        }

        return 0;
    }

    static EnumerationOptions sizeOptions = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint,
        IgnoreInaccessible = true,
        RecurseSubdirectories = true
    };

    // As one shell operation, so there is one progress dialog for the lot. Lode has asked
    // already, so the shell doesn't, except to warn before deleting outright something too big
    // for the Recycle Bin.
    static Remover ToRecycleBin(IntPtr owner) =>
        (paths, progress) =>
        {
            progress?.Report($"Moving {Items(paths.Count)} to the Recycle Bin");
            return FileOperations.OnStaThread<IReadOnlyList<Failure>>(() =>
            {
                ShellFileOperation.Outcome outcome;
                try
                {
                    outcome = ShellFileOperation.Run(
                        owner,
                        ShellFileOperation.Kind.Delete,
                        paths,
                        null,
                        ShellFileOperation.AllowUndo |
                        ShellFileOperation.RecycleOnDelete |
                        ShellFileOperation.NoConfirmation |
                        ShellFileOperation.WantNukeWarning);
                }
                catch (Exception exception)
                {
                    // None of it done, which each says, so what was found is still listed.
                    return paths
                        .Select(_ => new Failure(_, exception.Message))
                        .ToList();
                }

                // What has gone since the dry run, removed by a build say, is as good as
                // purged.
                var done = outcome.Changes
                    .Select(_ => _.Source)
                    .Concat(outcome.Missing)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return paths
                    .Where(_ => !done.Contains(_))
                    .Select(_ => new Failure(_, "Not moved to the Recycle Bin"))
                    .ToList();
            });
        };

    // Straight through the file system: much faster than the shell for the thousands of small
    // files obj and node_modules hold.
    static Task<IReadOnlyList<Failure>> Outright(IReadOnlyList<string> paths, IProgress<string>? progress) =>
        Task.Run<IReadOnlyList<Failure>>(() =>
        {
            var failures = new List<Failure>();
            for (var index = 0; index < paths.Count; index++)
            {
                progress?.Report($"Deleting {index + 1} of {paths.Count}");
                try
                {
                    DeleteOutright(paths[index]);
                }
                catch (Exception exception)
                    when (
                        exception is
                            IOException or
                            UnauthorizedAccessException)
                {
                    failures.Add(new(paths[index], exception.Message));
                }
            }

            return failures;
        });

    /// <summary>
    /// Deletes a file or folder outright, not to the Recycle Bin, read-only files and all, as git
    /// leaves its objects.
    /// </summary>
    internal static void DeleteOutright(string path)
    {
        if (Directory.Exists(path))
        {
            Delete(new DirectoryInfo(path));
            return;
        }

        // Gone already counts as done.
        if (File.Exists(path))
        {
            Delete(new FileInfo(path));
        }
    }

    // Read-only files, as some tools leave them, go too. A link to a folder is deleted, not
    // what it points at.
    static void Delete(FileSystemInfo entry)
    {
        if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
        {
            entry.Attributes &= ~FileAttributes.ReadOnly;
        }

        if (entry is DirectoryInfo folder &&
            !folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            DeleteContents(folder);
        }

        entry.Delete();
    }

    static EnumerationOptions contentOptions = new()
    {
        AttributesToSkip = 0
    };

    // Carries on past a file that won't go, such as one in use, so as much goes as can; then
    // fails with the first problem, as the folder can't go.
    static void DeleteContents(DirectoryInfo folder)
    {
        Exception? first = null;
        foreach (var child in folder.EnumerateFileSystemInfos("*", contentOptions))
        {
            try
            {
                Delete(child);
            }
            catch (Exception exception)
                when (
                    exception is
                        IOException or
                        UnauthorizedAccessException)
            {
                first ??= exception;
            }
        }

        if (first != null)
        {
            ExceptionDispatchInfo.Throw(first);
        }
    }

    /// <summary>
    /// What happened: how many items went and where, how many didn't, and in which folders git
    /// failed; then, folder by folder, what was deleted, folders with a problem first.
    /// </summary>
    internal static ActionLog.Outcome Outcome(IReadOnlyList<Found> found, IReadOnlyList<Failure> failures, bool permanent)
    {
        var failed = failures.ToDictionary(
            _ => _.Path,
            _ => _.Reason,
            StringComparer.OrdinalIgnoreCase);
        var total = found.Sum(_ => _.Entries.Count);
        var errors = found.Count(_ => _.Error != null);

        var where = "moved to the Recycle Bin";
        if (permanent)
        {
            where = "deleted";
        }

        var parts = new List<string>();
        if (total > failed.Count)
        {
            parts.Add($"{Items(total - failed.Count)} {where}");
        }

        if (failed.Count > 0)
        {
            parts.Add($"{failed.Count} couldn't be");
        }

        if (errors > 0)
        {
            parts.Add($"git failed in {Count(errors, "folder")}");
        }

        if (parts.Count == 0)
        {
            return new(true, "Nothing to purge", "");
        }

        var summary = string.Join(", ", parts);
        summary = char.ToUpperInvariant(summary[0]) + summary[1..];

        var details = new StringBuilder();
        foreach (var folder in found.OrderBy(_ => _.Error == null &&
                                                  _.Entries.All(entry => !failed.ContainsKey(entry.Path))))
        {
            if (details.Length > 0)
            {
                details.AppendLine();
            }

            var name = Path.GetFileName(folder.Folder);
            if (folder.Error != null)
            {
                details.AppendLine($"{name}: FAILED");
                foreach (var line in folder.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    details.AppendLine($"  {line}");
                }

                continue;
            }

            var entries = folder.Entries;
            var notDeleted = entries.Count(_ => failed.ContainsKey(_.Path));
            var state = Items(entries.Count);
            if (entries.Count == 0)
            {
                state = "nothing to purge";
            }
            else if (notDeleted > 0)
            {
                state = $"{notDeleted} of {Items(entries.Count)} couldn't be {where}";
            }

            details.AppendLine($"{name}: {state}");
            foreach (var entry in entries.OrderBy(_ => !failed.ContainsKey(_.Path)))
            {
                if (failed.TryGetValue(entry.Path, out var reason))
                {
                    details.AppendLine($"  {entry.Name}: {reason}");
                    continue;
                }

                details.AppendLine($"  {entry.Name}");
            }
        }

        return new(
            failed.Count == 0 &&
            errors == 0,
            summary,
            details.ToString().TrimEnd());
    }

    static string Items(int count) =>
        Count(count, "item");

    static string Count(int count, string noun)
    {
        if (count == 1)
        {
            return $"1 {noun}";
        }

        return $"{count:N0} {noun}s";
    }
}
