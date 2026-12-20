using ModelContextProtocol;
using ModelContextProtocol.Server;

/// <summary>
/// The Git column as an MCP tool: where each repository stands, read as the folder list reads it
/// (<see cref="InProcessState.FromFaster"/>), from the files git keeps, in the server's own
/// process, with git run only for a repository that can't be read that way. Nothing is fetched
/// first, so it is as git last fetched, which Lode does in the background while it runs.
/// </summary>
[McpServerToolType]
sealed class RepositoryTools(ToolContext context)
{
    /// <summary>
    /// The repositories listed, in the order of their paths, and how many with nothing to say
    /// were left out.
    /// </summary>
    public sealed record RepositoryList(
        string Folder,
        List<RepositoryState> Repositories,
        int CleanLeftOut);

    /// <summary>
    /// Where a repository stands, as the Git column says it: the branch, or the commit when
    /// detached, and the branch it tracks; then each of the rest only where there is something to
    /// say, as a code folder can hold hundreds of repositories, and a count of none on each made
    /// the list longer for nothing.
    /// </summary>
    public sealed record RepositoryState(
        string Repository,
        string? Branch,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? DetachedAt = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Upstream = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool UpstreamGone = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool Unpublished = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool NoCommits = false,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        int Changes = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        int Ahead = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        int Behind = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        int ForkBehind = 0,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Tag = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Version = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? Error = null);

    [McpServerTool(Name = "list_repositories", ReadOnly = true, OpenWorld = false, UseStructuredContent = true)]
    [Description("Lists where each repository of the code folder chosen in Lode's Options, or of the folder given, stands, as Lode's Git column shows it: the branch checked out (or detachedAt, the commit, when detached), and upstream, the branch it tracks. Then, each only where there is something to say: changes not committed, staged or not, new files included; ahead, commits to push; behind, commits to pull; unpublished, a branch yet to be pushed to origin; upstreamGone, the branch it tracks deleted from the remote, as a merged pull request's is; noCommits; forkBehind, in a fork, the commits upstream's default branch has that it hasn't; and its most recent tag and version. Repositories with nothing to commit, push, pull or bring in from upstream are counted in cleanLeftOut unless includeClean lists them too. A worktree is listed as a repository of its own. Reads only what git has here, as it last fetched, running nothing on a remote, so commits pushed from elsewhere since count as behind only once fetched.")]
    public async Task<RepositoryList> ListRepositories(
        [Description("A repository, or a folder holding repositories, up to two levels down. Defaults to the code folder chosen in Lode's Options.")]
        string? folder = null,
        [Description("Also list the repositories with nothing to commit, push, pull or bring in from upstream. Defaults to false.")]
        bool includeClean = false,
        IProgress<ProgressNotificationValue>? progress = null,
        Cancel cancel = default)
    {
        var settings = context.ReadSettings() ?? new();
        var root = ToolFolders.Resolve(folder, settings.CodeDirectory);
        var repos = ToolFolders.Repos(root, settings.CodeDirectory);
        var read = await ToolFolders.ReadEach(
            repos,
            _ => new Read(_, InProcessState.FromFaster(_, cancel)),
            progress,
            cancel);
        cancel.ThrowIfCancellationRequested();

        var clean = 0;
        var listed = new List<RepositoryState>();
        foreach (var (repo, state) in read)
        {
            if (state == null)
            {
                listed.Add(new(repo, null, Error: "Couldn't be read, by git either: a clone still under way, say, or a repository git won't open."));
                continue;
            }

            if (!includeClean &&
                IsClean(state))
            {
                clean++;
                continue;
            }

            listed.Add(Describe(repo, state));
        }

        return new(root, listed, clean);
    }

    // A repository read, or not, by its path: InParallel keeps only those given, and null would
    // have lost which repository couldn't be read.
    sealed record Read(string Repo, GitState? State);

    /// <summary>
    /// Whether the repository has nothing to say beside its branch: on one, with commits, nothing
    /// to commit, push, pull, publish or bring in from upstream, and the branch it tracks there
    /// still, where it tracks one.
    /// </summary>
    internal static bool IsClean(GitState state) =>
        state is
        {
            Branch: not null,
            Commit: not null,
            Changes: 0,
            Ahead: 0,
            Behind: 0,
            ForkBehind: 0,
            Unpublished: false,
            UpstreamGone: false
        };

    static RepositoryState Describe(string repo, GitState state)
    {
        string? detachedAt = null;
        if (state is {Branch: null, Commit: { } commit})
        {
            detachedAt = commit[..Math.Min(commit.Length, 7)];
        }

        return new(
            repo,
            state.Branch,
            detachedAt,
            state.UpstreamName,
            state.UpstreamGone,
            state.Unpublished,
            state.Commit == null,
            state.Changes,
            state.Ahead,
            state.Behind,
            state.ForkBehind,
            state.Tag,
            state.Version);
    }
}
