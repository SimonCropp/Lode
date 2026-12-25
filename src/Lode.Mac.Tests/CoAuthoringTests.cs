/// <summary>
/// Who else wrote the commit: the box under the description that the button beside the summary
/// shows, the authors of the repository's history suggested as a name is typed, and each
/// co-author in the commit as a trailer. Of a repository made for the test, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class CoAuthoringTests
{
    const string grace = "Grace Hopper <grace@example.com>";

    [Test]
    public async Task TheButtonBesideTheSummaryShowsTheBoxAndHidesItWhileItSaysNothing()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Pane()).DoesNotContain("Co-authors");

        window.Click("person.badge.plus");

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);
        await Assert.That(window.Pane()).EndsWith("  Description\n  Co-authors: Name <email>, …\n  Commit to main");

        window.Click("person.badge.plus");
        await Assert.That(window.Pane()).DoesNotContain("Co-authors");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);

        // With something typed, it stays.
        window.Click("person.badge.plus");
        window.Type(grace);
        window.Click("person.badge.plus");
        await Assert.That(window.Fields()).Contains(grace);
    }

    [Test]
    public async Task EachCoAuthorGoesInTheCommitAsATrailer()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add notes");
        window.Click("person.badge.plus");
        window.Type($"{grace}, Alan Turing <alan@example.com>");

        window.Run(Browser.Command.Commit);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%B")).IsEqualTo(
            """
                Add notes

                Co-authored-by: Grace Hopper <grace@example.com>
                Co-authored-by: Alan Turing <alan@example.com>
                """.Replace("\r\n", "\n"));

        // What went in is cleared, and the box put away with it.
        await Assert.That(CommitDrafts.Of(repo.Folder).CoAuthors).IsEqualTo("");
        await Assert.That(window.Pane()).DoesNotContain("Co-authors");
    }

    [Test]
    public async Task OneThatIsNotWholeYetHoldsTheCommitBack()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        var before = await repo.Git("rev-parse", "HEAD");
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add notes");
        window.Click("person.badge.plus");
        window.Type("Grace Hopper");

        // Its box is edged in red while it is so.
        var box = window.Browser.Draw().Fields.Single(_ => _.Text == "Grace Hopper").Bounds;
        await Assert.That(window.Browser.Draw().Items.Any(_ => _.Kind == ItemKind.Stroke && _.Color == Palette.Light.Deleted && _.Bounds.Contains(box))).IsTrue();

        window.Head.Log.Clear();
        window.Run(Browser.Command.Commit);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: A co-author isn’t whole yet"]);
        await Assert.That(await repo.Git("rev-parse", "HEAD")).IsEqualTo(before);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);
    }

    [Test]
    public async Task TheAuthorsOfTheHistoryAreSuggestedAsANameIsTyped()
    {
        using var window = TestWindow.Open();
        var repo = await Authored(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("person.badge.plus");
        await Assert.That(window.Pane()).DoesNotContain("grace@example.com");

        window.Type("gr");

        // Over the description and the summary, which are still read under them.
        await Assert.That(window.Pane()).Contains("  Grace Hopper  grace@example.com");
        await Assert.That(window.Pane()).DoesNotContain("alan@example.com");

        // Return takes the one lit, with a comma after it for the next.
        window.Key(KeyCodes.Return);
        await Assert.That(CommitDrafts.Of(repo.Folder).CoAuthors).IsEqualTo($"{grace}, ");
        await Assert.That(window.Pane()).DoesNotContain("Grace Hopper  grace@example.com");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);

        // One typed already is not suggested again; another is clicked.
        window.Type("example");
        await Assert.That(window.Pane()).DoesNotContain("Grace Hopper  grace@example.com");
        await Assert.That(window.Pane()).Contains("Alan Turing  alan@example.com");
        window.Click("Alan Turing");
        await Assert.That(CommitDrafts.Of(repo.Folder).CoAuthors).IsEqualTo($"{grace}, Alan Turing <alan@example.com>, ");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);
    }

    [Test]
    public async Task TheArrowsGoThroughTheSuggestionsAndEscapePutsThemAway()
    {
        using var window = TestWindow.Open();
        var repo = await Authored(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("person.badge.plus");
        window.Type("example");
        await Assert.That(window.Pane()).Contains("grace@example.com");
        await Assert.That(window.Pane()).Contains("alan@example.com");

        // The newest author is nearest the box, and lit: up is the one after.
        window.Key(KeyCodes.Up);
        window.Key(KeyCodes.Tab);
        var first = CommitDrafts.Of(repo.Folder).CoAuthors;
        await Assert.That(first).IsEqualTo("Alan Turing <alan@example.com>, ");

        window.Type("example");
        await Assert.That(window.Pane()).Contains("Grace Hopper  grace@example.com");
        window.Key(KeyCodes.Escape);
        await Assert.That(window.Pane()).DoesNotContain("Grace Hopper  grace@example.com");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);

        // Escape again leaves the box, which stays for what it says.
        window.Key(KeyCodes.Escape);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Fields()).Contains($"{first}example");
    }

    [Test]
    public async Task ALineTheSuggestionsCoverPartOfIsLeftOut()
    {
        const string description = "First line\nSecond line\nThird line";
        using var window = TestWindow.Open();
        var repo = await Authored(window);
        CommitDrafts.SetMessage(repo.Folder, "Add notes", description, "");
        window.Run(Browser.Command.ShowChanges);
        window.Click("person.badge.plus");

        // One suggested starts where the description's second line ends: the two lines above
        // it are read whole, and the third is under it.
        window.Type("gr");
        await Assert.That(window.Pane()).Contains("grace@example.com");
        await Assert.That(window.Pane()).Contains("  First line\n  Second line\n");
        await Assert.That(window.Pane()).DoesNotContain("Third line");

        // Two start part way down its first line, which is left out rather than drawn cut along
        // its length. The summary, which they don't reach, is read as it was.
        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("example");
        await Assert.That(window.Pane()).Contains("alan@example.com");
        await Assert.That(window.Pane()).DoesNotContain("First line");
        await Assert.That(window.Pane()).Contains("  Add notes");

        // Put away, they are over nothing, and the description is the platform's box again.
        window.Key(KeyCodes.Escape);
        await Assert.That(window.Fields()).Contains(description);
    }

    [Test]
    public async Task TabGoesThroughTheCommitsBoxesAndRound()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("person.badge.plus");

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Description);
        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.CoAuthors);
        window.Key(KeyCodes.Tab, InputModifiers.Shift);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Description);
    }

    [Test]
    public async Task TheSuggestionsOverTheCommit()
    {
        using var window = TestWindow.Open();
        var repo = await Authored(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add notes");
        window.Click("person.badge.plus");
        window.Type("example");

        await Verify(window.Svg(), "svg");
    }

    // A repository with a file changed.
    static async Task<TestRepo> Changed(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Write("notes.txt", "Notes");
        window.Run(Browser.Command.Refresh);
        return repo;
    }

    // And with two others having committed to it, Alan Turing first.
    internal static async Task<TestRepo> Authored(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("commit", "--quiet", "--allow-empty", "--author=Alan Turing <alan@example.com>", "-m", "Alan's");
        await repo.Git("commit", "--quiet", "--allow-empty", $"--author={grace}", "-m", "Grace's");
        await repo.Write("notes.txt", "Notes");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
