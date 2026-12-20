using ModelContextProtocol;
using ModelContextProtocol.Server;

/// <summary>
/// Clean up branches, as MCP tools: the local branches of the user's repositories weighed as the
/// dialog weighs them (<see cref="BranchCleanup"/>), and those named deleted. Nothing is ticked
/// for the assistant, as nothing starts ticked in the dialog: it lists, and deletes only the
/// branches it names, each weighed again first, so one the dialog wouldn't list, the default
/// branch, one kept for good, or one checked out since, is refused rather than deleted, whatever
/// it was told.
/// </summary>
[McpServerToolType]
sealed class BranchTools(BranchTools.Context context)
{
    /// <summary>
    /// The user's options, read at each call, and the time a branch's last commit is told
    /// against.
    /// </summary>
    public sealed record Context(Func<Settings?> ReadSettings, TimeProvider Time);

    /// <summary>
    /// The branches listed, those of each repository together, oldest commit first, and how many
    /// were weighed and left out.
    /// </summary>
    public sealed record StaleBranches(
        string Folder,
        int StaleDays,
        List<RepositoryBranches> Repositories,
        int NotSuggestedLeftOut,
        int RemoteOnlyLeftOut);

    /// <summary>
    /// A repository's branches listed, or, where git failed, why there are none. One with none
    /// to list, and nothing wrong, isn't there at all.
    /// </summary>
    public sealed record RepositoryBranches(
        string Repository,
        string? DefaultBranch,
        List<StaleBranch> Branches,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Error = null);

    /// <summary>
    /// A branch as the dialog weighs it: the day it was last committed to, how far it is from the
    /// default branch, and whether it looks done with and why. Then, only where there is something
    /// to say, that deleting it would leave commits of it on no other, and the remote branch
    /// deleting it from its remote too would delete. Not the dialog's column for how it stands
    /// with its remote, which, for one that looks done with, said again what why and
    /// remoteToDelete do, and made a list a sixth longer: a code folder had 325 branches to list,
    /// near the most an assistant takes from one call.
    /// </summary>
    public sealed record StaleBranch(
        string Name,
        string? LastCommit,
        string FromDefault,
        bool Suggested,
        string Why,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool LosesCommits = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? RemoteToDelete = null);

    public sealed record BranchToDelete(
        [property: Description("The repository's path, as list_stale_branches gives it.")]
        string Repository,
        [property: Description("The branch's name, as list_stale_branches gives it: origin/feature for one only on the remote.")]
        string Name);

    /// <summary>
    /// What deleting did: what git said in each repository, the commit each branch was at among
    /// it, and the branches refused, with why.
    /// </summary>
    public sealed record Deleted(
        string Summary,
        List<DeletedIn> Repositories,
        List<Refusal> Refused);

    public sealed record DeletedIn(string Repository, bool Succeeded, string Output);

    public sealed record Refusal(string Repository, string Name, string Why);

    [McpServerTool(Name = "list_stale_branches", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Lists the local branches that look done with, in every repository of the code folder chosen in Lode's Options, or of the folder given, as Lode's Clean up branches weighs them: merged into the default branch, their changes in it already (squash-merged), deleted from their remote, or stale with every commit on their remote. Each says the day it was last committed to, how far it is from the default branch, why it looks done with, whether deleting it loses commits no other branch has (losesCommits, left out where false), and the remote branch fromRemote would delete with it (remoteToDelete, left out where none). Oldest commit first, under its repository. The rest are counted in notSuggestedLeftOut unless includeAll lists them too, each saying why it doesn't look done with. The default branch, branches kept for good and those checked out are never listed. Reads only what git has here, as it last fetched, running nothing on a remote.")]
    public async Task<StaleBranches> ListStaleBranches(
        [Description("A repository, or a folder holding repositories, up to two levels down. Defaults to the code folder chosen in Lode's Options.")]
        string? folder = null,
        [Description("Days without a commit that make a branch stale. Defaults to Stale after in Lode's Clean up branches, 90 at first.")]
        int? staleDays = null,
        [Description("Also list the branches that don't look done with, each saying why not. Defaults to false.")]
        bool includeAll = false,
        [Description("Also weigh and list origin's branches that no local branch tracks, named as origin/feature, which only deleting from the remote deletes. Otherwise they are only counted, in remoteOnlyLeftOut. Defaults to false.")]
        bool includeRemoteOnly = false,
        IProgress<ProgressNotificationValue>? progress = null,
        Cancel cancel = default)
    {
        var settings = context.ReadSettings() ?? new();
        var root = FolderToRead(folder, settings.CodeDirectory);
        var days = Math.Max(1, staleDays ?? settings.BranchStaleDays);

        // A repository and its worktrees share their branches, so only the first of them is
        // read, or each branch would be listed once for each, as the dialog reads them.
        var found = CodeCommands.FindRepos(root, settings.CodeDirectory);
        if (found.Count == 0)
        {
            throw new McpException($"{root} is no git repository, and holds none, up to two levels down.");
        }

        var repos = CodeCommands.SharingRepository(found)
            .Select(_ => found[_[0]])
            .ToList();
        var listings = await Task.Run(
            () => CodeCommands.InParallel(
                repos,
                _ => BranchCleanup.Read(_, cancel, weighRemote: includeRemoteOnly),
                _ => progress?.Report(
                    new()
                    {
                        Progress = _,
                        Total = repos.Count,
                        Message = $"{_} of {repos.Count} repositories read"
                    }),
                cancel),
            cancel);
        cancel.ThrowIfCancellationRequested();

        var now = context.Time.GetUtcNow();
        var notSuggested = 0;
        var remoteOnly = 0;
        var repositories = new List<RepositoryBranches>();
        foreach (var listing in listings)
        {
            if (listing.Error != null)
            {
                repositories.Add(new(listing.Repo, null, [], listing.Error));
                continue;
            }

            remoteOnly += listing.RemoteLeftOut;
            var branches = new List<StaleBranch>();
            foreach (var branch in listing.Branches)
            {
                var suggestion = BranchCleanup.Suggest(branch, days, now);
                if (!suggestion.Delete &&
                    !includeAll)
                {
                    notSuggested++;
                    continue;
                }

                branches.Add(
                    new(
                        branch.Name,
                        Day(branch.Committed),
                        BranchCleanup.Difference(branch),
                        suggestion.Delete,
                        suggestion.Why,
                        BranchCleanup.LosesCommits(branch),
                        BranchCleanup.RemoteToDelete(branch)));
            }

            if (branches.Count > 0)
            {
                repositories.Add(new(listing.Repo, listing.Branches[0].Default, branches, null));
            }
        }

        return new(root, days, repositories, notSuggested, remoteOnly);
    }

    // The day of a commit, here, as 2026-12-20: a time to the second, in the committer's zone,
    // and how long ago beside it, made each branch half as long again, to say no more.
    string? Day(DateTimeOffset? committed)
    {
        if (committed is not { } at)
        {
            return null;
        }

        return TimeZoneInfo.ConvertTime(at, context.Time.LocalTimeZone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    [McpServerTool(Name = "delete_branches", Destructive = true, UseStructuredContent = true)]
    [Description("Deletes the branches named, as Lode's Clean up branches deletes those ticked: here only, unless fromRemote. Use only when the user asks for branches to be deleted. Each is weighed again first, so one list_stale_branches wouldn't list, the default branch, one kept for good, or one checked out here or in another worktree, is refused, with why, rather than deleted. A branch is deleted whether it looks done with or not, and whatever commits it has, so name one whose losesCommits is true to the user first. Git says the commit each was at, which is what gets one back: pass that on.")]
    public static async Task<Deleted> DeleteBranches(
        [Description("The branches to delete, each by its repository and name, as list_stale_branches gives them.")]
        List<BranchToDelete> branches,
        [Description("Also delete each from its remote, where list_stale_branches gives a remoteToDelete for it: for everyone, not only here. Needed for those only on the remote. Defaults to false.")]
        bool fromRemote = false,
        Cancel cancel = default)
    {
        if (branches.Count == 0)
        {
            throw new McpException("Name the branches to delete.");
        }

        var byRepo = branches
            .GroupBy(_ => RepositoryToDeleteIn(_.Repository), StringComparer.OrdinalIgnoreCase)
            .ToList();
        var listings = await Task.Run(
            () => CodeCommands.InParallel(byRepo, _ => ReadToDelete(_.Key, _, fromRemote, cancel), cancel: cancel),
            cancel);
        cancel.ThrowIfCancellationRequested();

        var picked = new List<BranchCleanup.Branch>();
        var refused = new List<Refusal>();
        for (var i = 0; i < byRepo.Count; i++)
        {
            var listing = listings[i];
            var names = byRepo[i]
                .Select(_ => _.Name)
                .Distinct(StringComparer.Ordinal);
            foreach (var name in names)
            {
                if (listing.Error != null)
                {
                    refused.Add(new(listing.Repo, name, $"Couldn't read the branches: {listing.Error}"));
                    continue;
                }

                if (listing.Branches.FirstOrDefault(_ => _.Name == name) is { } branch)
                {
                    picked.Add(branch);
                    continue;
                }

                refused.Add(new(listing.Repo, name, WhyNotListed(listing.Repo, name, fromRemote, cancel)));
            }
        }

        if (picked.Count == 0)
        {
            return new("Nothing deleted", [], refused);
        }

        var results = await BranchCleanup.Delete(picked, fromRemote, null, cancel);
        var remoteDeleted = 0;
        if (fromRemote)
        {
            remoteDeleted = picked.Count(_ => BranchCleanup.RemoteToDelete(_) != null);
        }

        var outcome = BranchCleanup.Outcome(results, picked.Count, remoteDeleted);
        return new(
            outcome.Summary,
            results
                .Select(_ => new DeletedIn(_.Repo, _.Succeeded, _.Output))
                .ToList(),
            refused);
    }

    // The folder to look for repositories in, as a full path: the one given, or the code folder.
    static string FolderToRead(string? folder, string? codeFolder)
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

            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(codeFolder));
        }

        var full = FullPath(folder);
        if (!Directory.Exists(full))
        {
            throw new McpException($"There is no folder {full}.");
        }

        return full;
    }

    // The repository a branch to delete is in, as a full path, which has to be the repository
    // itself, as list_stale_branches gives it, not a folder in it: git deleting from a folder in
    // one deletes the same branches, but nothing would say which repository they were of.
    static string RepositoryToDeleteIn(string repository)
    {
        var full = FullPath(repository);
        if (!Directory.Exists(full) ||
            !CodeCommands.IsRepo(full))
        {
            throw new McpException($"{full} isn't a git repository: pass each branch's repository as list_stale_branches gives it.");
        }

        return full;
    }

    static string FullPath(string path)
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

    // The repository's branches weighed again, to delete those named. The remote branches no
    // local branch tracks too, only where they're to go from the remote and one named isn't
    // local: weighing them all, for a remote with hundreds, was a wait to delete one local one.
    static BranchCleanup.Listing ReadToDelete(string repo, IEnumerable<BranchToDelete> named, bool fromRemote, Cancel cancel)
    {
        var listing = BranchCleanup.Read(repo, cancel, weighRemote: false);
        if (fromRemote &&
            listing is {Error: null, RemoteLeftOut: > 0} &&
            named.Any(_ => listing.Branches.All(branch => branch.Name != _.Name)))
        {
            return BranchCleanup.Read(repo, cancel);
        }

        return listing;
    }

    // Why a branch named isn't one Clean up branches lists: there, but never deleted from here,
    // a local branch or a remote one, or not there at all.
    static string WhyNotListed(string repo, string name, bool fromRemote, Cancel cancel)
    {
        if (RefExists(repo, $"refs/heads/{name}", cancel))
        {
            return "Kept for good, as the default branch, main, master, develop and the like are, or checked out, here or in another worktree, so never deleted from here.";
        }

        if (!RefExists(repo, $"refs/remotes/{name}", cancel))
        {
            return "No branch of that name. Names are case sensitive, as list_stale_branches gives them.";
        }

        if (!fromRemote)
        {
            return "A remote branch, which can only be deleted from the remote: pass fromRemote.";
        }

        return "A remote branch never deleted on its own: one a local branch tracks, which goes with that branch under fromRemote, one kept for good, or one of a remote other than origin.";
    }

    static bool RefExists(string repo, string reference, Cancel cancel) =>
        CodeCommands.GitOutput(repo, cancel, ["rev-parse", "--verify", "--quiet", reference]).Succeeded;
}
