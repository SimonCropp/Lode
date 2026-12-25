/// <summary>
/// A merge, a rebase or a cherry-pick stopped part way by a conflict, over a repository made for
/// the test: what the Changes pane says of it, a file settled by taking one side's or marked as
/// resolved, and the whole gone on with or aborted, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ConflictTests
{
    [Test]
    public async Task AMergeStoppedByAConflictSaysSoOverTheFiles()
    {
        using var window = TestWindow.Open();
        await Merging(window);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes (2)  History  [xmark]
                  [exclamationmark.triangle]  Merging feature into main: 1 file left in conflict
                  Abort Merge
                  2 changed files
                  C  readme.md  1 conflict
                  A  theirs.txt
                  Merge branch 'feature'  [person.badge.plus]
                  Description
                  Commit Merge
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task WithAFileInConflictNothingIsCommitted()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("Commit Merge");

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Ours");

        window.Run(Browser.Command.Commit);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: 1 file left in conflict"]);
    }

    [Test]
    public async Task AFileInConflictOffersEachSidesFile()
    {
        using var window = TestWindow.Open();
        await Merging(window);
        window.Run(Browser.Command.ShowChanges);

        window.RightClickAt(window.Find("readme.md", last: true));

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Use the File from main | Use the File from feature | Mark as Resolved (greyed) | - | Open | Reveal in Finder | Copy Path | - | Ignore File | Ignore All .md Files"]);
    }

    [Test]
    public async Task UsingOneSidesFileSettlesItAndTheMergeCanBeCommitted()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(9);

        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();

        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Theirs");
        await Assert.That(window.Pane()).Contains("Merging feature into main: no conflicts left");

        window.Click("Commit Merge");
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Merge branch 'feature'");
        await Assert.That(await repo.Git("rev-list", "--count", "--merges", "HEAD")).IsEqualTo("1");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(window.Pane()).DoesNotContain("Merging");
        await Assert.That(window.Head.Log.Count).IsEqualTo(1);
    }

    [Test]
    public async Task UsingOurOwnKeepsTheBranchesFile()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(8);

        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();

        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Ours");
        await Assert.That(await repo.Git("diff", "--name-only", "--diff-filter=U")).IsEqualTo("");
    }

    [Test]
    public async Task SettledByHandAFileIsMarkedAsResolved()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        await repo.Write("readme.md", "Both");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(10);

        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Use the File from main | Use the File from feature | Mark as Resolved | -");
        await Assert.That(await repo.Git("diff", "--name-only", "--diff-filter=U")).IsEqualTo("");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Both");
    }

    [Test]
    public async Task AbortAsksThenPutsTheBranchBackAsItWas()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Abort Merge");
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Abort the merge?"]);
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Ours");
        await Assert.That(window.Pane()).DoesNotContain("Merging");
    }

    [Test]
    public async Task AbortLeftAtItsQuestionLeavesTheMergeAsItIs()
    {
        using var window = TestWindow.Open();
        var repo = await Merging(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("Abort Merge");

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("diff", "--name-only", "--diff-filter=U")).IsEqualTo("readme.md");
    }

    [Test]
    public async Task ARebaseStoppedByAConflictIsGoneOnWithOnceItIsSettled()
    {
        using var window = TestWindow.Open();
        var repo = await Diverged(window);
        await repo.Git("switch", "--quiet", "feature");
        await Fails(repo, "rebase", "main");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains("[exclamationmark.triangle]  Rebasing feature onto main: 1 file left in conflict\n  Continue Rebase  Abort Rebase");

        // Part way through a rebase git's own side is what it goes onto.
        window.RightClickAt(window.Find("readme.md", last: true));
        await Assert.That(window.Head.Log[0]).StartsWith("menu: Use the File from main | Use the File from feature | ");

        window.Head.MenuAnswers.Enqueue(9);
        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();
        window.Click("Continue Rebase");
        await window.GitDone();

        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Theirs\nOurs\nInitial");
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Theirs");
        await Assert.That(window.Pane()).DoesNotContain("Rebasing");
    }

    [Test]
    public async Task ARebaseIsAbortedBackToTheBranchAsItWas()
    {
        using var window = TestWindow.Open();
        var repo = await Diverged(window);
        await repo.Git("switch", "--quiet", "feature");
        await Fails(repo, "rebase", "main");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Abort Rebase");
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Abort the rebase?"]);
        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Theirs\nInitial");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
    }

    [Test]
    public async Task ACherryPickStoppedByAConflictIsGoneOnWith()
    {
        using var window = TestWindow.Open();
        var repo = await Diverged(window);
        var picked = await repo.Git("rev-parse", "--short=7", "feature");
        await Fails(repo, "cherry-pick", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains($"Cherry-picking {picked} onto main: 1 file left in conflict\n  Continue Cherry-pick  Abort Cherry-pick");

        window.Head.MenuAnswers.Enqueue(9);
        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();
        window.Click("Continue Cherry-pick");
        await window.GitDone();

        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Theirs\nOurs\nInitial");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
    }

    [Test]
    public async Task AFileOneSideDeletedOffersTheDeletion()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("switch", "--quiet", "-c", "feature");
        await repo.Git("rm", "--quiet", "readme.md");
        await repo.Git("commit", "--quiet", "-m", "Theirs");
        await repo.Git("switch", "--quiet", "main");
        await repo.Commit("readme.md", "Ours", "Ours");
        await Fails(repo, "merge", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(9);

        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Use the File from main | Use the Deletion from feature | ");
        await Assert.That(repo.Has("readme.md")).IsFalse();
        await Assert.That(await repo.Git("diff", "--name-only", "--diff-filter=U")).IsEqualTo("");
    }

    [Test]
    public async Task AMergeInConflictBesideTheRows()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Merging(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);

        await Verify(window.Svg(), "svg");
    }

    // A git command that is to stop part way, which git says by failing.
    static async Task Fails(TestRepo repo, params string[] arguments)
    {
        try
        {
            await repo.Git(arguments);
        }
        catch (Exception)
        {
            return;
        }

        throw new("Expected git to stop at a conflict");
    }

    // main and feature each a commit on from the first, each with its own readme.
    static async Task<TestRepo> Diverged(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("switch", "--quiet", "-c", "feature");
        await repo.Write("theirs.txt", "Theirs");
        await repo.Write("readme.md", "Theirs");
        await repo.Git("add", "--all");
        await repo.Git("commit", "--quiet", "-m", "Theirs");
        await repo.Git("switch", "--quiet", "main");
        await repo.Commit("readme.md", "Ours", "Ours");
        return repo;
    }

    // feature merged into main, stopped at the readme both changed.
    internal static async Task<TestRepo> Merging(TestWindow window)
    {
        var repo = await Diverged(window);
        await Fails(repo, "merge", "feature");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
