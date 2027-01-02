/// <summary>
/// The last commit amended: Amend Commit in History, its message put back in Changes, and the
/// commit going in its place. Of a repository made for the test, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class AmendTests
{
    [Test]
    public async Task OnlyTheLastCommitWhileItIsNotPushedCanBeAmended()
    {
        using var window = TestWindow.Open();
        await HistoryPaneTests.Committed(window);
        window.Run(Browser.Command.ShowHistory);

        window.RightClickAt(window.Find("Keep notes"));
        window.RightClickAt(window.Find("Add the app"));

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Copy SHA | Copy Message | - | Push | Amend Commit… | Create Branch from Commit… | Checkout Commit…",
            "menu: Copy SHA | Copy Message | - | Create Branch from Commit… | Checkout Commit…"
        ]);
    }

    [Test]
    public async Task PushedTheLastCommitIsNotOfferedToAmend()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        await repo.Git("push", "--quiet");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);

        window.RightClickAt(window.Find("Keep notes"));

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy SHA | Copy Message | - | Create Branch from Commit… | Checkout Commit…"]);
    }

    [Test]
    public async Task AmendPutsTheMessageBackAndTheCommitGoesInItsPlace()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        await repo.Git("commit", "--quiet", "--amend", "-m", "Keep notes\n\nWhy they are kept.\n\nCo-authored-by: Grace Hopper <grace@example.com>");
        await repo.Write("more.txt", "More");
        window.Run(Browser.Command.Refresh);
        var count = await repo.Git("rev-list", "--count", "HEAD");
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);

        window.RightClickAt(window.Find("Keep notes"));

        // Changes, with the summary to type over, the trailers out of the description and in
        // the co-authors, and what the commit then does said over the button.
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
        await Assert.That(window.Fields()).IsEquivalentTo(["", "Keep notes", "Why they are kept.", "Grace Hopper <grace@example.com>"]);
        await Assert.That(window.Pane()).EndsWith(
            """
                  Your changes will modify your most recent commit.
                  Stop Amending  to make them a new commit.
                  Amend Last Commit
                """.Replace("\r\n", "\n"));

        window.Type("!");
        window.Run(Browser.Command.Commit);
        await window.GitDone();

        await Assert.That(await repo.Git("rev-list", "--count", "HEAD")).IsEqualTo(count);
        await Assert.That(await repo.Git("log", "-1", "--format=%B")).IsEqualTo("Keep notes!\n\nWhy they are kept.\n\nCo-authored-by: Grace Hopper <grace@example.com>");
        await Assert.That(await repo.Git("show", "--name-only", "--format=", "HEAD")).IsEqualTo("more.txt\nnotes.txt");

        // And the next commit is a new one.
        await Assert.That(CommitDrafts.Of(repo.Folder).Amending).IsNull();
        await Assert.That(window.Pane()).DoesNotContain("Amend");
        await Assert.That(window.Fields()).IsEquivalentTo(["", "", ""]);
    }

    [Test]
    public async Task TheSummaryAloneIsAmendedWithNoFileTicked()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        var count = await repo.Git("rev-list", "--count", "HEAD");
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);
        window.RightClickAt(window.Find("Keep notes"));

        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("Keep some notes");
        window.Click("Amend Last Commit");
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Keep some notes");
        await Assert.That(await repo.Git("rev-list", "--count", "HEAD")).IsEqualTo(count);
    }

    [Test]
    public async Task StopAmendingMakesTheCommitANewOneWithWhatIsTypedKept()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        await repo.Write("more.txt", "More");
        window.Run(Browser.Command.Refresh);
        var count = int.Parse(await repo.Git("rev-list", "--count", "HEAD"));
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);
        window.RightClickAt(window.Find("Keep notes"));

        window.Click("Stop Amending");

        await Assert.That(window.Pane()).EndsWith("  Commit to main");
        await Assert.That(window.Fields()).Contains("Keep notes");

        window.Run(Browser.Command.Commit);
        await window.GitDone();
        await Assert.That(int.Parse(await repo.Git("rev-list", "--count", "HEAD"))).IsEqualTo(count + 1);
    }

    [Test]
    public async Task OnceTheCommitIsNotTheLastThereIsNothingToAmend()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);
        window.RightClickAt(window.Find("Keep notes"));
        await Assert.That(window.Pane()).Contains("Amend Last Commit");

        // Committed on, from a terminal say.
        await repo.Commit("later.txt", "Later", "Later");
        window.Run(Browser.Command.Refresh);

        await Assert.That(window.Pane()).DoesNotContain("Amend");
        await Assert.That(CommitDrafts.Of(repo.Folder).Amending).IsNull();
    }

    [Test]
    public async Task ACommitPushedSinceHistoryWasReadIsRefused()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        window.Run(Browser.Command.ShowHistory);
        await repo.Git("push", "--quiet");
        window.Head.MenuAnswers.Enqueue(6);
        window.Head.Log.Clear();

        window.RightClickAt(window.Find("Keep notes"));

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: The commit can’t be amended");
        await Assert.That(CommitDrafts.Of(repo.Folder).Amending).IsNull();
    }

    [Test]
    public async Task AmendingOverTheWindow()
    {
        using var window = TestWindow.Open();
        var repo = await HistoryPaneTests.Committed(window);
        await repo.Git("commit", "--quiet", "--amend", "-m", "Keep notes\n\nWhy they are kept.\n\nCo-authored-by: Grace Hopper <grace@example.com>");
        await repo.Write("more.txt", "More");
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);
        window.RightClickAt(window.Find("Keep notes"));

        await Verify(window.Svg(), "svg");
    }
}
