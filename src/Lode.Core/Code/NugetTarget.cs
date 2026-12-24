/// <summary>
/// A folder PackageUpdateLib is run over, for Update NuGets and Preview NuGet updates. It goes
/// through everything in the folder but forks and worktrees, with no way to say what else to leave,
/// so a folder holding repositories excluded from package updates is run over a part at a time,
/// around them.
/// </summary>
/// <param name="Folder">The folder run over.</param>
/// <param name="Found">Whether it was found in the folder picked, or is one of several picked,
/// rather than picked alone, so a fork or a worktree is skipped, as not being what was picked.</param>
/// <param name="Excluded">The excluded repositories still in it, where it can't be run over a part
/// at a time: what is found in them is left out of what was found.</param>
sealed record NugetTarget(string Folder, bool Found, IReadOnlyList<string> Excluded)
{
    /// <summary>
    /// What to run over for <paramref name="folders"/>, none inside another, but where one of
    /// <paramref name="excluded"/> is between them. One that is excluded, or is in one that is, was
    /// picked all the same, so is run over: only those further in are left out.
    /// </summary>
    public static List<NugetTarget> For(IReadOnlyList<string> folders, IReadOnlyList<string> excluded)
    {
        var several = folders.Count > 1;
        return folders
            .SelectMany(folder => Around(
                folder,
                several,
                [.. excluded.Where(_ => !Locations.Same(_, folder) && Locations.IsWithin(_, folder))]))
            .ToList();
    }

    // The folder, or where it holds excluded ones, each folder in it that isn't one, those holding
    // others gone into in turn.
    static IEnumerable<NugetTarget> Around(string folder, bool found, IReadOnlyList<string> excluded)
    {
        if (excluded.Count == 0 ||
            Parts(folder) is not { } parts)
        {
            return [new(folder, found, excluded)];
        }

        return parts
            .Where(part => !excluded.Any(_ => Locations.Same(_, part)))
            .SelectMany(part => Around(
                part,
                true,
                [.. excluded.Where(_ => Locations.IsWithin(_, part))]));
    }

    // The folders in one that can be run over each on its own, or null where they can't be, or it
    // can't be read, which running over it then says. Not in a repository, whose solutions take their
    // versions from the Directory.Packages.props at its root, where running over a folder in it looks
    // no higher than that folder, nor where the folder has files of its own to update, which only
    // running over all of it finds.
    static List<string>? Parts(string folder)
    {
        if (CodeCommands.RepoContaining(folder, Path.GetPathRoot(folder) ?? folder) != null)
        {
            return null;
        }

        try
        {
            var directory = new DirectoryInfo(folder);
            if (directory
                .EnumerateFiles()
                .Any(_ => IsUpdated(_.Name)))
            {
                return null;
            }

            // Those PackageUpdateLib never looks in, it still would, one given it.
            return directory
                .EnumerateDirectories()
                .Where(_ => !_.Name.Equals("node_modules", StringComparison.OrdinalIgnoreCase))
                .Select(_ => _.FullName)
                .ToList();
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    static bool IsUpdated(string name) =>
        name.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
        name.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Directory.Packages.props", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("dotnet-tools.json", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Updates everything in the folder but the excluded repositories. With those still in it,
    /// what there is to update is found first, and all but theirs then made: those whose version
    /// has reached nuget.config's minimum publish age, as an update makes no others.
    /// </summary>
    public async Task<UpdateResult> Update(bool build, IProgress<UpdateProgress>? progress)
    {
        if (Excluded.Count == 0)
        {
            return await PackageUpdater.Run(Folder, null, build, progress, null, Found);
        }

        var preview = await Preview(progress);
        var now = DateTimeOffset.UtcNow;
        var picked = preview.Changes
            .Where(_ => !Excludes(_) &&
                        HasReachedMinPublishAge(_, 0, now))
            .ToList();
        return await Apply(picked, build, progress);
    }

    public Task<UpdateResult> Preview(IProgress<UpdateProgress>? progress) =>
        PackageUpdater.Preview(Folder, null, progress, null, Found);

    public Task<UpdateResult> Apply(IReadOnlyList<PackageChange> picked, bool build, IProgress<UpdateProgress>? progress) =>
        PackageUpdater.Apply(Folder, picked, build, progress, null, Found);

    /// <summary>
    /// Whether a change is to a file in an excluded repository, a project a migration changes too.
    /// </summary>
    public bool Excludes(PackageChange change) =>
        Excludes(change.File) ||
        change.Projects.Any(Excludes);

    public bool Excludes(string file) =>
        Excluded.Any(_ => Locations.IsWithin(file, _));

    /// <summary>
    /// Whether <paramref name="change"/> moves to a version that has reached the minimum publish age
    /// it is held to, from when it was published to <paramref name="now"/>: nuget.config's, where it
    /// sets one for its source, which PackageUpdateLib offers a version that hasn't reached all the
    /// same, where it is newer than any that has, so it can be picked knowingly; otherwise
    /// <paramref name="hours"/>. One exempt, or held to none, has. One whose source doesn't say when
    /// it was published never has, as NuGet doesn't take it to have either.
    /// </summary>
    internal static bool HasReachedMinPublishAge(PackageChange change, int hours, DateTimeOffset now)
    {
        var age = change.MinPublishAge ?? TimeSpan.FromHours(hours);
        if (age <= TimeSpan.Zero)
        {
            return true;
        }

        if (change.Published is not { } published)
        {
            return false;
        }

        return now - published >= age;
    }
}
