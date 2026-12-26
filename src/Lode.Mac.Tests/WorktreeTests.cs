/// <summary>
/// Worktrees: those of a repository made for the test listed, gone to, added, renamed and
/// deleted by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class WorktreeTests
{
    [Test]
    public async Task TheWorktreesAreListedTheMainOneFirst()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);

        window.Run(Browser.Command.Worktrees);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Worktrees of “work”
                  [magnifyingglass]  Filter worktrees
                > [folder]  work  the main worktree  main
                  [folder]  work-feature  feature
                  New Worktree…  Cancel  Go To
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ReturnGoesToTheWorktreeTheKeyboardIsOn()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);
        window.Key(KeyCodes.Down);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Where).IsEqualTo("work-feature");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    [Test]
    public async Task FromAWorktreeTheListIsTheSame()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Browser.Open([Path.Combine(window.Root, "work-feature")]);

        window.Run(Browser.Command.Worktrees);

        await Assert.That(window.Picker()).Contains("[folder]  work  the main worktree  main\n  [folder]  work-feature  feature");
    }

    [Test]
    public async Task NewWorktreeWithANewBranchIsMadeBesideTheMainOneAndOpenedInATab()
    {
        using var window = TestWindow.Open();
        var repo = await WithWorktree(window);
        window.Head.PromptAnswers.Enqueue("spike");
        window.Head.PromptAnswers.Enqueue(Path.Combine(window.Root, "work-spike"));

        window.Run(Browser.Command.Worktrees);
        window.Click("New Worktree…", last: true);
        await window.GitDone();

        await Assert.That(window.Head.Log[1]).IsEqualTo($"prompt: New Worktree [{Path.Combine(window.Root, "work-spike")}]");
        await Assert.That(window.Where).IsEqualTo("work-spike");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(3);
        await Assert.That(await repo.Git("-C", Path.Combine(window.Root, "work-spike"), "branch", "--show-current")).IsEqualTo("spike");
    }

    [Test]
    public async Task NewWorktreeForABranchThereIsChecksThatBranchOut()
    {
        using var window = TestWindow.Open();
        var repo = await WithWorktree(window);
        await repo.Git("branch", "spare");
        var folder = Path.Combine(window.Root, "elsewhere");
        window.Head.PromptAnswers.Enqueue("spare");
        window.Head.PromptAnswers.Enqueue(folder);

        window.Run(Browser.Command.Worktrees);
        window.Click("New Worktree…", last: true);
        await window.GitDone();

        await Assert.That(await repo.Git("-C", folder, "branch", "--show-current")).IsEqualTo("spare");
        await Assert.That(window.Where).IsEqualTo("elsewhere");
    }

    [Test]
    public async Task ABranchCheckedOutAlreadyGetsNoSecondWorktree()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Head.PromptAnswers.Enqueue("feature");

        window.Run(Browser.Command.Worktrees);
        window.Click("New Worktree…", last: true);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: “feature” is checked out in a worktree already");
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AFolderThatIsThereAlreadyIsRefused()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Head.PromptAnswers.Enqueue("spike");
        window.Head.PromptAnswers.Enqueue(Path.Combine(window.Root, "docs"));

        window.Run(Browser.Command.Worktrees);
        window.Click("New Worktree…", last: true);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: There is something at that path already");
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ARowsMenuHasWhatCanBeDoneWithItsWorktree()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);

        window.RightClickAt(window.Find("work", last: true));
        window.RightClickAt(window.Find("work-feature", last: true));

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open in New Tab | - | Copy Name | Copy Folder | - | Rename… (greyed) | Delete… (greyed)",
            "menu: Open in New Tab | - | Copy Name | Copy Folder | - | Rename… | Delete…"
        ]);
    }

    [Test]
    public async Task OpenInNewTabOpensTheWorktree()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClickAt(window.Find("work-feature", last: true));

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(3);
        await Assert.That(window.Where).IsEqualTo("work-feature");
    }

    [Test]
    public async Task RenameMovesTheWorktreesFolder()
    {
        using var window = TestWindow.Open();
        var repo = await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(4);
        window.Head.PromptAnswers.Enqueue("work-renamed");

        window.RightClickAt(window.Find("work-feature", last: true));
        await window.GitDone();

        await Assert.That(Directory.Exists(Path.Combine(window.Root, "work-renamed"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "work-feature"))).IsFalse();
        await Assert.That(await repo.Git("-C", Path.Combine(window.Root, "work-renamed"), "branch", "--show-current")).IsEqualTo("feature");
    }

    [Test]
    public async Task DeleteCountsWhatWouldBeLostThenDeletesTheFolder()
    {
        using var window = TestWindow.Open();
        var repo = await WithWorktree(window);
        await File.WriteAllTextAsync(Path.Combine(window.Root, "work-feature", "draft.txt"), "Draft");
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(5);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("work-feature", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Delete the worktree “work-feature”?");
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Its folder is deleted with it, and its branch stays. 1 change in it not committed, which would be lost.");
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "work-feature"))).IsFalse();
        await Assert.That(await repo.Git("branch", "--format=%(refname:short)")).IsEqualTo("feature\nmain");
    }

    [Test]
    public async Task ATabInAWorktreeDeletedGoesToTheMainOne()
    {
        using var window = TestWindow.Open();
        await WithWorktree(window);
        window.Browser.Open([Path.Combine(window.Root, "work-feature")]);
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(5);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("work-feature", last: true));
        await window.GitDone();

        await Assert.That(window.Where).IsEqualTo("work");
    }

    [Test]
    public async Task AWorktreeWhoseFolderHasGoneIsRemovedOnAsking()
    {
        using var window = TestWindow.Open();
        var repo = await WithWorktree(window);
        Directory.Delete(Path.Combine(window.Root, "work-feature"), true);
        window.Run(Browser.Command.Worktrees);

        await Assert.That(window.Picker()).Contains("[folder]  work-feature  its folder has gone  feature");

        window.Click("work-feature", last: true);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Remove the worktree “work-feature”?"]);
        await Assert.That(await repo.Git("worktree", "list", "--porcelain")).DoesNotContain("work-feature");
    }

    // Git has a worktree's folder with every link in its path followed, which is no folder
    // under the one the window was opened on: it is gone to as that one is reached.
    [Test]
    public async Task AWorktreeIsGoneToThroughALink()
    {
        using var linked = LinkedFolder.Make();
        using var window = TestWindow.Open(under: linked.Link);
        await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);
        window.Key(KeyCodes.Down);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Where).IsEqualTo("work-feature");

        // And back from the worktree, with the keyboard on the main one, the first listed.
        window.Run(Browser.Command.Worktrees);
        window.Key(KeyCodes.Return);

        await Assert.That(window.Where).IsEqualTo("work");
    }

    [Test]
    public async Task OpenInNewTabOpensAWorktreeThroughALink()
    {
        using var linked = LinkedFolder.Make();
        using var window = TestWindow.Open(under: linked.Link);
        await WithWorktree(window);
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClickAt(window.Find("work-feature", last: true));

        await Assert.That(window.Where).IsEqualTo("work-feature");
    }

    [Test]
    public async Task ATabInAWorktreeDeletedThroughALinkGoesToTheMain()
    {
        using var linked = LinkedFolder.Make();
        using var window = TestWindow.Open(under: linked.Link);
        await WithWorktree(window);
        window.Browser.Open([Path.Combine(window.Root, "work-feature")]);
        window.Run(Browser.Command.Worktrees);
        window.Head.MenuAnswers.Enqueue(5);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("work-feature", last: true));
        await window.GitDone();

        await Assert.That(window.Where).IsEqualTo("work");
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "work-feature"))).IsFalse();
    }

    [Test]
    public async Task TheWorktreesOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await WithWorktree(window);
        await repo.Dated();
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Worktrees);

        await Verify(window.Svg(), "svg");
    }

    // The repository, with feature checked out in a worktree beside it.
    static async Task<TestRepo> WithWorktree(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("worktree", "add", "--quiet", "-b", "feature", Path.Combine(window.Root, "work-feature"));
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
