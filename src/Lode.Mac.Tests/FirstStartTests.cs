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

    // Started over with several windows open, each comes back, and it is asked once for them all.
    [Test]
    public async Task StartedOverWithSeveralWindowsItIsAskedOnce()
    {
        using var windows = new TestWindows(TestWindow.Open(), started: false);
        var root = windows.First.Root;
        windows.First.Settings.FirstStart = true;
        windows.First.Settings.RestartWindows =
        [
            new()
            {
                Tabs = [root]
            },
            new()
            {
                Tabs = [Path.Combine(root, "docs")]
            }
        ];

        windows.Windows.Start([]);

        await Assert.That(windows.Opened.Count).IsEqualTo(2);
        await Assert.That(windows.Front).IsEqualTo("docs");
        await Assert.That(windows.First.Head.Log.Count(_ => _ == "ask: Welcome to Lode")).IsEqualTo(1);
        await Assert.That(windows.First.Settings.FirstStart).IsFalse();
    }

    // Lode goes, with the next start to be a first one, and a shell left to start it again as it
    // was started.
    [Test]
    public async Task SettingsRestartLodeAsAtItsFirstStart()
    {
        using var window = TestWindow.Open();
        window.AddApp(made: true, running: true);
        window.Settings.CodeDirectory = window.Root;
        window.Browser.Size = new(1100, 1200);
        window.Run(Browser.Command.Options);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Restart as first start");
        var cancelled = (window.Settings.FirstStartNext, window.Browser.Closed, window.AfterExit.Count);
        window.Click("Restart as first start");

        await Assert.That(cancelled).IsEqualTo((false, false, 0));
        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Restart Lode as at its first start?");
        await Assert.That(window.Settings.FirstStartNext).IsTrue();
        await Assert.That(window.Settings.CodeDirectory).IsEqualTo(window.Root);
        await Assert.That(window.Browser.Quitting).IsTrue();
        await Assert.That(window.AfterExit).IsEquivalentTo([$"/usr/bin/open -n -a '{Path.Combine(window.Apps, "Lode.app")}'"]);
    }

    // Purging has Cancel as what a Return picks. Lode started by the tool's command, rather than
    // from its app, is started again by it.
    [Test]
    public async Task SettingsPurgesTheSettingsOnceAsked()
    {
        using var window = TestWindow.Open();
        window.AddApp();
        window.Browser.Size = new(1100, 1200);
        window.Run(Browser.Command.Options);

        window.Click("Purge settings and restart");
        var cancelled = (window.Browser.Closed, window.AfterExit.Count);
        window.Head.AskAnswers.Enqueue(1);
        window.Click("Purge settings and restart");

        await Assert.That(cancelled).IsEqualTo((false, 0));
        await Assert.That(window.Head.Buttons[^1]).IsEqualTo("Cancel | Purge and Restart");
        await Assert.That(window.Browser.Quitting).IsTrue();
        await Assert.That(window.AfterExit).IsEquivalentTo([$"nohup '{Path.Combine(window.Apps, "lode")}' >/dev/null 2>&1 </dev/null &"]);
    }

    // What is under way would be stopped part way, so is asked about, and then nothing is purged.
    [Test]
    public async Task WithSomethingUnderWayPurgingAsksAgain()
    {
        using var window = TestWindow.Open();
        window.AddApp();
        window.Browser.Size = new(1100, 1200);
        window.Actions.Add(new("Pull", [window.Root]));
        window.Run(Browser.Command.Options);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Purge settings and restart");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Quit Lode with this still under way?");
        await Assert.That(window.Browser.Closed).IsFalse();
        await Assert.That(window.AfterExit).IsEmpty();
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
