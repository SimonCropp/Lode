/// <summary>
/// Copies files and folders into a folder, as a paste does: each under its own name, or, where
/// the folder has something of that name already, under the name Finder gives a copy, so nothing
/// there is written over. And moves them into one, where one named as something already there
/// is left where it was.
/// </summary>
static class FilePaste
{
    public sealed record Result(IReadOnlyList<string> Pasted, IReadOnlyList<string> Failed);

    /// <summary>
    /// What a move did: each item moved, with where it was and where it now is, and why each
    /// of the rest wasn't.
    /// </summary>
    public sealed record Moved(IReadOnlyList<(string From, string To)> Done, IReadOnlyList<string> Failed);

    public static Moved Move(IReadOnlyList<string> sources, string folder, IProgress<string> progress, Cancel cancel)
    {
        var done = new List<(string From, string To)>();
        var failed = new List<string>();
        foreach (var source in sources)
        {
            cancel.ThrowIfCancellationRequested();
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
            progress.Report(name);
            var target = Path.Combine(folder, name);

            // Nothing is written over, and nobody is there to ask: it stays where it is.
            if (Exists(target))
            {
                failed.Add($"{name}: something of that name is there already");
                continue;
            }

            try
            {
                MoveOne(source, target, cancel);
                done.Add((source, target));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failed.Add($"{name}: {exception.Message}");
            }
        }

        return new(done, failed);
    }

    /// <summary>
    /// A rename, which is all a move within one volume is. A folder that can't be renamed to
    /// where it goes, another volume being the usual reason, is copied there and then deleted
    /// from where it was, as .NET does itself for a file.
    /// </summary>
    internal static void MoveOne(string source, string target, Cancel cancel)
    {
        if (!Directory.Exists(source))
        {
            File.Move(source, target);
            return;
        }

        try
        {
            Directory.Move(source, target);
        }
        catch (IOException) when (Directory.Exists(source) && !Exists(target))
        {
            CopyOne(source, target, cancel);
            Directory.Delete(source, true);
        }
    }

    public static Result Copy(IReadOnlyList<string> sources, string folder, IProgress<string> progress, Cancel cancel)
    {
        var pasted = new List<string>();
        var failed = new List<string>();
        foreach (var source in sources)
        {
            cancel.ThrowIfCancellationRequested();
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source));
            progress.Report(name);
            try
            {
                var target = Free(folder, name);
                CopyOne(source, target, cancel);
                pasted.Add(target);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                failed.Add($"{name}: {exception.Message}");
            }
        }

        return new(pasted, failed);
    }

    /// <summary>
    /// Where something named <paramref name="name"/> goes in <paramref name="folder"/>: under
    /// that name, or the first of “name copy”, “name copy 2” and so on that nothing there has,
    /// before the extension of a file's.
    /// </summary>
    internal static string Free(string folder, string name)
    {
        var target = Path.Combine(folder, name);
        if (!Exists(target))
        {
            return target;
        }

        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);

        // A name that is all extension, .gitignore say, has no stem to put it before.
        if (stem.Length == 0)
        {
            stem = name;
            extension = "";
        }

        for (var count = 1;; count++)
        {
            var suffix = count == 1 ? " copy" : $" copy {count}";
            target = Path.Combine(folder, $"{stem}{suffix}{extension}");
            if (!Exists(target))
            {
                return target;
            }
        }
    }

    /// <summary>
    /// Whether two paths are on one volume, where a move is a rename: by the volumes mounted,
    /// each path being on the one mounted deepest of those it is under.
    /// </summary>
    public static bool SameVolume(string first, string second)
    {
        string[] mounted;
        try
        {
            mounted = DriveInfo.GetDrives()
                .Select(_ => _.Name)
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }

        return string.Equals(VolumeOf(first, mounted), VolumeOf(second, mounted), StringComparison.OrdinalIgnoreCase);
    }

    internal static string VolumeOf(string path, IReadOnlyList<string> mounted)
    {
        var volume = "";
        foreach (var mount in mounted)
        {
            if (mount.Length > volume.Length &&
                Locations.IsWithin(path, mount))
            {
                volume = mount;
            }
        }

        return volume;
    }

    internal static bool Exists(string path) =>
        File.Exists(path) ||
        Directory.Exists(path) ||
        new FileInfo(path).LinkTarget != null;

    // A link is copied as a link to what it pointed at, not as what it points at: a link to a
    // folder above itself would otherwise be copied without end.
    static void CopyOne(string source, string target, Cancel cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var info = new FileInfo(source);
        if (info.LinkTarget is { } link)
        {
            if (Directory.Exists(source))
            {
                Directory.CreateSymbolicLink(target, link);
            }
            else
            {
                File.CreateSymbolicLink(target, link);
            }

            return;
        }

        if (!Directory.Exists(source))
        {
            File.Copy(source, target);
            return;
        }

        Directory.CreateDirectory(target);
        foreach (var entry in Directory.EnumerateFileSystemEntries(source))
        {
            CopyOne(entry, Path.Combine(target, Path.GetFileName(entry)), cancel);
        }
    }
}
