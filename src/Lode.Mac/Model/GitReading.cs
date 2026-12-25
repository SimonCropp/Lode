/// <summary>
/// What git says of a folder: the repository it is in and that repository's state, or, where it
/// is in none, the states of the repositories it lists, as a folder of clones does. Read off the
/// main thread, since either can take a while.
/// </summary>
sealed record GitReading(string? Repo, GitState? State, GitCells Cells)
{
    public static GitReading None { get; } = new(null, null, GitCells.None);

    /// <summary>
    /// Whether a repository the folder lists has a tag, and whether one has a version: what
    /// the Tag and Version columns show for, as neither has anything to say otherwise.
    /// </summary>
    public bool Tagged { get; private init; }

    public bool Versioned { get; private init; }

    public static GitReading Read(string folder, GitState.Reader reader)
    {
        // A zip is no folder to git, wherever it is: one in a repository has none of the
        // repository's commands.
        if (Zip.IsArchivePath(folder))
        {
            return None;
        }

        try
        {
            if (RepoOf(folder) is { } repo)
            {
                var state = reader(repo, Cancel.None);
                return new(repo, state, new(new Dictionary<string, GitState>(), repo, state));
            }

            var states = new ConcurrentDictionary<string, GitState>();
            var repos = Directory.EnumerateDirectories(folder).Where(CodeCommands.IsRepo);
            Parallel.ForEach(
                repos,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = 4
                },
                _ =>
                {
                    if (reader(_, Cancel.None) is { } state)
                    {
                        states[_] = state;
                    }
                });
            if (states.IsEmpty)
            {
                return None;
            }

            return new(null, null, new(states, null, null))
            {
                Tagged = states.Values.Any(_ => _.Tag != null),
                Versioned = states.Values.Any(_ => _.Version != null)
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return None;
        }
    }

    /// <summary>
    /// The top of the repository <paramref name="folder"/> is in: the nearest folder up from it
    /// that holds a .git.
    /// </summary>
    internal static string? RepoOf(string folder)
    {
        for (var current = folder; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if (CodeCommands.IsRepo(current))
            {
                return current;
            }
        }

        return null;
    }
}
