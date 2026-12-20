using ModelContextProtocol;

/// <summary>
/// The folder an MCP tool works in, and the repositories in it: the folder given, or the code
/// folder chosen in Lode's Options, with its repositories found as the Git menu finds a folder's
/// (<see cref="CodeCommands.FindRepos(string, string?)"/>). Each fault is thrown as an
/// <see cref="McpException"/>, whose message the SDK passes on to the assistant, where any other
/// it replaces with "An error occurred".
/// </summary>
static class ToolFolders
{
    /// <summary>
    /// The folder to look for repositories in, as a full path: the one given, or the code folder.
    /// </summary>
    public static string Resolve(string? folder, string? codeFolder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            if (codeFolder == null)
            {
                throw new McpException("No code folder is chosen in Lode's Options, so pass folder: a repository, or a folder holding repositories.");
            }

            if (!Directory.Exists(codeFolder))
            {
                throw new McpException($"The code folder chosen in Lode's Options, {codeFolder}, isn't there: renamed, moved or deleted. Pass folder, or choose another code folder on the Code page of Options.");
            }

            return FullPath(codeFolder);
        }

        var full = FullPath(folder);
        if (!Directory.Exists(full))
        {
            throw new McpException($"There is no folder {full}.");
        }

        return full;
    }

    /// <summary>
    /// The repository <paramref name="root"/> is in, or those it holds, up to two levels down.
    /// None is said, rather than answered with an empty list an assistant would take for nothing
    /// to report.
    /// </summary>
    public static List<string> Repos(string root, string? codeFolder)
    {
        var found = CodeCommands.FindRepos(root, codeFolder);
        if (found.Count == 0)
        {
            throw new McpException($"{root} is no git repository, and holds none, up to two levels down.");
        }

        return found;
    }

    /// <summary>
    /// <paramref name="read"/> of each repository, several at once, as the Git menu runs git in
    /// them, telling the assistant how many are read as each is, where it asked to be told: over
    /// a code folder of 186 repositories, a call could take 15 seconds, which with nothing said
    /// looked hung. In the order given. Cancelled, those not yet started aren't.
    /// </summary>
    public static Task<List<T>> ReadEach<T>(IReadOnlyList<string> repos, Func<string, T> read, IProgress<ProgressNotificationValue>? progress, Cancel cancel)
        where T : class =>
        Task.Run(
            () => CodeCommands.InParallel(
                repos,
                read,
                _ => progress?.Report(
                    new()
                    {
                        Progress = _,
                        Total = repos.Count,
                        Message = $"{_} of {repos.Count} repositories read"
                    }),
                cancel),
            cancel);

    public static string FullPath(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception)
            when (
                exception is
                    ArgumentException or
                    NotSupportedException or
                    PathTooLongException)
        {
            throw new McpException($"{path} isn't a path: {exception.Message}");
        }
    }
}
