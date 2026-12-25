/// <summary>
/// Clean up branches: the branches of a repository, or of every one in a folder of the code
/// folder, each with why it looks done with or not, none ticked to start with, and those
/// ticked deleted, here only, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class CleanUpBranchesTests
{
    [Test]
    public async Task EachBranchSaysWhyItLooksDoneWithOrNot()
    {
        using var window = TestWindow.Open();
        await Merged(window);

        window.Run(Browser.Command.CleanUpBranches);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clean Up Branches in “work”
                  [magnifyingglass]  Filter branches
                > merged  Merged into main  just now
                  unmerged  Committed to within 3 months  just now
                  Tick Suggested  Cancel  Delete
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task WithNoneTickedThereIsNothingToDelete()
    {
        using var window = TestWindow.Open();
        await Merged(window);
        window.Run(Browser.Command.CleanUpBranches);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Browser.Picking).IsTrue();
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TickSuggestedTicksThoseThatLookDoneWith()
    {
        using var window = TestWindow.Open();
        await Merged(window);
        window.Run(Browser.Command.CleanUpBranches);

        window.Click("Tick Suggested", last: true);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clean Up Branches in “work”
                  [magnifyingglass]  Filter branches
                > [checkmark]  merged  Merged into main  just now
                  unmerged  Committed to within 3 months  just now
                  Tick Suggested  Cancel  Delete 1
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ThoseTickedAreDeletedHereOnly()
    {
        using var window = TestWindow.Open();
        var repo = await Merged(window);
        await repo.Git("push", "--quiet", "origin", "merged");
        window.Run(Browser.Command.CleanUpBranches);
        window.Click("Tick Suggested", last: true);

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("main\nunmerged");
        await Assert.That(await repo.AtOrigin("branch", "--format=%(refname:short)")).IsEqualTo("main\nmerged");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("1 branch deleted");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task SpaceAndAClickTickTheRow()
    {
        using var window = TestWindow.Open();
        await Merged(window);
        window.Run(Browser.Command.CleanUpBranches);

        window.Key(KeyCodes.Space, text: " ");
        window.Click("unmerged", last: true);

        await Assert.That(window.Picker()).Contains("[checkmark]  merged");
        await Assert.That(window.Picker()).Contains("> [checkmark]  unmerged");
        await Assert.That(window.Picker()).Contains("Delete 2");
    }

    [Test]
    public async Task ABranchWhoseCommitsNothingElseHasIsAskedAbout()
    {
        using var window = TestWindow.Open();
        var repo = await Merged(window);
        window.Run(Browser.Command.CleanUpBranches);
        window.Click("unmerged", last: true);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Delete 1 branch?"]);
        await Assert.That(window.Head.Messages[^1]).StartsWith("unmerged: with commits neither the default branch nor the remote has.");
        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("main\nmerged\nunmerged");

        // Asked again, and told to go ahead.
        window.Run(Browser.Command.CleanUpBranches);
        window.Click("unmerged", last: true);
        window.Head.AskAnswers.Enqueue(1);
        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("main\nmerged");
    }

    [Test]
    public async Task WithNoBranchesToCleanUpItSaysSo()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.CleanUpBranches);

        await Assert.That(window.Picker()).Contains("No branches to clean up: the default branch, the one checked out and those kept for good aren’t");
    }

    [Test]
    public async Task InAFolderOfTheCodeFolderEveryRepositorysAreListedUnderItsName()
    {
        using var window = TestWindow.Open();
        var one = await TestRepo.Under(window, "code", "one");
        var two = await TestRepo.Under(window, "code", "two");
        await one.Git("branch", "done");
        await two.Git("branch", "finished");
        window.Settings.CodeDirectory = Path.Combine(window.Root, "code");
        window.Browser.Open([Path.Combine(window.Root, "code")]);

        window.Run(Browser.Command.CleanUpBranches);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clean Up Branches in the 2 repositories in “code”
                  [magnifyingglass]  Filter branches
                  one
                > done  Merged into main  just now
                  two
                  finished  Merged into main  just now
                  Tick Suggested  Cancel  Delete
                """.Replace("\r\n", "\n"));

        window.Click("Tick Suggested", last: true);
        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await one.Git("branch", "--format=%(refname:short)")).IsEqualTo("main");
        await Assert.That(await two.Git("branch", "--format=%(refname:short)")).IsEqualTo("main");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("2 branches deleted");
    }

    [Test]
    public async Task BranchesTickedOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Merged(window);
        await repo.Dated();
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.CleanUpBranches);
        window.Click("Tick Suggested", last: true);

        await Verify(window.Svg(), "svg");
    }

    // main, checked out, with a branch merged into it and one a commit on from it.
    internal static async Task<TestRepo> Merged(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("branch", "merged");
        await repo.Git("switch", "--quiet", "-c", "unmerged");
        await repo.Commit("draft.txt", "Draft", "A draft");
        await repo.Git("switch", "--quiet", "main");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
