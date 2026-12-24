using static CodeCommandsTests;

/// <summary>
/// A window's own commands as the keys, the ⋯ menu and the command palette reach them: going
/// back, forward and up, the tabs opened, closed and gone round, the address and Ctrl+Z kept for
/// the text being typed, F4 through Find Results, the views and what is listed, pinning to Quick
/// access, the Git commands of a repository, the NuGet and npm caches, Clone, About, and the
/// palette shown. Quick access, the caches and the dialogs are stood in for, so the machine is
/// left as it was.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class CommandsTests
{
    // Ctrl+Tab goes to the next tab, round from the last to the first, Ctrl+Shift+Tab to the one
    // before; Ctrl+T opens a tab and Ctrl+W closes the one showing. With one tab, Ctrl+Tab stays.
    [Test]
    public async Task TheTabKeys()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root, fixture.At("Docs"), fixture.At("Source"));
        var tabs = form.Tabs;
        tabs.SelectedIndex = 2;

        form.Commands.RunKey(Keys.Control | Keys.Tab);
        var next = tabs.SelectedIndex;
        form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.Tab);
        var before = tabs.SelectedIndex;
        form.Commands.RunKey(Keys.Control | Keys.T);
        var opened = tabs.TabCount;
        form.Commands.RunKey(Keys.Control | Keys.W);
        form.Commands.RunKey(Keys.Control | Keys.W);
        form.Commands.RunKey(Keys.Control | Keys.W);
        var left = tabs.TabCount;
        form.Commands.RunKey(Keys.Control | Keys.Tab);

        await Assert.That((next, before, opened, left)).IsEqualTo((0, 2, 4, 1));
        await Assert.That(tabs.SelectedIndex).IsEqualTo(0);
    }

    // Alt+Up goes to the folder above, Alt+Left back to where it was, Alt+Right forward again.
    [Test]
    public async Task GoingUpBackAndForward()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.At("Docs"));
        var view = form.ActiveView!;
        var been = new List<string>();

        foreach (var keys in new[] { Keys.Alt | Keys.Up, Keys.Alt | Keys.Left, Keys.Alt | Keys.Right })
        {
            var from = view.CurrentPath;
            form.Commands.RunKey(keys);
            await Pump.Until(() => view.CurrentPath != from);
            await Pump.Loaded(view);
            been.Add(fixture.Relative(view.CurrentPath));
        }

        await Assert.That(been).IsEquivalentTo(["Projects", "Projects/Docs", "Projects"], CollectionOrdering.Matching);
    }

    // On the list, Ctrl+Z and Ctrl+Y are the window's, undoing through the tab's view, which with
    // nothing done says nothing. Ctrl+L, Alt+D and F4 each go to the address, to type a path
    // over; there Ctrl+Z, and Ctrl+Y, are the text's, so the window leaves them to the box.
    [Test]
    public async Task TheAddressKeys()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root);
        var breadcrumb = (Breadcrumb) form.Controls.Find("address", true)[0].Parent!;
        var editing = new List<bool>();
        form.ActiveView!.FocusList();
        Application.DoEvents();
        var onTheList = (form.Commands.RunKey(Keys.Control | Keys.Z), form.Commands.RunKey(Keys.Control | Keys.Y));
        await Pump.For(TimeSpan.FromMilliseconds(100));
        await Assert.That(onTheList).IsEqualTo((true, true));

        foreach (var keys in new[] { Keys.Control | Keys.L, Keys.Alt | Keys.D, Keys.F4 })
        {
            form.ActiveView!.FocusList();
            Application.DoEvents();
            await Assert.That(form.Commands.RunKey(keys)).IsTrue();
            Application.DoEvents();
            editing.Add(breadcrumb.Editing);
        }

        var undo = form.Commands.RunKey(Keys.Control | Keys.Z);
        var redo = form.Commands.RunKey(Keys.Control | Keys.Y);

        await Assert.That(editing).IsEquivalentTo([true, true, true]);
        await Assert.That((undo, redo)).IsEqualTo((false, false));
    }

    // With Find Results showing, which has no address, F4 goes to the next match and Shift+F4 to
    // the one before; Ctrl+Z and Ctrl+Y, which it has no view for, the window asks of the
    // history itself, which with nothing done says nothing.
    [Test]
    public async Task TheKeysOverFindResults()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "notes.txt"), "alpha\nbeta\nalpha\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        var results = form.FindHost.ResultsView!;
        await results.Searching;
        results.List.Focus();
        results.Select(0);
        var opened = new List<int>();
        results.OpenAt = (_, line, _) => opened.Add(line);

        form.Commands.RunKey(Keys.F4);
        form.Commands.RunKey(Keys.F4);
        form.Commands.RunKey(Keys.Shift | Keys.F4);
        var undone = new[]
        {
            form.Commands.RunKey(Keys.Control | Keys.Z),
            form.Commands.RunKey(Keys.Control | Keys.Y),
            form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.Z)
        };
        await Pump.For(TimeSpan.FromMilliseconds(100));

        await Assert.That(form.ActiveView).IsNull();
        await Assert.That(opened).IsEquivalentTo([1, 3, 1], CollectionOrdering.Matching);
        await Assert.That(undone).IsEquivalentTo([true, true, true]);
    }

    // The keys of what the window opens: Ctrl+Shift+F the find strip, Ctrl+Shift+O Clone, asking
    // what to clone first, cancelled here, Ctrl+Shift+P the palette, Ctrl+N a window on the same
    // folder. Ctrl+H shows hidden items and hides them again. Ctrl+B, outside any repository,
    // has no branches to show. A key the window has nothing for goes on to the focus.
    [Test]
    public async Task TheKeysOfWhatTheWindowOpens()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.At("Docs"));
        var cloneAsked = 0;
        form.Commands.ShowCloneDialog = _ =>
        {
            cloneAsked++;
            return DialogResult.Cancel;
        };
        var hiddenBefore = settings.ShowHidden;

        form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.F);
        form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.O);
        form.Commands.RunKey(Keys.Control | Keys.H);
        var hiddenToggled = settings.ShowHidden;
        form.Commands.RunKey(Keys.Control | Keys.H);
        var branches = form.Commands.RunKey(Keys.Control | Keys.B);
        form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.P);
        var palette = Application.OpenForms.OfType<CommandPalette>().SingleOrDefault();
        palette?.Close();
        Application.DoEvents();
        var windows = Application.OpenForms.OfType<MainForm>().ToList();
        form.Commands.RunKey(Keys.Control | Keys.N);
        var opened = Application.OpenForms.OfType<MainForm>().Except(windows).SingleOrDefault();
        string? openedOn = null;
        if (opened != null)
        {
            await Pump.Loaded(opened.ActiveView!);
            openedOn = opened.ActiveView!.CurrentPath;
            opened.Close();
            opened.Dispose();
        }

        await Assert.That(form.FindHost.Panel.Visible).IsTrue();
        await Assert.That(cloneAsked).IsEqualTo(1);
        await Assert.That(hiddenToggled).IsEqualTo(!hiddenBefore);
        await Assert.That(settings.ShowHidden).IsEqualTo(hiddenBefore);
        await Assert.That(branches).IsTrue();
        await Assert.That(palette).IsNotNull();
        await Assert.That(openedOn).IsEqualTo(fixture.At("Docs"));
        await Assert.That(form.Commands.RunKey(Keys.F12)).IsFalse();
    }

    // The ⋯ menu's views switch the list, and Show system files shows them, then hides them.
    [Test]
    public async Task TheMenusViews()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root);
        var view = form.ActiveView!;
        var systemBefore = settings.ShowSystem;

        Run(form, "Large icons");
        var large = view.LargeIcons;
        Run(form, "Details");
        Run(form, "Show system files");
        var systemShown = settings.ShowSystem;
        Run(form, "Show system files");

        await Assert.That(large).IsTrue();
        await Assert.That(view.LargeIcons).IsFalse();
        await Assert.That(systemShown).IsEqualTo(!systemBefore);
        await Assert.That(settings.ShowSystem).IsEqualTo(systemBefore);
    }

    // The folder open pinned to Quick access from the ⋯ menu, or unpinned where it is pinned,
    // through Quick access, stood in for.
    [Test]
    public async Task PinningTheFolder()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root, fixture.At("Docs"));
        var changePinned = ShellContextMenu.ChangePinned;
        var changed = new List<string>();
        ShellContextMenu.ChangePinned = (_, path, pin) =>
        {
            lock (changed)
            {
                changed.Add($"{fixture.Relative(path)} {pin}");
            }
        };

        try
        {
            form.Tabs.SelectedIndex = 1;
            Run(form, "Pin this folder to Quick access");
            await Pump.Until(() => Volatile.Read(ref changed).Count == 1);
            form.Tabs.SelectedIndex = 0;
            Run(form, "Unpin this folder from Quick access");
            await Pump.Until(() => changed.Count == 2);
        }
        finally
        {
            ShellContextMenu.ChangePinned = changePinned;
        }

        await Assert.That(changed).IsEquivalentTo(["Projects/Docs True", "Projects False"], CollectionOrdering.Matching);
    }

    // This PC isn't a folder to pin, nor to open a terminal in, and its drives, with nothing
    // selected, have no commands of their own in the palette.
    [Test]
    public async Task ThisPCHasNothingToPin()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), Locations.ThisPC);
        var view = form.ActiveView!;
        view.List.SelectedIndices.Clear();

        var palette = form.Commands.Palette().Select(_ => _.Name).ToList();

        await Assert.That(form.Commands.PinMenuText()).IsNull();
        await Assert.That(form.Commands.Menu().Any(_ => _?.Text.Contains("Quick access") == true)).IsFalse();
        await Assert.That(palette).DoesNotContain("Terminal");
        await Assert.That(palette).DoesNotContain("New: Folder");
        await Assert.That(palette).Contains("Options…");
    }

    // In a repository on GitHub, on a branch of its own, the ⋯ menu and the palette have the
    // Git panes, Compare to branch, and Create pull request, the palette's with Ctrl+R.
    [Test]
    public async Task TheGitCommandsOfARepository()
    {
        using var code = new Scratch();
        var repo = OnGitHub(code);
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new() { CodeDirectory = code.Root }, repo);
        await Pump.Until(() => form.StatusBar.PullRequestCommand() != null && form.GitPanes.Repo != null);

        var menu = form.Commands.Menu().Select(_ => _?.Text).ToList();
        var palette = form.Commands.Palette().Select(_ => $"{_.Name} {_.Shortcut}".Trim()).ToList();

        var changes = menu.IndexOf("Changes");
        await Assert.That(menu[changes - 1]).IsNull();
        await Assert.That(menu.Skip(changes).Take(4).Select(_ => _ ?? "-")).IsEquivalentTo(["Changes", "History", "Compare to branch…", "Create pull request…"], CollectionOrdering.Matching);
        await Assert.That(palette).Contains("Changes Ctrl+Shift+G");
        await Assert.That(palette).Contains("History Ctrl+Shift+H");
        await Assert.That(palette).Contains("Compare to branch…");
        await Assert.That(palette).Contains("Create pull request… Ctrl+R");
    }

    // A repository selected in a folder of them, which the status bar is about but the panes
    // aren't: Create pull request in the ⋯ menu after a separator of its own, with no panes.
    [Test]
    public async Task APullRequestForARepositorySelected()
    {
        using var code = new Scratch();
        var repo = OnGitHub(code);
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new() { CodeDirectory = code.Root }, code.Root);
        var listing = form.ActiveView!;
        await Pump.Until(() => listing.GitReading.IsCompleted);
        listing.List.SelectedIndices.Add(listing.Entries.ToList().FindIndex(_ => _.FullPath == repo));
        await Pump.Until(() => form.StatusBar.PullRequestCommand() != null);

        var menu = form.Commands.Menu().Select(_ => _?.Text).ToList();

        var pullRequest = menu.IndexOf("Create pull request…");
        await Assert.That(form.GitPanes.Repo).IsNull();
        await Assert.That(menu).DoesNotContain("Changes");
        await Assert.That(pullRequest).IsGreaterThan(0);
        await Assert.That(menu[pullRequest - 1]).IsNull();
    }

    // Open NuGet cache, and Open npm cache, open a tab on the cache, or say it isn't there. Purge
    // npm cache runs in the Actions panel, failing here for there being no npm to run. In the npm
    // lane as well as the windows one, as how npm is found and run is replaced for every test at
    // once: beside the npm tests, this purge found the npm of theirs and cleared, while an update
    // of theirs found none, as here, and installed nothing.
    [Test]
    [NotInParallel(["windows", "npm"])]
    public async Task TheCaches()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            NuGetIntegration = true,
            NpmIntegration = true
        };
        using var form = await Show(fixture, settings, fixture.Root);
        var nuget = fixture.At("Caches", "nuget");
        var npm = fixture.At("Caches", "npm");
        var nugetBefore = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        var npmBefore = Environment.GetEnvironmentVariable("npm_config_cache");
        var showing = MessageBoxes.Showing;
        var find = Npm.Find;
        var said = new List<string>();
        var tabs = new List<string>();
        Environment.SetEnvironmentVariable("NUGET_PACKAGES", nuget);
        Environment.SetEnvironmentVariable("npm_config_cache", npm);
        MessageBoxes.Showing = (_, text, caption, _, _, _) =>
        {
            said.Add($"{caption}: {text.Replace(fixture.Root, "{root}")}");
            return DialogResult.OK;
        };
        Npm.Find = _ => null;
        ActionLog.Reset();
        try
        {
            Run(form, "Open NuGet cache");
            Run(form, "Open npm cache");
            Directory.CreateDirectory(nuget);
            Directory.CreateDirectory(npm);
            foreach (var command in new[] { "Open NuGet cache", "Open npm cache" })
            {
                Run(form, command);
                await Pump.Loaded(form.ActiveView!);
                tabs.Add(fixture.Relative(form.ActiveView!.CurrentPath));
            }

            Run(form, "Purge npm cache");
            await Pump.Until(() => ActionLog.Entries is [{ State: not ActionLog.State.Running }]);
            var entry = ActionLog.Entries.Single();

            await Assert.That((entry.Title, entry.Where, entry.Summary)).IsEqualTo(("Purge npm cache", npm, "Failed"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("NUGET_PACKAGES", nugetBefore);
            Environment.SetEnvironmentVariable("npm_config_cache", npmBefore);
            MessageBoxes.Showing = showing;
            Npm.Find = find;
            ActionLog.Reset();
        }

        await Assert.That(said).IsEquivalentTo(
            [
                "Open NuGet cache: The NuGet cache isn't there:\n{root}\\Caches\\nuget",
                "Open npm cache: The npm cache isn't there:\n{root}\\Caches\\npm"
            ],
            CollectionOrdering.Matching);
        await Assert.That(tabs).IsEquivalentTo(["Projects/Caches/nuget", "Projects/Caches/npm"], CollectionOrdering.Matching);
    }

    // About Lode says the version, links to the project and to raising an issue, and has OK.
    [Test]
    public async Task About()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root);
        var showingDialog = MessageBoxes.ShowingDialog;
        TaskDialogPage? shown = null;
        MessageBoxes.ShowingDialog = (_, page, _) =>
        {
            shown = page;
            return TaskDialogButton.OK;
        };

        try
        {
            Run(form, "About Lode");
        }
        finally
        {
            MessageBoxes.ShowingDialog = showingDialog;
        }

        await Assert.That(shown!.Caption).IsEqualTo("About Lode");
        await Assert.That(shown.Heading).IsEqualTo($"Lode {typeof(MainForm).Assembly.GetName().Version!.ToString(3)}");
        await Assert.That(shown.Text).Contains("<a href=\"https://github.com/SimonCropp/Lode\">");
        await Assert.That(shown.Text).Contains("<a href=\"raise-issue\">Raise an issue</a>");
        await Assert.That(shown.EnableLinks).IsTrue();
        await Assert.That(shown.Buttons.Single()).IsEqualTo(TaskDialogButton.OK);
    }

    // Without a code folder that's there, a clone goes in the folder open, or, with none, home.
    [Test]
    public async Task WhereACloneGoesWithoutACodeFolder()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            CodeDirectory = fixture.At("Gone")
        };

        await Assert.That(Commands.CloneParent(settings, fixture.Root)).IsEqualTo(fixture.Root);
        await Assert.That(Commands.CloneParent(settings, null)).IsEqualTo(Locations.Home);
    }

    // A repository on GitHub as Lode reads origin, on a branch of its own, which it offers to
    // create a pull request from.
    static string OnGitHub(Scratch code)
    {
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "remote", "set-url", "origin", "https://github.com/octo/Repo.git");
        Scratch.Git(repo, "switch", "-c", "feature");
        return repo;
    }

    static void Run(MainForm form, string text) =>
        form.Commands.Menu().Single(_ => _?.Text == text)!.Action();

    static async Task<MainForm> Show(Fixture fixture, Settings settings, params string[] paths)
    {
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var form = new QuietForm(paths, settings, places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            MaximumSize = new(10_000, 10_000),
            ClientSize = new(1200, 760)
        };
        form.Show();
        foreach (var view in form.Views)
        {
            await Pump.Loaded(view);
        }

        return form;
    }

    sealed class QuietForm(string[] arguments, Settings settings, Places places) :
        MainForm(arguments, settings, places)
    {
        protected override bool ShowWithoutActivation => true;
    }
}
