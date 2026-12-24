/// <summary>
/// What git says of a folder: the repository it is in and that repository's state, or, where it
/// is in none, the states of the repositories it lists, as a folder of clones does. Read off the
/// main thread, since either can take a while.
/// </summary>
sealed record GitReading(string? Repo, GitState? State, GitCells Cells)
{
    public static GitReading None { get; } = new(null, null, GitCells.None);

    public static GitReading Read(string folder, GitState.Reader reader)
    {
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
            return states.IsEmpty ? None : new(null, null, new(states, null, null));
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
