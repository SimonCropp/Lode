/// <summary>
/// What the server tells an assistant when it connects, before it has read a single tool. An
/// assistant that defers its tools sees only their names until one is needed, so without this
/// "what haven't I pushed?" is matched against a few names, and inside a repository reads just
/// as well as a question for git itself, of that repository alone. It goes to every session, so
/// it holds only what the tool descriptions can't say for themselves: which questions are
/// Lode's, and how the tools lead into each other.
/// </summary>
static class McpInstructions
{
    public const string Text =
        """
        Lode is the user's file manager and git client on Windows. Its tools work on the user's repositories, every one in the code folder chosen in Lode's Options unless a folder is given. Questions across those repositories usually mean these, even when Lode is not named: "what haven't I pushed?", "which repositories have uncommitted changes?", "what's out of date?", "which branches can I delete?".

        list_repositories says where each repository stands, as Lode's Git column does: its branch, changes not committed, commits to push and to pull, and, in a fork, how far behind upstream it is. Those with nothing to say are only counted unless includeClean is passed. Like every tool here, it reads what git has, as it last fetched, which Lode does in the background while it runs: behind counts only what has been fetched.

        list_stale_branches and delete_branches are Lode's Clean up branches: they weigh each repository's local branches and say which look done with, and why. Start from list_stale_branches. A branch looks done with where nothing would be lost, or its remote let it go: merged into the default branch; its changes in it already, squash-merged say; deleted from its remote, as a merged pull request's branch is; or stale, no commit for staleDays, with every commit on its remote. Never one with changes stashed for it. The default branch, those kept for good (main, master, develop and the like), and those checked out, here or in another worktree, are neither listed nor deleted. How each stands with its remote is as git last fetched it.

        Use delete_branches only when the user asks to delete branches, naming those it will delete. It deletes them here only, unless fromRemote, which deletes each from its remote too, for everyone. A branch whose losesCommits is true has commits no other branch has: say so before deleting it. Git says the commit each deleted branch was at, which is what gets one back, so pass that on.
        """;
}
