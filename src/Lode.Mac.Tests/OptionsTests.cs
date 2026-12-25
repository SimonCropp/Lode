/// <summary>
/// Settings, the Windows head's Options: a page shown in place of the folder's rows, with a row
/// for each setting that a click changes.
/// </summary>
public class OptionsTests
{
    [Test]
    public async Task TheApplicationMenuHasSettings()
    {
        var items = MenuBar.Build();

        var settings = items.Single(_ => _.Id == (int) Browser.Command.Options);

        await Assert.That(settings.Title).IsEqualTo("Settings…");
        await Assert.That(settings.Key).IsEqualTo(",");
        // In the application's own menu, the first, where a Mac has it.
        await Assert.That(settings.Parent).IsEqualTo(0);
    }

    [Test]
    public async Task SettingsAreShownInPlaceOfTheRows()
    {
        using var window = TestWindow.Open();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "repo");

        window.Run(Browser.Command.Options);

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task DoneAndEscapePutTheRowsBack()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.Options);
        var shown = window.Browser.ShowingOptions;
        window.Click("Done");
        var afterDone = window.Browser.ShowingOptions;
        window.Run(Browser.Command.Options);
        window.Key(KeyCodes.Escape);

        await Assert.That(shown).IsTrue();
        await Assert.That(afterDone).IsFalse();
        await Assert.That(window.Browser.ShowingOptions).IsFalse();
        await Assert.That(window.Svg()).Contains("notes.txt");
    }

    // Going anywhere is to see its rows: a place in the sidebar, the one already shown too, or
    // another tab.
    [Test]
    public async Task GoingToAFolderPutsTheRowsBack()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.Options);
        window.Click("Home");
        var afterHome = window.Browser.ShowingOptions;
        window.Run(Browser.Command.Options);
        window.Click("docs");
        var afterDocs = window.Browser.ShowingOptions;
        window.Run(Browser.Command.Options);
        window.Run(Browser.Command.NewTab);

        await Assert.That(afterHome).IsFalse();
        await Assert.That(afterDocs).IsFalse();
        await Assert.That(window.Browser.ShowingOptions).IsFalse();
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    // The folder shown is offered where there is no code folder yet, so going to it first, then
    // here, sets it with a Return.
    [Test]
    public async Task TheCodeFolderIsAskedForAsAPath()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("~/repo/");

        window.Click("Code folder");

        await Assert.That(window.Head.Log).IsEquivalentTo([$"prompt: Code Folder [{Path.Combine(window.Root, "docs")}]"]);
        await Assert.That(window.Settings.CodeDirectory).IsEqualTo(Path.Combine(window.Root, "repo"));
        await Assert.That(window.Svg()).Contains(">~/repo<");
    }

    [Test]
    public async Task TheCodeFolderOfferedIsTheOneSet()
    {
        using var window = TestWindow.Open();
        var code = Path.Combine(window.Root, "repo");
        window.Settings.CodeDirectory = code;
        window.Run(Browser.Command.Options);

        // Left at Cancel, which is what the head answers with none queued.
        window.Click("Code folder");

        await Assert.That(window.Head.Log).IsEquivalentTo([$"prompt: Code Folder [{code}]"]);
        await Assert.That(window.Settings.CodeDirectory).IsEqualTo(code);
    }

    [Test]
    public async Task AnEmptyPathIsNoCodeFolder()
    {
        using var window = TestWindow.Open();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "repo");
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue(" ");

        window.Click("Code folder");

        await Assert.That(window.Settings.CodeDirectory).IsNull();
        await Assert.That(window.Svg()).Contains(">None<");
    }

    [Test]
    public async Task APathThatIsNoFolderIsNotTakenForTheCodeFolder()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("~/nowhere");

        window.Click("Code folder");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: There is no folder at that path");
        await Assert.That(window.Settings.CodeDirectory).IsNull();
    }

    [Test]
    public async Task TheAppearanceIsPickedFromAMenu()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.MenuAnswers.Enqueue(3);

        window.Click("Appearance");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: System (ticked) | Light | Dark"]);
        await Assert.That(window.Settings.Theme).IsEqualTo(Theme.Dark);
        await Assert.That(window.Browser.Draw().Dark).IsTrue();
    }

    [Test]
    public async Task AMenuLeftWithNothingPickedLeavesTheAppearance()
    {
        using var window = TestWindow.Open();
        window.Settings.Theme = Theme.Light;
        window.Run(Browser.Command.Options);

        window.Click("Appearance");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: System | Light (ticked) | Dark"]);
        await Assert.That(window.Settings.Theme).IsEqualTo(Theme.Light);
    }

    [Test]
    public async Task HiddenFilesAreLeftOutOnceSwitchedOff()
    {
        using var window = TestWindow.Open();
        var before = window.Names;
        window.Run(Browser.Command.Options);

        window.Click("Hidden files");
        window.Click("Done");

        await Assert.That(before).Contains(".hidden");
        await Assert.That(window.Settings.ShowHidden).IsFalse();
        await Assert.That(window.Names).DoesNotContain(".hidden");
    }

    [Test]
    public async Task FetchingInTheBackgroundIsSwitchedOffAndOn()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);

        window.Click("Fetch in the background");
        var off = window.Settings.FetchInBackground;
        window.Click("Fetch in the background");

        await Assert.That(off).IsFalse();
        await Assert.That(window.Settings.FetchInBackground).IsTrue();
    }

    [Test]
    public async Task ClosingTabsNotLookedAtIsSwitchedOnAndOff()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);

        window.Click("Close tabs not looked at");
        var on = window.Settings.CloseUnusedTabs;
        window.Click("Close tabs not looked at");

        await Assert.That(on).IsTrue();
        await Assert.That(window.Settings.CloseUnusedTabs).IsFalse();
    }

    // At least an hour: none would close every tab the moment it stopped showing.
    [Test]
    public async Task HowLongATabGoesUnlookedAtIsAskedForInHours()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("6");
        window.Head.PromptAnswers.Enqueue("0");
        window.Head.PromptAnswers.Enqueue("soon");
        window.Head.PromptAnswers.Enqueue(null);

        window.Click("Close them after");
        var six = (window.Settings.UnusedTabHours, window.Svg().Contains(">6 hours<"));
        window.Click("Close them after");
        window.Click("Close them after");
        window.Click("Close them after");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "prompt: Close Tabs Not Looked At [24]",
            "prompt: Close Tabs Not Looked At [6]",
            "prompt: Close Tabs Not Looked At [6]",
            "prompt: Close Tabs Not Looked At [6]"
        ]);
        await Assert.That(six).IsEqualTo((6, true));
        await Assert.That(window.Settings.UnusedTabHours).IsEqualTo(6);
    }

    // More settings than the window has room for: the wheel brings the rest up, under the
    // heading, which stays.
    [Test]
    public async Task TheSettingsScrollWhereTheWindowIsTooShortForThemAll()
    {
        using var window = TestWindow.Open();
        window.Browser.Size = new(900, 400);
        window.Run(Browser.Command.Options);
        var page = window.Find("Code folder");
        await Assert.That(window.Svg()).DoesNotContain(">Purge keeps<");
        await Assert.That(window.Browser.Draw().Scrollers.Count(_ => _.Id == 10)).IsEqualTo(1);

        window.Browser.Handle(new(InputKind.Wheel, X: page.X, Y: page.Y + 60, Amount: 100));

        await Assert.That(window.Svg()).Contains(">Purge keeps<");
        await Assert.That(window.Svg()).Contains(">Settings<");

        // One scrolled up under the heading is not clicked through it.
        var done = window.Find("Done");
        window.ClickAt(new(page.X, done.Y));
        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Browser.ShowingOptions).IsTrue();

        // And the scroller's own knob goes back to the top.
        window.Browser.Handle(new(InputKind.ScrollTo, Id: 10, Value: 0));
        await Assert.That(window.Svg()).Contains(">Code folder<");
    }

    // No less than five minutes, nor more than a day, as the Windows head's Options has it.
    [Test]
    public async Task HowOftenToFetchIsAskedForInMinutes()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("90");
        window.Head.PromptAnswers.Enqueue("1");
        window.Head.PromptAnswers.Enqueue("100000");

        window.Click("Fetch every");
        var ninety = (window.Settings.FetchMinutes, window.Svg().Contains(">90 minutes<"));
        window.Click("Fetch every");
        var least = window.Settings.FetchMinutes;
        window.Click("Fetch every");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "prompt: Fetch Every [60]",
            "prompt: Fetch Every [90]",
            "prompt: Fetch Every [5]"
        ]);
        await Assert.That(ninety).IsEqualTo((90, true));
        await Assert.That(least).IsEqualTo(5);
        await Assert.That(window.Settings.FetchMinutes).IsEqualTo(1440);
        await Assert.That(window.Svg()).Contains(">24 hours<");
    }

    [Test]
    public async Task WhatIsNoNumberOfMinutesIsNotTaken()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("hourly");

        window.Click("Fetch every");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: That isn’t a number of minutes");
        await Assert.That(window.Settings.FetchMinutes).IsEqualTo(60);
    }

    // With the settings shown in place of the rows, what is picked can't be seen, and no
    // command is for it: Move to Trash with a file picked put it in the Trash unseen.
    [Test]
    public async Task WithSettingsShownACommandIsNotForWhatIsPicked()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");
        window.Run(Browser.Command.Options);

        window.Run(Browser.Command.Trash);
        window.Run(Browser.Command.Open);
        window.Run(Browser.Command.Rename);
        window.Key(KeyCodes.Down);
        window.Type("b");

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(File.Exists(Path.Combine(window.Root, "notes.txt"))).IsTrue();
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
    }

    // A row the window is too short for is under the status line, where a click is not for it.
    [Test]
    public async Task ARowTheWindowIsTooShortForIsNotClicked()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        var fetch = window.Find("Fetch in the background");
        window.Browser.Size = new(700, 250);
        window.Browser.Draw();

        window.ClickAt(fetch);

        await Assert.That(window.Settings.FetchInBackground).IsTrue();
    }
}
