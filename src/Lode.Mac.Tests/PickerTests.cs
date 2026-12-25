/// <summary>
/// A picker, the list put up over the window to pick from, by way of the command palette, which
/// is one with nothing to read first: what is typed narrows it, the arrows and a click move
/// over it, Return picks, and nothing behind it answers until it has gone.
/// </summary>
public class PickerTests
{
    [Test]
    public async Task ThePaletteListsEveryCommandWithItsMenuAndKey()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.Palette);

        var lines = window.Picker().Split('\n');
        await Assert.That(lines[0]).IsEqualTo("  Commands");
        await Assert.That(lines[1]).IsEqualTo("  [magnifyingglass]  Type a command");
        await Assert.That(lines[2]).IsEqualTo("> Settings  Lode  ⌘,");
        await Assert.That(lines[3]).IsEqualTo("  Check for Updates  Lode");
        await Assert.That(lines[4]).IsEqualTo("  New Window  File  ⌘N");
        await Assert.That(lines[5]).IsEqualTo("  New Tab  File  ⌘T");
        await Assert.That(lines[^1]).IsEqualTo("  Cancel  Run");
    }

    [Test]
    public async Task EveryCommandOfTheMenuBarIsInThePalette()
    {
        using var window = TestWindow.Open(name: "Tall");
        window.Browser.Size = new(900, 4000);

        window.Run(Browser.Command.Palette);
        window.Type("git");

        // Twelve rows at most are shown at once, so those of one menu are asked for.
        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Commands
                  [magnifyingglass]  git
                > Fetch  Git  ⇧⌘F
                  Pull  Git  ⇧⌘P
                  Push  Git  ⇧⌘U
                  Commit  Git  ⌘↩
                  Stash All Changes  Git
                  Switch Branch  Git  ⌘B
                  New Branch  Git
                  Worktrees  Git
                  Merge into Current Branch  Git
                  Squash and Merge into Current Branch  Git
                  Rebase Current Branch  Git
                  Clean Up Branches  Git
                  Cancel  Run
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task WhatIsTypedNarrowsTheRowsToThoseWithEveryWordOfIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);

        window.Type("tab show");

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Commands
                  [magnifyingglass]  tab show
                > Show Next Tab  Go  ⇧⌘]
                  Show Previous Tab  Go  ⇧⌘[
                  Cancel  Run
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ReturnRunsTheCommandTheKeyboardIsOn()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Type("hidden");

        window.Key(KeyCodes.Return);

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(window.Names).DoesNotContain(".hidden");
    }

    [Test]
    public async Task AClickOnARowRunsIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Type("new tab");

        window.Click("New Tab", last: true);

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    [Test]
    public async Task TheArrowsMoveOverTheRowsAndStopAtTheEnds()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Type("tab");

        window.Key(KeyCodes.Up);
        await Assert.That(Focused(window)).IsEqualTo("New Tab  File  ⌘T");

        window.Key(KeyCodes.Down);
        window.Key(KeyCodes.Down);
        await Assert.That(Focused(window)).IsEqualTo("Close Tab  File  ⌘W");

        window.Key(KeyCodes.End);
        window.Key(KeyCodes.Down);
        await Assert.That(Focused(window)).IsEqualTo("Move Tab to New Window  Window");

        window.Key(KeyCodes.Home);
        await Assert.That(Focused(window)).IsEqualTo("New Tab  File  ⌘T");
    }

    [Test]
    public async Task TheRowTheKeyboardGoesToIsScrolledIntoView()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);

        window.Key(KeyCodes.End);

        var lines = window.Picker().Split('\n');
        await Assert.That(lines[^2]).IsEqualTo("> Move Tab to New Window  Window");
        await Assert.That(window.Picker()).DoesNotContain("Settings");
    }

    [Test]
    public async Task TheWheelScrollsTheRowsWhereThereAreMoreThanFit()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        var over = window.Find("New Tab", last: true);

        // A trackpad turns it a little at a time, which adds up to rows.
        for (var turn = 0; turn < 13; turn++)
        {
            window.Browser.Handle(new(InputKind.Wheel, X: over.X, Y: over.Y, Amount: 4, Precise: true));
        }

        var lines = window.Picker().Split('\n');
        await Assert.That(lines[2]).IsEqualTo("  New Window  File  ⌘N");
    }

    [Test]
    public async Task DeleteTakesBackWhatWasTypedAndWithCommandAllOfIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Type("tabs");

        window.Key(KeyCodes.Delete);
        await Assert.That(window.Picker()).Contains("[magnifyingglass]  tab\n");

        window.Key(KeyCodes.Delete, InputModifiers.Command);
        await Assert.That(window.Picker()).Contains("[magnifyingglass]  Type a command\n");
    }

    [Test]
    public async Task WithNothingLeftToPickReturnDoesNothing()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Type("no such command");

        window.Key(KeyCodes.Return);

        await Assert.That(window.Browser.Picking).IsTrue();
        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Commands
                  [magnifyingglass]  no such command
                  Cancel  Run
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task EscapeClosesIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);

        window.Key(KeyCodes.Escape);

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(window.Picker()).IsEqualTo("");
    }

    [Test]
    public async Task CancelAndAClickOutsideItCloseIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);
        window.Click("Cancel", last: true);
        await Assert.That(window.Browser.Picking).IsFalse();

        window.Run(Browser.Command.Palette);
        window.Browser.Draw();
        window.ClickAt(new(5, 300));
        await Assert.That(window.Browser.Picking).IsFalse();
    }

    [Test]
    public async Task NothingBehindItAnswersAClickOrAKey()
    {
        using var window = TestWindow.Open();
        var docs = window.Find("docs");
        window.Browser.Size = new(900, 300);
        window.Run(Browser.Command.Palette);

        // On the panel, over where the row is: neither the row nor the picker takes it.
        var panel = window.Find("Commands", last: true);
        window.ClickAt(new(docs.X, panel.Y), clicks: 2);
        window.Key(KeyCodes.Down, InputModifiers.Command);

        await Assert.That(window.Browser.Picking).IsTrue();
        await Assert.That(window.Where).IsEqualTo(".");
        await Assert.That(window.Selected).IsEqualTo("");
    }

    [Test]
    public async Task ACommandFromTheMenuBarTakesItsPlace()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Palette);

        window.Run(Browser.Command.NewTab);

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    [Test]
    public async Task NothingBehindItIsLitForThePointer()
    {
        using var window = TestWindow.Open();
        window.Hover("docs");
        var before = window.Browser.Draw().Items.Count(_ => _.Color == Palette.Light.Hover);

        window.Run(Browser.Command.Palette);
        var after = window.Browser.Draw().Items.Count(_ => _.Color == Palette.Light.Hover);

        await Assert.That(before).IsEqualTo(1);
        await Assert.That(after).IsEqualTo(0);
    }

    [Test]
    public async Task ThePaletteOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        window.Run(Browser.Command.Palette);
        window.Type("branch");

        await Verify(window.Svg(), "svg");
    }

    // What the row the keyboard is on says.
    static string Focused(TestWindow window) =>
        window.Picker()
            .Split('\n')
            .Single(_ => _.StartsWith('>'))[2..]
            .Trim();
}
