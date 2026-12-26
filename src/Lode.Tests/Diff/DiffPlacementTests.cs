/// <summary>
/// Where a file picked in the Changes or History pane shows its changes, as Options says: the
/// Diff tab, over the folder list, the diff window, or the text editor.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public partial class DiffPlacementTests
{
    // Picked in Changes: the Diff tab, made and shown, the panes staying beside it, on the
    // repository, as the other tabs come and go.
    [Test]
    public async Task Tab()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);

        await Pick(form, 0);

        var host = form.DiffHost;
        await Pump.Until(() => host.TabView?.Source != null);
        await host.TabView!.Reading;
        await Assert.That(host.TabShowing).IsTrue();
        await Assert.That(host.TabView.Source!.File).IsEqualTo(PaneStubs.Files[0]);
        await Assert.That(host.Page!.Text).IsEqualTo("Projects: guide.aleph");
        await Assert.That(host.Page.ToolTipText).IsEqualTo(fixture.At("Docs", "guide.aleph"));
        await Assert.That(form.ActiveView).IsNull();
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);
        await Assert.That(form.GitPanes.ChangesPane.Visible).IsTrue();

        // Back to the folder, and to the diff again: the panes stay.
        form.Tabs.SelectedIndex = 0;
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);
        form.Tabs.SelectedTab = host.Page;
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);
        await Assert.That(form.GitPanes.ChangesPane.Visible).IsTrue();

        // Not a folder's tab: not saved, and not counted as the tab showing among them.
        form.RememberTabs();
        await Assert.That(settings.Tabs).IsEquivalentTo([fixture.Root]);
        await Assert.That(settings.ActiveTab).IsEqualTo(0);

        // Closed, and made again for the next file.
        form.CloseTab(host.Page);
        await Assert.That(host.Page).IsNull();
        await Pick(form, 3);
        await Pump.Until(() => host.TabView?.Source?.File == PaneStubs.Files[3]);
        await Assert.That(host.TabShowing).IsTrue();
    }

    // The Diff tab goes beside the folder's tab that asked for it, not after every tab, and moves
    // beside another when that one asks.
    [Test]
    public async Task TheTabGoesBesideTheTabThatAsked()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var docs = (TabPage) form.AddTab(fixture.At("Docs"), false).Parent!;
        var source = (TabPage) form.AddTab(fixture.At("Source"), false).Parent!;
        await PaneStubs.Settled(form);
        var host = form.DiffHost;

        await Pick(form, 0);
        await Pump.Until(() => host.TabShowing);
        await Assert.That(form.Tabs.TabPages.IndexOf(host.Page!)).IsEqualTo(1);
        await Assert.That(form.Tabs.TabPages.IndexOf(docs)).IsEqualTo(2);

        form.Tabs.SelectedTab = source;
        await PaneStubs.Settled(form);
        await Pick(form, 1);
        await Pump.Until(() => host.TabShowing);
        await Assert.That(form.Tabs.TabPages.IndexOf(source)).IsEqualTo(2);
        await Assert.That(form.Tabs.TabPages.IndexOf(host.Page!)).IsEqualTo(3);
    }

    // The Diff tab has no folder: the address says what the tab is, the file's name and its
    // repository's with it, in place of the folder the tab before it showed, and the window's
    // title says the file and the repository, so they read with the folders' tabs closed. Both
    // follow the file picked while it shows. The folder's tab, showing again, has its folder back.
    [Test]
    public async Task TheAddressAndTitleSayTheFileAndRepository()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var breadcrumb = (Breadcrumb) form.Controls.Find("address", true)[0].Parent!;
        var folder = breadcrumb.Reads;
        var host = form.DiffHost;

        await Pick(form, 0);
        await Pump.Until(() => host.TabView?.Source != null);
        var first = breadcrumb.Reads;
        await Pick(form, 5);
        await Pump.Until(() => host.TabView?.Source?.File == PaneStubs.Files[5]);
        var second = breadcrumb.Reads;
        var secondTitle = form.Text;
        form.Tabs.SelectedIndex = 0;
        var backOnTheFolder = breadcrumb.Reads;
        form.Tabs.SelectedTab = host.Page;

        await Assert.That(folder).EndsWith(" › Projects");
        await Assert.That(first).IsEqualTo("Diff: guide.aleph – Projects");
        await Assert.That(second).IsEqualTo("Diff: main.aleph – Projects");
        await Assert.That(secondTitle).IsEqualTo("main.aleph – Projects" + MainForm.TitleSuffix);
        await Assert.That(backOnTheFolder).IsEqualTo(folder);
        await Assert.That(breadcrumb.Reads).IsEqualTo("Diff: main.aleph – Projects");
        await Assert.That(form.Text).IsEqualTo("main.aleph – Projects" + MainForm.TitleSuffix);
    }

    // A folder picked in the tree while the Diff tab shows, which has no folder: the folder's tab
    // that showed before it goes there, and shows in its place, the Diff tab staying open behind.
    [Test]
    public async Task TheTreeGoesToTheTabTheDiffShowedOver()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var view = form.ActiveView!;
        view.Navigate(fixture.At("Docs"));
        await PaneStubs.Settled(form);
        await Pick(form, 0);
        var host = form.DiffHost;
        await Pump.Until(() => host.TabShowing);

        // Pinned's one folder, the repository's.
        form.Tree.SelectByUser(form.Tree.Nodes[0].Nodes[0]);
        await Pump.Loaded(view);

        await Assert.That(form.ActiveView).IsEqualTo(view);
        await Assert.That(view.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(host.Page).IsNotNull();
        await Assert.That(host.TabView!.Source!.File).IsEqualTo(PaneStubs.Files[0]);
    }

    // The status bar stays as the folder's tab had it while the Diff tab shows, and acts on what
    // it says there too: the commits ahead clicked offer to push them.
    [Test]
    public async Task StatusBarActsWhileTheTabShows()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);

        var ask = GitStatusActions.Ask;
        GitStatusActions.Question? asked = null;
        GitStatusActions.Ask = (_, question) =>
        {
            asked = question;
            return null;
        };
        try
        {
            var ahead = form.StatusBar.Strip.Items["gitAhead"]!;
            await Assert.That(ahead.Text).IsEqualTo("1 ahead");
            ahead.PerformClick();
            await Pump.Until(() => asked != null);
        }
        finally
        {
            GitStatusActions.Ask = ask;
        }

        await Assert.That(asked!.Caption).IsEqualTo("Git push");
        await Assert.That(asked.Heading).StartsWith("main is 1 commit ahead of ");

        // And the branch clicked opens the branches, to switch to.
        var branch = form.StatusBar.Strip.Items["git"]!;
        await Assert.That(branch.Text).IsEqualTo("main");
        branch.PerformClick();
        var picker = form.OwnedForms.OfType<BranchPicker>().SingleOrDefault();
        try
        {
            await Assert.That(picker).IsNotNull();
        }
        finally
        {
            picker?.Close();
        }
    }

    // The actions bar's git actions act on the diff's repository in the Diff tab, which has no
    // folder: Push asks whether to push it.
    [Test]
    public Task ActionsBarPushesWhileTheTabShows() =>
        ActionsBarPushes(DiffPlacement.Tab);

    // And on the folder's, with the diff over its list.
    [Test]
    public Task ActionsBarPushesWithTheDiffOverTheFolder() =>
        ActionsBarPushes(DiffPlacement.Folder);

    static async Task ActionsBarPushes(DiffPlacement placement)
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = placement;
        settings.SetButtonPlacement("gitPush", true, false);
        using var form = await Show(fixture.Root, settings);
        // Wide enough for every button, as one that doesn't fit isn't there to click.
        WindowSize.Set(form, 2400, form.Height);
        await PaneStubs.Settled(form);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing || form.DiffHost.Overlaid);

        var showing = MessageBoxes.Showing;
        string? asked = null;
        MessageBoxes.Showing = (_, text, caption, _, _, _) =>
        {
            asked = $"{caption}: {text}";
            return DialogResult.Cancel;
        };
        try
        {
            var push = form.ActionsBar.Item("Git push");
            await Assert.That(push.Available).IsTrue();
            await Assert.That(push.Enabled).IsTrue();
            push.PerformClick();
            await Pump.Until(() => asked != null);
        }
        finally
        {
            MessageBoxes.Showing = showing;
        }

        await Assert.That(asked).StartsWith("Git push: Push Projects to origin?");
    }

    // What acts on a folder or what is selected in it has neither in the Diff tab, so its button
    // is greyed there, rather than left as the folder's tab had it, doing nothing. Back on the
    // folder's tab, it is as it was.
    [Test]
    public async Task ActionsBarInTheTabHasOnlyTheRepositorysActions()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var bar = form.ActionsBar;
        var paste = bar.Item("Paste");
        var git = bar.Item("Git");
        await Assert.That(paste.Enabled).IsTrue();

        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        await Assert.That(paste.Enabled).IsFalse();
        await Assert.That(git.Enabled).IsTrue();
        await Assert.That(bar.ParentEntries("Git").Single(_ => _!.Id == "gitPush")!.Enabled).IsTrue();

        // A preview of a replace, in the same tab, is of no repository.
        form.Tabs.SelectedIndex = 0;
        form.DiffHost.Preview(new(fixture.Root, PaneStubs.Files[0]));
        await Assert.That(form.DiffHost.TabShowing).IsTrue();
        await Assert.That(paste.Enabled).IsFalse();
        await Assert.That(git.Enabled).IsFalse();

        form.Tabs.SelectedIndex = 0;
        await Assert.That(paste.Enabled).IsTrue();
        await Assert.That(git.Enabled).IsTrue();
    }

    // With nothing to push as the Diff tab shows, Push is greyed, as on the folder's tab, until
    // there is something, committed in a terminal say.
    [Test]
    public async Task ActionsBarFollowsTheRepositoryWhileTheTabShows()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var ahead = 0;
        FolderView.ReadGit = (_, _) => State(Volatile.Read(ref ahead));
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        settings.SetButtonPlacement("gitPush", true, false);
        using var form = await Show(fixture.Root, settings);
        await Pump.Until(() => CodeCommands.KnownNothingToPush(fixture.Root));
        var push = form.ActionsBar.Item("Git push");
        await Pump.Until(() => !push.Enabled);

        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        await Assert.That(push.Enabled).IsFalse();

        Volatile.Write(ref ahead, 1);
        GitCache.ChangedAt(fixture.At(".git", "refs", "heads", "main"));
        await Pump.Until(() => push.Enabled);
        await Assert.That(form.DiffHost.TabShowing).IsTrue();
    }

    // Pushed while the Diff tab shows, with no folder's tab showing to read that it was: the
    // panes, the status bar and the actions bar follow, rather than offering to push it again
    // until the folder's tab shows.
    [Test]
    public async Task PushedWhileTheTabShows()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var ahead = 1;
        FolderView.ReadGit = (_, _) => State(Volatile.Read(ref ahead));
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        settings.SetButtonPlacement("gitPush", true, false);
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        var push = form.ActionsBar.Item("Git push");
        var aheadPart = form.StatusBar.Strip.Items["gitAhead"]!;
        var noChanges = form.GitPanes.ChangesPane.NoChanges;
        await Assert.That(noChanges.Suggested?.Text).IsEqualTo("1 commit not pushed yet.");
        await Assert.That(aheadPart.Available).IsTrue();
        await Assert.That(push.Enabled).IsTrue();

        Volatile.Write(ref ahead, 0);
        GitCache.ChangedAt(fixture.At(".git", "refs", "remotes", "origin", "main"));
        await Pump.Until(() => form.GitPanes.State?.Ahead == 0);

        await Assert.That(form.DiffHost.TabShowing).IsTrue();
        await Assert.That(noChanges.Suggested).IsNull();
        await Assert.That(aheadPart.Available).IsFalse();
        await Assert.That(push.Enabled).IsFalse();
    }

    // Refresh reads it again too, whatever the watch has heard.
    [Test]
    public async Task RefreshReadsTheTabsRepository()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var ahead = 1;
        FolderView.ReadGit = (_, _) => State(Volatile.Read(ref ahead));
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        await Pump.Until(() => form.DiffTabRepo.Reading.IsCompleted);

        Volatile.Write(ref ahead, 2);
        form.Reload();
        await Pump.Until(() => form.GitPanes.State?.Ahead == 2);

        await Assert.That(form.StatusBar.Strip.Items["gitAhead"]!.Text).IsEqualTo("2 ahead");
    }

    // A change while nobody can see the window is read once they can, as a folder's is.
    [Test]
    public async Task HiddenTheTabsRepositoryIsReadOnceShown()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var ahead = 1;
        FolderView.ReadGit = (_, _) => State(Volatile.Read(ref ahead));
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        await Pump.Until(() => form.DiffTabRepo.Reading.IsCompleted);

        form.Hide();
        Volatile.Write(ref ahead, 2);
        await PaneStubs.Change(fixture.Root, fixture.At("notes.aleph"));
        var whileHidden = form.GitPanes.State?.Ahead;

        form.Show();
        await Pump.Until(() => form.GitPanes.State?.Ahead == 2);

        await Assert.That(whileHidden).IsEqualTo(1);
    }

    // Back on the Diff tab from a folder in another repository: the status bar is on the diff's
    // again, as the panes are, rather than left on the other's, whose commits it would push.
    [Test]
    public async Task TheStatusBarIsOnTheTabsRepositoryAgain()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        foreach (var name in (string[]) ["Docs", "Source"])
        {
            Directory.CreateDirectory(fixture.At(name, ".git"));
        }

        var docs = fixture.At("Docs");
        FolderView.ReadGit = (repo, _) =>
        {
            if (Locations.Same(repo, docs))
            {
                return State(1);
            }

            return State(5);
        };
        var settings = new Settings
        {
            CodeDirectory = fixture.Root,
            DiffPlacement = DiffPlacement.Tab
        };
        using var form = await Show(docs, settings);
        await Pick(form, 0);
        await Pump.Until(() => form.DiffHost.TabShowing);
        var ahead = form.StatusBar.Strip.Items["gitAhead"]!;

        form.AddTab(fixture.At("Source"), true);
        await PaneStubs.Settled(form);
        await Pump.Until(() => ahead.Text == "5 ahead");

        form.Tabs.SelectedTab = form.DiffHost.Page;
        await Assert.That(form.GitPanes.Repo).IsEqualTo(docs);
        await Assert.That(form.GitPanes.State?.Ahead).IsEqualTo(1);
        await Assert.That(ahead.Text).IsEqualTo("1 ahead");
    }

    // Left for a folder in another repository while the diff's is read: what that finds isn't
    // shown over the other's. And what changes while it is read is read once it is done.
    [Test]
    public async Task TheTabLeftWhileItsRepositoryIsRead()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Docs", ".git"));
        Directory.CreateDirectory(fixture.At("Source", ".git"));
        var docs = fixture.At("Docs");
        using var held = new ManualResetEventSlim(true);
        var started = 0;
        var ahead = 1;
        FolderView.ReadGit = (repo, _) =>
        {
            if (!Locations.Same(repo, docs))
            {
                return State(5);
            }

            var read = State(Volatile.Read(ref ahead));
            Interlocked.Increment(ref started);
            held.Wait(TimeSpan.FromSeconds(30), Cancel.None);
            return read;
        };
        var settings = new Settings
        {
            CodeDirectory = fixture.Root,
            DiffPlacement = DiffPlacement.Tab
        };
        try
        {
            using var form = await Show(docs, settings);
            await Pick(form, 0);
            await Pump.Until(() => form.DiffHost.TabShowing);
            var source = form.AddTab(fixture.At("Source"), true);
            await PaneStubs.Settled(form);
            form.Tabs.SelectedTab = form.DiffHost.Page;
            await Pump.Until(() => form.DiffTabRepo.Reading.IsCompleted);
            var part = form.StatusBar.Strip.Items["gitAhead"]!;

            held.Reset();
            await ChangeAndAwaitRead(2);
            form.Tabs.SelectedTab = (TabPage) source.Parent!;
            held.Set();
            await Pump.Until(() => form.DiffTabRepo.Reading.IsCompleted);
            await Assert.That(part.Text).IsEqualTo("5 ahead");
            await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.At("Source"));

            form.Tabs.SelectedTab = form.DiffHost.Page;
            await Pump.Until(() => part.Text == "2 ahead");
            held.Reset();
            await ChangeAndAwaitRead(3);
            Volatile.Write(ref ahead, 4);
            await PaneStubs.Change(docs, fixture.At("Docs", "guide.aleph"));
            held.Set();
            await Pump.Until(() => part.Text == "4 ahead");
        }
        finally
        {
            held.Set();
        }

        Task ChangeAndAwaitRead(int to)
        {
            var before = Volatile.Read(ref started);
            Volatile.Write(ref ahead, to);
            GitCache.ChangedAt(fixture.At("Docs", "guide.aleph"));
            return Pump.Until(() => Volatile.Read(ref started) > before);
        }
    }

    // Nothing uncommitted, and as many commits ahead of origin.
    static GitState State(int ahead) =>
        new("main", PaneStubs.History[0].Sha, ahead, 0, [])
        {
            UpstreamName = "origin/main"
        };

    // Several picked: said so, in the tab already showing a diff.
    [Test]
    public async Task SeveralPicked()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        var host = form.DiffHost;
        await Pump.Until(() => host.TabView?.Source != null);

        await Pick(form, 0, 3);

        await Pump.Until(() => host.TabView!.MessageText != null);
        await Assert.That(host.TabView!.MessageText).IsEqualTo("2 files picked");
    }

    // Over the folder list, the folder still the tab's; gone once nothing is picked, the tab
    // changes, or Escape is pressed in it.
    [Test]
    public async Task Folder()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Folder;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;

        await Pick(form, 0);

        await Pump.Until(() => host.Overlaid);
        await Assert.That(host.Overlay!.Parent).IsEqualTo(form.ActiveView!.Parent);
        await Assert.That(host.Overlay.ShowsClose).IsTrue();
        await Assert.That(host.Page).IsNull();
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);

        await Pick(form);
        await Pump.Until(() => !host.Overlaid);

        await Pick(form, 1);
        await Pump.Until(() => host.Overlaid);
        host.CloseOverlay(focus: true);
        await Assert.That(host.Overlaid).IsFalse();
    }

    // The diff over the folder list, put away, lets go of what it showed, and isn't read again
    // as its repository changes. Kept, it was read and laid out again, unseen, on every change.
    [Test]
    public async Task FolderPutAwayLetsGo()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Folder;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        await Pick(form, 0);
        await Pump.Until(() => host.Overlaid);
        var overlay = host.Overlay!;
        await Pump.Until(() => overlay.Canvas.Rows.Count > 0);

        host.CloseOverlay(focus: true);
        var read = DiffView.Read;
        var reads = 0;
        DiffView.Read = (source, hideWhitespace, evenIfLarge, cancel) =>
        {
            Interlocked.Increment(ref reads);
            return read(source, hideWhitespace, evenIfLarge, cancel);
        };
        try
        {
            host.ChangesRead(fixture.Root, PaneStubs.Files);
            await overlay.Reading;
            await Pump.For(TimeSpan.FromMilliseconds(100));
        }
        finally
        {
            DiffView.Read = read;
        }

        await Assert.That(reads).IsEqualTo(0);
        await Assert.That(overlay.Source).IsNull();
        await Assert.That(overlay.Canvas.Rows).IsEmpty();
    }

    // The window opens for a file asked for outright, and then follows what is picked; picking
    // alone opens none.
    [Test]
    public async Task Window()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Window;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;

        await Pick(form, 0);
        await Pump.For(TimeSpan.FromMilliseconds(100));
        await Assert.That(host.Window).IsNull();

        var source = new DiffSource(fixture.Root, PaneStubs.Files[3]);
        host.Request(new(fixture.Root, source, PaneStubs.Files, null, [source.File], Open: true));
        var window = host.Window!;
        try
        {
            await Pump.Until(() => window.View.Source != null);
            await Assert.That(window.Files.SelectedIndices.Cast<int>()).IsEquivalentTo([3]);
            await Assert.That(window.Text).StartsWith("Uncommitted changes – ");

            // Picked down its own list.
            window.Files.SelectedIndices.Clear();
            window.Files.SelectedIndices.Add(5);
            await Pump.Until(() => window.View.Source?.File == PaneStubs.Files[5]);

            // And from the pane.
            await Pick(form, 1);
            await Pump.Until(() => window.View.Source?.File == PaneStubs.Files[1]);
        }
        finally
        {
            window.Close();
        }
    }

    // The window's own list follows the files as they are read again, with the same file
    // still picked in the pane: one committed goes from it, and the one picked down the list
    // is shown as it is now, a file git didn't track, some of it committed, as changed. The
    // list was only given when another file was picked in the pane, so it kept files no
    // longer changed, and showed a file once new whole, as added, lines picked of that diff
    // then refused as picked of one that had changed.
    [Test]
    public async Task TheWindowsListFollowsTheFilesReadAgain()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Window;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        await Pick(form, 3);
        var source = new DiffSource(fixture.Root, PaneStubs.Files[3]);
        host.Request(new(fixture.Root, source, PaneStubs.Files, null, [source.File], Open: true));
        var window = host.Window!;
        try
        {
            await Pump.Until(() => window.View.Source != null);
            window.Files.SelectedIndices.Clear();
            window.Files.SelectedIndices.Add(4);
            await Pump.Until(() => window.View.Source?.File == PaneStubs.Files[4]);
            var tracked = PaneStubs.Files[4] with
            {
                Kind = GitChange.Modified
            };
            List<Change> now = [PaneStubs.Files[3], tracked, PaneStubs.Files[5]];
            ChangesPane.Read = (_, _) => new("main", true, false, now);

            form.GitPanes.ChangesPane.Reload();
            await PaneStubs.Settled(form);
            await Pump.Until(() => window.View.Source?.File == tracked);

            await Assert.That(window.Files.VirtualListSize).IsEqualTo(3);
            await Assert.That(window.Files.SelectedIndices.Cast<int>()).IsEquivalentTo([1]);
        }
        finally
        {
            window.Close();
        }
    }

    // Ctrl+F with the focus in the diff over the folder list opens the diff's find bar, the
    // focus in it, rather than going to the folder's search box as the window's Ctrl+F does, and
    // F3 there goes to the next match rather than to the search box too. Escape closes the bar,
    // the focus back in the diff, which stays till Escape is pressed again. Outside the diff,
    // Ctrl+F is still the search box's.
    [Test]
    public async Task CtrlFInTheDiffFindsInIt()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Folder;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        var host = form.DiffHost;
        await Pump.Until(() => host.Overlay?.Source != null);
        var view = host.Overlay!;
        await Pump.Until(() => view.Reading.IsCompleted);
        var search = Descendants(form).OfType<TextBox>().Single(_ => _.Name == "filter");

        view.Canvas.Focus();
        await Assert.That(Keystroke.Press(view.Canvas, Keys.Control | Keys.F)).IsTrue();
        await Assert.That(view.FindBar.Visible).IsTrue();
        await Assert.That(view.FindBar.Box.Focused).IsTrue();
        await Assert.That(search.Focused).IsFalse();

        view.FindBar.Box.Text = "previous";
        view.Canvas.Focus();
        Keystroke.Press(view.Canvas, Keys.F3);
        await Assert.That(view.Canvas.CurrentMatch).IsEqualTo(1);
        await Assert.That(view.Canvas.Focused).IsTrue();

        view.FindBar.FocusBox();
        Keystroke.Press(view.FindBar.Box, Keys.Escape);
        await Assert.That(view.FindBar.Visible).IsFalse();
        await Assert.That(view.Canvas.Focused).IsTrue();
        await Assert.That(host.Overlaid).IsTrue();

        var list = form.GitPanes.ChangesPane.List;
        list.Focus();
        Keystroke.Press(list, Keys.Control | Keys.F);
        await Assert.That(search.Focused).IsTrue();
        await Assert.That(view.FindBar.Visible).IsFalse();
    }

    // And in the Diff tab, where the folder's search box is greyed, having no folder.
    [Test]
    public async Task CtrlFInTheDiffTabFindsInIt()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        var host = form.DiffHost;
        await Pump.Until(() => host.TabView?.Source != null);
        var view = host.TabView!;
        await Pump.Until(() => view.Reading.IsCompleted);

        view.Canvas.Focus();
        await Assert.That(Keystroke.Press(view.Canvas, Keys.Control | Keys.F)).IsTrue();
        await Assert.That(view.FindBar.Visible).IsTrue();
        await Assert.That(view.FindBar.Box.Focused).IsTrue();

        Keystroke.Press(view.FindBar.Box, Keys.Escape);
        await Assert.That(view.FindBar.Visible).IsFalse();
        await Assert.That(view.Canvas.Focused).IsTrue();
        await Assert.That(host.TabShowing).IsTrue();
    }

    // And in the diff window, which Escape closes only once the find bar is closed.
    [Test]
    public async Task CtrlFInTheDiffWindowFindsInIt()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Window;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        host.Request(new(fixture.Root, new(fixture.Root, PaneStubs.Files[3]), PaneStubs.Files, null, [PaneStubs.Files[3]], Open: true));
        var window = host.Window!;
        try
        {
            var view = window.View;
            await Pump.Until(() =>
                view is
                {
                    Source: not null,
                    Reading.IsCompleted: true
                });

            view.Canvas.Focus();
            await Assert.That(Keystroke.Press(view.Canvas, Keys.Control | Keys.F)).IsTrue();
            await Assert.That(view.FindBar.Visible).IsTrue();
            await Assert.That(view.FindBar.Box.Focused).IsTrue();

            Keystroke.Press(view.FindBar.Box, Keys.Escape);
            await Assert.That(view.FindBar.Visible).IsFalse();
            await Assert.That(view.Canvas.Focused).IsTrue();
            await Assert.That(window.Visible).IsTrue();
        }
        finally
        {
            window.Close();
        }
    }

    static IEnumerable<Control> Descendants(Control control) =>
        control.Controls
            .Cast<Control>()
            .SelectMany(_ => Descendants(_).Prepend(_));

    // In the text editor: nothing of Lode's own shows when a file is picked.
    [Test]
    public async Task Editor()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Editor;
        using var form = await Show(fixture.Root, settings);

        await Pick(form, 0);
        await Pump.For(TimeSpan.FromMilliseconds(100));

        await Assert.That(form.DiffHost.Page).IsNull();
        await Assert.That(form.DiffHost.Overlaid).IsFalse();
        await Assert.That(form.DiffHost.Window).IsNull();
    }

    // History's files: the commit's change.
    [Test]
    public async Task FromHistory()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.SetPaneTab(fixture.Root, GitPane.History);
        using var form = await Show(fixture.Root, settings);
        var history = form.GitPanes.HistoryPane;
        history.CommitList.SelectedIndices.Add(1);
        await Pump.Until(() => history.ReadingFiles.IsCompleted && history.FileList.VirtualListSize > 0);

        history.FileList.SelectedIndices.Add(2);

        var host = form.DiffHost;
        await Pump.Until(() => host.TabView?.Source != null);
        var source = host.TabView!.Source!;
        await Assert.That(source.Commit).IsEqualTo(PaneStubs.History[1]);
        await Assert.That(source.File).IsEqualTo(PaneStubs.CommitFiles[2]);

        // A commit's lines aren't discarded.
        await host.TabView.Reading;
        var canvas = host.TabView.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);
        await Assert.That(canvas.MenuCommands(added, right: false).Any(_ => _?.Text.StartsWith("Discard", StringComparison.Ordinal) == true)).IsFalse();
    }

    // A right-click picks the file for its menu, and shows no diff, nor does reading the files
    // again after it. Clicked then, picked already, it does.
    [Test]
    public Task ARightClickInChangesShowsNoDiffInATab() =>
        ARightClickInChangesShowsNoDiff(DiffPlacement.Tab);

    [Test]
    public Task ARightClickInChangesShowsNoDiffOverTheFolder() =>
        ARightClickInChangesShowsNoDiff(DiffPlacement.Folder);

    static async Task ARightClickInChangesShowsNoDiff(DiffPlacement placement)
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = placement;
        using var form = await Show(fixture.Root, settings);
        var pane = form.GitPanes.ChangesPane;
        var host = form.DiffHost;

        await RightClick(pane.List, 1);
        var picked = pane.List.Selected();
        var shownByClick = host.TabShowing || host.Overlaid;
        pane.Reload();
        await Pump.Until(() => pane.Reading.IsCompleted);
        await Pump.For(TimeSpan.FromMilliseconds(100));
        var shownByReading = host.TabShowing || host.Overlaid;

        await Assert.That(picked).IsEquivalentTo([1]);
        await Assert.That(shownByClick).IsFalse();
        await Assert.That(shownByReading).IsFalse();

        Click(pane.List, 1, 0x0201, 0x0202);
        await Pump.Until(() => host.TabShowing || host.Overlaid);
    }

    // With a diff showing, it stays as it is, and picking its file again shows it.
    [Test]
    public async Task ARightClickLeavesTheDiffShowing()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var list = form.GitPanes.ChangesPane.List;
        var host = form.DiffHost;
        await Pick(form, 0);
        await Pump.Until(() => host.TabShowing);

        await RightClick(list, 1);
        await Assert.That(list.Selected()).IsEquivalentTo([1]);
        await Assert.That(host.TabView!.Source!.File).IsEqualTo(PaneStubs.Files[0]);

        form.Tabs.SelectedIndex = 0;
        await Pick(form, 0);
        await Pump.Until(() => host.TabShowing);
    }

    // As in Changes, a commit's file right-clicked shows no diff till it is clicked.
    [Test]
    public async Task ARightClickInHistoryShowsNoDiff()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        settings.SetPaneTab(fixture.Root, GitPane.History);
        using var form = await Show(fixture.Root, settings);
        var history = form.GitPanes.HistoryPane;
        history.CommitList.SelectedIndices.Add(1);
        await Pump.Until(() => history.ReadingFiles.IsCompleted && history.FileList.VirtualListSize > 0);

        await RightClick(history.FileList, 2);
        await Assert.That(history.FileList.Selected()).IsEquivalentTo([2]);
        await Assert.That(form.DiffHost.TabShowing).IsFalse();

        Click(history.FileList, 2, 0x0201, 0x0202);
        await Pump.Until(() => form.DiffHost.TabShowing);
    }

    // Pressed, which is when the list picks the row. No menu shows, as WinForms tells of the button
    // coming up only where the pointer really is.
    static Task RightClick(RowList list, int row)
    {
        Click(list, row, 0x0204, 0x0205);
        return Pump.For(TimeSpan.FromMilliseconds(100));
    }

    // The button up waiting in the queue, as the list doesn't come back from the press until
    // it is.
    static void Click(RowList list, int row, int down, int up)
    {
        var bounds = list.GetItemRect(row);
        var point = (IntPtr) ((bounds.Top + bounds.Height / 2) << 16 | (bounds.Left + list.LogicalToDeviceUnits(60)));
        PostMessage(list.Handle, up, 0, point);
        NativeMethods.SendMessage(list.Handle, down, 1, point);
        Application.DoEvents();
    }

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    // Lines discarded in the Diff tab: the Changes pane reads the repository again, and the diff
    // its file, as after Discard changes in Changes.
    [Test]
    public async Task DiscardingReadsAgain()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        await Pick(form, 0);
        var host = form.DiffHost;
        await Pump.Until(() => host.TabView?.Source != null);
        var view = host.TabView!;
        await view.Reading;

        var changesRead = 0;
        var readChanges = ChangesPane.Read;
        ChangesPane.Read = (repo, cancel) =>
        {
            Interlocked.Increment(ref changesRead);
            return readChanges(repo, cancel);
        };
        var diffsRead = 0;
        var readDiff = DiffView.Read;
        DiffView.Read = (source, hideWhitespace, evenIfLarge, cancel) =>
        {
            Interlocked.Increment(ref diffsRead);
            return readDiff(source, hideWhitespace, evenIfLarge, cancel);
        };
        IReadOnlyCollection<int>? discarded = null;
        var discardLines = DiffView.DiscardLines;
        DiffView.DiscardLines = (source, _, lines, _, _) =>
        {
            discarded = lines;
            return Task.FromResult(new CodeCommands.RepoResult(source.Repo, true, ""));
        };
        var ask = ChangesPane.AskDiscard;
        ChangesPane.AskDiscard = (_, _) => DialogResult.OK;
        try
        {
            var canvas = view.Canvas;
            var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);
            var index = canvas.Rows[added].After!.Index!.Value;

            canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Discard line…")!.Action();
            await view.Discarding;
            await Pump.Until(() => changesRead > 0 && diffsRead > 0);
            await Pump.Until(() => form.GitPanes.ChangesPane.Reading.IsCompleted && view.Reading.IsCompleted);

            await Assert.That(discarded).IsEquivalentTo([index]);
        }
        finally
        {
            ChangesPane.Read = readChanges;
            DiffView.Read = readDiff;
            DiffView.DiscardLines = discardLines;
            ChangesPane.AskDiscard = ask;
            ActionLog.Reset();
        }
    }

    // Its file discarded, the Diff tab closes, back to the tab it was opened from rather than the
    // one after it, the panes staying where they are. It stayed, saying nothing had changed.
    [Test]
    public async Task DiscardedItsFileTheTabCloses()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var opener = form.Tabs.SelectedTab;
        form.AddTab(fixture.At("Docs"), false);
        var host = form.DiffHost;
        await Pick(form, 3);
        await Pump.Until(() => host.TabShowing);

        // Another of the files discarded, it stays.
        await ReadAgain(form, PaneStubs.Files.Skip(1));
        await Assert.That(host.TabShowing).IsTrue();

        await ReadAgain(form, PaneStubs.Files.Where(_ => _ != PaneStubs.Files[3]));

        await Assert.That(host.Page).IsNull();
        await Assert.That(form.Tabs.TabCount).IsEqualTo(2);
        await Assert.That(form.Tabs.SelectedTab).IsEqualTo(opener);
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);

        // Made again for the next file.
        await Pick(form, 0);
        await Pump.Until(() => host.TabShowing);
    }

    // Several picked and all discarded, the Diff tab, saying how many were picked, closes, and
    // not while one of them is still changed. It went on saying so with none picked.
    [Test]
    public async Task DiscardedTheSeveralPickedTheTabCloses()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        await Pick(form, 0);
        await Pump.Until(() => host.TabShowing);
        await Pick(form, 0, 3, 4);
        await Pump.Until(() => host.TabView!.MessageText == "3 files picked");

        await ReadAgain(form, PaneStubs.Files.Skip(1));
        await Pump.Until(() => host.TabView!.MessageText == "2 files picked");

        await ReadAgain(form, [PaneStubs.Files[1]]);

        await Assert.That(host.Page).IsNull();
        await Assert.That(form.Tabs.TabCount).IsEqualTo(1);
    }

    // The filter hiding the file, which is still changed, isn't it discarded, nor is a commit's
    // diff of a file any the less for the file not being changed since.
    [Test]
    public async Task NotDiscardedTheTabStays()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        var pane = form.GitPanes.ChangesPane;
        await Pick(form, 3);
        await Pump.Until(() => host.TabShowing);

        pane.ShowFilter(true);
        pane.FilterBox.Text = "guide";
        await ReadAgain(form, PaneStubs.Files);
        await Assert.That(pane.List.VirtualListSize).IsEqualTo(1);
        await Assert.That(host.TabShowing).IsTrue();

        var file = PaneStubs.Files[3];
        var commit = PaneStubs.History[1];
        host.Request(new(fixture.Root, new(fixture.Root, file, commit), [file], commit, [file], Open: true));
        await ReadAgain(form, []);
        await Assert.That(host.TabShowing).IsTrue();
        await Assert.That(host.TabView!.Source!.Commit).IsEqualTo(commit);
    }

    // The only tab, the window stays, on the folder of the repository it was of.
    [Test]
    public async Task DiscardedItsFileTheOnlyTabGivesWayToTheRepository()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.At("Docs"), settings);
        var host = form.DiffHost;
        await Pick(form, 3);
        await Pump.Until(() => host.TabShowing);
        form.CloseOtherTabs(host.Page!);
        await Assert.That(form.Tabs.TabCount).IsEqualTo(1);

        await ReadAgain(form, []);

        await Assert.That(form.IsDisposed).IsFalse();
        await Assert.That(host.Page).IsNull();
        await Assert.That(form.Tabs.TabCount).IsEqualTo(1);
        await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(fixture.Root);
        await PaneStubs.Settled(form);
        await Assert.That(form.GitPanes.Repo).IsEqualTo(fixture.Root);
    }

    // With no room for Changes beside the list, it slides back to the strip once a file is picked,
    // and the Diff tab still follows the file: changed again, its diff is read again, and
    // discarded, the tab closes. Changes was read only while it could be seen, and the diff, and
    // whether its tab had anything left to show, only as Changes was, so the tab stayed as it was
    // till Changes slid out again. Changes is read for the tab only while the tab shows: left for
    // a folder's, what changes is read once it is back, and the tab closed, no more till Changes
    // shows.
    [Test]
    public async Task TheTabFollowsWithChangesSlidBack()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();

        // Another state each time, as one the same as the last has the cache hold off telling of
        // the repository's next change for seconds.
        var ahead = 0;
        FolderView.ReadGit = (_, _) => State(Interlocked.Increment(ref ahead));
        var changesRead = 0;
        var files = PaneStubs.Files;
        ChangesPane.Read = (_, _) =>
        {
            Interlocked.Increment(ref changesRead);
            return new("main", true, false, files);
        };
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Tab;
        using var form = await Show(fixture.Root, settings, narrow);
        var panes = form.GitPanes;
        var pane = panes.ChangesPane;
        var host = form.DiffHost;
        panes.Float(GitPane.Changes, focus: false);
        await PaneStubs.Settled(form);
        await Pick(form, 3);
        await Pump.Until(() => host.TabShowing);
        var view = host.TabView!;
        await Pump.Until(() => view.Reading.IsCompleted);
        panes.Retract(animate: false);
        await Assert.That(panes.Floating).IsNull();
        await Assert.That((panes.Layout, pane.Showing)).IsEqualTo((PaneLayout.Narrow, false));

        var diffsRead = 0;
        var readDiff = DiffView.Read;
        DiffView.Read = (source, hideWhitespace, evenIfLarge, cancel) =>
        {
            Interlocked.Increment(ref diffsRead);
            return readDiff(source, hideWhitespace, evenIfLarge, cancel);
        };
        var changed = fixture.At("Source", "Deep", "leaf.aleph");
        var shown = Volatile.Read(ref changesRead);
        (int Changes, int Diffs) Read() =>
            (Volatile.Read(ref changesRead) - shown, Volatile.Read(ref diffsRead));

        try
        {
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.Until(() => Read() == (1, 1));
            await Pump.Until(() => pane.Reading.IsCompleted && view.Reading.IsCompleted);
            await Assert.That(host.TabShowing).IsTrue();

            form.Tabs.SelectedIndex = 0;
            await PaneStubs.Settled(form);
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.For(TimeSpan.FromMilliseconds(100));
            var behindAFolder = Read();
            form.Tabs.SelectedTab = host.Page;
            await Pump.Until(() => Read() == (2, 2));
            await Pump.Until(() => pane.Reading.IsCompleted && view.Reading.IsCompleted);

            files = [.. PaneStubs.Files.Where(_ => _ != PaneStubs.Files[3])];
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.Until(() => host.Page == null);
            await PaneStubs.Settled(form);
            var closed = Read();
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.For(TimeSpan.FromMilliseconds(100));

            await Assert.That(behindAFolder).IsEqualTo((1, 1));
            await Assert.That(closed).IsEqualTo((3, 2));
            await Assert.That(Read()).IsEqualTo((3, 2));
            await Assert.That(pane.Showing).IsFalse();
        }
        finally
        {
            DiffView.Read = readDiff;
        }
    }

    // The diff window is no part of the window it was opened from: that one minimized, where
    // nobody can see its panes, the diff window still shows, and still follows its file, Changes
    // read for it. Minimized too, nothing is read, till it is back, when what changed meanwhile
    // is.
    [Test]
    public async Task TheWindowFollowsWithItsOwnerMinimized()
    {
        using var stubs = new PaneStubs();
        using var diff = DiffSample.Stub();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.DiffPlacement = DiffPlacement.Window;
        using var form = await Show(fixture.Root, settings);
        var host = form.DiffHost;
        var pane = form.GitPanes.ChangesPane;
        var source = new DiffSource(fixture.Root, PaneStubs.Files[3]);
        host.Request(new(fixture.Root, source, PaneStubs.Files, null, [source.File], Open: true));
        var window = host.Window!;
        var view = window.View;
        var readDiff = DiffView.Read;
        try
        {
            await Pump.Until(() =>
                view is
                {
                    Source: not null,
                    Reading.IsCompleted: true
                });
            var diffsRead = 0;
            DiffView.Read = (asked, hideWhitespace, evenIfLarge, cancel) =>
            {
                Interlocked.Increment(ref diffsRead);
                return readDiff(asked, hideWhitespace, evenIfLarge, cancel);
            };
            var changed = fixture.At("Source", "Deep", "leaf.aleph");

            form.WindowState = FormWindowState.Minimized;
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.Until(() => Volatile.Read(ref diffsRead) == 1);
            await Pump.Until(() => pane.Reading.IsCompleted && view.Reading.IsCompleted);

            window.WindowState = FormWindowState.Minimized;
            await PaneStubs.Change(fixture.Root, changed);
            await Pump.For(TimeSpan.FromMilliseconds(100));
            var whileMinimized = Volatile.Read(ref diffsRead);

            window.WindowState = FormWindowState.Normal;
            await Pump.Until(() => Volatile.Read(ref diffsRead) == 2);

            await Assert.That(whileMinimized).IsEqualTo(1);
        }
        finally
        {
            DiffView.Read = readDiff;
            window.Close();
        }
    }

    // The files uncommitted now, read by the Changes pane, and all that follows from it posted.
    static async Task ReadAgain(MainForm form, IEnumerable<Change> files)
    {
        List<Change> now = [.. files];
        ChangesPane.Read = (_, _) => new("main", true, false, now);
        var pane = form.GitPanes.ChangesPane;
        pane.Reload();
        await Pump.Until(() => pane.Reading.IsCompleted);
        await Pump.For(TimeSpan.FromMilliseconds(50));
    }

    static Task Pick(MainForm form, params int[] rows)
    {
        var list = form.GitPanes.ChangesPane.List;
        list.SelectedIndices.Clear();
        foreach (var row in rows)
        {
            list.SelectedIndices.Add(row);
        }

        return Pump.For(TimeSpan.FromMilliseconds(30));
    }

    // How wide the window is, at 100% scale, with room for one pane beside the list, and for
    // neither.
    const int medium = 1200;
    const int narrow = 900;

    static async Task<QuietForm> Show(string folder, Settings settings, int width = medium)
    {
        var places = new Places([folder], [], ShowComputer: false, _ => "");
        var form = new QuietForm([folder], settings, places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            // Wider than CI's screen, which Windows lets a window be only with a maximum size of
            // its own: WindowSize has it so. Then the size it opens at.
            MaximumSize = new(10_000, 10_000)
        };
        WindowSize.Set(form, form.LogicalToDeviceUnits(width), form.LogicalToDeviceUnits(700));
        form.Show();
        await PaneStubs.Settled(form);
        return form;
    }

    sealed class QuietForm(string[] arguments, Settings settings, Places places) :
        MainForm(arguments, settings, places)
    {
        protected override bool ShowWithoutActivation => true;
    }
}
