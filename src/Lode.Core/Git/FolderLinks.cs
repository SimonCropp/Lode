/// <summary>
/// The links on the way to a folder, each a symbolic link or a junction. Git says where a
/// worktree is, and writes where its git folder is, by the path with every link in it followed:
/// /private/var/code/Lode for a Mac's /var/code/Lode, D:\Code\Lode for a C:\Code that is a
/// junction to D:\Code. That is not the path Lode has for a folder reached through the link, so
/// a worktree gone to was outside the code folder, and one being shown was taken for another.
/// What git says is put back as the path the folder it was asked about was reached by.
/// </summary>
sealed class FolderLinks
{
    // A link whose folder is reached through another, and that one's through another, is
    // followed this far and no further.
    const int deepest = 8;

    // Each link, as it is reached, with the folder it leads to, every link in that followed
    // too, in the order they are met on the way.
    readonly List<(string Link, string Target)> links = [];

    FolderLinks()
    {
    }

    /// <summary>
    /// The links on the way to <paramref name="folder"/>, as it was reached. None, for most
    /// folders, and none where it can't be told.
    /// </summary>
    public static FolderLinks To(string folder)
    {
        var found = new FolderLinks();
        try
        {
            Follow(folder, found.links, 0);
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            found.links.Clear();
        }

        return found;
    }

    /// <summary>
    /// <paramref name="said"/>, a full path as git says it, as it is reached: through the link
    /// whose folder it is in, where it is in one's, and as it is where it is in none.
    /// </summary>
    public string Reached(string said)
    {
        // The last met first: its folder is in those of the links before it.
        for (var index = links.Count - 1; index >= 0; index--)
        {
            var (link, target) = links[index];
            if (Locations.Moved(said, target, link) is { } reached)
            {
                return reached;
            }
        }

        return said;
    }

    // The path with every link in it followed, as git has it, noting each link met on the way.
    static string Follow(string path, List<(string Link, string Target)>? met, int depth)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? "";
        var reached = root;
        var followed = root;
        foreach (var part in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            reached = Path.Combine(reached, part);
            followed = Path.Combine(followed, part);
            if (depth < deepest &&
                Target(followed) is { } target)
            {
                followed = Follow(target, null, depth + 1);
                met?.Add((reached, followed));
            }
        }

        return followed;
    }

    // Where a link leads, or null for what is no link: asked only of one marked as a link, as
    // every part of a path is looked at, and most are plain folders.
    static string? Target(string path)
    {
        var folder = new DirectoryInfo(path);
        if (!folder.Exists ||
            (folder.Attributes & FileAttributes.ReparsePoint) == 0)
        {
            return null;
        }

        return folder.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
    }
}
