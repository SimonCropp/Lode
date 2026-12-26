/// <summary>
/// What a new install is asked, once, as its first window comes up, and the terminal picked in
/// Settings.
/// </summary>
public class FirstStartTests
{
    [Test]
    public async Task ANewInstallIsAskedForItsCodeFolderAndAppearance()
    {
        using var windows = new TestWindows(TestWindow.Open(), started: false);
        var window = windows.First;
        var code = Path.Combine(window.Root, "docs");
        window.Settings.FirstStart = true;
        window.Head.AskAnswers.Enqueue(0);
        window.Head.Chosen.Enqueue(code);
        window.Head.AskAnswers.Enqueue(2);

        windows.Windows.Start([window.Root]);

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Welcome to Lode",
            $"choose folder: Pick the folder your git repositories are in. [{Path.GetFileName(window.Root)}] (Choose)",
            "ask: How should Lode look?"
        ]);
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Choose Code Folder… | Skip", "As macOS Is | Light | Dark"]);
        await Assert.That(window.Settings.CodeDirectory).IsEqualTo(code);
        await Assert.That(window.Settings.Theme).IsEqualTo(Theme.Dark);
        await Assert.That(window.Settings.FirstStart).IsFalse();
    }

    [Test]
    public async Task SkippedNothingIsSetAndItIsNotAskedAgain()
    {
        using var windows = new TestWindows(TestWindow.Open(), started: false);
        var window = windows.First;
        window.Settings.FirstStart = true;
        window.Head.AskAnswers.Enqueue(1);

        windows.Windows.Start([window.Root]);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Welcome to Lode", "ask: How should Lode look?"]);
        await Assert.That(window.Settings.CodeDirectory).IsNull();
        await Assert.That(window.Settings.Theme).IsEqualTo(Theme.System);
        await Assert.That(window.Settings.FirstStart).IsFalse();
    }

    [Test]
    public async Task OneWithSettingsAlreadyIsAskedNothing()
    {
        using var windows = new TestWindows(TestWindow.Open(), started: false);

        windows.Windows.Start([windows.First.Root]);

        await Assert.That(windows.First.Head.Log.Count).IsEqualTo(0);
    }

    [Test]
    public async Task OpenInTerminalOpensTheTerminalPicked()
    {
        const string iTerm = "/Applications/iTerm.app";
        using var window = TestWindow.Open();
        window.Browser.Editors = new(["/Applications"], static _ => _ == iTerm);
        window.Browser.Size = new(1100, 1200);

        window.Run(Browser.Command.Options);
        window.Head.MenuAnswers.Enqueue(10);
        window.Click("Terminal");
        window.Run(Browser.Command.Options);

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Terminal (ticked) | iTerm | - | Other…");
        await Assert.That(window.Settings.TerminalApp).IsEqualTo(iTerm);

        window.Key(KeyCodes.Escape);
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.Terminal);
        await Assert.That(window.Head.Log[^1]).IsEqualTo("open with iTerm.app: docs");
    }

    // One gone since it was picked is macOS's own again.
    [Test]
    public async Task WithNonePickedOrOneGoneItIsMacOssOwn()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.Terminal);
        window.Settings.TerminalApp = "/Applications/Gone.app";
        window.Run(Browser.Command.Terminal);

        await Assert.That(window.Head.Log).IsEquivalentTo(["terminal: docs", "terminal: docs"]);
    }
}
