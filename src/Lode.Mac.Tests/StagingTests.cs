/// <summary>
/// What is staged, in a terminal or from Lode's own menus: only that is ticked to go in a commit,
/// until a tick is set, and the Git submenu of the rows stages, unstages, commits, discards and
/// ignores what is picked.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class StagingTests
{
    // As first reported: one of several files of a new repository was staged in a terminal, and
    // Commit committed every one.
    [Test]
    public async Task InANewRepositoryOnlyWhatWasStagedInATerminalIsCommitted()
    {
        using var window = TestWindow.Open();
        var repo = await New(window);
        await repo.Git("add", "one.txt");
        window.Run(Browser.Command.Refresh);

        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains("  [-]  3 changed files\n  [checkmark]  A  one.txt\n  [ ]  U  three.txt\n  [ ]  U  two.txt\n");

        window.Click("Summary (required)");
        window.Type("One");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("ls-tree", "--name-only", "HEAD")).IsEqualTo("one.txt");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? three.txt\n?? two.txt");
    }

    [Test]
    public async Task ATickSetStaysWhateverIsStaged()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.ClickAt(ChangesPaneTests.Tick(window, "new.txt"));
        window.ClickAt(ChangesPaneTests.Tick(window, "new.txt"));

        await repo.Git("add", "readme.md");
        window.Run(Browser.Command.Refresh);

        await Assert.That(window.Pane()).Contains("  [checkmark]  U  new.txt\n  [checkmark]  S  readme.md\n  [ ]  U  src/app.cs");
    }

    [Test]
    public async Task ChangesCanStartWithNothingTicked()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Settings.ChangesStartUnticked = true;
        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Pane()).Contains("  [ ]  3 changed files\n  [ ]  U  new.txt\n  [ ]  M  readme.md\n  [ ]  U  src/app.cs");

        window.ClickAt(ChangesPaneTests.Tick(window, "new.txt"));
        window.Click("Summary (required)");
        window.Type("The new one");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("show", "--format=%s", "--name-only", "HEAD")).IsEqualTo("The new one\n\nnew.txt");
    }

    [Test]
    public async Task SettingsSwitchesWhetherChangesStartUnticked()
    {
        using var window = TestWindow.Open();
        await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Browser.Size = new(1100, 1200);
        window.Run(Browser.Command.Options);

        window.Click("Changes start unticked");

        await Assert.That(window.Settings.ChangesStartUnticked).IsTrue();
        window.Click("Done");
        await Assert.That(window.Pane()).Contains("  [ ]  U  new.txt");

        window.Run(Browser.Command.Options);
        window.Click("Changes start unticked");
        await Assert.That(window.Settings.ChangesStartUnticked).IsFalse();
        window.Click("Done");
        await Assert.That(window.Pane()).Contains("  [checkmark]  U  new.txt");
    }

    [Test]
    public async Task AFilesMenuHasGit()
    {
        using var window = TestWindow.Open();
        await ChangesPaneTests.Changed(window);

        window.RightClick("new.txt");
        window.RightClick("readme.md");

        await Assert.That(window.Head.Log[0]).Contains("| Git | Stage | Unstage (greyed) | Commit… | Discard Changes… | Ignore | - |");
        await Assert.That(window.Head.Log[1]).Contains("| Git | Stage | Unstage | Commit… | Discard Changes… | Ignore (greyed) | - |");
    }

    [Test]
    public async Task AFileWithNothingChangedHasNothingToStage()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("new.txt", "new");
        window.Run(Browser.Command.Refresh);

        window.RightClick("readme.md");

        await Assert.That(window.Head.Log[0]).Contains("| Git | Stage (greyed) | Unstage (greyed) | Commit… (greyed) | Discard Changes… (greyed) | Ignore (greyed) | - |");
    }

    [Test]
    public async Task OutsideARepositoryAFilesMenuHasNoGit()
    {
        using var window = TestWindow.Open();

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[0]).DoesNotContain("Git");
    }

    [Test]
    public async Task StageInAFilesMenuStagesItAndUnstagePutsItBack()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);

        await Pick(window, "new.txt", Browser.Command.StagePicked);
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("new.txt");
        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Pane()).Contains("  [checkmark]  A  new.txt\n  [ ]  M  readme.md\n  [ ]  U  src/app.cs");

        await Pick(window, "new.txt", Browser.Command.UnstagePicked);
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("");
        await Assert.That(repo.Has("new.txt")).IsTrue();
        await Assert.That(window.Pane()).Contains("  [checkmark]  U  new.txt\n  [checkmark]  M  readme.md\n  [checkmark]  U  src/app.cs");
    }

    [Test]
    public async Task StageOnAFolderStagesAllThatChangedInIt()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);

        await Pick(window, "src", Browser.Command.StagePicked);

        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("src/app.cs");
    }

    [Test]
    public async Task UnstageBeforeTheFirstCommitKeepsTheFile()
    {
        using var window = TestWindow.Open();
        var repo = await New(window);
        await repo.Git("add", "one.txt", "two.txt");
        window.Run(Browser.Command.Refresh);

        await Pick(window, "one.txt", Browser.Command.UnstagePicked);

        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("A  two.txt\n?? one.txt\n?? three.txt");
        await Assert.That(await repo.Read("one.txt")).IsEqualTo("one.txt");
    }

    [Test]
    public async Task CommitInAFilesMenuTicksItAloneAndWaitsForASummary()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);

        await Pick(window, "new.txt", Browser.Command.CommitPicked);

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Summary);
        await Assert.That(window.Pane()).Contains("  [checkmark]  U  new.txt\n  [ ]  M  readme.md\n  [ ]  U  src/app.cs");
        await Assert.That(await repo.Git("log", "--format=%s")).IsEqualTo("Initial");

        window.Type("The new one");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("show", "--format=%s", "--name-only", "HEAD")).IsEqualTo("The new one\n\nnew.txt");
    }

    [Test]
    public async Task DiscardInAFilesMenuAsksThenPutsItBack()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Head.AskAnswers.Enqueue(1);

        await Pick(window, "readme.md", Browser.Command.DiscardPicked);

        await Assert.That(window.Head.Log).Contains("ask: Discard the changes to “readme.md”?");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("As committed");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? new.txt\n?? src/");
    }

    [Test]
    public async Task IgnoreInAFilesMenuIgnoresWhatIsPicked()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);

        await Pick(window, "new.txt", Browser.Command.IgnorePicked);
        await Pick(window, "src", Browser.Command.IgnorePicked);

        await Assert.That((await repo.Read(".gitignore")).Trim()).IsEqualTo("/new.txt\n/src/");
    }

    [Test]
    public async Task TheMenuOfTheEmptySpaceHasGitForTheFolder()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.StagePicked);

        window.Browser.Draw();
        window.RightClickAt(new(600, 500));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).Contains("| Git | Stage All | Unstage All | Commit… | Stash All Changes… | Discard All Changes… | - | Fetch | Pull | Push | Switch Branch… | - |");
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("new.txt\nreadme.md\nsrc/app.cs");
    }

    [Test]
    public async Task BelowTheRootStageAllIsForTheFolderShown()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Click("src", clicks: 2);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.StagePicked);

        window.Browser.Draw();
        window.RightClickAt(new(600, 500));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).Contains("| Git | Stage All in This Folder | Unstage All in This Folder (greyed) | Commit… |");
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("src/app.cs");
    }

    [Test]
    public async Task ChangesOwnMenuStagesAndUnstages()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Head.MenuAnswers.Enqueue(11);
        window.RightClick("readme.md", last: true);
        await window.GitDone();
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("readme.md");

        window.Head.MenuAnswers.Enqueue(12);
        window.RightClick("readme.md", last: true);
        await window.GitDone();
        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task ARowsMenuOpensTheCommandPalette()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.Palette);

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[0]).EndsWith(" | - | Command Palette…");
        await Assert.That(window.Picker()).IsNotEqualTo("");
        window.Key(KeyCodes.Escape);

        window.Head.MenuAnswers.Enqueue((int) Browser.Command.Palette);
        window.Browser.Draw();
        window.RightClickAt(new(600, 500));

        await Assert.That(window.Head.Log[1]).EndsWith(" | - | Command Palette…");
        await Assert.That(window.Picker()).IsNotEqualTo("");
    }

    // A window as Lode opens it offers Changes in a repository, one with no commits too, with
    // nothing asked for.
    [Test]
    public async Task ChangesShowsByItselfInANewRepository()
    {
        using var windows = new TestWindows(TestWindow.Open());
        var window = windows.First;
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.None);

        await New(window);

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
        await Assert.That(window.Pane()).Contains("3 changed files");
        await Assert.That(window.Pane()).Contains("one.txt");
    }

    [Test]
    public async Task ChangesPutAwayStaysAwayUntilAskedFor()
    {
        using var windows = new TestWindows(TestWindow.Open());
        var window = windows.First;
        await New(window);

        var pane = window.Browser.PaneBounds;
        window.Browser.Draw();
        window.ClickAt(new(pane.Right - 16, pane.Y + 16));
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.None);
        await Assert.That(window.Settings.GitPanePutAway).IsTrue();

        var other = windows.New();
        await Assert.That(other.Browser.Pane).IsEqualTo(Browser.GitPane.None);

        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
        await Assert.That(window.Settings.GitPanePutAway).IsFalse();
    }

    [Test]
    public async Task ANarrowWindowKeepsItsRowsUntilChangesIsAskedFor()
    {
        using var windows = new TestWindows(TestWindow.Open());
        var window = windows.First;
        await New(window);

        window.Browser.Size = new(700, 500);
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.None);

        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
    }

    static async Task Pick(TestWindow window, string file, Browser.Command command)
    {
        window.Head.MenuAnswers.Enqueue((int) command);
        window.RightClick(file);
        await window.GitDone();
    }

    // A repository with nothing committed, and three files made in it.
    static async Task<TestRepo> New(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Git("update-ref", "-d", "HEAD");
        await repo.Git("rm", "--cached", "--quiet", "readme.md");
        File.Delete(Path.Combine(repo.Folder, "readme.md"));
        foreach (var name in new[] {"one.txt", "two.txt", "three.txt"})
        {
            await repo.Write(name, name);
        }

        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
