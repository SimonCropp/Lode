/// <summary>
/// The search box's search: what in a folder, and in every folder beneath it, has a name that
/// matches what was typed, by its wildcards where it has any, and otherwise by having it
/// anywhere in the name. In a repository only what git doesn't ignore, unless asked for, and
/// never what is in .git. Links to folders aren't gone into, which can lead round in a circle.
/// </summary>
static class NameSearch
{
    /// <summary>
    /// The most a search finds before it stops.
    /// </summary>
    public const int Most = 100_000;

    /// <param name="Stopped">Whether it stopped at <see cref="Most"/>, with more to find.</param>
    public sealed record Found(List<FileEntry> Entries, bool Stopped);

    /// <summary>
    /// Whether what was typed matches a name.
    /// </summary>
    public static bool Matches(string typed, CharSpan name)
    {
        if (typed.AsSpan().IndexOfAny('*', '?') >= 0)
        {
            return FileSystemName.MatchesSimpleExpression(typed, name);
        }

        return name.Contains(typed, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// What matches beneath <paramref name="folder"/>, its own items left out: those are listed
    /// already. Cancelled, it throws.
    /// </summary>
    /// <param name="list">Lists what git doesn't ignore in a repository. Null where it can't,
    /// which is then searched whole.</param>
    public static Found Beneath(
        string folder,
        string typed,
        bool hidden,
        bool includeIgnored,
        Func<string, GitScope?> list,
        Cancel cancel,
        int most = Most)
    {
        var found = new List<FileEntry>();
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = default
        };
        if (!hidden)
        {
            options.AttributesToSkip = FileAttributes.Hidden;
        }

        GitScope? ScopeOf(string top)
        {
            if (includeIgnored)
            {
                return null;
            }

            return list(top);
        }

        GitScope? rootScope = null;
        if (SearchWalk.RepoAbove(folder) is { } above)
        {
            rootScope = ScopeOf(above);
        }

        var pending = new Stack<(string Folder, GitScope? Scope, bool Top)>();
        pending.Push((folder, rootScope, true));
        while (pending.Count > 0)
        {
            cancel.ThrowIfCancellationRequested();
            var (current, scope, top) = pending.Pop();
            var (matches, folders) = Read(current, typed, options, top);
            foreach (var match in matches)
            {
                if (scope != null &&
                    !IsNotIgnored(scope, match))
                {
                    continue;
                }

                if (found.Count == most)
                {
                    return new(found, true);
                }

                found.Add(match);
            }

            // Pushed last first, so they are gone into in the order they were read.
            for (var index = folders.Count - 1; index >= 0; index--)
            {
                var subfolder = folders[index];
                var within = scope;
                if (SearchWalk.IsRepo(subfolder))
                {
                    within = ScopeOf(subfolder);
                }
                else if (scope != null &&
                         !scope.AllowsFolder(subfolder))
                {
                    continue;
                }

                pending.Push((subfolder, within, false));
            }
        }

        return new(found, false);
    }

    // What of a folder matches, none of it where the folder is the one searched from, and its
    // folders to go into.
    static (List<FileEntry> Matches, List<string> Folders) Read(string folder, string typed, EnumerationOptions options, bool top)
    {
        var matches = new List<FileEntry>();
        var folders = new List<string>();
        var items = new FileSystemEnumerable<(string? Subfolder, FileEntry? Match)>(
            folder,
            (ref entry) =>
            {
                string? subfolder = null;
                if (entry.IsDirectory &&
                    !SearchWalk.IsVersionControl(entry.FileName) &&
                    SearchWalk.CanSearch(ref entry, null))
                {
                    subfolder = entry.ToFullPath();
                }

                FileEntry? match = null;
                if (!top &&
                    !(entry.IsDirectory && SearchWalk.IsVersionControl(entry.FileName)) &&
                    Matches(typed, entry.FileName))
                {
                    var size = 0L;
                    if (!entry.IsDirectory)
                    {
                        size = entry.Length;
                    }

                    match = new(entry.FileName.ToString(), entry.ToFullPath(), entry.IsDirectory, size, entry.LastWriteTimeUtc.LocalDateTime, entry.Attributes);
                }

                return (subfolder, match);
            },
            options);
        try
        {
            foreach (var (subfolder, match) in items)
            {
                if (subfolder != null)
                {
                    folders.Add(subfolder);
                }

                if (match != null)
                {
                    matches.Add(match);
                }
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            // The folder went while it was being searched, or its volume did.
        }

        folders.Sort(NaturalOrder.Compare);
        return (matches, folders);
    }

    // Whether git doesn't ignore what matched. A folder with nothing in it git lists, an empty
    // one say, isn't ignored for that.
    static bool IsNotIgnored(GitScope scope, FileEntry match)
    {
        if (match.IsDirectory)
        {
            return scope.AllowsFolder(match.FullPath);
        }

        return scope.HasFile(match.FullPath);
    }
}
