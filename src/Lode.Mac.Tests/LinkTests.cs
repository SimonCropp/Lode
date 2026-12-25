/// <summary>
/// What macOS hands Lode to open: a folder, a file to show, and the links code sites give to
/// hand a repository to a desktop app, which open the repository in a tab from the code folder.
/// One not there is cloned there once asked, by a clone of the test's own, so nothing leaves the
/// machine.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class LinkTests
{
    const string lodeLink = "x-github-client://openRepo/https://github.com/SimonCropp/Lode";

    // A code folder with a clone of SimonCropp/Lode in it, by its origin, however that is written.
    static string CodeWithLode(TestWindow window)
    {
        var code = window.Folder("code");
        window.Folder("code/lode/.git");
        window.File("code/lode/readme.md", 64);
        File.WriteAllText(Path.Combine(code, "lode", ".git", "config"), "[remote \"origin\"]\n\turl = git@github.com:SimonCropp/Lode.git\n");
        window.Settings.CodeDirectory = code;
        return code;
    }

    // A path in what was said, as a Mac writes one, whichever system the test is run on.
    static string Slashed(string message) =>
        message.Replace('\\', '/');

    // The app the links were for before Lode took them, which they are handed on to.
    static void TakenFromGitHubDesktop(TestWindow window)
    {
        var desktop = Path.Combine(window.Apps, "GitHub Desktop.app");
        Directory.CreateDirectory(desktop);
        window.Settings.LinksTaken["x-github-client"] = desktop;
    }

    [Test]
    public async Task AFolderHandedOverIsShownInTheTabThatHasItOrANewOne()
    {
        using var window = TestWindow.Open();
        var docs = Path.Combine(window.Root, "docs");

        window.Browser.Arrive([docs]);
        var tabs = window.Browser.Tabs.Count;
        var where = window.Where;
        window.Browser.Arrive([window.Root]);
        var back = window.Where;
        window.Browser.Arrive([docs + Path.DirectorySeparatorChar]);

        await Assert.That(tabs).IsEqualTo(2);
        await Assert.That(where).IsEqualTo("docs");
        await Assert.That(back).IsEqualTo(".");
        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    // Another app's Show in Finder: the file picked, in the tab that shows its folder.
    [Test]
    public async Task AFileHandedOverIsPickedInItsFolder()
    {
        using var window = TestWindow.Open();

        window.Browser.Arrive([Path.Combine(window.Root, "notes.txt")]);
        var here = window.Selected;
        window.Browser.Arrive([Path.Combine(window.Root, "docs", "guide.md")]);

        await Assert.That(here).IsEqualTo("notes.txt");
        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Selected).IsEqualTo("guide.md");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    // Made since the tab read its folder: read again, and picked then.
    [Test]
    public async Task AFileTheTabHasNotReadYetIsPickedOnceItHas()
    {
        using var window = TestWindow.Open();
        var made = window.File("made since.txt", 12);

        window.Browser.Arrive([made]);

        await Assert.That(window.Selected).IsEqualTo("made since.txt");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
    }

    [Test]
    public async Task WhatIsNotThereOpensNothing()
    {
        using var window = TestWindow.Open();

        window.Browser.Arrive([Path.Combine(window.Root, "gone")]);

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
        await Assert.That(window.Head.Log).IsEmpty();
    }

    // As the renderer reports it: each with a zero between, a folder as its path, a link as it is.
    [Test]
    public async Task WhatMacOSHandsTheAppIsOpened()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);
        var docs = Path.Combine(window.Root, "docs");

        window.Browser.Handle(new(InputKind.Open, Text: $"{docs}\0{lodeLink}"));

        await Assert.That(window.Titles).EndsWith("docs, lode");
        await Assert.That(window.Where).IsEqualTo("code/lode");
    }

    [Test]
    [Arguments(lodeLink)]
    [Arguments("x-github-client://openRepo/https://github.com/simoncropp/lode.git")]
    [Arguments("git-client://clone?repo=https%3A%2F%2Fgithub.com%2FSimonCropp%2FLode")]
    public async Task ALinkOpensTheRepositoryFromTheCodeFolder(string link)
    {
        using var window = TestWindow.Open(member: $"{nameof(ALinkOpensTheRepositoryFromTheCodeFolder)}{link.Length}");
        CodeWithLode(window);

        window.Browser.Arrive([link]);

        await Assert.That(window.Where).IsEqualTo("code/lode");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task ALinkToAFilePicksTheFile()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);

        window.Browser.Arrive([$"{lodeLink}?branch=main&filepath=readme.md"]);

        await Assert.That(window.Where).IsEqualTo("code/lode");
        await Assert.That(window.Selected).IsEqualTo("readme.md");
    }

    // Opened twice, the repository has the one tab.
    [Test]
    public async Task ALinkToARepositoryAlreadyShownShowsItsTab()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);

        window.Browser.Arrive([lodeLink]);
        window.Browser.Arrive([window.Root]);
        window.Browser.Arrive([lodeLink]);

        await Assert.That(window.Where).IsEqualTo("code/lode");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ARepositoryNotInTheCodeFolderIsAskedAbout()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);
        window.Head.AskAnswers.Enqueue(1);

        window.Browser.Arrive(["x-github-client://openRepo/https://github.com/octo/widgets"]);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: octo/widgets isn’t cloned in the code folder"]);
        await Assert.That(window.Head.Buttons[0]).IsEqualTo("Clone | Cancel");
        await Assert.That(Slashed(window.Head.Messages[0])).IsEqualTo("Lode looked for it up to two levels into ~/code. It can be cloned to ~/code/widgets, then opened.");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
    }

    // Where the links were another app's before Lode took them, the link can go to it instead.
    [Test]
    public async Task ARepositoryNotInTheCodeFolderCanGoToTheAppTheLinkWasFor()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);
        TakenFromGitHubDesktop(window);
        window.Head.AskAnswers.Enqueue(1);

        window.Browser.Arrive(["x-github-client://openRepo/https://github.com/octo/widgets"]);

        await Assert.That(window.Head.Buttons[0]).IsEqualTo("Clone | Open in GitHub Desktop | Cancel");
        await Assert.That(window.Head.Log[^1]).IsEqualTo("open with GitHub Desktop.app: widgets");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
    }

    // Cloned in the Actions panel, into a folder named for it in the code folder, then opened.
    [Test]
    public async Task ARepositoryNotInTheCodeFolderIsClonedThereAndOpened()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        window.Settings.CodeDirectory = window.Folder("code");
        string? asked = null;
        window.Browser.LinkClone = (remote, destination, branch, progress, cancel) =>
        {
            asked = remote;
            return GitClone.Clone(repo.Origin, destination, branch, progress, cancel);
        };

        window.Browser.Arrive(["x-github-client://openRepo/https://github.com/octo/widgets"]);
        await window.GitDone();

        await Assert.That(asked).IsEqualTo("https://github.com/octo/widgets");
        await Assert.That(window.Where).IsEqualTo("code/widgets");
        await Assert.That(window.Names).Contains("readme.md");
        await Assert.That(window.Status).IsEqualTo("Git clone done");
    }

    // A link from a web page could name any repository, and so its submodules any url: they are
    // fetched only once asked, saying where from, and the clone opens without them otherwise.
    [Test]
    public async Task SubmodulesAreAskedAboutBeforeAnyIsFetched()
    {
        using var window = TestWindow.Open();
        window.ReadTheLog();
        window.Settings.CodeDirectory = window.Folder("code");
        window.Browser.LinkClone = (_, destination, _, _, _) =>
        {
            Directory.CreateDirectory(destination);
            File.WriteAllText(Path.Combine(destination, ".gitmodules"), "[submodule \"library\"]\n\tpath = library\n\turl = https://example.invalid/somewhere/library.git\n");
            return new(destination, true, "");
        };

        // Clone, then open it without them.
        window.Head.AskAnswers.Enqueue(0);
        window.Head.AskAnswers.Enqueue(1);
        window.Browser.Arrive(["x-github-client://openRepo/https://github.com/octo/widgets"]);
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: Fetch the submodules of octo/widgets?");
        await Assert.That(window.Head.Buttons[^1]).IsEqualTo("Fetch Them | Open Without Them");
        await Assert.That(window.Head.Messages[^1]).Contains("  https://example.invalid/somewhere/library.git");
        await Assert.That(window.Where).IsEqualTo("code/widgets");
        await Assert.That(ActionLog.Entries.Select(_ => _.Title)).IsEquivalentTo(["Git clone"]);
    }

    [Test]
    public async Task ACloneThatFailsOpensNothing()
    {
        using var window = TestWindow.Open();
        window.ReadTheLog();
        window.Settings.CodeDirectory = window.Folder("code");
        window.Browser.LinkClone = static (_, destination, _, _, _) => new(destination, false, "fatal: repository not found");

        window.Browser.Arrive(["x-github-client://openRepo/https://github.com/octo/widgets"]);
        await window.GitDone();

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
        await Assert.That(ActionLog.Entries.Single().State).IsEqualTo(ActionLog.State.Failed);
    }

    [Test]
    public async Task WithNoCodeFolderALinkIsNotOpened()
    {
        using var window = TestWindow.Open();

        window.Browser.Arrive([lodeLink]);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode can’t open that link"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("No code folder is chosen, so Lode can’t look for SimonCropp/Lode. Choose one in Settings.");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
    }

    [Test]
    public async Task WithNoCodeFolderALinkCanGoToTheAppItWasFor()
    {
        using var window = TestWindow.Open();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "gone");
        TakenFromGitHubDesktop(window);

        window.Browser.Arrive([lodeLink]);

        await Assert.That(window.Head.Buttons[0]).IsEqualTo("Open in GitHub Desktop | Cancel");
        await Assert.That(Slashed(window.Head.Messages[0])).IsEqualTo("Lode can’t find the code folder, ~/gone, to look for SimonCropp/Lode in. Choose another in Settings.");
        await Assert.That(window.Head.Log[^1]).IsEqualTo("open with GitHub Desktop.app: Lode");
    }

    // GitHub Desktop's sign-in, say: the app's to open, without asking, as macOS would have
    // handed it on.
    [Test]
    public async Task AnotherOfTheAppsLinksGoesStraightToIt()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);
        TakenFromGitHubDesktop(window);

        window.Browser.Arrive(["x-github-client://oauth?code=1234"]);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open with GitHub Desktop.app: oauth?code=1234"]);
    }

    [Test]
    public async Task ALinkLodeCantReadWithNoAppToHandItToSaysSo()
    {
        using var window = TestWindow.Open();
        CodeWithLode(window);

        window.Browser.Arrive(["x-github-client://oauth?code=1234"]);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode can’t tell which repository this link is for"]);
        await Assert.That(window.Head.Messages[0]).Contains("GitHub Desktop isn’t there to hand it to.");
    }
}
