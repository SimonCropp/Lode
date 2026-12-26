/// <summary>
/// Where git keeps what it says of a repository, for a change made to it elsewhere to show: a file
/// staged, a commit made or a branch switched in a terminal writes nothing in the folder a tab
/// shows, only here.
/// </summary>
static class GitFolders
{
    /// <summary>
    /// The folders to watch for the repository <paramref name="folder"/> is in, each with whether
    /// what is beneath it counts too: its git folder, and that of the repository a worktree was
    /// added to, for the branches they share. None where it is in no repository.
    /// </summary>
    public static IReadOnlyList<(string Path, bool Beneath)> Of(string folder)
    {
        try
        {
            if (GitReading.RepoOf(folder) is not { } repo ||
                CodeCommands.GitDirectory(repo) is not { } git)
            {
                return [];
            }

            var common = CodeCommands.CommonDirectory(git);
            List<(string Path, bool Beneath)> folders = [(git, false)];
            if (!Locations.Same(git, common))
            {
                folders.Add((common, false));
            }

            folders.Add((Path.Combine(common, "refs"), true));
            return folders;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Whether a change to a file of a folder of <see cref="Of"/> changes what is said of the
    /// repository. Not a lock, which git makes to write the file it is named for, nor what it
    /// keeps of its own work, its logs and the message last typed, as a fetch or a reading of it
    /// would have the repository read again for nothing.
    /// </summary>
    public static bool Matters(string folder, string path)
    {
        var name = Path.GetRelativePath(folder, path);
        if (name.EndsWith(".lock", StringComparison.Ordinal))
        {
            return false;
        }

        // All that is in refs is a branch, a tag or the stash.
        if (Path.GetFileName(folder) == "refs")
        {
            return true;
        }

        return name is
            "index" or
            "HEAD" or
            "packed-refs" or
            "MERGE_HEAD" or
            "CHERRY_PICK_HEAD" or
            "REVERT_HEAD" or
            "rebase-merge" or
            "rebase-apply";
    }
}
