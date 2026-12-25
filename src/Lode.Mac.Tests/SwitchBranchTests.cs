/// <summary>
/// Switch branch, and what its picker's rows offer: the branches of a repository made for the
/// test, listed as the core groups them, switched to, made, renamed and deleted by the git
/// installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class SwitchBranchTests
{
    [Test]
    public async Task TheBranchesAreListedUnderTheirHeadings()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);

        window.Run(Browser.Command.SwitchBranch);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Switch Branch in “work”
                  [magnifyingglass]  Filter branches
                  Default branch
                > [checkmark]  main  checked out  just now
                  Long-lived branches
                  [arrow.triangle.branch]  develop  just now
                  Other branches
                  [arrow.triangle.branch]  feature  just now
                  [cloud]  origin/topic  just now
                  New Branch…  Cancel  Switch
                """.Replace("\r\n", "\n"));
        await Assert.That(repo.Has("readme.md")).IsTrue();
    }

    [Test]
    public async Task ReturnSwitchesToTheBranchTheKeyboardIsOn()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Type("feat");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(window.Status).IsEqualTo("Switch branch done");
        await Assert.That(window.Browser.Picking).IsFalse();
    }

    [Test]
    public async Task ABranchOnlyOriginHasIsSwitchedToAsOneHere()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Run(Browser.Command.SwitchBranch);

        window.Click("origin/topic", last: true);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("topic");
        await Assert.That(await repo.Git("rev-parse", "--abbrev-ref", "topic@{upstream}")).IsEqualTo("origin/topic");
    }

    [Test]
    public async Task TheBranchCheckedOutIsNotSwitchedTo()
    {
        using var window = TestWindow.Open();
        await Branches(window);
        window.Run(Browser.Command.SwitchBranch);

        window.Key(KeyCodes.Return);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(window.Browser.Picking).IsFalse();
    }

    [Test]
    public async Task WithChangesUncommittedTheyCanBeLeftOnTheBranch()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        await repo.Write("readme.md", "Changed");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.SwitchBranch);
        window.Type("feature");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Switch to “feature” with changes not committed?"]);
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("As committed");

        // Coming back puts them back.
        window.Run(Browser.Command.SwitchBranch);
        window.Type("main");
        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task WithChangesUncommittedTheyCanBeBroughtAlong()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        await repo.Write("readme.md", "Changed");
        window.Run(Browser.Command.Refresh);
        window.Head.AskAnswers.Enqueue(1);
        window.Run(Browser.Command.SwitchBranch);
        window.Type("feature");

        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task WithChangesUncommittedCancelSwitchesNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        await repo.Write("readme.md", "Changed");
        window.Run(Browser.Command.Refresh);
        window.Head.AskAnswers.Enqueue(2);
        window.Run(Browser.Command.SwitchBranch);
        window.Type("feature");

        window.Key(KeyCodes.Return);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("main");
    }

    [Test]
    public async Task NewBranchMakesOneAndSwitchesToIt()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Head.PromptAnswers.Enqueue(" fix/typo ");

        window.Run(Browser.Command.NewBranch);
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("fix/typo");
        await Assert.That(window.Status).IsEqualTo("New branch done");
    }

    [Test]
    public async Task NewBranchFromThePickerClosesIt()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Head.PromptAnswers.Enqueue("next");
        window.Run(Browser.Command.SwitchBranch);

        window.Click("New Branch…", last: true);
        await window.GitDone();

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("next");
    }

    [Test]
    public async Task ANameGitRefusesSaysSoOnItsLine()
    {
        using var window = TestWindow.Open();
        await Branches(window);
        window.Head.PromptAnswers.Enqueue("feature");

        window.Run(Browser.Command.NewBranch);
        await window.GitDone();

        await Assert.That(window.Status).IsEqualTo("New branch failed");
        await Assert.That(ActionLog.Entries[0].Details).Contains("already exists");
    }

    [Test]
    public async Task ARowsMenuHasWhatCanBeDoneWithItsBranch()
    {
        using var window = TestWindow.Open();
        await Branches(window);
        window.Run(Browser.Command.SwitchBranch);

        window.RightClickAt(window.Find("feature", last: true));
        window.RightClickAt(window.Find("main", last: true));

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Switch | - | Merge into “main”… | Squash and Merge into “main”… | Rebase “main” onto It… | - | Rename… | Delete… | - | Copy Name | Check Out in New Worktree…",
            "menu: Switch (greyed) | - | Merge into “main”… (greyed) | Squash and Merge into “main”… (greyed) | Rebase “main” onto It… (greyed) | - | Rename… | Delete… (greyed) | - | Copy Name | Check Out in New Worktree… (greyed)"
        ]);
    }

    [Test]
    public async Task CopyNameLeavesThePickerUp()
    {
        using var window = TestWindow.Open();
        await Branches(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Head.MenuAnswers.Enqueue(7);

        window.RightClickAt(window.Find("feature", last: true));

        await Assert.That(window.Head.Copied).IsEqualTo("feature");
        await Assert.That(window.Browser.Picking).IsTrue();
    }

    [Test]
    public async Task RenameFromARowsMenuRenamesTheBranch()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Head.MenuAnswers.Enqueue(5);
        window.Head.PromptAnswers.Enqueue("feature/renamed");

        window.RightClickAt(window.Find("feature", last: true));
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("develop\nfeature/renamed\nmain");
        await Assert.That(window.Head.Log[^1]).IsEqualTo("prompt: Rename Branch [feature]");
    }

    [Test]
    public async Task DeleteFromARowsMenuAsksThenDeletesTheBranch()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Head.MenuAnswers.Enqueue(6);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("feature", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Delete “feature”?");
        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("develop\nmain");
    }

    [Test]
    public async Task DeleteLeftAtItsQuestionDeletesNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        window.Run(Browser.Command.SwitchBranch);
        window.Head.MenuAnswers.Enqueue(6);

        window.RightClickAt(window.Find("feature", last: true));

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("develop\nfeature\nmain");
    }

    [Test]
    public async Task ABranchAnotherWorktreeHasIsGoneToThere()
    {
        using var window = TestWindow.Open();
        var repo = await Branches(window);
        var other = Path.Combine(window.Root, "work-feature");
        await repo.Git("worktree", "add", "--quiet", other, "feature");
        window.Run(Browser.Command.SwitchBranch);

        await Assert.That(window.Picker()).Contains("feature  in the worktree “work-feature”  just now");

        window.Click("feature", last: true);

        await Assert.That(window.Where).IsEqualTo("work-feature");
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("main");
    }

    [Test]
    public async Task OutsideARepositoryItSaysSo()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.SwitchBranch);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “docs” isn’t in a git repository"]);
        await Assert.That(window.Browser.Picking).IsFalse();
    }

    [Test]
    public async Task TheBranchesOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Branches(window);
        await repo.Dated();
        window.Run(Browser.Command.Refresh);

        // Without its .git, which is as new as the test.
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.SwitchBranch);
        window.Key(KeyCodes.Down);

        await Verify(window.Svg(), "svg");
    }

    // main, checked out, with develop and feature beside it, and topic on origin alone.
    internal static async Task<TestRepo> Branches(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("branch", "feature");
        await repo.Git("branch", "develop");
        await repo.Git("switch", "--quiet", "-c", "topic");
        await repo.Commit("topic.txt", "Topic", "On topic");
        await repo.Git("push", "--quiet", "origin", "topic");
        await repo.Git("switch", "--quiet", "main");
        await repo.Git("branch", "--quiet", "-D", "topic");
        await repo.Git("fetch", "--quiet");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
