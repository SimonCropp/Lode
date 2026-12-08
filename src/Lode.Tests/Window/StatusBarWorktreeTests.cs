using Scratch = CodeCommandsTests.Scratch;

/// <summary>
/// The status bar's worktree, before the branch: shown where the repository has others, by its
/// folder's name, with GitHub Desktop's entries on its right-click menu.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class StatusBarWorktreeTests
{
    static StatusBar Bar(Form window) =>
        new(window, new(), Updates.Instance, () => null, _ => { }, _ => { }, _ => { }, _ => { });

    // Not for a repository alone, nor outside one; for one with others, its folder's name.
    [Test]
    public async Task ShowsWhereThereAreOthers()
    {
        using var window = new Form();
        using var bar = Bar(window);
        var worktree = bar.Strip.Items["worktree"]!;
        var state = new GitState("main", "1234567", 0, 0, []);

        bar.ShowRepo(@"C:\Code\OfficeHost", state, null);
        var alone = worktree.Available;
        bar.ShowRepo(@"C:\Code\OfficeHost", state with { Worktrees = 2 }, null);
        var withOthers = (worktree.Available, worktree.Text, bar.ShowsWorktrees);
        bar.ShowRepo(null, null, null);
        var outside = (worktree.Available, bar.ShowsWorktrees);

        await Assert.That(alone).IsFalse();
        await Assert.That(withOthers).IsEqualTo((true, "OfficeHost", true));
        await Assert.That(outside).IsEqualTo((false, false));
    }

    // New worktree…, then the worktree's own, as GitHub Desktop's Current worktree has them: one
    // added can be renamed and deleted, the main one can't.
    [Test]
    public async Task RightClickEntries()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        using var window = new Form();
        using var bar = Bar(window);
        var worktree = bar.Strip.Items["worktree"]!;

        bar.ShowRepo(tree, GitState.FromGit(tree, Cancel.None), null);
        var added = bar.CommandsFor(worktree).Select(_ => _?.Text).ToList();
        bar.ShowRepo(repo, GitState.FromGit(repo, Cancel.None), null);
        var main = bar.CommandsFor(worktree).Select(_ => _?.Text).ToList();

        await Assert.That(added).IsEquivalentTo(["New worktree…", null, "Copy worktree name", "Copy worktree path", null, "Rename…", "Delete…"], CollectionOrdering.Matching);
        await Assert.That(main).IsEquivalentTo(["New worktree…", null, "Copy worktree name", "Copy worktree path"], CollectionOrdering.Matching);
    }

#if DEBUG
    // As OfficeHost's worktree shows: the worktree a coding agent added, before its branch, with
    // a change and the branch not yet published. Pixels depend on the machine, so only in Debug,
    // as MainFormTests are.
    [Test]
    public async Task Capture()
    {
        using var window = new Form
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            ClientSize = new(640, 60)
        };
        using var bar = Bar(window);
        window.Controls.Add(bar.Strip);
        window.Show();
        bar.ShowRepo(WorktreePickerTests.Agent, WorktreePickerTests.AgentState, null);
        Application.DoEvents();

        await Verify(bar.Strip);
    }
#endif
}
