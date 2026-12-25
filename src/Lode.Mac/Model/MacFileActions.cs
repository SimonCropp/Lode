/// <summary>
/// The file system an undo or a redo is done through on a Mac: .NET's own renames and moves, and
/// the Trash, which the head moves things to, saying where each went.
/// </summary>
sealed class MacFileActions(IHead head, Work work) : UndoHistory.IFileActions
{
    // Where each thing in the Trash came from, by where it is there. macOS knows, for Finder's
    // Put Back, and tells an app nothing of it.
    Dictionary<string, string> trashed = new(StringComparer.Ordinal);

    public string Bin => "Trash";

    // On the main thread, which is where the head is asked for anything, the Trash included.
    public Task<UndoHistory.Outcome> Run(Func<UndoHistory.Outcome> undo)
    {
        var done = new TaskCompletionSource<UndoHistory.Outcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.OnMain(() =>
        {
            try
            {
                done.SetResult(undo());
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        });
        return done.Task;
    }

    public string? Rename(IntPtr owner, string path, string newName)
    {
        if (Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) is not { } folder)
        {
            return null;
        }

        var target = Path.Combine(folder, newName);
        if (Move(path, target))
        {
            return target;
        }

        return null;
    }

    public IReadOnlyList<(string From, string To)> Move(IntPtr owner, IReadOnlyList<(string From, string Folder, string Name)> items)
    {
        var moved = new List<(string From, string To)>();
        foreach (var (from, folder, name) in items)
        {
            var target = Path.Combine(folder, name);
            if (Move(from, target))
            {
                moved.Add((from, target));
            }
        }

        return moved;
    }

    // Only where nothing is: there is nobody to ask whether what is there is to be replaced,
    // and an undo is not to lose a file made since. But for the same file under another case,
    // which on a Mac's disc is where it already is.
    static bool Move(string from, string to)
    {
        if (FilePaste.Exists(to) &&
            !string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            FilePaste.MoveOne(from, to, Cancel.None);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Each moved to the Trash, with where it went there, kept so it can be put back, or null
    /// where macOS moved it and didn't say where to. One that couldn't be moved is left out.
    /// </summary>
    public IReadOnlyList<(string Original, string? InBin)> Recycle(IntPtr owner, IReadOnlyList<string> paths)
    {
        var recycled = new List<(string Original, string? InBin)>();
        foreach (var path in paths)
        {
            var moved = head.Trash(path);
            if (moved == null)
            {
                continue;
            }

            if (moved.Length == 0)
            {
                recycled.Add((path, null));
                continue;
            }

            trashed[moved] = path;
            recycled.Add((path, moved));
        }

        return recycled;
    }

    // Moved back out of the Trash to where each came from, unless something has that name
    // since, or the folder it was in has gone.
    public IReadOnlyCollection<string> Restore(IntPtr owner, IReadOnlyList<string> inBin)
    {
        var left = new List<string>();
        foreach (var item in inBin)
        {
            if (trashed.TryGetValue(item, out var original) &&
                FilePaste.Exists(item) &&
                Path.GetDirectoryName(original) is { } folder &&
                Directory.Exists(folder) &&
                Move(item, original))
            {
                trashed.Remove(item);
                continue;
            }

            left.Add(item);
        }

        return left;
    }

    public bool Exists(string path) =>
        FilePaste.Exists(path);

    public void CreateFolder(string path) =>
        Directory.CreateDirectory(path);

    public void DeleteIfEmpty(string path)
    {
        try
        {
            if (Directory.Exists(path) &&
                !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Left there: an empty folder does no harm, and the move itself was done.
        }
    }
}
