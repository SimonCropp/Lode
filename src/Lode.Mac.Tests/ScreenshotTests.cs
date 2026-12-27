/// <summary>
/// The window as it looks on a Mac, which is what the readme shows: laid out by the model with
/// text as wide as AppKit measures it, and drawn by the renderer into a bitmap, with no window
/// opened. The other tests' drawings say where each thing goes, and are the same on every system.
/// These are the system's own fonts, symbols and icons, so they are the same only from one run
/// to the next on one version of macOS, and are opted into: see <see cref="ScreenshotAttribute"/>.
/// </summary>
// One at a time. The renderer keeps the symbols it has drawn, for a window that draws on one
// thread, and two pictures drawn at once would both be writing to that. And in turn with every
// other test that runs a command for real, as the one that fetches does: each is in the log of
// commands the process shares.
[NotInParallel([nameof(ScreenshotTests), nameof(ActionLog)])]
public class ScreenshotTests
{
    // Wide enough for what git says of a repository to be read whole, and no taller than the
    // rows need, so the picture is of the window rather than of the space under them.
    const int width = 1000;
    const int height = 520;

    [Test]
    [Screenshot]
    public async Task Folder()
    {
        using var window = Open();
        window.Click("notes.txt");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task RepositoryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Click("repo", clicks: 2);
        window.Click("readme.md");

        await VerifyFile(Capture(window));
    }

    // Git's colours on white, and its word for each kind of change, a row apiece, with a folder
    // that has a file deleted in it, under a branch whose name and counts the toolbar reads.
    [Test]
    [Screenshot]
    public async Task Repository()
    {
        using var window = Open();
        window.File("repo/added.cs", 200);
        window.File("repo/renamed.cs", 300);
        window.File("repo/staged.cs", 400);
        window.File("repo/untracked.cs", 500);
        window.State = new(
            "feature/pictures",
            "0123456789abcdef",
            2,
            0,
            [
                new("added.cs", GitChange.Added),
                new("notes.txt", GitChange.Modified),
                new("readme.md", GitChange.Conflicted),
                new("renamed.cs", GitChange.Renamed),
                new("staged.cs", GitChange.Staged),
                new("untracked.cs", GitChange.Untracked),
                new("src/old.cs", GitChange.Deleted)
            ]);
        window.Click("repo", clicks: 2);

        await VerifyFile(Capture(window));
    }

    // The tab in front has its cross, and the others none until the pointer is over them.
    [Test]
    [Screenshot]
    public async Task Tabs()
    {
        using var window = Open();
        OpenTabs(window);

        await VerifyFile(Capture(window));
    }

    // More than fit at their full width: each gives up its share, and a long name is cut short.
    [Test]
    [Screenshot]
    public async Task ManyTabs()
    {
        using var window = Open();
        string[] names = ["docs", "repo", "a rather long folder name", "photos from the summer", "work in progress", "invoices", "to sort out"];
        window.Browser.Open(names.Select(window.Folder).ToList());

        await VerifyFile(Capture(window));
    }

    // A tab behind is lit under the pointer and shows its cross, itself lit where the pointer is.
    [Test]
    [Screenshot]
    public async Task PointerOverATabsClose()
    {
        using var window = Open();
        OpenTabs(window);
        OverTheLastTabsClose(window);

        await VerifyFile(Capture(window));
    }

    // The same in dark: the strip, the tab in front, and what is lit under the pointer.
    [Test]
    [Screenshot]
    public async Task TabsInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        OpenTabs(window);
        OverTheLastTabsClose(window);

        await VerifyFile(Capture(window));
    }

    // Beside a row that is picked, which is lit another way.
    [Test]
    [Screenshot]
    public async Task PointerOverARow()
    {
        using var window = Open();
        window.Click("notes.txt");
        window.Hover("build.sh");

        await VerifyFile(Capture(window));
    }

    // Enclosing folder lit, Back there to go to, and Forward greyed with nowhere to.
    [Test]
    [Screenshot]
    public async Task PointerOverAToolbarButton()
    {
        using var window = Open();
        window.Click("docs", clicks: 2);
        window.Hover("arrow.up");

        await VerifyFile(Capture(window));
    }

    // A folder of the path above the one shown, which is somewhere to click to.
    [Test]
    [Screenshot]
    public async Task PointerOverThePath()
    {
        using var window = Open();
        window.Click("docs", clicks: 2);
        window.Hover("Home", last: true);

        await VerifyFile(Capture(window));
    }

    // A place that isn't the one shown, which is lit another way.
    [Test]
    [Screenshot]
    public async Task PointerOverTheSidebar()
    {
        using var window = Open();
        window.Hover("docs", last: true);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task PointerOverAColumnHeader()
    {
        using var window = Open();
        window.Hover("Date Modified");

        await VerifyFile(Capture(window));
    }

    // Three that aren't next to each other, which the status line counts.
    [Test]
    [Screenshot]
    public async Task SeveralPicked()
    {
        using var window = Open();
        window.Click("docs");
        window.Click("build.sh", modifiers: InputModifiers.Command);
        window.Click("photo 2.png", modifiers: InputModifiers.Command);

        await VerifyFile(Capture(window));
    }

    // Shown greyed until asked not to be: then left out, and counted in the status line.
    [Test]
    [Screenshot]
    public async Task HiddenFilesLeftOut()
    {
        using var window = Open();
        window.Run(Browser.Command.ToggleHidden);

        await VerifyFile(Capture(window));
    }

    // Its header clicked: the biggest first, folders still before files, which its arrow says.
    [Test]
    [Screenshot]
    public async Task SortedBySize()
    {
        using var window = Open();
        window.Click("Size");

        await VerifyFile(Capture(window));
    }

    // Too narrow for the whole path and too short for every row: the folders furthest up give
    // way, and the rows scroll, with a knob that says how far down they are.
    [Test]
    [Screenshot]
    public async Task SmallWindow()
    {
        using var window = Open();
        var deep = window.Folder("docs/a rather long folder name/another one below it");
        for (var index = 1; index <= 30; index++)
        {
            window.File($"docs/a rather long folder name/another one below it/file {index}.txt", index * 100);
        }

        window.Browser.Size = new(560, 360);
        window.Browser.Navigate(deep);
        window.Key(KeyCodes.End);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task EmptyFolder()
    {
        using var window = Open();

        window.Browser.Navigate(window.Folder("empty"));

        await VerifyFile(Capture(window));
    }

    // What the system said of it, which names the folder by its whole path: so under /tmp,
    // which is the same on every Mac, where the temp folder is one of the machine's own.
    [Test]
    [Screenshot]
    public async Task AFolderThatCannotBeRead()
    {
        using var window = Open(under: "/tmp");

        window.Browser.Navigate(Path.Combine(window.Root, "not there"));

        await VerifyFile(Capture(window));
    }

    // The Desktop once macOS has asked whether Lode can read it and been told Don't Allow: what
    // to do about it in place of its rows, and in the sidebar, where it is open, the line that
    // leads there.
    [Test]
    [Screenshot]
    public async Task AFolderMacOSKeepsFromLode()
    {
        using var window = Open();
        window.AddApp(made: true, running: true);
        var desktop = window.Folder("Desktop");
        window.Refused.Add(desktop);
        window.Settings.PinnedFolders.Add(desktop);
        var pinned = window.Find("Desktop", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: 14, Y: pinned.Y));
        window.Browser.Navigate(desktop);

        await VerifyFile(Capture(window));
    }

    // Settings, in place of the folder's rows: a code folder set, which is read from home, the
    // two switches on, and Done to go back to the rows.
    [Test]
    [Screenshot]
    public async Task Settings()
    {
        using var window = Open();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "repo");

        window.Run(Browser.Command.Options);

        await VerifyFile(Capture(window));
    }

    // Scrolled to the last of them, with closing the tabs nobody has looked at switched on.
    [Test]
    [Screenshot]
    public async Task SettingsScrolledToTheLast()
    {
        using var window = Open();
        window.Settings.CloseUnusedTabs = true;
        window.Settings.UnusedTabHours = 8;
        window.Run(Browser.Command.Options);
        var page = window.Find("Code folder");

        window.Browser.Handle(new(InputKind.Wheel, X: page.X, Y: page.Y + 60, Amount: 100));

        await VerifyFile(Capture(window));
    }

    // With no code folder, hidden files left out and the background fetch off: a switch that
    // is off, and the knob of one that is on, on a dark window.
    [Test]
    [Screenshot]
    public async Task SettingsInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Settings.FetchMinutes = 90;
        window.Run(Browser.Command.Options);

        window.Click("Hidden files");

        await VerifyFile(Capture(window));
    }

    // The macOS page of Settings, as a Lode started from a terminal has it: no app in
    // Applications yet, and nothing handed to Lode. Which app macOS hands things to is the
    // test's own to say, so the picture is the same whatever the machine has installed.
    [Test]
    [Screenshot]
    public async Task SettingsForMacOS()
    {
        using var window = Open();
        window.AddApp();
        window.Run(Browser.Command.Options);

        window.Click("macOS");

        await VerifyFile(Capture(window));
    }

    // Running from its app, with GitHub Desktop's links and folders handed to it: the app in
    // Applications, two switches on and what the last click did in the status line, on a dark
    // window.
    [Test]
    [Screenshot]
    public async Task SettingsForMacOSWithLinksAndFolders()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.AddApp(made: true, running: true);
        window.Run(Browser.Command.Options);
        window.Click("macOS");

        window.Click("GitHub Desktop’s links");
        window.Click("Folders open in Lode");

        await VerifyFile(Capture(window));
    }

    // The Actions panel, under the rows, the newest first: one under way and saying how far it
    // has got, one that failed, one cancelled and one done, each with its mark, and Clear for
    // those that have ended. The one under way is in the status line too.
    [Test]
    [Screenshot]
    public async Task ActionsPanel()
    {
        using var window = Open();
        Actions(window);

        await VerifyFile(Capture(window));
    }

    // The pointer on a line, which is lit, with the cross that takes it off the list.
    [Test]
    [Screenshot]
    public async Task PointerOverAnAction()
    {
        using var window = Open();
        Actions(window);

        window.Hover("Push – repo");

        await VerifyFile(Capture(window));
    }

    // On the cross of the one under way, which stops it.
    [Test]
    [Screenshot]
    public async Task ActionsInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        Actions(window);

        window.Hover("Pull – repo");
        window.Hover("xmark");

        await VerifyFile(Capture(window));
    }

    // More than the panel shows at once: five of them, the rest scrolled to.
    [Test]
    [Screenshot]
    public async Task MoreActionsThanFit()
    {
        using var window = Open();
        foreach (var number in Enumerable.Range(1, 7))
        {
            window.Actions.Add(Ended(window, "Fetch", $"repo {number}", ActionLog.State.Succeeded, "Done"));
        }

        await VerifyFile(Capture(window));
    }

    // As the log would have them, oldest first, which is the order they were started in.
    static void Actions(TestWindow window)
    {
        window.Actions.Add(Ended(window, "Fetch", "docs", ActionLog.State.Succeeded, "Done"));
        // Cancelled is how one stopped ended, which is no failure: it goes, in time, as one
        // that went well does.
        var cancelled = Ended(window, "Sync fork", "docs", ActionLog.State.Failed, "Cancelled");
        cancelled.AgesOut = true;
        window.Actions.Add(cancelled);
        window.Actions.Add(Ended(window, "Push", "repo", ActionLog.State.Failed, "Refused: pull first"));
        window.Actions.Add(
            new("Pull", [Path.Combine(window.Root, "repo")])
            {
                Summary = "3 of 12 done",
                Cancellation = new()
            });
    }

    static ActionLog.Entry Ended(TestWindow window, string title, string folder, ActionLog.State state, string summary) =>
        new(title, [Path.Combine(window.Root, folder)])
        {
            State = state,
            Summary = summary
        };

    // How the last git command ended, at the status line's right, and on its line in the Actions
    // panel: a fetch, by the git installed, of a repository made here, whose branch the toolbar
    // reads from it.
    [Test]
    [Screenshot]
    public async Task AfterAGitCommand()
    {
        using var window = Open();
        var repo = await TestRepo.In(window);
        // Its one file as old as the rest of the picture's, and git told so, or it would be
        // read as changed.
        File.SetLastWriteTime(Path.Combine(repo.Folder, "readme.md"), new(2025, 3, 14, 9, 26, 0));
        await repo.Git("status");
        // Without its .git, which is as new as the fetch.
        window.Run(Browser.Command.ToggleHidden);

        window.Run(Browser.Command.Fetch);
        await window.GitDone();

        await VerifyFile(Capture(window));
    }

    // The command palette, narrowed by what is typed, each command with its menu and its key.
    [Test]
    [Screenshot]
    public async Task CommandPalette()
    {
        using var window = Open();
        window.Run(Browser.Command.Palette);
        window.Type("tab");

        await VerifyFile(Capture(window));
    }

    // The branches of a repository under their headings, the keyboard on one to switch to.
    [Test]
    [Screenshot]
    public async Task SwitchBranch()
    {
        using var window = Open();
        await InRepo(window, SwitchBranchTests.Branches);
        window.Run(Browser.Command.SwitchBranch);
        window.Key(KeyCodes.Down);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task SwitchBranchInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        await InRepo(window, SwitchBranchTests.Branches);
        window.Run(Browser.Command.SwitchBranch);
        window.Hover("feature", last: true);

        await VerifyFile(Capture(window));
    }

    // What merging the branch the keyboard is on would do, said before anything is done.
    [Test]
    [Screenshot]
    public async Task MergeIntoCurrentBranch()
    {
        using var window = Open();
        await InRepo(window, MergeTests.Ahead);
        window.Run(Browser.Command.Merge);
        window.Key(KeyCodes.Down);

        await VerifyFile(Capture(window));
    }

    // A branch with nothing to merge: its button is greyed.
    [Test]
    [Screenshot]
    public async Task NothingToMerge()
    {
        using var window = Open();
        await InRepo(window, MergeTests.Ahead);
        window.Run(Browser.Command.Merge);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task Worktrees()
    {
        using var window = Open();
        var repo = await InRepo(window, _ => TestRepo.In(_));
        await repo.Git("worktree", "add", "--quiet", "-b", "feature", Path.Combine(window.Root, "work-feature"));
        window.Run(Browser.Command.Worktrees);

        await VerifyFile(Capture(window));
    }

    // Those that look done with ticked, and the button saying how many would go.
    [Test]
    [Screenshot]
    public async Task CleanUpBranches()
    {
        using var window = Open();
        await InRepo(window, CleanUpBranchesTests.Merged);
        window.Run(Browser.Command.CleanUpBranches);
        window.Click("Tick Suggested", last: true);

        await VerifyFile(Capture(window));
    }

    // What the sites list, under their owners, with an address typed offered first.
    [Test]
    [Screenshot]
    public async Task CloneARepository()
    {
        using var window = Open();
        CloneRepositoryTests.Lists(window, null, "https://github.com/lode-tests/work.git");
        window.Run(Browser.Command.Clone);
        window.Click("List Azure DevOps", last: true);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task CloneFromAnAddress()
    {
        using var window = Open();
        CloneRepositoryTests.Lists(window, null, "https://github.com/lode-tests/work.git");
        window.Run(Browser.Command.Clone);
        window.Type("octo/lode");

        await VerifyFile(Capture(window));
    }

    // What is uncommitted beside the diff of the file picked among it, which has the rows'
    // place: one file left out of the commit, so the tick over them is a dash.
    [Test]
    [Screenshot]
    public async Task ChangesPane()
    {
        using var window = Open();
        await InRepo(window, ChangesPaneTests.Changed);
        window.Run(Browser.Command.ShowChanges);
        window.ClickAt(ChangesPaneTests.Tick(window, "new.txt"));
        window.Click("readme.md", last: true);

        await VerifyFile(Capture(window));
    }

    // With a summary typed, the commit button is lit.
    [Test]
    [Screenshot]
    public async Task ChangesWithASummaryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        var repo = await InRepo(window, ChangesPaneTests.Changed);
        CommitDrafts.SetMessage(repo.Folder, "Add the app", "", "");
        window.Run(Browser.Command.ShowChanges);
        window.Hover("src/app.cs", last: true);

        await VerifyFile(Capture(window));
    }

    // Co-authors, in the box the button beside the summary shows: those who have committed to
    // the repository are suggested as a name is typed, over the description.
    [Test]
    [Screenshot]
    public async Task ChangesWithCoAuthorsSuggested()
    {
        using var window = Open();
        await InRepo(window, CoAuthoringTests.Authored);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add notes");
        window.Click("person.badge.plus");
        window.Type("example");

        await VerifyFile(Capture(window));
    }

    // Amend Commit, in History, puts the last commit's message back, its co-authors with it,
    // and the commit then goes in its place.
    [Test]
    [Screenshot]
    public async Task ChangesAmendingTheLastCommit()
    {
        using var window = Open();
        await InRepo(
            window,
            async _ =>
            {
                var repo = await HistoryPaneTests.Committed(_);
                await repo.Git("commit", "--quiet", "--amend", "-m", "Keep notes\n\nWhy they are kept.\n\nCo-authored-by: Grace Hopper <grace@example.com>");
                await repo.Write("more.txt", "More");
                return repo;
            });
        window.Run(Browser.Command.ShowHistory);
        window.Head.MenuAnswers.Enqueue(6);
        window.RightClickAt(window.Find("Keep notes"));

        await VerifyFile(Capture(window));
    }

    // In a window too narrow for the rows and the pane, the pane has the rows' place.
    [Test]
    [Screenshot]
    public async Task ChangesInANarrowWindow()
    {
        using var window = Open();
        await InRepo(window, ChangesPaneTests.Changed);
        window.Browser.Size = new(600, 500);
        window.Run(Browser.Command.ShowChanges);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task NothingUncommitted()
    {
        using var window = Open();
        await InRepo(window, _ => TestRepo.In(_));
        window.Run(Browser.Command.ShowChanges);

        await VerifyFile(Capture(window));
    }

    // Outside a repository the pane says so, in place of files and a commit button.
    [Test]
    [Screenshot]
    public async Task ChangesOutsideARepository()
    {
        using var window = Open();
        window.Run(Browser.Command.ShowChanges);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task Stashes()
    {
        using var window = Open();
        await InRepo(window, StashTests.Stashed);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Stashed changes (2)");
        window.Hover("An idea");

        await VerifyFile(Capture(window));
    }

    // A merge stopped part way: what is left to settle over the files, with the way out, and
    // nothing to tick, as git commits everything.
    [Test]
    [Screenshot]
    public async Task MergeInConflict()
    {
        using var window = Open();
        await InRepo(window, ConflictTests.Merging);
        window.Run(Browser.Command.ShowChanges);
        window.Click("readme.md", last: true);

        await VerifyFile(Capture(window));
    }

    // The commits of the branch, the one not pushed with its arrow, and under them the files
    // of the one picked.
    [Test]
    [Screenshot]
    public async Task HistoryPane()
    {
        using var window = Open();
        await InRepo(window, HistoryPaneTests.Committed);
        window.Run(Browser.Command.ShowHistory);
        window.Click("Add the app");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task HistoryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        await InRepo(window, HistoryPaneTests.Committed);
        window.Run(Browser.Command.ShowHistory);
        window.Hover("Keep notes");

        await VerifyFile(Capture(window));
    }

    // The updates found, under their files: one ticked by hand though too new, which is said
    // under them.
    [Test]
    [Screenshot]
    public async Task PreviewNugetUpdates()
    {
        using var window = Open();
        PackageUpdateTests.Fake(window, PackageUpdateTests.Found(window));
        window.Run(Browser.Command.PreviewNugets);
        window.Click("Verify");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task PreviewNugetUpdatesInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        PackageUpdateTests.Fake(window, PackageUpdateTests.Found(window));
        window.Run(Browser.Command.PreviewNugets);
        window.Click("Tick All");
        window.Hover("Build Afterwards: Off");

        await VerifyFile(Capture(window));
    }

    // A newer Lode, said after what the folder has.
    [Test]
    [Screenshot]
    public async Task UpdateNotice()
    {
        using var window = Open();
        UpdateNoticeTests.Installed(window, "1.9.0", known: true);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task UpdateNoticeHoveredInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        UpdateNoticeTests.Installed(window, "1.9.0", known: true);
        window.Hover("Update to Lode 1.9.0");

        await VerifyFile(Capture(window));
    }

    // The sidebar's folders, open down to the one the tab shows, with one pinned and the one
    // lately gone to.
    [Test]
    [Screenshot]
    public async Task FolderTree()
    {
        using var window = Open();
        window.Settings.PinnedFolders.Add(Path.Combine(window.Root, "docs"));
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task FolderTreeInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Click("chevron.forward");
        window.Hover("folder");

        await VerifyFile(Capture(window));
    }

    // A section folded away, under its heading, which the pointer is on.
    [Test]
    [Screenshot]
    public async Task SidebarSectionFoldedAway()
    {
        using var window = Open();
        window.Click("Favourites");
        window.Hover("Favourites");

        await VerifyFile(Capture(window));
    }

    // A repository's root with the files Settings names listed there from the folders just
    // below it, each with an alias's arrow, and one with its folder after a name the root has.
    [Test]
    [Screenshot]
    public async Task FilesPromotedToARepositorysRoot()
    {
        using var window = Open();
        PromotedFileTests.Promoted(window);
        window.Click("Lode.slnx");

        await VerifyFile(Capture(window));
    }

    // A folder of repositories, with each one's most recent tag and its version beside what
    // git says of it.
    [Test]
    [Screenshot]
    public async Task TagAndVersionColumns()
    {
        using var window = Open();
        window.Browser.Size = new(1240, 628);
        TagColumnTests.Tag(window);

        await VerifyFile(Capture(window));
    }

    // A file dragged in and held over a closed folder of the sidebar, which has opened for it:
    // it has gone on to a folder inside, lit as where letting go would put it.
    [Test]
    [Screenshot]
    public async Task ASidebarFolderOpenedUnderADrag()
    {
        using var window = Open();
        var carried = Path.Combine(window.Root, "docs", "guide.md");
        window.DragOver(carried, InSidebar(window, "repo"));
        window.Clock += TimeSpan.FromSeconds(1);
        window.Browser.Tick();

        window.DragOver(carried, InSidebar(window, "src"));

        await VerifyFile(Capture(window));
    }

    // Where a name is in the sidebar, which lists some of what the rows do.
    static PointF InSidebar(TestWindow window, string name)
    {
        var item = window.Browser.Draw().Items.First(_ => _.Kind == ItemKind.Text && _.Text == name && _.Bounds.Right <= window.Browser.SidebarBounds.Right);
        return new(item.Bounds.X + 4, item.Bounds.Y + item.Bounds.Height / 2);
    }

    // The sidebar dragged wider by its edge, the rows starting past it.
    [Test]
    [Screenshot]
    public async Task WiderSidebar()
    {
        using var window = Open();
        window.Browser.Draw();
        window.Browser.Handle(new(InputKind.MouseDown, X: 189, Y: 300));
        window.Browser.Handle(new(InputKind.MouseDragged, X: 300, Y: 300));
        window.Browser.Handle(new(InputKind.MouseUp, X: 300, Y: 300));

        await VerifyFile(Capture(window));
    }

    // Age ticked in a header's menu, and the folder sorted by kind. Without Git's column, which
    // home has for its repository: in a window this wide the kind gives way to it, with the
    // age there too.
    [Test]
    [Screenshot]
    public async Task ColumnsWithAgeSortedByKind()
    {
        using var window = Open();
        window.Settings.AgeColumn = true;
        window.Settings.HiddenColumns.Add("Git");
        window.Click("Kind");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task ColumnsWithKindAndSizeHidden()
    {
        using var window = Open();
        window.Settings.HiddenColumns.Add("Type");
        window.Settings.HiddenColumns.Add("Size");

        await VerifyFile(Capture(window));
    }

    // What the search box found: in the folder, and beneath it, each with its folder.
    [Test]
    [Screenshot]
    public async Task SearchBox()
    {
        using var window = Open();
        window.Run(Browser.Command.Search);
        window.Type("notes");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task SearchBoxWithNothingFoundInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Run(Browser.Command.Search);
        window.Type("nowhere");

        await VerifyFile(Capture(window));
    }

    // Find in Files' strip, opened over a folder's rows, before anything is looked for.
    [Test]
    [Screenshot]
    public async Task FindInFilesStrip()
    {
        using var window = Open(under: "/tmp");
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.FindInFiles);
        window.Click("Aa");

        await VerifyFile(Capture(window));
    }

    // What it found, in the tab of its own, with the keyboard on a line.
    [Test]
    [Screenshot]
    public async Task FindInFilesResults()
    {
        using var window = Open(under: "/tmp");
        await Found(window);
        window.Run(Browser.Command.FindNext);

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task FindInFilesResultsInDark()
    {
        using var window = Open(under: "/tmp");
        window.Settings.Theme = Theme.Dark;
        await Found(window);
        window.Hover("Search Again");

        await VerifyFile(Capture(window));
    }

    // After Replace All: each line as it now is, with Undo Replace over them.
    [Test]
    [Screenshot]
    public async Task FindInFilesReplaced()
    {
        using var window = Open(under: "/tmp");
        await Found(window);
        window.Click("What each match becomes");
        window.Type("omega");
        window.Click("Replace All…");
        await window.ActionsDone();

        await VerifyFile(Capture(window));
    }

    // A zip gone into as a folder: its path in the crumbs, and what it holds as rows, each with
    // the icon of its kind.
    [Test]
    [Screenshot]
    public async Task AZipGoneIntoAsAFolder()
    {
        using var window = Open();
        ZipFolderTests.Pack(window);
        window.Click("pack.zip", clicks: 2);
        window.Click("src");

        await VerifyFile(Capture(window));
    }

    // Preview Replace on a file found: the file as it is against what Replace would make of
    // it, in the results' place, before anything is replaced.
    [Test]
    [Screenshot]
    public async Task FindInFilesPreviewingAReplace()
    {
        using var window = Open(under: "/tmp");
        await Found(window);
        window.Click("What each match becomes");
        window.Type("omega");
        window.Click("alpha one");
        window.Key(KeyCodes.Space);

        await VerifyFile(Capture(window));
    }

    // The diff of a file picked in Changes: three hunks, each line with its numbers, the part
    // of a line that changed lit, and a box to each line that can be left out of the commit.
    [Test]
    [Screenshot]
    public async Task Diff()
    {
        using var window = Open();
        await InRepo(window, DiffViewTests.Edited);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        await VerifyFile(Capture(window));
    }

    // A line left out of the commit: its box empty, its hunk's a dash, as is the file's.
    [Test]
    [Screenshot]
    public async Task DiffWithALineLeftOutInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        await InRepo(window, DiffViewTests.Edited);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.ClickAt(DiffViewTests.Tick(window, "line 21"));
        window.Hover("xmark");

        await VerifyFile(Capture(window));
    }

    // Code in the colours of its language, the old file beside the new: a line changed is one
    // row, as it was and as it is, and one taken out or put in has nothing beside it.
    [Test]
    [Screenshot]
    public async Task DiffSideBySide()
    {
        using var window = Open();
        window.Settings.DiffSplit = true;
        await InRepo(window, DiffShownTests.Program);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);

        await VerifyFile(Capture(window));
    }

    // The lines between two hunks shown, which makes them one, and the pointer on the arrow
    // that shows more of the file above.
    [Test]
    [Screenshot]
    public async Task DiffWithMoreOfTheFileShownInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        await InRepo(window, DiffShownTests.Program);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);
        window.Click("arrow.up.and.down");
        window.Hover("chevron.up");

        await VerifyFile(Capture(window));
    }

    // Changes in whitespace alone left out: a loop put inside an if shows the if, and none
    // of the loop's lines, which only moved in. No line has a box, and the diff says why.
    [Test]
    [Screenshot]
    public async Task DiffWithWhitespaceChangesHidden()
    {
        using var window = Open();
        window.Settings.DiffHideWhitespace = true;
        await InRepo(window, DiffShownTests.Indented);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);

        await VerifyFile(Capture(window));
    }

    // The find bar over the diff: every match of what is typed lit, the one gone to more, and
    // which of how many it is.
    [Test]
    [Screenshot]
    public async Task DiffWithItsFindBar()
    {
        using var window = Open();
        await InRepo(window, DiffShownTests.Program);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);
        window.Run(Browser.Command.Search);
        window.Type("name");
        window.Key(KeyCodes.Return);

        await VerifyFile(Capture(window));
    }

    // Scrolled to its end, the scroller beside it.
    [Test]
    [Screenshot]
    public async Task DiffScrolled()
    {
        using var window = Open();
        var repo = await InRepo(window, _ => TestRepo.In(_));
        await repo.Write("long.txt", string.Join('\n', Enumerable.Range(1, 200).Select(_ => $"row {_}")) + "\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("long.txt", last: true);
        window.Key(KeyCodes.End);

        await VerifyFile(Capture(window));
    }

    // What a commit changed in one of its files, with no boxes: nothing of a commit is picked.
    [Test]
    [Screenshot]
    public async Task DiffOfACommitsFile()
    {
        using var window = Open();
        await InRepo(window, HistoryPaneTests.Committed);
        window.Run(Browser.Command.ShowHistory);
        window.Click("Add the app");
        window.Click("readme.md", last: true);

        await VerifyFile(Capture(window));
    }

    // A picture as it was beside it as it is, each no bigger than it is.
    [Test]
    [Screenshot]
    public async Task DiffOfAPicture()
    {
        using var window = Open();
        var repo = await InRepo(window, _ => TestRepo.In(_));
        var picture = Path.Combine(repo.Folder, "flag.png");
        await File.WriteAllBytesAsync(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAHgAAABUCAIAAADGaGTIAAAAuElEQVR42u3aoREAIAwDwGrmZGi2gQ0oKobPVVe8zKXGXO3th/hzTwECDRo0aNCgAYEGDRo0aNCAItAQM39AgwYNGjRo0IBAgwYNGjRoQBloiNo70KBBgwYNCDRo0KBBgwYE2q4DovYONGhAoEGDBg0aNCDQoEGDtuvQ3gECDRo0aNCgAYEGDRo0aNCA7Dq0d6BBgwYNCDRo0KBBgwYEGjRouw7tHWhAoEGDBg0aNCDQoEGDBv0l9AEOFOvuOmpdlwAAAABJRU5ErkJggg=="));
        await repo.Git("add", "flag.png");
        await repo.Git("commit", "--quiet", "-m", "A flag");
        await File.WriteAllBytesAsync(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAKgAAABgCAIAAAAGkq46AAABEElEQVR42u3aMQ0AIAxFwerACFKQg1K0gISuJb2E+Q3/xhJjz/Tds9Kn81cnDATeQOANBN7Q4A0N3tDgDQ1eB7wOeB3wOmXgjdizAx68gcAbCLyhwRsavKHBGxq8Dngd8DrgderAG9F1zkDgDQTe0OANDd7Q4A0NXge8Dngd8Drgdfyr13Gd0wGvA14HvA54HfA64HXA64DXAa8D3r96I7rOGQi8gcAbGryhwRsavA54HfA64HXA64DX8a9ex3VOB7wOeB3wOuB1wOuA1wGvA14HPHgD+VdvRNc5A4E3NHhDgzc0eEOD1wGvA14HvA54HfA6/tXruM7pgNcBrwNeB7wOeB3wOuB1wOuAB2+gZvAPR5TkA7lKzXcAAAAASUVORK5CYII="));
        await repo.Dated();
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("flag.png", last: true);

        await VerifyFile(Capture(window));
    }

    // A file with nothing in it that can be shown as lines says so, in the diff's place.
    [Test]
    [Screenshot]
    public async Task DiffOfABinaryFile()
    {
        using var window = Open();
        var repo = await InRepo(window, _ => TestRepo.In(_));
        await File.WriteAllBytesAsync(Path.Combine(repo.Folder, "data.bin"), new byte[64]);
        await repo.Dated();
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("data.bin", last: true);

        await VerifyFile(Capture(window));
    }

    // A commit's message typed in the pane: its summary, and under it the rest, over several
    // lines, where the keyboard is.
    [Test]
    [Screenshot]
    public async Task CommitWithADescription()
    {
        using var window = Open();
        await InRepo(window, ChangesPaneTests.Changed);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Summary (required)");
        window.Type("Add the app");
        window.Key(KeyCodes.Tab);
        window.Type("It only says hello so far.");
        window.Key(KeyCodes.Return);
        window.Type("The readme says how to run it.");

        await VerifyFile(Capture(window));
    }

    // The keyboard in the summary, before anything is typed there: Commit, from the menu.
    [Test]
    [Screenshot]
    public async Task CommitAskedForWithNoSummaryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        await InRepo(window, ChangesPaneTests.Changed);
        window.Run(Browser.Command.Commit);

        await VerifyFile(Capture(window));
    }

    // Two files of docs with "alpha" in them, looked for from docs. For a window opened under
    // /tmp: the strip's Where box says the folder's whole path, which under the temp folder is
    // one of the machine's own.
    static Task Found(TestWindow window)
    {
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        window.Write("docs/guide.md", "The alpha of the guide\n");
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        return window.Searched();
    }

    // A repository made for the picture, shown with its files dated as every other file of a
    // test is, and without its .git, which is as new as the test.
    static async Task<TestRepo> InRepo(TestWindow window, Func<TestWindow, Task<TestRepo>> make)
    {
        var repo = await make(window);
        await repo.Dated();
        window.Run(Browser.Command.ToggleHidden);
        window.Run(Browser.Command.Refresh);
        return repo;
    }

    // Three tabs, the middle one in front.
    static void OpenTabs(TestWindow window)
    {
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);
        window.Click("docs", last: true);
    }

    // The pointer on the last tab, which has it show its cross, then on the cross.
    static void OverTheLastTabsClose(TestWindow window)
    {
        window.Hover("repo", last: true);
        window.Hover("xmark", last: true);
    }

    // A folder as large icons: a thumbnail of each picture, the icon of everything else, each
    // over its name, with one picked.
    [Test]
    [Screenshot]
    public async Task LargeIcons()
    {
        using var window = Open();
        window.Run(Browser.Command.ViewAsIcons);
        window.Click("notes.txt");

        await VerifyFile(Capture(window));
    }

    // A repository as icons, in dark: each name in the colour of its change, with what git says
    // of it under that, and the one under the pointer lit.
    [Test]
    [Screenshot]
    public async Task LargeIconsOfARepositoryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Click("repo", clicks: 2);
        window.Run(Browser.Command.ViewAsIcons);
        window.Hover("readme.md");

        await VerifyFile(Capture(window));
    }

    // A file dragged over a folder's row, which is outlined: let go, it is moved into it.
    [Test]
    [Screenshot]
    public async Task DraggingOverAFolder()
    {
        using var window = Open();
        window.Press("notes.txt");
        window.DragOver(Path.Combine(window.Root, "notes.txt"), window.Find("docs"), own: 1);

        await VerifyFile(Capture(window));
    }

    // Over an icon, where it is the icon that is outlined.
    [Test]
    [Screenshot]
    public async Task DraggingOverAnIcon()
    {
        using var window = Open();
        window.Run(Browser.Command.ViewAsIcons);
        window.Press("photo 2.png");
        window.DragOver(Path.Combine(window.Root, "photo 2.png"), window.Find("docs"), own: 1);

        await VerifyFile(Capture(window));
    }

    // Over a tab behind, for the folder it shows.
    [Test]
    [Screenshot]
    public async Task DraggingOverATab()
    {
        using var window = Open();
        OpenTabs(window);
        window.Press("guide.md");
        window.DragOver(Path.Combine(window.Root, "docs", "guide.md"), window.Find("repo", last: true), own: 1);

        await VerifyFile(Capture(window));
    }

    // A tab dragged off its row, on its way to another window or to one of its own: it is
    // drawn under the pointer, and stays in the row until it is let go.
    [Test]
    [Screenshot]
    public async Task DraggingATabOffTheRow()
    {
        using var window = Open();
        window.Settings.GitPanePutAway = true;
        using var windows = new TestWindows(window);
        OpenTabs(window);
        var tab = window.Find("docs", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: tab.X, Y: tab.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: 430, Y: 250));

        await VerifyFile(Capture(window));
    }

    // A tab dragged over the sidebar, which is edged: let go there, its folder is pinned, and
    // the tab stays where it was.
    [Test]
    [Screenshot]
    public async Task DraggingATabOverTheSidebarToPinIt()
    {
        using var window = Open();
        OpenTabs(window);
        var tab = window.Find("docs", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: tab.X, Y: tab.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: 90, Y: 260));

        await VerifyFile(Capture(window));
    }

    // The window a tab is dragged over from another: where it would go among this one's tabs
    // is marked, between the two it is over.
    [Test]
    [Screenshot]
    public async Task ATabDraggedOverFromAnotherWindow()
    {
        using var window = Open();
        window.Settings.GitPanePutAway = true;
        using var windows = new TestWindows(window);
        OpenTabs(window);
        window.Run(Browser.Command.NewWindow);
        var other = windows.Opened[^1];
        other.Browser.Open([Path.Combine(window.Root, "repo")]);

        // Over this one's row, nearest the edge between its second tab and its third.
        var between = window.Find("repo", last: true).X - 100;
        windows.Spot = new(window.Browser, new(between, 17), null);
        var tab = other.Find("repo", last: true);
        other.Browser.Handle(new(InputKind.MouseDown, X: tab.X, Y: tab.Y));
        other.Browser.Handle(new(InputKind.MouseDragged, X: tab.X, Y: 300));

        await VerifyFile(Capture(window));
    }

    // A file dragged in from another app, over a file's row: the rows as a whole are outlined,
    // for the folder shown.
    [Test]
    [Screenshot]
    public async Task DraggingInOverTheRowsInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.DragOver(Path.Combine(window.Root, "repo", "readme.md"), window.Find("notes.txt"), InputModifiers.Option);

        await VerifyFile(Capture(window));
    }

    // How an undo ended, at the status line's right: a file dragged into a folder, which is on
    // its line of the Actions panel, and moved back by Edit > Undo. Without the dates, which
    // for the folders it went into and came out of are now.
    [Test]
    [Screenshot]
    public async Task AfterAnUndo()
    {
        using var window = Open();
        window.ReadTheLog();
        window.Settings.HiddenColumns.Add("Date");
        window.Drag("notes.txt", "docs");
        await window.GitDone();

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        await window.Browser.UndoDone;

        await VerifyFile(Capture(window));
    }

    // A folder compressed: the zip made of it picked, and the action on its line. Without the
    // zip's date, which is now, and its size, which is the compressor's to decide.
    [Test]
    [Screenshot]
    public async Task AfterCompressing()
    {
        using var window = Open();
        window.ReadTheLog();
        window.Settings.HiddenColumns.Add("Date");
        window.Settings.HiddenColumns.Add("Size");
        window.Click("docs");

        window.Run(Browser.Command.Compress);
        await window.GitDone();

        await VerifyFile(Capture(window));
    }

    // The folder is named, where another test's is called after the test: its tab is in the
    // picture, reading what a home folder would. The renderer says how wide text is and no more:
    // a menu, a question or the Trash is the test's own head's to answer, as in any other test,
    // since AppKit ends the process for an alert put up from a test's thread.
    static TestWindow Open(string? under = null, [CallerMemberName] string member = "")
    {
        LodeUi.Resolve();
        var window = TestWindow.Open(new NativeHead(), "alex", under: under, member: member);
        window.Browser.Size = new(width, height);
        return window;
    }

    // As big as the window is, written beside the folder shown rather than in it, and gone with
    // it when the test is done.
    static string Capture(TestWindow window)
    {
        var payload = new ScreenPayload();
        payload.Build(window.Browser.Draw());
        var size = window.Browser.Size;
        var path = Path.Combine(Path.GetDirectoryName(window.Root)!, "window.png");
        if (payload.Capture((int) size.Width, (int) size.Height, path) == 0)
        {
            throw new InvalidOperationException($"The renderer drew nothing to {path}.");
        }

        return path;
    }
}

/// <summary>
/// A test that draws with liblode_ui, which is there only on a Mac that has built it, and whose
/// picture is of the fonts and icons of the macOS it ran on. Skipped unless asked for, as the
/// mac job of the Build workflow does, on the runner image the verified pictures were made on:
/// anywhere else they would fail for a renderer that isn't there, or for an icon Apple has since
/// redrawn. Asked for where there is no renderer, they fail rather than being passed over.
/// </summary>
public sealed class ScreenshotAttribute() :
    SkipAttribute($"Set {Variable}=true, on a Mac with the renderer built, to draw the window.")
{
    public const string Variable = "LODE_SCREENSHOTS";

    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
        Task.FromResult(Environment.GetEnvironmentVariable(Variable) != "true");
}
