/// <summary>
/// Merge into current branch, Squash and merge, and Rebase current branch: a branch is picked,
/// the picker says what that would do before anything is done, and the git installed does it.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class MergeTests
{
    [Test]
    public async Task ThePickerSaysWhatMergingTheRowWouldDo()
    {
        using var window = TestWindow.Open();
        await Ahead(window);

        window.Run(Browser.Command.Merge);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Merge into “main”
                  [magnifyingglass]  Filter branches
                  Long-lived branches
                > [arrow.triangle.branch]  develop  just now
                  Recent branches
                  [arrow.triangle.branch]  feature  just now
                  main is already up to date with develop.
                  Cancel  Merge
                """.Replace("\r\n", "\n"));

        window.Key(KeyCodes.Down);

        await Assert.That(window.Picker()).Contains("  This will merge 2 commits from feature into main.\n");
    }

    [Test]
    public async Task ABranchWithNothingToMergeIsNotMerged()
    {
        using var window = TestWindow.Open();
        await Ahead(window);
        window.Run(Browser.Command.Merge);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Browser.Picking).IsTrue();
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ReturnMergesTheBranchTheKeyboardIsOn()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        window.Run(Browser.Command.Merge);
        window.Type("feature");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Second on feature\nFirst on feature\nInitial");
        await Assert.That(window.Status).IsEqualTo("Merge done");
    }

    [Test]
    public async Task AClickReadsWhatARowWouldDoAndASecondMerges()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        window.Run(Browser.Command.Merge);

        window.Click("feature", last: true);

        await Assert.That(window.Browser.Picking).IsTrue();
        await Assert.That(window.Picker()).Contains("  This will merge 2 commits from feature into main.\n");

        window.Click("feature", clicks: 2, last: true);
        await window.GitDone();

        await Assert.That(repo.Has("second.txt")).IsTrue();
    }

    [Test]
    public async Task SquashAndMergeMakesOneCommitOfTheBranchs()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        window.Run(Browser.Command.Squash);
        window.Type("feature");

        await Assert.That(window.Picker()).Contains("Squash and Merge");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Squashed commit of the following:\nInitial");
        await Assert.That(await repo.Git("show", "--format=", "--name-only", "HEAD")).IsEqualTo("first.txt\nsecond.txt");
        await Assert.That(window.Status).IsEqualTo("Squash and merge done");
    }

    [Test]
    public async Task RebasePutsTheBranchsCommitsOnTheOnePicked()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        await repo.Commit("main.txt", "Main", "On main");
        await repo.Git("switch", "--quiet", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.Rebase);
        window.Type("main");

        await Assert.That(window.Picker()).Contains("Rebase “feature”");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Second on feature\nFirst on feature\nOn main\nInitial");
        await Assert.That(window.Status).IsEqualTo("Rebase done");
    }

    [Test]
    public async Task ARebaseThatRewritesWhatOriginHasAsksAboutAForcePush()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        await repo.Commit("main.txt", "Main", "On main");
        await repo.Git("switch", "--quiet", "feature");
        await repo.Git("push", "--quiet", "--set-upstream", "origin", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.Rebase);
        window.Type("main");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Force push “feature” after the rebase?"]);
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "feature")).IsEqualTo("Second on feature\nFirst on feature\nOn main\nInitial");
    }

    [Test]
    public async Task ARebaseLeftAtTheForcePushQuestionRebasesNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        await repo.Commit("main.txt", "Main", "On main");
        await repo.Git("switch", "--quiet", "feature");
        await repo.Git("push", "--quiet", "--set-upstream", "origin", "feature");
        window.Run(Browser.Command.Refresh);
        window.Head.AskAnswers.Enqueue(2);
        window.Run(Browser.Command.Rebase);
        window.Type("main");

        window.Key(KeyCodes.Return);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Second on feature\nFirst on feature\nInitial");
    }

    [Test]
    public async Task FromABranchsMenuItAsksWithWhatItWouldDo()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClickAt(window.Find("feature", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Merge into “main”: “feature”");
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("This will merge 2 commits from feature into main.");
        await Assert.That(repo.Has("second.txt")).IsTrue();
    }

    [Test]
    public async Task WithNoBranchCheckedOutItSaysSo()
    {
        using var window = TestWindow.Open();
        var repo = await Ahead(window);
        await repo.Git("switch", "--quiet", "--detach");
        window.Run(Browser.Command.Refresh);

        window.Run(Browser.Command.Merge);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Merge needs a branch checked out"]);
        await Assert.That(window.Browser.Picking).IsFalse();
    }

    [Test]
    public async Task WhatAMergeWouldDoOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Ahead(window);
        await repo.Dated();
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Merge);
        window.Key(KeyCodes.Down);

        await Verify(window.Svg(), "svg");
    }

    // main, checked out, with develop where main is, and feature two commits on from it.
    internal static async Task<TestRepo> Ahead(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("branch", "develop");
        await repo.Git("switch", "--quiet", "-c", "feature");
        await repo.Commit("first.txt", "First", "First on feature");
        await repo.Commit("second.txt", "Second", "Second on feature");
        await repo.Git("switch", "--quiet", "main");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
