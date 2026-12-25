/// <summary>
/// Stashes, over a repository made for the test: everything uncommitted stashed with a message,
/// the stashes listed under the changes, and one restored or discarded, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class StashTests
{
    [Test]
    public async Task StashAllAsksForAMessageAndStashesEveryChange()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.PromptAnswers.Enqueue("An idea");

        window.Run(Browser.Command.Stash);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Stash All Changes []"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("A message for the stash of 3 files, new files included.");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(await repo.Git("stash", "list", "--format=%gs")).IsEqualTo("On main: An idea");
        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes  History  [xmark]
                  No uncommitted changes
                  [chevron.down]  Stashed changes (1)
                  [tray.and.arrow.down]  An idea  just now
                  Summary (required)  [person.badge.plus]
                  Description
                  Commit to main
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task StashLeftAtItsMessageStashesNothing()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);

        window.Run(Browser.Command.Stash);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("stash", "list")).IsEqualTo("");
    }

    [Test]
    public async Task WithNothingUncommittedThereIsNothingToStash()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.Stash);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to stash"]);
    }

    [Test]
    public async Task TheStashesAreShutAwayUntilTheirHeadingIsClicked()
    {
        using var window = TestWindow.Open();
        await Stashed(window);
        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains("[chevron.right]  Stashed changes (2)");
        await Assert.That(window.Pane()).DoesNotContain("An idea");

        window.Click("Stashed changes (2)");

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes (1)  History  [xmark]
                  [checkmark]  1 changed file
                  [checkmark]  U  new.txt
                  [chevron.down]  Stashed changes (2)
                  [tray.and.arrow.down]  Another  9 months
                  [tray.and.arrow.down]  An idea  9 months
                  Summary (required)  [person.badge.plus]
                  Description
                  Commit to main
                """.Replace("\r\n", "\n"));

        window.Click("Stashed changes (2)");

        await Assert.That(window.Pane()).DoesNotContain("An idea");
    }

    [Test]
    public async Task RestorePutsAStashesChangesBackAndDropsIt()
    {
        using var window = TestWindow.Open();
        var repo = await Stashed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Stashed changes (2)");
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClickAt(window.Find("An idea"));
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Restore | Discard…"]);
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("An idea");
        await Assert.That(await repo.Git("stash", "list", "--format=%gs")).IsEqualTo("On main: Another");
        await Assert.That(window.Pane()).Contains("M  readme.md");
        await Assert.That(window.Pane()).Contains("Stashed changes (1)");
    }

    [Test]
    public async Task DiscardAsksThenDropsTheStash()
    {
        using var window = TestWindow.Open();
        var repo = await Stashed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Stashed changes (2)");
        window.Head.MenuAnswers.Enqueue(2);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("Another"));
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Discard the stash “Another”?");
        await Assert.That(await repo.Git("stash", "list", "--format=%gs")).IsEqualTo("On main: An idea");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? new.txt");
    }

    [Test]
    public async Task DiscardLeftAtItsQuestionKeepsTheStash()
    {
        using var window = TestWindow.Open();
        var repo = await Stashed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Stashed changes (2)");
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClickAt(window.Find("Another"));

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That((await repo.Git("stash", "list")).Split('\n').Length).IsEqualTo(2);
    }

    [Test]
    public async Task TheStashesUnderTheChanges()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Stashed(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Stashed changes (2)");

        await Verify(window.Svg(), "svg");
    }

    // Two stashes of a changed readme, dated, and a new file left uncommitted.
    internal static async Task<TestRepo> Stashed(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        repo.Date = "2025-03-14T09:26:00";
        await repo.Write("readme.md", "An idea");
        await repo.Git("stash", "push", "--quiet", "-m", "An idea");
        await repo.Write("readme.md", "Another");
        await repo.Git("stash", "push", "--quiet", "-m", "Another");
        await repo.Write("new.txt", "New");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
