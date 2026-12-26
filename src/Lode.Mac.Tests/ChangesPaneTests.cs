/// <summary>
/// The Changes pane, over a repository made for the test: what is uncommitted, ticked to go in
/// the commit, committed, discarded, stashed and ignored by the git installed, and what it says
/// with nothing to commit, or outside a repository.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ChangesPaneTests
{
    [Test]
    public async Task WhatIsUncommittedIsListedEachFileTicked()
    {
        using var window = TestWindow.Open();
        await Changed(window);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes (3)  History  [xmark]
                  [checkmark]  3 changed files
                  [checkmark]  U  new.txt
                  [checkmark]  M  readme.md
                  [checkmark]  U  src/app.cs
                  Summary (required)  [person.badge.plus]
                  Description
                  Commit to main
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task TheRowsMakeRoomForThePane()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        var before = window.Find("Size");

        window.Run(Browser.Command.ShowChanges);

        var pane = window.Browser.PaneBounds;
        await Assert.That(pane.Width).IsEqualTo(382);
        await Assert.That(before.X).IsGreaterThan(pane.X);
        await Assert.That(window.Svg()).DoesNotContain(">Size<");
        await Assert.That(window.Find("Name").X).IsLessThan(pane.X);
    }

    [Test]
    public async Task InAWindowTooNarrowForBothThePaneHasTheRowsPlace()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Browser.Size = new(600, 500);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Browser.PaneBounds.X).IsEqualTo(190);
        await Assert.That(window.Svg()).DoesNotContain(">Name<");
        await Assert.That(window.Pane()).Contains("3 changed files");
    }

    [Test]
    public async Task AskedForAgainItIsPutAway()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).IsEqualTo("");
        await Assert.That(window.Find("Size").X).IsGreaterThan(900);
    }

    [Test]
    public async Task ItsCrossPutsItAway()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        var pane = window.Browser.PaneBounds;
        window.Browser.Draw();
        window.ClickAt(new(pane.Right - 16, pane.Y + 16));

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.None);
    }

    [Test]
    public async Task ATickClickedLeavesTheFileOutOfTheCommit()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        var tick = Tick(window, "new.txt");

        window.ClickAt(tick);

        await Assert.That(window.Pane()).Contains("  [ ]  U  new.txt\n");
        await Assert.That(window.Pane()).Contains("  [-]  3 changed files\n");

        window.Click("Summary (required)");
        window.Type("Reworded the readme");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("show", "--format=%s", "--name-only", "HEAD")).IsEqualTo("Reworded the readme\n\nreadme.md\nsrc/app.cs");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? new.txt");
        await Assert.That(window.Pane()).Contains("  [ ]  U  new.txt\n");
    }

    [Test]
    public async Task TheTickOverTheFilesTicksOrUnticksThemAll()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("3 changed files");

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes (3)  History  [xmark]
                  [ ]  3 changed files
                  [ ]  U  new.txt
                  [ ]  M  readme.md
                  [ ]  U  src/app.cs
                  Summary (required)  [person.badge.plus]
                  Description
                  Commit to main
                """.Replace("\r\n", "\n"));

        window.ClickAt(Tick(window, "readme.md"));
        window.Click("3 changed files");

        await Assert.That(window.Pane()).Contains("  [checkmark]  3 changed files\n  [checkmark]  U  new.txt");
    }

    [Test]
    public async Task WithNoneTickedThereIsNothingToCommit()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("3 changed files");

        window.Run(Browser.Command.Commit);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing is ticked to commit"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TheSummaryIsTypedInItsBoxAndKeptUntilItGoesIn()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("Summary (required)");
        window.Type("  Add the app  ");

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
        await Assert.That(window.Pane()).Contains("    Add the app    [person.badge.plus]\n  Description\n  Commit to main");

        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Add the app");
        await Assert.That(window.Head.Log.Count).IsEqualTo(0);
        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes  History  [xmark]
                  No uncommitted changes
                  Summary (required)  [person.badge.plus]
                  Description
                  Commit to main
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task CommitFromTheMenuShowsThePaneAndPutsTheKeyboardInTheSummary()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);

        window.Run(Browser.Command.Commit);

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
        await Assert.That(window.Head.Log.Count).IsEqualTo(0);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);

        // Typed, and asked for again, it goes in.
        window.Type("All of it");
        window.Run(Browser.Command.Commit);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("All of it");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(window.Status).IsEqualTo("Commit done");
    }

    [Test]
    public async Task ASummaryOfNothingButSpacesCommitsNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("  ");

        window.Click("Commit to main");

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Initial");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
    }

    [Test]
    public async Task WhatIsTypedUnderTheSummaryIsTheRestOfTheCommitsMessage()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add the app");

        // Return in the summary goes on to the description, where it starts a new line.
        window.Key(KeyCodes.Return);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Description);
        window.Type("It starts.");
        window.Key(KeyCodes.Return);
        window.Type("It stops.");

        await Assert.That(window.Pane()).Contains("  Add the app  [person.badge.plus]\n  It starts.\n  It stops.\n  Commit to main");

        window.Run(Browser.Command.Commit);
        await window.GitDone();

        await Assert.That(await repo.Git("log", "-1", "--format=%B")).IsEqualTo("Add the app\n\nIt starts.\nIt stops.");
        await Assert.That(window.Said(Browser.Typing.Summary)).IsEqualTo("");
        await Assert.That(window.Said(Browser.Typing.Description)).IsEqualTo("");
    }

    [Test]
    public async Task TabGoesBetweenTheSummaryAndTheDescriptionAndEscapeBackToTheRows()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.ClickInto(Browser.Typing.Description);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Description);

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Description);

        window.Key(KeyCodes.Escape);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
    }

    [Test]
    public async Task WhatIsTypedIsKeptWithItsRepositoryWhileAnotherTabIsInFront()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Half a thought");

        window.Run(Browser.Command.PreviousTab);
        await Assert.That(window.Said(Browser.Typing.Summary)).IsNull();
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);

        window.Run(Browser.Command.NextTab);
        await Assert.That(window.Said(Browser.Typing.Summary)).IsEqualTo("Half a thought");
    }

    [Test]
    public async Task WithNothingUncommittedItSaysSo()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.Commit);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to commit"]);
        await Assert.That(window.Pane()).Contains("No uncommitted changes");
    }

    [Test]
    public async Task OutsideARepositoryThePaneSaysSo()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes  History  [xmark]
                  “docs” isn’t in a git repository
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AFileClickedIsPickedAndTwiceIsOpened()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("readme.md", last: true);

        await Assert.That(window.Pane()).Contains("> [checkmark]  M  readme.md");

        window.Click("readme.md", clicks: 2, last: true);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: readme.md"]);
    }

    [Test]
    public async Task AFilesMenuHasWhatCanBeDoneWithIt()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.RightClickAt(window.Find("src/app.cs", last: true));

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Stage | Unstage (greyed) | - | Discard Changes… | Stash All Changes… | - | Open | Reveal in Finder | Copy Path | - | Ignore File | Ignore All .cs Files | Ignore Folder “src”"]);
    }

    [Test]
    public async Task DiscardPutsTheFileBackHavingPutItInTheTrash()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(1);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("readme.md", last: true));
        await window.GitDone();

        await Assert.That(window.Head.Log).Contains("ask: Discard the changes to “readme.md”?");
        await Assert.That(window.Head.Log[^1]).IsEqualTo("trash: readme.md");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("As committed");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? new.txt\n?? src/");
    }

    [Test]
    public async Task DiscardLeftAtItsQuestionDiscardsNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClickAt(window.Find("readme.md", last: true));

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task DiscardAllFromTheRowOverTheFilesDiscardsEveryOne()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(1);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClickAt(window.Find("3 changed files"));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Discard All Changes… | Stash All Changes…");
        await Assert.That(window.Head.Log[1]).IsEqualTo("ask: Discard the changes to 3 files?");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
    }

    [Test]
    public async Task IgnoreFileAddsALineToTheGitignore()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(6);

        window.RightClickAt(window.Find("new.txt", last: true));

        await Assert.That((await repo.Read(".gitignore")).Trim()).IsEqualTo("/new.txt");
        await Assert.That(window.Pane()).DoesNotContain("new.txt");
    }

    [Test]
    public async Task IgnoreAllOfATypeAndAFolderWriteTheirLines()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(7);
        window.RightClickAt(window.Find("new.txt", last: true));
        window.Head.MenuAnswers.Enqueue(100);
        window.RightClickAt(window.Find("src/app.cs", last: true));

        await Assert.That((await repo.Read(".gitignore")).Replace("\r\n", "\n").Trim()).IsEqualTo("*.txt\n/src/");
    }

    [Test]
    public async Task CopyPathCopiesTheFilesWholePath()
    {
        using var window = TestWindow.Open();
        var repo = await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Head.MenuAnswers.Enqueue(5);

        window.RightClickAt(window.Find("readme.md", last: true));

        await Assert.That(window.Head.Copied).IsEqualTo(Path.Combine(repo.Folder, "readme.md"));
    }

    [Test]
    public async Task TheTicksAreKeptThroughAnotherRepositoryAndBack()
    {
        using var window = TestWindow.Open();
        await Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.ClickAt(Tick(window, "new.txt"));

        window.Click("Home");
        await Assert.That(window.Pane()).Contains("isn’t in a git repository");
        window.Click("work", clicks: 2);

        await Assert.That(window.Pane()).Contains("  [ ]  U  new.txt\n");
    }

    [Test]
    public async Task WhatGitCannotReadIsSaidInPlaceOfTheFiles()
    {
        using var window = TestWindow.Open();
        window.Click("repo", clicks: 2);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains("not a git repository");
        await Assert.That(window.Pane()).Contains("No uncommitted changes");
    }

    [Test]
    public async Task ThePaneBesideTheRows()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Changed(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.ClickAt(Tick(window, "new.txt"));
        window.Click("readme.md", last: true);

        await Verify(window.Svg(), "svg");
    }

    // Where a file's tick is: at the left of its line.
    internal static PointF Tick(TestWindow window, string path)
    {
        var name = window.Find(path, last: true);
        return new(window.Browser.PaneBounds.X + 18, name.Y);
    }

    // The readme changed, and two files git doesn't track, one in a folder of its own.
    internal static async Task<TestRepo> Changed(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "Changed");
        await repo.Write("new.txt", "New");
        await repo.Write("src/app.cs", "class App;");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
