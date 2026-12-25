/// <summary>
/// Lode's app in Applications and what macOS hands it, on the macOS page of Settings: the app
/// made and removed, each kind of repository link and folders taken over and given back, and
/// the Dock's menu. The fake head answers for which app macOS hands things to.
/// </summary>
public class LodeAppTests
{
    const string gitHubDesktop = "x-github-client";
    const string visualStudio = "git-client";

    // Settings at its macOS page, with an app to make, or made.
    static TestWindow OnThePage(bool made = false, bool running = false, [CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.AddApp(made, running);
        window.Run(Browser.Command.Options);
        window.Click("macOS");
        return window;
    }

    // An app that had the links before Lode: a folder, as an app is.
    static string AppCalled(TestWindow window, string name)
    {
        var app = Path.Combine(window.Apps, name);
        Directory.CreateDirectory(app);
        return app;
    }

    static string InfoPlist(TestWindow window) =>
        File.ReadAllText(Path.Combine(window.Apps, "Lode.app", "Contents", "Info.plist"));

    [Test]
    public async Task WithNoAppToMakeSettingsHaveTheOnePage()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.Options);

        await Assert.That(window.Svg()).DoesNotContain(">macOS<");
    }

    [Test]
    public async Task TheMacOSPage()
    {
        using var window = OnThePage();

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task TheMacOSPageWithLinksAndFoldersHandedToLode()
    {
        using var window = OnThePage(made: true, running: true);
        window.Head.LinkApps[gitHubDesktop] = AppCalled(window, "GitHub Desktop.app");

        window.Click("GitHub Desktop’s links");
        window.Click("Folders open in Lode");

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task AddingLodeToApplicationsMakesItAndStartsLodeFromIt()
    {
        using var window = OnThePage();

        window.Click("Lode.app");

        var bundle = Path.Combine(window.Apps, "Lode.app");
        await Assert.That(window.Head.Log).Contains("ask: Add Lode to Applications?");
        await Assert.That(window.Head.Buttons[^1]).IsEqualTo("Add | Cancel");
        await Assert.That(File.Exists(Path.Combine(bundle, "Contents", "MacOS", "Lode"))).IsTrue();

        // macOS is told of it, and the shell left to start it once this Lode has gone.
        await Assert.That(window.Head.Log).Contains("registered: Lode.app");
        await Assert.That(window.AfterExit).IsEquivalentTo([$"/usr/bin/open -n -a '{bundle}'"]);
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    [Test]
    public async Task AddingCancelledMakesNothing()
    {
        using var window = OnThePage();
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Lode.app");

        await Assert.That(Directory.Exists(Path.Combine(window.Apps, "Lode.app"))).IsFalse();
        await Assert.That(window.AfterExit).IsEmpty();
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task ALodeAppThatIsNotLodesIsLeftAsItIs()
    {
        using var window = TestWindow.Open();
        window.AddApp();
        var contents = Path.Combine(window.Apps, "Lode.app", "Contents");
        Directory.CreateDirectory(contents);
        await File.WriteAllTextAsync(Path.Combine(contents, "Info.plist"), "another's");
        window.Run(Browser.Command.Options);
        window.Click("macOS");
        var shown = window.Svg();

        window.Click("Lode.app");
        window.Click("GitHub Desktop’s links");

        await Assert.That(shown).Contains("Not Lode’s");
        await Assert.That(window.Head.Log.Where(_ => _.StartsWith("ask:"))).IsEquivalentTo(["ask: That Lode.app isn’t one Lode made", "ask: That Lode.app isn’t one Lode made"]);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(contents, "Info.plist"))).IsEqualTo("another's");
        await Assert.That(window.Head.LinkApps).IsEmpty();
    }

    [Test]
    public async Task LinksAreTakenFromTheAppThatHadThemAndGivenBack()
    {
        using var window = OnThePage(made: true, running: true);
        var desktop = AppCalled(window, "GitHub Desktop.app");
        window.Head.LinkApps[gitHubDesktop] = desktop;

        window.Click("GitHub Desktop’s links");
        var taken = window.Head.LinkApps[gitHubDesktop];
        var said = InfoPlist(window);
        var remembered = window.Settings.LinksTaken[gitHubDesktop];
        var status = window.Status;
        window.Click("GitHub Desktop’s links");

        // The app says it opens them, which is what lets macOS hand them over.
        await Assert.That(Path.GetFileName(taken)).IsEqualTo("Lode.app");
        await Assert.That(said).Contains($"<string>{gitHubDesktop}</string>");
        await Assert.That(said).DoesNotContain(visualStudio);
        await Assert.That(remembered).IsEqualTo(desktop);
        await Assert.That(status).IsEqualTo("GitHub Desktop’s links open in Lode");

        // Given back: to the app that had them, and Lode no longer says it opens them.
        await Assert.That(window.Head.LinkApps[gitHubDesktop]).IsEqualTo(desktop);
        await Assert.That(InfoPlist(window)).DoesNotContain("CFBundleURLTypes");
        await Assert.That(window.Settings.LinksTaken).IsEmpty();
        await Assert.That(window.Status).IsEqualTo("GitHub Desktop’s links given back");

        // Running from the app already: nothing is started again.
        await Assert.That(window.AfterExit).IsEmpty();
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    // macOS hands a link only to an app: taking them where there is none makes it, once asked,
    // and Lode starts again from it, as the one the links are handed to.
    [Test]
    public async Task TakingLinksWithNoAppMakesItFirstAndStartsLodeFromIt()
    {
        using var window = OnThePage();

        window.Click("Visual Studio’s links");

        var bundle = Path.Combine(window.Apps, "Lode.app");
        await Assert.That(window.Head.Log).Contains("ask: This needs Lode.app");
        await Assert.That(InfoPlist(window)).Contains($"<string>{visualStudio}</string>");
        await Assert.That(Path.GetFileName(window.Head.LinkApps[visualStudio])).IsEqualTo("Lode.app");

        // Nothing opened them before, which is what they are given back to.
        await Assert.That(window.Settings.LinksTaken[visualStudio]).IsEqualTo("");
        await Assert.That(window.AfterExit).IsEquivalentTo([$"/usr/bin/open -n -a '{bundle}'"]);
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    [Test]
    public async Task TakingLinksWithNoAppAndTheAppRefusedTakesNothing()
    {
        using var window = OnThePage();
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Visual Studio’s links");

        await Assert.That(Directory.Exists(Path.Combine(window.Apps, "Lode.app"))).IsFalse();
        await Assert.That(window.Head.LinkApps).IsEmpty();
        await Assert.That(window.Settings.LinksTaken).IsEmpty();
    }

    // GitHub Desktop makes itself what opens its links each time it starts. The page says so,
    // and a click has them open in Lode again, still to be given back to GitHub Desktop.
    [Test]
    public async Task LinksTheAppTookBackAreSaidToBeAndTakenAgain()
    {
        using var window = OnThePage(made: true, running: true);
        var desktop = AppCalled(window, "GitHub Desktop.app");
        window.Head.LinkApps[gitHubDesktop] = desktop;
        window.Click("GitHub Desktop’s links");

        window.Head.LinkApps[gitHubDesktop] = desktop;
        window.Click("General");
        window.Click("macOS");
        var shown = window.Svg();
        window.Click("GitHub Desktop’s links");

        await Assert.That(shown).Contains("GitHub Desktop has taken its links back. A click has them open in Lode again.");
        await Assert.That(Path.GetFileName(window.Head.LinkApps[gitHubDesktop])).IsEqualTo("Lode.app");
        await Assert.That(window.Settings.LinksTaken[gitHubDesktop]).IsEqualTo(desktop);
    }

    [Test]
    public async Task LinksMacOSWontHandOverStayAsTheyWere()
    {
        using var window = OnThePage(made: true, running: true);
        var desktop = AppCalled(window, "GitHub Desktop.app");
        window.Head.LinkApps[gitHubDesktop] = desktop;
        window.Head.RefusesDefaults = true;

        window.Click("GitHub Desktop’s links");

        await Assert.That(window.Head.Log).Contains("ask: macOS wouldn’t hand GitHub Desktop’s links to Lode");
        await Assert.That(window.Head.LinkApps[gitHubDesktop]).IsEqualTo(desktop);
        await Assert.That(window.Settings.LinksTaken).IsEmpty();
        await Assert.That(InfoPlist(window)).DoesNotContain("CFBundleURLTypes");
    }

    [Test]
    public async Task FoldersAreTakenFromFinderAndGivenBack()
    {
        using var window = OnThePage(made: true, running: true);
        var finder = window.Head.FolderApp;

        window.Click("Folders open in Lode");
        var taken = window.Head.FolderApp;
        var remembered = window.Settings.FoldersTakenFrom;
        var status = window.Status;
        window.Click("Folders open in Lode");

        await Assert.That(Path.GetFileName(taken)).IsEqualTo("Lode.app");
        await Assert.That(remembered).IsEqualTo(finder);
        await Assert.That(status).IsEqualTo("Folders open in Lode");
        await Assert.That(window.Head.FolderApp).IsEqualTo(finder);
        await Assert.That(window.Settings.FoldersTakenFrom).IsNull();
        await Assert.That(window.Status).IsEqualTo("Folders open in Finder again");
    }

    // A program can't delete the app it is running from and carry on. What the app was handed
    // is given back while it is still there to say so of, and the rest is left to the shell.
    [Test]
    public async Task RemovingTheAppLodeRunsFromGivesBackWhatItHadAndIsLeftToTheShell()
    {
        using var window = OnThePage(made: true, running: true);
        var desktop = AppCalled(window, "GitHub Desktop.app");
        var finder = window.Head.FolderApp;
        window.Head.LinkApps[gitHubDesktop] = desktop;
        window.Click("GitHub Desktop’s links");
        window.Click("Folders open in Lode");

        window.Click("Lode.app");

        var bundle = Path.Combine(window.Apps, "Lode.app");
        await Assert.That(window.Head.Log).Contains("ask: Remove Lode.app from Applications?");
        await Assert.That(window.Head.LinkApps[gitHubDesktop]).IsEqualTo(desktop);
        await Assert.That(window.Head.FolderApp).IsEqualTo(finder);
        await Assert.That(window.Settings.LinksTaken).IsEmpty();
        await Assert.That(window.Settings.FoldersTakenFrom).IsNull();
        await Assert.That(Directory.Exists(bundle)).IsTrue();
        await Assert.That(window.AfterExit).IsEquivalentTo([$"rm -rf '{bundle}'; nohup '{Path.Combine(window.Apps, "lode")}' >/dev/null 2>&1 </dev/null &"]);
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    [Test]
    public async Task RemovingTheAppFromALodeNotRunningFromItDeletesIt()
    {
        using var window = OnThePage(made: true);

        window.Click("Lode.app");

        await Assert.That(Directory.Exists(Path.Combine(window.Apps, "Lode.app"))).IsFalse();
        await Assert.That(window.Status).IsEqualTo("Lode.app removed");
        await Assert.That(window.AfterExit).IsEmpty();
        await Assert.That(window.Browser.Closed).IsFalse();
        await Assert.That(window.Svg()).Contains("Not there");
    }

    [Test]
    public async Task RemovingCancelledLeavesTheApp()
    {
        using var window = OnThePage(made: true, running: true);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Lode.app");

        await Assert.That(Directory.Exists(Path.Combine(window.Apps, "Lode.app"))).IsTrue();
        await Assert.That(window.AfterExit).IsEmpty();
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    // A new tab, then the folders pinned, then those lately gone to that aren't pinned.
    [Test]
    public async Task TheDockMenuHasANewWindowAndTabThenThePinnedAndRecentFolders()
    {
        using var window = TestWindow.Open();
        var docs = Path.Combine(window.Root, "docs");
        var repo = Path.Combine(window.Root, "repo");
        window.Settings.PinnedFolders.Add(docs);
        window.Settings.RecentFolders.AddRange([docs, repo]);

        var menu = window.Browser.DockMenu();

        await Assert.That(menu.Select(Described)).IsEquivalentTo(["New Window", "New Tab", "-", "docs", "-", "repo"]);
        await Assert.That(menu[0].Id).IsEqualTo((int) Browser.Command.NewWindow);
        await Assert.That(menu[1].Id).IsEqualTo((int) Browser.Command.NewTab);
    }

    [Test]
    public async Task WithNothingPinnedOrRecentTheDockMenuIsANewWindowAndTab()
    {
        using var window = TestWindow.Open();
        window.Settings.RecentFolders.Clear();

        await Assert.That(window.Browser.DockMenu().Select(Described)).IsEquivalentTo(["New Window", "New Tab"]);
    }

    [Test]
    public async Task RecentFoldersLeftOutOfTheSidebarAreLeftOutOfTheDockMenu()
    {
        using var window = TestWindow.Open();
        window.Settings.RecentFolders.Add(Path.Combine(window.Root, "repo"));
        window.Settings.ShowRecent = false;

        await Assert.That(window.Browser.DockMenu().Select(Described)).IsEquivalentTo(["New Window", "New Tab"]);
    }

    // In the tab that shows it already, or a new one: picked twice, there is the one tab of it.
    [Test]
    public async Task AFolderOfTheDockMenuIsShownInItsTabOrANewOne()
    {
        using var window = TestWindow.Open();
        window.Settings.RecentFolders.Clear();
        window.Settings.PinnedFolders.Add(Path.Combine(window.Root, "docs"));
        var docs = window.Browser.DockMenu().Single(_ => _.Title == "docs");

        window.Browser.Handle(new(InputKind.Command, docs.Id));
        var where = window.Where;
        window.Browser.Arrive([window.Root]);
        var back = window.Where;
        window.Browser.Handle(new(InputKind.Command, docs.Id));

        await Assert.That(where).IsEqualTo("docs");
        await Assert.That(back).IsEqualTo(".");
        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    static string Described(MenuEntry entry)
    {
        if (entry.Separator)
        {
            return "-";
        }

        return entry.Title;
    }
}
