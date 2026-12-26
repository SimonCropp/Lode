/// <summary>
/// Several files of Changes at once, and its keys: picked with Command, Shift and the arrows, and
/// ticked, opened, discarded and staged together.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ChangesPickedTests
{
    [Test]
    public async Task TheArrowsGoDownTheFilesEachWithItsDiff()
    {
        using var window = await Shown(TestWindow.Open());

        // Asked for, the pane has the keyboard.
        window.Key(KeyCodes.Down);
        await Assert.That(Picked(window)).IsEqualTo("new.txt");
        await Assert.That(window.Diff()).StartsWith("  U  new.txt");

        window.Key(KeyCodes.Down);
        await Assert.That(Picked(window)).IsEqualTo("readme.md");
        await Assert.That(window.Diff()).StartsWith("  M  readme.md");

        window.Key(KeyCodes.Down);
        window.Key(KeyCodes.Down);
        await Assert.That(Picked(window)).IsEqualTo("src/app.cs");

        window.Key(KeyCodes.Up);
        await Assert.That(Picked(window)).IsEqualTo("readme.md");
    }

    [Test]
    public async Task ShiftAndCommandPickSeveral()
    {
        using var window = await Shown(TestWindow.Open());

        window.Click("new.txt", last: true);
        window.Click("src/app.cs", modifiers: InputModifiers.Shift, last: true);
        await Assert.That(Picked(window)).IsEqualTo("new.txt, readme.md, src/app.cs");

        window.Click("readme.md", modifiers: InputModifiers.Command, last: true);
        await Assert.That(Picked(window)).IsEqualTo("new.txt, src/app.cs");

        window.Click("new.txt", last: true);
        await Assert.That(Picked(window)).IsEqualTo("new.txt");

        window.Key(KeyCodes.Down, InputModifiers.Shift);
        await Assert.That(Picked(window)).IsEqualTo("new.txt, readme.md");

        window.Key(KeyCodes.Up, InputModifiers.Shift);
        await Assert.That(Picked(window)).IsEqualTo("new.txt");
    }

    [Test]
    public async Task SelectAllPicksEveryFileWithTheKeyboardOnThem()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);

        window.Browser.Handle(new(InputKind.Command, MenuEntry.SelectAll));

        await Assert.That(Picked(window)).IsEqualTo("new.txt, readme.md, src/app.cs");
        await Assert.That(window.Selected).IsEqualTo("");
    }

    [Test]
    public async Task SpaceTicksAndUnticksThosePicked()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Key(KeyCodes.Down, InputModifiers.Shift);

        window.Key(KeyCodes.Space);
        await Assert.That(window.Pane()).Contains("> [ ]  U  new.txt\n> [ ]  M  readme.md\n  [checkmark]  U  src/app.cs");

        window.Key(KeyCodes.Space);
        await Assert.That(window.Pane()).Contains("> [checkmark]  U  new.txt\n> [checkmark]  M  readme.md\n  [checkmark]  U  src/app.cs");
    }

    [Test]
    public async Task ATickClickedOnOneOfSeveralPickedIsForThemAll()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Click("readme.md", modifiers: InputModifiers.Shift, last: true);

        window.ClickAt(ChangesPaneTests.Tick(window, "readme.md"));
        await Assert.That(window.Pane()).Contains("> [ ]  U  new.txt\n> [ ]  M  readme.md\n  [checkmark]  U  src/app.cs");

        // And on another, for it alone.
        window.ClickAt(ChangesPaneTests.Tick(window, "src/app.cs"));
        await Assert.That(window.Pane()).Contains("> [ ]  U  new.txt\n> [ ]  M  readme.md\n  [ ]  U  src/app.cs");
    }

    [Test]
    public async Task ReturnOpensThosePicked()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Key(KeyCodes.Down, InputModifiers.Shift);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: new.txt", "open: readme.md"]);
    }

    [Test]
    public async Task TheMenuOfSeveralIsForThemAll()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Click("readme.md", modifiers: InputModifiers.Command, last: true);
        window.Head.MenuAnswers.Enqueue(1);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClick("readme.md", last: true);
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Stage | Unstage (greyed) | - | Discard Changes… | - | Open | Copy Paths | - | Ignore Files (greyed)");
        await Assert.That(window.Head.Log[1]).IsEqualTo("ask: Discard the changes to 2 files?");
        await Assert.That(window.Pane()).Contains("1 changed file\n");
        await Assert.That(window.Pane()).Contains("src/app.cs");
    }

    [Test]
    public async Task SeveralAreStagedTogether()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("new.txt", last: true);
        window.Click("readme.md", modifiers: InputModifiers.Command, last: true);
        window.Head.MenuAnswers.Enqueue(11);

        window.RightClick("new.txt", last: true);
        await window.GitDone();

        await Assert.That(await repo.Git("diff", "--cached", "--name-only")).IsEqualTo("new.txt\nreadme.md");
    }

    [Test]
    public async Task ARightClickOnOneNotPickedPicksItAlone()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Click("readme.md", modifiers: InputModifiers.Command, last: true);

        window.RightClick("src/app.cs", last: true);

        await Assert.That(Picked(window)).IsEqualTo("src/app.cs");
        await Assert.That(window.Head.Log[0]).Contains("Ignore Folder “src”");
    }

    // The arrows are the rows' again once a row is clicked.
    [Test]
    public async Task TheKeysAreForWhatWasClickedLast()
    {
        using var window = await Shown(TestWindow.Open());
        window.Click("new.txt", last: true);
        window.Key(KeyCodes.Escape);
        await Assert.That(window.Diff()).IsEqualTo("");

        window.Click("new.txt");
        window.Key(KeyCodes.Down);

        await Assert.That(window.Diff()).IsEqualTo("");
        await Assert.That(window.Selected).IsEqualTo("readme.md");
    }

    [Test]
    public async Task OneOutOfViewIsScrolledTo()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        for (var i = 10; i < 70; i++)
        {
            await repo.Write($"file{i}.txt", "new");
        }

        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Browser.Draw();
        window.Key(KeyCodes.Up);

        await Assert.That(window.Pane()).Contains("> [checkmark]  U  file69.txt");
        await Assert.That(window.Pane()).DoesNotContain("file10.txt");

        for (var i = 0; i < 59; i++)
        {
            window.Key(KeyCodes.Up);
        }

        await Assert.That(window.Pane()).Contains("> [checkmark]  U  file10.txt");
    }

    static async Task<TestWindow> Shown(TestWindow window)
    {
        await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        return window;
    }

    static string Picked(TestWindow window) =>
        string.Join(
            ", ",
            window
                .Pane()
                .Split('\n')
                .Where(_ => _.StartsWith("> "))
                .Select(_ => _.Split("  ")[^1]));
}
