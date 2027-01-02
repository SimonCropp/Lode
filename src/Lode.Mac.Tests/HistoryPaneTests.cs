/// <summary>
/// The History pane, over a repository made for the test: the branch's commits, newest first,
/// the files the one picked changed, and what a commit's menu does, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class HistoryPaneTests
{
    [Test]
    public async Task TheCommitsAreListedNewestFirst()
    {
        using var window = TestWindow.Open();
        await Committed(window);

        window.Run(Browser.Command.ShowHistory);

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes  History  [xmark]
                  Keep notes  [arrow.up]
                  Lode Tests · 9 months
                  Add the app
                  Lode Tests · 9 months · v1.0
                  Initial
                  Lode Tests · 9 months
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ACommitPickedListsTheFilesItChanged()
    {
        using var window = TestWindow.Open();
        await Committed(window);
        window.Run(Browser.Command.ShowHistory);

        window.Click("Add the app");

        await Assert.That(window.Pane()).IsEqualTo(
            $"""
                   Changes  History  [xmark]
                   Keep notes  [arrow.up]
                   Lode Tests · 9 months
                 > Add the app
                 > Lode Tests · 9 months · v1.0
                   Initial
                   Lode Tests · 9 months
                   Add the app
                   {await Sha(window, "HEAD~1")} · Lode Tests · 03/14/2025 09:26am · 2 changed files
                   M  readme.md
                   A  src/app.cs
                 """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task PickedAgainACommitIsLetGo()
    {
        using var window = TestWindow.Open();
        await Committed(window);
        window.Run(Browser.Command.ShowHistory);
        window.Click("Add the app");

        window.Click("Add the app");

        await Assert.That(window.Pane()).DoesNotContain("changed file");
        await Assert.That(window.Pane()).DoesNotContain(">");
    }

    [Test]
    public async Task TheTabsGoFromOnePaneToTheOther()
    {
        using var window = TestWindow.Open();
        await Committed(window);
        window.Run(Browser.Command.ShowChanges);

        window.Click("History");

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.History);
        await Assert.That(window.Pane()).Contains("Keep notes");

        window.Click("Changes");

        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.Changes);
        await Assert.That(window.Pane()).Contains("No uncommitted changes");
    }

    [Test]
    public async Task ACommitMadeIsListedOnceItIsIn()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        window.Run(Browser.Command.ShowHistory);
        await repo.Write("more.txt", "More");
        window.Run(Browser.Command.Refresh);

        window.Run(Browser.Command.Commit);
        window.Type("One more");
        window.Run(Browser.Command.Commit);
        await window.GitDone();
        window.Run(Browser.Command.ShowHistory);

        await Assert.That(window.Pane().Split('\n')[1]).IsEqualTo("  One more  [arrow.up]");
    }

    [Test]
    public async Task ACommitsMenuHasWhatCanBeDoneWithIt()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        await repo.OnGitHub();
        window.Run(Browser.Command.ShowHistory);

        window.RightClickAt(window.Find("Add the app"));

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy SHA | Copy Message | - | Create Branch from Commit… | Checkout Commit… | - | View on GitHub"]);
        await Assert.That(window.Pane()).Contains("> Add the app");
    }

    [Test]
    public async Task PushSendsTheCommitsNotPushedAndLeavesWhatIsUncommitted()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        await repo.Commit("more.txt", "More", "One more");
        await repo.Write("uncommitted.txt", "Uncommitted");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(7);

        // Not the last, which goes too.
        window.RightClickAt(window.Find("Keep notes"));
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy SHA | Copy Message | - | Push | Create Branch from Commit… | Checkout Commit…"]);
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-2", "main")).IsEqualTo("One more\nKeep notes");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("?? uncommitted.txt");
        await Assert.That(window.Pane()).DoesNotContain("[arrow.up]");
    }

    [Test]
    public async Task PushOnABranchNotOnOriginPublishesIt()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        await repo.Git("switch", "--quiet", "--create", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(7);

        window.RightClickAt(window.Find("Keep notes"));
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy SHA | Copy Message | - | Push | Amend Commit… | Create Branch from Commit… | Checkout Commit…"]);
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-1", "feature")).IsEqualTo("Keep notes");
        await Assert.That(await repo.Git("rev-parse", "--abbrev-ref", "feature@{upstream}")).IsEqualTo("origin/feature");
    }

    [Test]
    public async Task CopyShaCopiesTheCommitsWholeSha()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClickAt(window.Find("Add the app"));

        await Assert.That(window.Head.Copied).IsEqualTo(await repo.Git("rev-parse", "HEAD~1"));
    }

    [Test]
    public async Task CopyMessageCopiesTheWholeMessage()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        await repo.Write("long.txt", "Long");
        await repo.Git("add", "--", "long.txt");
        await repo.Git("commit", "--quiet", "-m", "A subject", "-m", "And a body under it.");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClickAt(window.Find("A subject"));

        await Assert.That(window.Head.Copied!.Replace("\r\n", "\n").Trim()).IsEqualTo("A subject\n\nAnd a body under it.");
    }

    [Test]
    public async Task CreateBranchFromCommitMakesOneThereAndSwitchesToIt()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(3);
        window.Head.PromptAnswers.Enqueue("from-the-app");

        window.RightClickAt(window.Find("Add the app"));
        await window.GitDone();

        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("from-the-app");
        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Add the app");
        await Assert.That(window.Pane().Split('\n')[1]).IsEqualTo("> Add the app");
    }

    [Test]
    public async Task CheckoutCommitAsksThenChecksItOutOnNoBranch()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(4);

        window.RightClickAt(window.Find("Add the app"));
        await window.GitDone();

        await Assert.That(window.Head.Log[^1]).IsEqualTo($"ask: Check out {await Sha(window, "HEAD")} on no branch?");
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("");
        await Assert.That(await repo.Git("log", "-1", "--format=%s")).IsEqualTo("Add the app");
    }

    [Test]
    public async Task ViewOnTheSiteOpensTheCommitsPage()
    {
        using var window = TestWindow.Open();
        var repo = await Committed(window);
        await repo.OnGitHub();
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(5);

        window.RightClickAt(window.Find("Add the app"));

        await Assert.That(window.Head.Log[^1]).IsEqualTo($"open: https://github.com/lode-tests/work/commit/{await repo.Git("rev-parse", "HEAD~1")}");
    }

    [Test]
    public async Task MoreCommitsAreReadAsTheListNearsItsEnd()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        repo.Date = "2025-03-14T09:26:00";
        await repo.Git("commit", "--quiet", "--allow-empty", "-m", "Commit 1");

        // A hundred and thirty on from it, made in one go.
        var parent = await repo.Git("rev-parse", "HEAD");
        var tree = await repo.Git("rev-parse", "HEAD^{tree}");
        for (var number = 2; number <= 130; number++)
        {
            parent = await repo.Git("commit-tree", tree, "-p", parent, "-m", $"Commit {number}");
        }

        await repo.Git("reset", "--quiet", "--hard", parent);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);

        await Assert.That(window.Pane()).Contains("Commit 130");

        // To the end of the first page, which reads the next, and on to the end of that.
        var over = window.Find("Commit 130");
        for (var turn = 0; turn < 3; turn++)
        {
            window.Browser.Handle(new(InputKind.Wheel, X: over.X, Y: over.Y, Amount: 6000, Precise: true));
            window.Browser.Draw();
        }

        var lines = window.Pane().Split('\n');
        await Assert.That(lines[^2]).IsEqualTo("  Initial");
    }

    [Test]
    public async Task BeforeTheFirstCommitItSaysThereAreNone()
    {
        using var window = TestWindow.Open();
        var folder = window.Folder("empty");
        var repo = await TestRepo.In(window);
        await repo.Git("-C", folder, "init", "--quiet", "--initial-branch=main");
        window.Browser.Open([folder]);

        window.Run(Browser.Command.ShowHistory);

        await Assert.That(window.Pane()).IsEqualTo(
            """
                  Changes  History  [xmark]
                  No commits yet
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task TheCommitsBesideTheRows()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        var repo = await Committed(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowHistory);
        window.Click("Keep notes");

        // The commit's sha is its own in each time zone, which is part of when it was made.
        var svg = window.Svg().Replace(await Sha(window, "HEAD"), "0123abc");
        await Verify(svg, "svg");
    }

    static async Task<string> Sha(TestWindow window, string revision)
    {
        var startInfo = new ProcessStartInfo("git", ["rev-parse", "--short=7", revision])
        {
            WorkingDirectory = Path.Combine(window.Root, "work"),
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using var process = Process.Start(startInfo)!;
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        return output.Trim();
    }

    // Two commits on from the first, all dated, the first of the two tagged and pushed.
    internal static async Task<TestRepo> Committed(TestWindow window)
    {
        var repo = await TestRepo.In(window, "2025-03-14T09:26:00");
        await repo.Write("readme.md", "With the app");
        await repo.Write("src/app.cs", "class App;");
        await repo.Git("add", "--all");
        await repo.Git("commit", "--quiet", "-m", "Add the app");
        await repo.Git("tag", "v1.0");
        await repo.Git("push", "--quiet");
        await repo.Commit("notes.txt", "Notes", "Keep notes");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
