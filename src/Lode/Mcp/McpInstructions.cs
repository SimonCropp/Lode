/// <summary>
/// What the server tells an assistant when it connects, before it has read a single tool. An
/// assistant that defers its tools sees only their names until one is needed, so without this
/// "which of my branches can go?" is matched against two names, and inside a repository reads
/// just as well as a question for git itself. It goes to every session, so it holds only what the
/// tool descriptions can't say for themselves: what the branches are, and how the tools lead into
/// each other.
/// </summary>
static class McpInstructions
{
    public const string Text =
        """
        Lode is the user's file manager and git client on Windows. These tools are its Clean up branches: they weigh the local branches of the user's repositories, every one in the code folder chosen in Lode's Options unless a folder is given, and say which look done with, and why. Questions about stale, old, merged or leftover branches, or which branches can be deleted, usually mean these, even when Lode is not named.

        Start from list_stale_branches. A branch looks done with where nothing would be lost, or its remote let it go: merged into the default branch; its changes in it already, squash-merged say; deleted from its remote, as a merged pull request's branch is; or stale, no commit for staleDays, with every commit on its remote. Never one with changes stashed for it. The default branch, those kept for good (main, master, develop and the like), and those checked out, here or in another worktree, are neither listed nor deleted. How each stands with its remote is as git last fetched it.

        Use delete_branches only when the user asks to delete branches, naming those it will delete. It deletes them here only, unless fromRemote, which deletes each from its remote too, for everyone. A branch whose losesCommits is true has commits no other branch has: say so before deleting it. Git says the commit each deleted branch was at, which is what gets one back, so pass that on.
        """;
}
