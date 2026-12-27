/// <summary>
/// Tabs moving between windows, and into windows of their own.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
// Shows windows, so not alongside the captures in MainFormTests.
public class WindowsTests
{
    [Test]
    public async Task MoveTabToAnotherWindow()
    {
        using var fixture = Fixture.Create();
        using var source = await Show(fixture, fixture.At("Source"), fixture.At("Docs"));
        using var target = await Show(fixture, fixture.Root);
        var moved = source.Views.Last();

        source.MoveTab((TabPage) moved.Parent!, target);

        // Still tied to the window it came from, this would retitle that one instead.
        moved.Navigate(fixture.At("Source", "Deep"));
        await Pump.Loaded(moved);

        await Verify(
                new
                {
                    source = Describe(source),
                    target = Describe(target)
                })
            .Snapshot(
                """
                {
                  source: {
                    title: Source,
                    tabs: [
                      Source
                    ],
                    active: {TempPath}LodeTests\WindowsTests.MoveTabToAnotherWindow\Projects\Source
                  },
                  target: {
                    title: Deep,
                    tabs: [
                      Projects,
                      Deep
                    ],
                    active: {TempPath}LodeTests\WindowsTests.MoveTabToAnotherWindow\Projects\Source\Deep
                  }
                }
                """);
    }

    // Dropped between two of another window's tabs, a tab goes in there, and is the one shown.
    [Test]
    public async Task MoveTabBetweenAnotherWindowsTabs()
    {
        using var fixture = Fixture.Create();
        using var source = await Show(fixture, fixture.At("Source"), fixture.At("Docs"));
        using var target = await Show(fixture, fixture.Root, fixture.At("Archive"));

        source.MoveTab((TabPage) source.Views.Last().Parent!, target, 1);

        await Assert.That(Titles(target)).IsEquivalentTo(["Projects", "Docs", "Archive"], CollectionOrdering.Matching);
        await Assert.That(target.ActiveView!.CurrentPath).IsEqualTo(fixture.At("Docs"));
    }

    // A tab dragged along the row goes where it is dragged, and stays the one shown: the window
    // doesn't show another on the way, nor bring itself in line again. Saved in that order.
    [Test]
    public async Task DraggingATabAlongTheRow()
    {
        const int leftButtonDown = 0x0201;
        const int leftButtonUp = 0x0202;
        const int mouseMove = 0x0200;
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root, fixture.At("Docs"), fixture.At("Source"));
        var tabs = (ClosableTabControl) form.ActiveView!.Parent!.Parent!;
        var source = tabs.GetTabRect(2);
        var middle = source.Top + source.Height / 2;

        void Send(int message, int left) =>
            NativeMethods.SendMessage(tabs.Handle, message, 1, (middle << 16) | (left & 0xFFFF));

        // Pressed, the tab is selected, and shown, before any drag.
        Send(leftButtonDown, source.Left + 10);
        var showing = form.ActiveView!;
        var synced = new List<string>();
        form.Synced += _ => synced.Add(Path.GetFileName(_.CurrentPath));
        Send(mouseMove, tabs.GetTabRect(0).Left + 10);
        Send(leftButtonUp, tabs.GetTabRect(0).Left + 10);
        var titles = Titles(form);
        var shown = form.ActiveView;
        form.Close();

        await Assert.That(titles).IsEquivalentTo(["Source", "Projects", "Docs"], CollectionOrdering.Matching);
        await Assert.That(showing.CurrentPath).IsEqualTo(fixture.At("Source"));
        await Assert.That(shown).IsSameReferenceAs(showing);
        await Assert.That(synced).IsEmpty();
        await Assert.That(settings.Tabs.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["Source", "Projects", "Docs"], CollectionOrdering.Matching);
    }

    // A column sized in one window is that wide in every tab of every window, the tab in the
    // background included.
    [Test]
    public async Task ColumnWidthsGoToEveryWindow()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var first = await Show(fixture, settings, fixture.Root, fixture.At("Docs"));
        using var second = await Show(fixture, settings, fixture.At("Source"));
        var list = first.ActiveView!.Controls.OfType<ListView>().Single();

        Header.LetGoOfDivider(list, 0, first.ActiveView.LogicalToDeviceUnits(250));

        var widths = first.Views
            .Concat(second.Views)
            .Where(_ => _ != first.ActiveView)
            .Select(_ => _.ColumnWidth(0) == _.LogicalToDeviceUnits(250))
            .ToList();
        await Assert.That(widths).IsEquivalentTo([true, true]);
    }

    static List<string> Titles(MainForm form) =>
        form.Views.Select(_ => ((TabPage) _.Parent!).Text).ToList();

    [Test]
    public async Task MovingTheLastTabClosesItsWindow()
    {
        using var fixture = Fixture.Create();
        var source = await Show(fixture, fixture.At("Docs"));
        using var target = await Show(fixture, fixture.Root);

        source.MoveTab((TabPage) source.Views.Single().Parent!, target);
        Application.DoEvents();

        await Verify(
                new
                {
                    sourceClosed = source.IsDisposed,
                    target = Describe(target)
                })
            .Snapshot(
                """
                {
                  sourceClosed: true,
                  target: {
                    title: Docs,
                    tabs: [
                      Projects,
                      Docs
                    ],
                    active: {TempPath}LodeTests\WindowsTests.MovingTheLastTabClosesItsWindow\Projects\Docs
                  }
                }
                """);
    }

    // While Lode runs, the tabs saved are those of the window used last, as they are when it
    // exits, so a Lode ended without closing comes back with them. A window with no folder left
    // in it, its last tab moved to another window, saves none in their place as it closes.
    [Test]
    public async Task TheWindowUsedLastSavesItsTabsWhileItIsOpen()
    {
        const int activate = 0x0006;
        using var fixture = Fixture.Create();
        var settings = new Settings();
        var first = await Show(fixture, settings, fixture.At("Docs"));
        using var second = await Show(fixture, settings, fixture.Root, fixture.At("Source"));
        NativeMethods.SendMessage(second.Handle, activate, 1, IntPtr.Zero);

        first.SaveTabs();
        var fromTheOther = settings.Tabs.ToList();
        second.SaveTabs();
        var fromTheOneUsedLast = settings.Tabs.Select(_ => Path.GetFileName(_)).ToList();
        first.MoveTab((TabPage) first.Views.Single().Parent!, second);
        Application.DoEvents();

        await Assert.That(fromTheOther).IsEmpty();
        await Assert.That(fromTheOneUsedLast).IsEquivalentTo(["Projects", "Source"], CollectionOrdering.Matching);
        await Assert.That(first.IsDisposed).IsTrue();
        await Assert.That(settings.Tabs.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["Projects", "Source"], CollectionOrdering.Matching);
    }

    // Update and restart closes every window, each writing its tabs over the last one's, so with
    // two open Lode came back with only the last's. Each window showing is saved for the
    // restart, in its place with its tabs, and the Lode the update starts opens each again, the
    // one used last last, so it is in front, then forgets them, so the start after opens one
    // window, as every start but the one after an update does. A window in the tray, which
    // would have closed as another did, isn't among them.
    [Test]
    public async Task AnUpdateBringsBackEveryWindowWithItsTabs()
    {
        using var fixture = Fixture.Create();
        var path = Path.Combine(Path.GetDirectoryName(fixture.Root)!, "settings.json");
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var settings = Settings.Load(path);
        var first = await Show(places, settings, fixture.At("Docs"), fixture.At("Source"));
        var inTray = await Show(places, settings, fixture.At("Cache"));
        var second = await Show(places, settings, fixture.Root, fixture.At("Archive"));
        first.Tabs.SelectedIndex = 0;
        second.Location = new(-20000, -19000);
        inTray.Hide();
        var bounds = new[]
        {
            first.Bounds,
            second.Bounds
        };

        // As Update and restart does, with the window used last first, then closing them.
        WindowContext.SaveForRestart([second, inTray, first], settings);
        foreach (var window in new[]
                 {
                     first,
                     inTray,
                     second
                 })
        {
            window.Close();
        }

        var restarted = Settings.Load(path);
        var saved = restarted.RestartWindows
            .Select(_ => new Rectangle(_.Left, _.Top, _.Width, _.Height))
            .ToList();
        var windows = MainForm.ForStart([], restarted, places);
        var opened = windows
            .Select(_ => new
            {
                tabs = _.Views.Select(view => fixture.Relative(view.CurrentPath)).ToList(),
                active = fixture.Relative(_.ActiveView!.CurrentPath)
            })
            .ToList();
        foreach (var window in windows)
        {
            window.Dispose();
        }

        var nextStart = MainForm.ForStart([], Settings.Load(path), places);
        var openedNext = nextStart.Select(_ => _.Views.Select(view => fixture.Relative(view.CurrentPath)).ToList()).ToList();
        foreach (var window in nextStart)
        {
            window.Dispose();
        }

        await Assert.That(saved).IsEquivalentTo(bounds, CollectionOrdering.Matching);
        await Verify(
                new
                {
                    opened,
                    forgotten = restarted.RestartWindows.Count == 0,
                    openedNext
                })
            .Snapshot(
                """
                {
                  opened: [
                    {
                      tabs: [
                        Projects/Docs,
                        Projects/Source
                      ],
                      active: Projects/Docs
                    },
                    {
                      tabs: [
                        Projects,
                        Projects/Archive
                      ],
                      active: Projects/Archive
                    }
                  ],
                  forgotten: true,
                  openedNext: [
                    [
                      Projects,
                      Projects/Archive
                    ]
                  ]
                }
                """);
    }

    // Options has Lode start over in two ways, each a first start for the Lode started. As a
    // first start, it has the settings and every window, as after an update. Purged, it has
    // neither, though the windows closing save theirs after.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StartingOverIsAFirstStart(bool purge)
    {
        var how = StartOver.AsFirstStart;
        if (purge)
        {
            how = StartOver.Purge;
        }

        using var fixture = Fixture.Create();
        var path = Path.Combine(Path.GetDirectoryName(fixture.Root)!, "settings.json");
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var settings = Settings.Load(path);
        settings.CodeDirectory = fixture.Root;
        settings.Save();
        var first = await Show(places, settings, fixture.At("Docs"));
        var second = await Show(places, settings, fixture.At("Source"), fixture.At("Archive"));

        WindowContext.SetToStartOver(how, [second, first], settings);
        first.Close();
        second.Close();

        var started = Settings.Load(path);
        await Assert.That(started.FirstStart).IsTrue();
        if (purge)
        {
            await Assert.That(started.CodeDirectory).IsNull();
            await Assert.That(started.Tabs).IsEmpty();
            await Assert.That(started.RestartWindows).IsEmpty();
            return;
        }

        await Assert.That(started.CodeDirectory).IsEqualTo(fixture.Root);
        await Assert.That(started.RestartWindows.Select(_ => string.Join(", ", _.Tabs.Select(tab => Path.GetFileName(tab)))))
            .IsEquivalentTo(["Docs", "Source, Archive"], CollectionOrdering.Matching);
    }

    // The tree is kept as wide at 100% scale, as the columns are, so it is as wide for its names
    // on a monitor at any scale: closed at 150% and opened at 100%, it was half as wide again,
    // kept in the first monitor's pixels. The same for the windows an update brings back.
    [Test]
    public async Task TheTreeIsAsWideAtAnotherScale()
    {
        using var fixture = Fixture.Create();
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var settings = new Settings();
        var atOneAndAHalf = await Show(places, settings, 144, fixture.Root);
        var startedAt = TreeSplit(atOneAndAHalf).SplitterDistance;
        TreeSplit(atOneAndAHalf).SplitterDistance = 360;
        settings.RestartWindows = [atOneAndAHalf.Saved()!];
        atOneAndAHalf.Close();

        using var atOne = await Show(places, settings, 96, fixture.Root);
        var restarted = MainForm.ForStart([], settings, places).Single();
        restarted.ShowInTaskbar = false;
        restarted.StartPosition = FormStartPosition.Manual;
        restarted.Location = new(-20000, -20000);
        restarted.Show();
        var restartedAt = TreeSplit(restarted).SplitterDistance;
        restarted.Dispose();

        await Assert.That(TreeSplit(atOne).SplitterDistance).IsEqualTo(240);
        await Assert.That(restartedAt).IsEqualTo(240);
        await Assert.That(startedAt).IsEqualTo(375);
    }

    // Settings an older Lode saved have the tree's width in the pixels of the monitor its window
    // was on, which is where it opens again unless it has moved since: taken as it was, the tree
    // opens as wide as that Lode would have opened it, and is kept at 100% scale from then on.
    [Test]
    public async Task AnOlderLodesTreeWidthOpensAsItWas()
    {
        using var fixture = Fixture.Create();
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var settings = new Settings
        {
            SplitterDistance = 300
        };

        var form = await Show(places, settings, 144, fixture.Root);
        var openedAt = TreeSplit(form).SplitterDistance;
        form.Close();

        await Assert.That(openedAt).IsEqualTo(300);
        await Assert.That(settings.TreeWidth).IsEqualTo(200);
        await Assert.That(settings.SplitterDistance).IsNull();
    }

    // Dropped on a tab, files go into the folder it shows, as dropped on its list: copied, with
    // Ctrl held, and said so beside the drag's picture. Find Results shows no folder, so takes
    // none.
    [Test]
    public async Task ADropOnATabGoesIntoItsFolder()
    {
        const int controlHeld = 8;
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Archive", "dragged.txt"), "");
        using var form = await Show(fixture, fixture.Root, fixture.At("Docs"));
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;

        DragEventArgs Over(int index)
        {
            var tab = form.Tabs.GetTabRect(index);
            var screen = form.Tabs.PointToScreen(new(tab.Left + 10, tab.Top + tab.Height / 2));
            return new(new DataObject(DataFormats.FileDrop, new[]
            {
                fixture.At("Archive", "dragged.txt")
            }), controlHeld, screen.X, screen.Y, DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.None);
        }

        var overResults = Over(2);
        form.Tabs.DraggedOver(overResults);
        var over = Over(1);
        form.Tabs.DraggedOver(over);
        form.Tabs.Dropped(Over(1));
        await Pump.Until(() => File.Exists(fixture.At("Docs", "dragged.txt")));

        await Assert.That(form.Tabs.TabPages[2].Text).IsEqualTo("Find Results");
        await Assert.That(overResults.Effect).IsEqualTo(DragDropEffects.None);
        await Assert.That(over.Effect).IsEqualTo(DragDropEffects.Copy);
        await Assert.That(over.Message?.Replace("%1", over.MessageReplacementToken)).IsEqualTo("Copy to Docs");
        await Assert.That(File.Exists(fixture.At("Archive", "dragged.txt"))).IsTrue();
    }

    static SplitContainer TreeSplit(MainForm form) =>
        (SplitContainer) form.Tree.Parent!.Parent!;

    static async Task<MainForm> Show(Places places, Settings settings, int dpi, string path)
    {
        var form = new QuietForm([path], settings, places)
        {
            Dpi = dpi,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            MaximumSize = new(10_000, 10_000),
            ClientSize = new(1200, 760)
        };
        form.Show();
        await Pump.Loaded(form.ActiveView!);
        return form;
    }

    [Test]
    public async Task MoveTabToNewWindow()
    {
        using var fixture = Fixture.Create();
        using var source = await Show(fixture, fixture.At("Source"), fixture.At("Docs"));
        var opened = new List<MainForm>();
        MainForm.WindowOpened += opened.Add;
        try
        {
            using var window = source.MoveTabToNewWindow((TabPage) source.Views.Last().Parent!, new(-20000, -20000));
            Application.DoEvents();

            await Verify(
                    new
                    {
                        source = Describe(source),
                        window = Describe(window),
                        announced = opened.SequenceEqual([window])
                    })
                .Snapshot(
                    """
                    {
                      source: {
                        title: Source,
                        tabs: [
                          Source
                        ],
                        active: {TempPath}LodeTests\WindowsTests.MoveTabToNewWindow\Projects\Source
                      },
                      window: {
                        title: Docs,
                        tabs: [
                          Docs
                        ],
                        active: {TempPath}LodeTests\WindowsTests.MoveTabToNewWindow\Projects\Docs
                      },
                      announced: true
                    }
                    """);
        }
        finally
        {
            MainForm.WindowOpened -= opened.Add;
        }
    }

    // Shown already, with its title and address bar for the folder: the tab control has no
    // handle until then, so selecting the tab says nothing of it.
    [Test]
    public async Task NewWindowShowsItsFolder()
    {
        using var fixture = Fixture.Create();
        using var source = await Show(fixture, fixture.Root, fixture.At("Docs"));
        var opened = new List<MainForm>();
        MainForm.WindowOpened += opened.Add;
        try
        {
            source.NewWindow(fixture.At("Docs"));
            using var window = opened.Single();
            var address = (Breadcrumb) window.Controls.Find("address", true)[0].Parent!;

            await Assert.That(window.ActiveView!.CurrentPath).IsEqualTo(fixture.At("Docs"));
            await Assert.That(window.Text).IsEqualTo(source.Text);
            await Assert.That(address.Path).IsEqualTo(fixture.At("Docs"));
        }
        finally
        {
            MainForm.WindowOpened -= opened.Add;
        }
    }

    // A folder of the address middle-clicked opens in a new tab behind the one showing, which
    // stays where it is, as one middle-clicked in the tree does; Open in new tab, on its
    // right-click menu, does the same.
    [Test]
    public async Task AFolderOfTheAddressOpensInANewTab()
    {
        const int middleButtonDown = 0x0207;
        const int middleButtonUp = 0x0208;
        const int middleButton = 0x0010;
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Source", "Deep"));
        var address = (Breadcrumb) form.Controls.Find("address", true)[0].Parent!;
        var source = address.FolderBounds(fixture.At("Source"));
        var point = ((source.Top + source.Height / 2) << 16) | (source.Left + source.Width / 2);

        NativeMethods.SendMessage(address.Handle, middleButtonDown, middleButton, point);
        NativeMethods.SendMessage(address.Handle, middleButtonUp, 0, point);
        address.FolderCommands(fixture.Root).Single(_ => _?.Id == "openInNewTab")!.Action();
        foreach (var view in form.Views)
        {
            await Pump.Loaded(view);
        }

        await Assert.That(form.Views.Select(_ => _.CurrentPath)).IsEquivalentTo(
            [fixture.At("Source", "Deep"), fixture.At("Source"), fixture.Root],
            CollectionOrdering.Matching);
        await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(fixture.At("Source", "Deep"));
    }

    // Closing the last window showing hides it to the tray. One already there, a window closed
    // before another opened for a folder from another app, closes for real, so the tray holds
    // one window at most: the one closed last. A window closed while another shows closes.
    [Test]
    public async Task OneWindowInTheTrayAtMost()
    {
        using var fixture = Fixture.Create();
        MainForm.HideLastWindowOnClose = true;
        try
        {
            using var first = await Show(fixture, fixture.Root);
            first.Close();
            var firstInTray = (first.IsDisposed, first.Visible);

            using var second = await Show(fixture, fixture.At("Docs"));
            using var third = await Show(fixture, fixture.At("Source"));
            third.Close();
            var thirdClosedWhileSecondShows = third.IsDisposed;
            second.Close();
            Application.DoEvents();

            await Assert.That(firstInTray).IsEqualTo((false, false));
            await Assert.That(thirdClosedWhileSecondShows).IsTrue();
            await Assert.That(first.IsDisposed).IsTrue();
            await Assert.That(second.IsDisposed).IsFalse();
            await Assert.That(second.Visible).IsFalse();
        }
        finally
        {
            MainForm.HideLastWindowOnClose = false;
        }
    }

    // Maximized and then minimized, a window comes back maximized, and so is saved as maximized
    // for the next start, as one closed from the tray or by Windows shutting down is.
    [Test]
    public async Task MinimizedKeepsWhetherItWasMaximized()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);

        form.WindowState = FormWindowState.Maximized;
        form.WindowState = FormWindowState.Minimized;
        var fromMaximized = form.WasMaximized;
        form.WindowState = FormWindowState.Normal;
        form.WindowState = FormWindowState.Minimized;
        var fromNormal = form.WasMaximized;

        await Assert.That(fromMaximized).IsTrue();
        await Assert.That(fromNormal).IsFalse();
    }

    [Test]
    public async Task CloseTabsToTheLeftAndRight()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root, fixture.At("Docs"), fixture.At("Source"), fixture.At("Archive"), fixture.At("Source", "Deep"));
        var middle = (TabPage) form.Views.ElementAt(2).Parent!;

        form.CloseTabsToTheRight(middle);
        var afterRight = Describe(form);
        form.CloseTabsToTheLeft(middle);

        await Verify(
                new
                {
                    afterRight,
                    afterLeft = Describe(form)
                })
            .Snapshot(
                """
                {
                  afterRight: {
                    title: Source,
                    tabs: [
                      Projects,
                      Docs,
                      Source
                    ],
                    active: {TempPath}LodeTests\WindowsTests.CloseTabsToTheLeftAndRight\Projects\Source
                  },
                  afterLeft: {
                    title: Source,
                    tabs: [
                      Source
                    ],
                    active: {TempPath}LodeTests\WindowsTests.CloseTabsToTheLeftAndRight\Projects\Source
                  }
                }
                """);
    }

    // Two folders with the same name are told apart by the folder each is in when they are tabs
    // in one window. In two windows they are not: each window is seen on its own. Each goes back
    // to its name alone once the other is no longer beside it.
    [Test]
    public async Task FoldersWithTheSameNameAreToldApart()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Docs", "Deep"));
        using var first = await Show(fixture, fixture.At("Source", "Deep"), fixture.At("Docs", "Deep"));
        var twoTabs = Describe(first);

        using var second = await Show(fixture, fixture.Root);
        var moved = (TabPage) first.Views.Last().Parent!;
        first.MoveTab(moved, second);
        var twoWindows = new
        {
            first = Describe(first),
            second = Describe(second)
        };

        second.MoveTab(moved, first);
        var movedBack = Describe(first);

        first.ActiveView!.Navigate(fixture.At("Docs"));
        await Pump.Loaded(first.ActiveView);
        var navigatedAway = Describe(first);

        first.CloseTabsToTheRight((TabPage) first.Views.First().Parent!);

        await Verify(
                new
                {
                    twoTabs,
                    twoWindows,
                    movedBack,
                    navigatedAway,
                    oneTab = Describe(first)
                })
            .Snapshot(
                """
                {
                  twoTabs: {
                    title: Docs\Deep,
                    tabs: [
                      Source\Deep,
                      Docs\Deep
                    ],
                    active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Docs\Deep
                  },
                  twoWindows: {
                    first: {
                      title: Deep,
                      tabs: [
                        Deep
                      ],
                      active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Source\Deep
                    },
                    second: {
                      title: Deep,
                      tabs: [
                        Projects,
                        Deep
                      ],
                      active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Docs\Deep
                    }
                  },
                  movedBack: {
                    title: Docs\Deep,
                    tabs: [
                      Source\Deep,
                      Docs\Deep
                    ],
                    active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Docs\Deep
                  },
                  navigatedAway: {
                    title: Docs,
                    tabs: [
                      Deep,
                      Docs
                    ],
                    active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Docs
                  },
                  oneTab: {
                    title: Deep,
                    tabs: [
                      Deep
                    ],
                    active: {TempPath}LodeTests\WindowsTests.FoldersWithTheSameNameAreToldApart\Projects\Source\Deep
                  }
                }
                """);
    }

    // Most recently closed first, each at the folder it was showing.
    [Test]
    public async Task ReopenClosedTabs()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root, fixture.At("Docs"), fixture.At("Source"));
        form.CloseOtherTabs((TabPage) form.Views.First().Parent!);
        var afterClose = Describe(form);

        form.ReopenClosedTab();
        await Pump.Loaded(form.ActiveView!);
        var reopenedOnce = Describe(form);
        form.ReopenClosedTab();
        await Pump.Loaded(form.ActiveView!);

        await Verify(
                new
                {
                    afterClose,
                    reopenedOnce,
                    reopenedTwice = Describe(form),
                    nothingLeft = !form.CanReopenClosedTab
                })
            .Snapshot(
                """
                {
                  afterClose: {
                    title: Projects,
                    tabs: [
                      Projects
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ReopenClosedTabs\Projects
                  },
                  reopenedOnce: {
                    title: Source,
                    tabs: [
                      Projects,
                      Source
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ReopenClosedTabs\Projects\Source
                  },
                  reopenedTwice: {
                    title: Docs,
                    tabs: [
                      Projects,
                      Source,
                      Docs
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ReopenClosedTabs\Projects\Docs
                  },
                  nothingLeft: true
                }
                """);
    }

    // One whose folder has gone since, with the folder it was in, opens at the nearest folder
    // still there, as a tab does when its folder is deleted, rather than as an empty This PC.
    [Test]
    public async Task ReopeningATabWhoseFolderHasGone()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root, fixture.At("Source", "Deep"));
        form.CloseOtherTabs((TabPage) form.Views.First().Parent!);
        Directory.Delete(fixture.At("Source"), true);

        form.ReopenClosedTab();
        await Pump.Loaded(form.ActiveView!);

        await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(form.ActiveView.Entries.Select(_ => _.Name)).Contains("Docs");
        await Assert.That(form.CanReopenClosedTab).IsFalse();
    }

    // The tabs closed are one list for every window: Ctrl+Shift+T in either brings back the one
    // closed most recently, whichever window it was closed in, into the window it is pressed in.
    [Test]
    public async Task ClosedTabsReopenInAnyWindow()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var first = (QuietForm) await Show(fixture, settings, fixture.Root, fixture.At("Docs"));
        using var second = (QuietForm) await Show(fixture, settings, fixture.Root, fixture.At("Source"));
        first.CloseTab((TabPage) first.Views.Last().Parent!);
        second.CloseTab((TabPage) second.Views.Last().Parent!);

        first.Press(Keys.Control | Keys.Shift | Keys.T);
        await Pump.Loaded(first.ActiveView!);
        second.Press(Keys.Control | Keys.Shift | Keys.T);
        await Pump.Loaded(second.ActiveView!);

        await Assert.That(Titles(first)).IsEquivalentTo(["Projects", "Source"], CollectionOrdering.Matching);
        await Assert.That(Titles(second)).IsEquivalentTo(["Projects", "Docs"], CollectionOrdering.Matching);
        await Assert.That(first.CanReopenClosedTab).IsFalse();
    }

    // Recently closed, in the ⋯ menu and a tab's, lists the tabs closed in any window, the most
    // recent first, each with its folder's icon. One picked opens again in the window whose menu
    // it is, and leaves the list, wherever it was in it.
    [Test]
    public async Task RecentlyClosedListsTheTabsClosedNewestFirst()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var first = await Show(fixture, settings, fixture.Root, fixture.At("Docs"), fixture.At("Archive"));
        using var second = await Show(fixture, settings, fixture.Root, fixture.At("Source"));
        first.CloseTab(PageShowing(first, "Docs"));
        second.CloseTab(PageShowing(second, "Source"));
        first.CloseTab(PageShowing(first, "Archive"));

        var inMenu = RecentlyClosedIn(first);
        List<string> inTabMenu;
        bool withIcons;
        using (var tabMenu = second.TabMenu(second.Tabs.TabPages[0]))
        {
            var submenu = tabMenu.Items.OfType<ToolStripMenuItem>().Single(_ => _.Text == "Recently closed");
            inTabMenu = submenu.DropDownItems.Cast<ToolStripItem>().Select(_ => _.Text!).ToList();
            withIcons = submenu.DropDownItems.Cast<ToolStripItem>().All(_ => _.Image != null);
        }

        first.Commands.Menu()
            .Single(_ => _?.Text == "Recently closed")!
            .Children!
            .Single(_ => _?.Text == "Source")!
            .Action();
        await Pump.Loaded(first.ActiveView!);

        await Assert.That(inMenu).IsEquivalentTo(["Archive", "Source", "Docs"], CollectionOrdering.Matching);
        await Assert.That(inTabMenu).IsEquivalentTo(["Archive", "Source", "Docs"], CollectionOrdering.Matching);
        await Assert.That(withIcons).IsTrue();
        await Assert.That(Titles(first)).IsEquivalentTo(["Projects", "Source"], CollectionOrdering.Matching);
        await Assert.That(RecentlyClosedIn(second)).IsEquivalentTo(["Archive", "Docs"], CollectionOrdering.Matching);
    }

    // A window closed keeps its tabs as closed, in their order, so another window can bring them
    // back, as does one closed by closing its last tab. Not one hidden in the tray, which keeps
    // them, to come back with.
    [Test]
    public async Task ClosingAWindowKeepsItsTabsAsClosed()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var staying = await Show(fixture, settings, fixture.Root);
        var closing = await Show(fixture, settings, fixture.At("Docs"), fixture.At("Source"));
        var lastTabClosing = await Show(fixture, settings, fixture.At("Archive"));

        closing.Close();
        lastTabClosing.CloseTab(lastTabClosing.Tabs.TabPages[0]);
        Application.DoEvents();
        var kept = RecentlyClosedIn(staying);
        MainForm.HideLastWindowOnClose = true;
        try
        {
            staying.Close();
        }
        finally
        {
            MainForm.HideLastWindowOnClose = false;
        }

        await Assert.That(kept).IsEquivalentTo(["Archive", "Source", "Docs"], CollectionOrdering.Matching);
        await Assert.That(lastTabClosing.IsDisposed).IsTrue();
        await Assert.That(staying.Visible).IsFalse();
        await Assert.That(RecentlyClosedIn(staying)).IsEquivalentTo(["Archive", "Source", "Docs"], CollectionOrdering.Matching);
    }

    static TabPage PageShowing(MainForm form, string name) =>
        (TabPage) form.Views.Single(_ => Path.GetFileName(_.CurrentPath) == name).Parent!;

    static List<string> RecentlyClosedIn(MainForm form) =>
        form.Commands.Menu()
            .Single(_ => _?.Text == "Recently closed")!
            .Children!
            .Select(_ => _!.Text)
            .ToList();

    // With closing unused tabs on, a tab not looked at for the hours given closes, the one looked
    // at longest ago first, so Reopen closed tab brings back the other first. The tab the window
    // shows stays however long it has shown, and one opened in the background has the hours from
    // when it opened. Off, as it is unless chosen, nothing closes.
    [Test]
    public async Task TabsNotLookedAtCloseAfterTheHoursGiven()
    {
        using var fixture = Fixture.Create();
        var clock = new Clock(new(2026, 11, 19, 9, 0, 0, TimeSpan.Zero));
        MainForm.Time = clock;
        try
        {
            var settings = new Settings
            {
                UnusedTabHours = 8
            };
            using var form = await Show(fixture, settings, fixture.Root, fixture.At("Docs"), fixture.At("Source"));
            var showing = form.ActiveView!;

            // 10:00, Docs looked at, then back to Source.
            clock.Now = clock.Now.AddHours(1);
            var docs = form.Views.ElementAt(1);
            Pick(docs);
            await Pump.Loaded(docs);
            Pick(showing);

            // 11:00, Archive opened in the background.
            clock.Now = clock.Now.AddHours(1);
            form.AddTab(fixture.At("Archive"), false);

            // 18:30: Projects 9.5 hours unused, Docs 8.5, Archive 7.5.
            clock.Now = clock.Now.AddHours(7.5);
            form.CloseUnusedTabs();
            var off = Describe(form);

            settings.CloseUnusedTabs = true;
            form.CloseUnusedTabs();
            var on = Describe(form);

            form.ReopenClosedTab();
            await Pump.Loaded(form.ActiveView!);
            var reopened = Describe(form);

            // 19:00: Archive 8 hours unused, untouched by the tabs closed and reopened beside it.
            clock.Now = clock.Now.AddHours(0.5);
            form.CloseUnusedTabs();

            await Verify(
                    new
                    {
                        off,
                        on,
                        reopened,
                        archiveToo = Describe(form)
                    })
                .Snapshot(
                    """
                    {
                      off: {
                        title: Source,
                        tabs: [
                          Projects,
                          Docs,
                          Source,
                          Archive
                        ],
                        active: {TempPath}LodeTests\WindowsTests.TabsNotLookedAtCloseAfterTheHoursGiven\Projects\Source
                      },
                      on: {
                        title: Source,
                        tabs: [
                          Source,
                          Archive
                        ],
                        active: {TempPath}LodeTests\WindowsTests.TabsNotLookedAtCloseAfterTheHoursGiven\Projects\Source
                      },
                      reopened: {
                        title: Docs,
                        tabs: [
                          Source,
                          Archive,
                          Docs
                        ],
                        active: {TempPath}LodeTests\WindowsTests.TabsNotLookedAtCloseAfterTheHoursGiven\Projects\Docs
                      },
                      archiveToo: {
                        title: Docs,
                        tabs: [
                          Source,
                          Docs
                        ],
                        active: {TempPath}LodeTests\WindowsTests.TabsNotLookedAtCloseAfterTheHoursGiven\Projects\Docs
                      }
                    }
                    """);
        }
        finally
        {
            MainForm.Time = TimeProvider.System;
        }
    }

    // With Find Results showing, which has no folder, the folder's tab that showed before it
    // stays however long ago it was looked at, as the tree goes to it, rather than every folder's
    // tab closing and leaving Find Results alone in the window. The rest close as they would.
    [Test]
    public async Task TheTabBeforeFindResultsStays()
    {
        using var fixture = Fixture.Create();
        var clock = new Clock(new(2026, 11, 19, 9, 0, 0, TimeSpan.Zero));
        MainForm.Time = clock;
        try
        {
            var settings = new Settings
            {
                CloseUnusedTabs = true,
                UnusedTabHours = 8
            };
            using var form = await Show(fixture, settings, fixture.Root, fixture.At("Docs"), fixture.At("Source"));

            // 10:00, Docs looked at, then Find Results opened over it.
            clock.Now = clock.Now.AddHours(1);
            var docs = form.Views.ElementAt(1);
            Pick(docs);
            await Pump.Loaded(docs);
            form.FindHost.Open();
            form.FindHost.Panel.FindBox.Text = "alpha";
            form.FindHost.Find();
            await form.FindHost.ResultsView!.Searching;

            // 19:00: every folder's tab 9 hours or more unused.
            clock.Now = clock.Now.AddHours(9);
            form.CloseUnusedTabs();
            var closed = Describe(form);

            form.CloseTab((TabPage) form.FindHost.ResultsView!.Parent!);

            await Verify(
                    new
                    {
                        closed,
                        findResultsClosed = Describe(form)
                    })
                .Snapshot(
                    """
                    {
                      closed: {
                        title: Find Results,
                        tabs: [
                          Docs
                        ]
                      },
                      findResultsClosed: {
                        title: Docs,
                        tabs: [
                          Docs
                        ],
                        active: {TempPath}LodeTests\WindowsTests.TheTabBeforeFindResultsStays\Projects\Docs
                      }
                    }
                    """);
        }
        finally
        {
            MainForm.Time = TimeProvider.System;
        }
    }

    // When each tab was last looked at is saved with the tabs, so after a restart, an update's
    // say, each is as unused as it was rather than starting the hours again. The tab that was
    // active stays, however long ago it was looked at, and is saved as looked at until the
    // window closed.
    [Test]
    public async Task RestoredTabsAreAsUnusedAsTheyWere()
    {
        using var fixture = Fixture.Create();
        var clock = new Clock(new(2026, 11, 19, 9, 0, 0, TimeSpan.Zero));
        MainForm.Time = clock;
        try
        {
            var settings = new Settings
            {
                CloseUnusedTabs = true,
                UnusedTabHours = 8,
                Tabs = [fixture.Root, fixture.At("Docs"), fixture.At("Source")],
                TabsLastShown = [clock.Now.AddHours(-9), clock.Now.AddHours(-4), clock.Now.AddHours(-9)],
                ActiveTab = 2
            };
            using var form = await Show(fixture, settings);
            form.CloseUnusedTabs();
            var restored = Describe(form);

            clock.Now = clock.Now.AddHours(1);
            form.Close();

            await Verify(
                    new
                    {
                        restored,
                        saved = settings.Tabs
                            .Select(Path.GetFileName)
                            .Zip(settings.TabsLastShown, (tab, shown) => $"{tab} {shown:HH:mm}")
                    })
                .Snapshot(
                    """
                    {
                      restored: {
                        title: Source,
                        tabs: [
                          Docs,
                          Source
                        ],
                        active: {TempPath}LodeTests\WindowsTests.RestoredTabsAreAsUnusedAsTheyWere\Projects\Source
                      },
                      saved: [
                        Docs 05:00,
                        Source 10:00
                      ]
                    }
                    """);
        }
        finally
        {
            MainForm.Time = TimeProvider.System;
        }
    }

    // Another launch's folders, a GitHub Desktop "Show in Explorer" say: one a tab in any
    // window already shows, however its path is written, selects that tab, and the rest open as
    // tabs in the window used last, each once.
    [Test]
    public async Task LaunchedFoldersOpenAsTabs()
    {
        using var fixture = Fixture.Create();
        using var older = await Show(fixture, fixture.Root, fixture.At("Docs"), fixture.At("Source"));
        using var recent = await Show(fixture, fixture.At("Archive"));
        var paths = MainForm.Openable(
        [
            fixture.At("docs"),
            fixture.At("Source", "Deep"),
            fixture.At("Source", "Deep") + @"\"
        ]);

        var front = WindowContext.OpenInTabs([recent, older], paths);
        await Pump.Loaded(older.ActiveView!);
        await Pump.Loaded(recent.ActiveView!);

        await Verify(
                new
                {
                    front = front == recent ? "recent" : "older",
                    recent = Describe(recent),
                    older = Describe(older)
                })
            .Snapshot(
                """
                {
                  front: recent,
                  recent: {
                    title: Deep,
                    tabs: [
                      Archive,
                      Deep
                    ],
                    active: {TempPath}LodeTests\WindowsTests.LaunchedFoldersOpenAsTabs\Projects\Source\Deep
                  },
                  older: {
                    title: Docs,
                    tabs: [
                      Projects,
                      Docs,
                      Source
                    ],
                    active: {TempPath}LodeTests\WindowsTests.LaunchedFoldersOpenAsTabs\Projects\Docs
                  }
                }
                """);
    }

    // A file opens in the tab already showing its folder, with the file selected, without a
    // second step back to the same folder.
    [Test]
    public async Task ALaunchedFileIsSelectedInTheTabShowingItsFolder()
    {
        using var fixture = Fixture.Create();
        using var older = await Show(fixture, fixture.At("Source"), fixture.Root);
        using var recent = await Show(fixture, fixture.At("Archive"));

        var front = WindowContext.OpenInTabs([recent, older], [fixture.At("Source", "main.aleph")]);
        await Pump.Loaded(older.ActiveView!);

        await Verify(
                new
                {
                    front = front == recent ? "recent" : "older",
                    recent = Describe(recent),
                    older = Describe(older),
                    selected = older.ActiveView!.SelectedEntries().Select(_ => _.Name).ToList(),
                    canGoBack = older.ActiveView.CanGoBack
                })
            .Snapshot(
                """
                {
                  front: older,
                  recent: {
                    title: Archive,
                    tabs: [
                      Archive
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ALaunchedFileIsSelectedInTheTabShowingItsFolder\Projects\Archive
                  },
                  older: {
                    title: Source,
                    tabs: [
                      Source,
                      Projects
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ALaunchedFileIsSelectedInTheTabShowingItsFolder\Projects\Source
                  },
                  selected: [
                    main.aleph
                  ],
                  canGoBack: false
                }
                """);
    }

    // Only the tab showing reads its folder. The rest, the tabs a window opens with and those
    // opened in the background alike, have their names but read nothing until they are picked.
    [Test]
    public async Task BackgroundTabsReadTheirFoldersWhenPicked()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Source"), fixture.Root);
        var restored = form.Views.First();
        var opened = form.AddTab(fixture.At("Docs"), false);
        var titles = form.Views.Select(_ => ((TabPage) _.Parent!).Text).ToList();
        var readInBackground = restored.Entries.Count + opened.Entries.Count;

        Pick(restored);
        await Pump.Until(() => restored.Entries.Count > 0);
        Pick(opened);
        await Pump.Until(() => opened.Entries.Count > 0);

        await Assert.That(titles).IsEquivalentTo(["Source", "Projects", "Docs"]);
        await Assert.That(readInBackground).IsEqualTo(0);
        await Assert.That(restored.Entries.Select(_ => _.Name)).Contains("main.aleph");
        await Assert.That(opened.Entries.Select(_ => _.Name)).Contains("guide.aleph");
    }

    static void Pick(FolderView view)
    {
        var page = (TabPage) view.Parent!;
        ((TabControl) page.Parent!).SelectedTab = page;
    }

    // In the tray, the tabs nobody was looking at let go of their folders. The one that was
    // showing keeps its rows. A tab let go is read again when it is picked, with what was
    // selected in it selected again.
    [Test]
    public async Task TabsNobodyWasLookingAtAreLetGoInTheTray()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Source"), fixture.Root);
        var showing = form.ActiveView!;
        var other = form.Views.First();
        Pick(other);
        other.Reveal(fixture.At("Source", "main.aleph"));
        await Pump.Loaded(other);
        Pick(showing);
        await Pump.Loaded(showing);

        form.Hide();
        form.ReleaseMemory();
        var otherHeld = other.Entries.Count;
        var showingHeld = showing.Entries.Count;

        form.Show();
        var showingBack = showing.Entries.Count;
        Pick(other);
        await Pump.Until(() => other.Entries.Count > 0);

        await Assert.That(otherHeld).IsEqualTo(0);
        await Assert.That(showingHeld).IsGreaterThan(0);
        await Assert.That(showingBack).IsEqualTo(showingHeld);
        await Assert.That(other.CurrentPath).IsEqualTo(fixture.At("Source"));
        await Assert.That(other.SelectedEntries().Select(_ => _.Name)).IsEquivalentTo(["main.aleph"]);
    }

    // Windows tells each window of Lode going behind another app's and coming back, which the
    // running app passes on to its collection in the background.
    [Test]
    public async Task TellsOfLodeGoingBehindAndComingBack()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var told = new List<bool>();
        var tell = told.Add;
        const int activateApp = 0x001C;

        MainForm.AppActivated += tell;
        try
        {
            NativeMethods.SendMessage(form.Handle, activateApp, 0, 0);
            NativeMethods.SendMessage(form.Handle, activateApp, 1, 0);
        }
        finally
        {
            MainForm.AppActivated -= tell;
        }

        await Assert.That(told).IsEquivalentTo([false, true], CollectionOrdering.Matching);
    }

    // Hidden, as closing the last window to the tray hides it, a window leaves changes on disk
    // unread until it is shown again.
    [Test]
    public async Task LeavesChangesUnreadWhileHidden()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var view = form.ActiveView!;

        form.Hide();
        await File.WriteAllBytesAsync(fixture.At("arrived.aleph"), new byte[3_000]);

        // Several times as long as a change takes to be read by a window that is showing.
        await Pump.For(TimeSpan.FromSeconds(2));
        var readWhileHidden = view.Entries.Any(_ => _.Name == "arrived.aleph");

        form.Show();
        await Pump.Until(() => view.Entries.Any(_ => _.Name == "arrived.aleph"));

        await Assert.That(readWhileHidden).IsFalse();
    }

    // Which of the actions bar's buttons work with nothing selected, then with a file.
    [Test]
    public async Task ActionsBar()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var nothingSelected = form.ActionsBar.Describe().ToList();
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();

        await Verify(
                new
                {
                    nothingSelected,
                    fileSelected = form.ActionsBar.Describe().ToList()
                })
            .Snapshot(
                """
                {
                  nothingSelected: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut (disabled),
                    Copy (disabled),
                    Paste,
                    Rename (disabled),
                    Delete (disabled),
                    ----,
                    Edit (disabled),
                    Open with (disabled),
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Compress to ZIP file (disabled),
                    Copy as path,
                    Properties,
                    ----,
                    Git (disabled),
                    ----,
                    See more
                  ],
                  fileSelected: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut,
                    Copy,
                    Paste,
                    Rename,
                    Delete,
                    ----,
                    Edit (disabled),
                    Open with,
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git (disabled),
                    ----,
                    See more
                  ]
                }
                """);
    }

    // A button showing only its icon has its name as a tooltip, with its keys. A drop-down shows
    // its name beside its icon, so has no tooltip, rather than its name again.
    [Test]
    public async Task OnlyButtonsWithoutTheirNameShownHaveATooltip()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);

        await Verify(
                new[]
                    {
                        "New",
                        "Open with",
                        "AI",
                        "Git",
                        "Copy",
                        "Terminal",
                        "See more"
                    }
                    .Select(_ => $"{_}: {form.ActionsBar.Item(_).ToolTipText ?? "none"}"))
            .Snapshot(
                """
                [
                  New: none,
                  Open with: none,
                  AI: none,
                  Git: none,
                  Copy: Copy (Ctrl+C),
                  Terminal: Terminal,
                  See more: See more
                ]
                """);
    }

    // With text shown beside the buttons' icons, only those with keys have a tooltip, for the
    // keys. It shows as soon as the bar is told of the change, and goes again with it.
    [Test]
    public async Task ButtonsShowTheirNamesWhenOptionsAsks()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root);

        List<string> Buttons() =>
        [
            .. new[]
                {
                    "New",
                    "Copy",
                    "Terminal",
                    "Properties",
                    "See more"
                }
                .Select(_ => form.ActionsBar.Item(_))
                .Select(_ => $"{_.Text}: {_.DisplayStyle}, tooltip {_.ToolTipText ?? "none"}")
        ];

        var before = Buttons();
        var width = form.ActionsBar.Item("Copy").Width;

        settings.ShowButtonText = true;
        form.ApplySettings(SettingsChange.Actions);
        var shown = Buttons();
        var wider = form.ActionsBar.Item("Copy").Width;
        // Wider buttons that no longer fit are under See more, as in a narrower window.
        var fit = form.ActionsBar.Describe().ToList();
        var seeMore = form.ActionsBar.OverflowCommands(Point.Empty).Select(_ => _?.Text).ToList();
        settings.ShowButtonText = false;
        form.ApplySettings(SettingsChange.Actions);

        await Assert.That(wider).IsGreaterThan(width);
        await Assert.That(fit).DoesNotContain("Properties");
        await Assert.That(seeMore).Contains("Properties");
        await Assert.That(Buttons()).IsEquivalentTo(before);
        await Verify(shown)
            .Snapshot(
                """
                [
                  New: ImageAndText, tooltip none,
                  Copy: ImageAndText, tooltip Copy (Ctrl+C),
                  Terminal: ImageAndText, tooltip none,
                  Properties: ImageAndText, tooltip Properties (Alt+Enter),
                  See more: Image, tooltip See more
                ]
                """);
    }

    // See more, filled again each time it opens, lets go of what it held before, rather than only
    // taking it out, which left each submenu's window behind, as many again each time.
    [Test]
    public async Task SeeMoreLetsGoOfWhatItHeldBefore()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var seeMore = (ToolStripDropDownButton) form.ActionsBar.Item("See more");

        seeMore.ShowDropDown();
        var submenus = seeMore.DropDownItems
            .OfType<ToolStripMenuItem>()
            .Where(_ => _.HasDropDown)
            .Select(_ => _.DropDown)
            .ToList();
        seeMore.HideDropDown();
        seeMore.ShowDropDown();
        seeMore.HideDropDown();

        await Assert.That(submenus).IsNotEmpty();
        await Assert.That(submenus.All(_ => _.IsDisposed)).IsTrue();
    }

    // A git button's text is what it is called under Git, without the prefix, or the ellipsis a
    // menu has. Its whole name is its tooltip and its accessible name, as it is with only its icon.
    [Test]
    public async Task GitButtonsTextLeavesOutGit()
    {
        using var window = new Form();
        var settings = new Settings();
        foreach (var id in LodeActions.GitIds)
        {
            settings.SetButtonPlacement(id, button: true, nested: false);
        }

        var bar = new ActionsBar(window, settings, () => null, () => null, _ =>
        {
        }, _ =>
        {
        });
        window.Controls.Add(bar.Strip);
        var whole = bar.Item("Git push").ToolTipText;
        settings.ShowButtonText = true;
        bar.Rebuild();

        await Assert.That(whole).IsEqualTo("Git push");
        await Verify(
                bar.Strip.Items
                    .OfType<ToolStripButton>()
                    .Where(_ => _.AccessibleName != null)
                    .Select(_ => $"{_.Text}: tooltip {_.ToolTipText}, accessible name {_.AccessibleName}"))
            .Snapshot(
                """
                [
                  Fetch: tooltip Git fetch, accessible name Git fetch,
                  Pull: tooltip Git pull, accessible name Git pull,
                  Sync fork: tooltip Git sync fork, accessible name Git sync fork,
                  Switch branch: tooltip Git switch branch, accessible name Git switch branch,
                  Switch to default branch: tooltip Git switch to default branch, accessible name Git switch to default branch,
                  Update from default branch: tooltip Git update from default branch, accessible name Git update from default branch,
                  Merge into current branch: tooltip Git merge into current branch, accessible name Git merge into current branch,
                  Merge current branch into: tooltip Git merge current branch into, accessible name Git merge current branch into,
                  Squash and merge into current branch: tooltip Git squash and merge into current branch, accessible name Git squash and merge into current branch,
                  Rebase current branch: tooltip Git rebase current branch, accessible name Git rebase current branch,
                  Clean up branches: tooltip Git clean up branches, accessible name Git clean up branches,
                  Push: tooltip Git push, accessible name Git push,
                  Tag: tooltip Git tag, accessible name Git tag,
                  Discard: tooltip Git discard, accessible name Git discard,
                  Purge: tooltip Git purge, accessible name Git purge
                ]
                """);
    }

    // On a display above 100% the form scales its controls after building them. The boxes in
    // the address bar and filter frames must still sit centred inside them, not pushed down and
    // over the right border.
    [Test]
    public async Task BoxesStayInsideTheirFramesWhenScaled()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        form.Scale(new SizeF(1.25f, 1.25f));
        var address = (TextBox) form.Controls.Find("address", true)[0];
        ((Breadcrumb) address.Parent!).BeginEdit();
        Application.DoEvents();

        await Verify(
                new
                {
                    filter = Placement((TextBox) form.Controls.Find("filter", true)[0]),
                    address = Placement(address)
                })
            .Snapshot(
                """
                {
                  filter: {
                    insideFrame: true,
                    gapAbove: 3,
                    gapBelow: 4
                  },
                  address: {
                    insideFrame: true,
                    gapAbove: 3,
                    gapBelow: 4
                  }
                }
                """);
    }

    static object Placement(TextBox box)
    {
        var frame = box.Parent!.ClientSize;
        return new
        {
            insideFrame = box.Left >= 0 && box.Right <= frame.Width,
            gapAbove = box.Top,
            gapBelow = frame.Height - box.Bottom
        };
    }

    // Exclude from package updates as a button of its own stays pressed while the repository open
    // is excluded, as its entry in the right-click menu is ticked, from its being clicked on.
    [Test]
    public async Task TheBarsExcludeButtonStaysPressed()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At(@"Docs\.git"));
        var settings = new Settings
        {
            CodeDirectory = fixture.Root
        };
        settings.SetButtonPlacement("excludeFromPackageUpdates", button: true, nested: false);
        using var form = await Show(fixture, settings, fixture.At("Docs"));
        form.ActionsBar.Update();
        var button = (ToolStripButton) form.ActionsBar.Item("Exclude from package updates");
        var before = button.Checked;

        form.ActionsBar.Run("excludeFromPackageUpdates");
        form.ActionsBar.Update();
        var excluded = button.Checked;
        form.ActionsBar.Run("excludeFromPackageUpdates");
        form.ActionsBar.Update();

        await Assert.That(before).IsFalse();
        await Assert.That(excluded).IsTrue();
        await Assert.That(button.Checked).IsFalse();
        await Assert.That(settings.PackageUpdateExclusions).IsEmpty();
    }

    // The bar shows the buttons Options asks for, in the catalog's order, and each does what its
    // right-click menu entry would.
    [Test]
    public async Task ActionsBarFollowsOptions()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        settings.SetPlacement("openInNewTab", button: true, menu: true);
        settings.SetPlacement("cut", button: false, menu: true);
        // Room for the two buttons added, so neither goes under See more.
        settings.SetPlacement("openWith", button: false, menu: true);
        settings.SetPlacement(LodeActions.More, button: true, menu: true);
        using var form = await Show(fixture, settings, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("Docs"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();
        var buttons = form.ActionsBar.Describe().ToList();

        form.ActionsBar.Run("openInNewTab");
        await Pump.Loaded(form.Views.Last());

        await Verify(
                new
                {
                    buttons,
                    tabs = form.Views.Select(_ => ((TabPage) _.Parent!).Text).ToList()
                })
            .Snapshot(
                """
                {
                  buttons: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Copy,
                    Paste,
                    Rename,
                    Delete,
                    ----,
                    Open in new tab,
                    Edit (disabled),
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git (disabled),
                    ----,
                    Windows Explorer menu,
                    ----,
                    See more
                  ],
                  tabs: [
                    Projects,
                    Docs
                  ]
                }
                """);
    }

    // Buttons nested under a parent share its drop-down, which stands where the first of them
    // would have, after the parent's that aren't nested, and lists them as See more would: here
    // Copy as path joins Cut and Copy under Clipboard, and Paste, left out, is before it.
    [Test]
    public async Task NestedButtonsShareTheirParentsDropDown()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        foreach (var id in new[]
                 {
                     "cut",
                     "copy",
                     "copyAsPath"
                 })
        {
            settings.SetPlacement(id, button: true, menu: true, buttonNested: true);
        }

        using var form = await Show(fixture, settings, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("Docs"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();

        await Verify(
                new
                {
                    buttons = form.ActionsBar.Describe().ToList(),
                    clipboard = form.ActionsBar.ParentEntries("Clipboard").Select(DescribeCommand).ToList()
                })
            .Snapshot(
                """
                {
                  buttons: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Paste,
                    Clipboard,
                    Rename,
                    Delete,
                    ----,
                    Edit (disabled),
                    Open with (disabled),
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Compress to ZIP file,
                    Properties,
                    ----,
                    Git (disabled),
                    ----,
                    See more
                  ],
                  clipboard: [
                    Cut,
                    Copy,
                    Copy as path
                  ]
                }
                """);
    }

    // The git actions, nested on the bar, share one Git drop-down, which calls them what the
    // Git submenu does: Pull rather than Git pull.
    [Test]
    public async Task NestedGitButtonsAreNamedAsInTheGitSubmenu()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            CodeDirectory = fixture.Root
        };
        foreach (var id in LodeActions.GitIds)
        {
            settings.SetPlacement(id, button: true, menu: true, buttonNested: true);
        }

        using var form = await Show(fixture, settings, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("Docs"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();

        await Verify(
                new
                {
                    buttons = form.ActionsBar.Describe().ToList(),
                    git = form.ActionsBar.ParentEntries("Git").Select(DescribeCommand).ToList()
                })
            .Snapshot(
                """
                {
                  buttons: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut,
                    Copy,
                    Paste,
                    Rename,
                    Delete,
                    ----,
                    Edit (disabled),
                    Open with (disabled),
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git,
                    ----,
                    See more
                  ],
                  git: [
                    Fetch,
                    Pull,
                    Sync fork,
                    Switch branch…,
                    Switch to default branch,
                    Update from default branch,
                    Merge into current branch… (disabled),
                    Merge current branch into…,
                    Squash and merge into current branch… (disabled),
                    Rebase current branch… (disabled),
                    Clean up branches…,
                    Push…,
                    Tag… (disabled),
                    Discard…,
                    Purge…
                  ]
                }
                """);
    }

    // Right-clicking an action's button opens its options, saying where it is now: OK with
    // Nested ticked nests it under its parent, in a drop-down where it was, which takes in the
    // next nested, and with Show unticked hides it, under See more. Where it is in the
    // right-click menu stays as it was, unless changed there too, and Cancel changes nothing.
    // Compress, File's too and in a later group, is before the drop-down.
    [Test]
    public async Task RightClickingAButtonOpensItsOptions()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();
        using var dialogs = new OptionsDialogs();

        await RightClickButton(form, "Rename", dialogs, _ => _.Tick("buttonNested").Checked = true);
        await RightClickButton(form, "Delete", dialogs, _ => _.Tick("buttonNested").Checked = true);
        await RightClickButton(
            form,
            "Copy",
            dialogs,
            _ =>
            {
                _.Tick("button").Checked = false;
                _.Tick("menuNested").Checked = true;
            });
        await RightClickButton(form, "Properties", dialogs, _ => _.Tick("button").Checked = false, DialogResult.Cancel);

        await Verify(
                new
                {
                    opened = dialogs.Opened,
                    buttons = form.ActionsBar.Describe().ToList(),
                    file = form.ActionsBar.ParentEntries("File").Select(DescribeCommand).ToList(),
                    copyUnderSeeMore = form.ActionsBar.OverflowCommands(Point.Empty).Any(_ => _?.Text == "Copy"),
                    copyInMenu = settings.ShowsInMenu("copy"),
                    copyNestedInMenu = settings.NestsInMenu("copy"),
                    renameNestedInMenu = settings.NestsInMenu("rename"),
                    propertiesButton = settings.ShowsAsButton("properties")
                })
            .Snapshot(
                """
                {
                  opened: [
                    {
                      Title: Rename,
                      Said: [
                        Button options,
                        [x] Show,
                        [ ] Nested under File,
                        Menu options,
                        [x] Show,
                        [ ] Nested under File
                      ]
                    },
                    {
                      Title: Delete,
                      Said: [
                        Button options,
                        [x] Show,
                        [ ] Nested under File,
                        Menu options,
                        [x] Show,
                        [ ] Nested under File
                      ]
                    },
                    {
                      Title: Copy,
                      Said: [
                        Button options,
                        [x] Show,
                        [ ] Nested under Clipboard,
                        Menu options,
                        [x] Show,
                        [ ] Nested under Clipboard
                      ]
                    },
                    {
                      Title: Properties,
                      Said: [
                        Button options,
                        [x] Show,
                        Menu options,
                        [x] Show
                      ]
                    }
                  ],
                  buttons: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut,
                    Paste,
                    Compress to ZIP file,
                    File,
                    ----,
                    Edit (disabled),
                    Open with,
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Copy as path,
                    Properties,
                    ----,
                    Git (disabled),
                    ----,
                    See more
                  ],
                  file: [
                    Rename,
                    Delete
                  ],
                  copyUnderSeeMore: true,
                  copyInMenu: true,
                  copyNestedInMenu: true,
                  renameNestedInMenu: false,
                  propertiesButton: true
                }
                """);
    }

    // Right-clicks the button <paramref name="text"/> on the bar, as the user does, and answers
    // the options it opens: ticked by <paramref name="tick"/>, then closed with
    // <paramref name="result"/>.
    static Task RightClickButton(MainForm form, string text, OptionsDialogs dialogs, Action<ActionOptionsForm> tick, DialogResult result = DialogResult.OK)
    {
        var opened = dialogs.Opened.Count;
        dialogs.Answer = dialog =>
        {
            tick(dialog);
            return result;
        };
        RightClick(form.ActionsBar.Strip, form.ActionsBar.Item(text));
        return Pump.Until(() => dialogs.Opened.Count > opened);
    }

    // The options dialogs right-clicking actions opens, each as it said when it opened, answered
    // by <see cref="Answer"/>. What answered them before is put back as it is disposed.
    sealed class OptionsDialogs : IDisposable
    {
        Func<ActionOptionsForm, IWin32Window?, DialogResult> showing = ActionOptionsForm.Showing;

        public List<OpenedDialog> Opened { get; } = [];

        public Func<ActionOptionsForm, DialogResult> Answer { get; set; } = _ => DialogResult.Cancel;

        public OptionsDialogs() =>
            ActionOptionsForm.Showing = (form, _) =>
            {
                Opened.Add(new(form.Text, form.Describe().ToList()));
                return Answer(form);
            };

        public void Dispose() =>
            ActionOptionsForm.Showing = showing;
    }

    public record OpenedDialog(string Title, List<string> Said);

    // Right-clicking a parent's drop-down un-nests one of what is in it, a button of its own
    // before the drop-down, or hides the drop-down, the rest going under See more, still nested
    // there for when they are buttons again.
    [Test]
    public async Task RightClickingADropDownUnnestsOneOrHidesIt()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        // Room for the button un-nested, so it doesn't go under See more.
        settings.SetPlacement("openWith", button: false, menu: true);
        using var form = await Show(fixture, settings, fixture.Root);
        var gitMenu = form.ActionsBar.MenuCommands("Git");

        Choose(gitMenu.Single(_ => _?.Text == "Un-nest one")!.Children!, "Git pull");
        var unnested = form.ActionsBar.Describe().ToList();
        Choose(form.ActionsBar.MenuCommands("Git"), "Hide button");

        await Verify(
                new
                {
                    gitMenu = gitMenu.Select(DescribeCommand).ToList(),
                    unnestOne = gitMenu.Single(_ => _?.Text == "Un-nest one")!.Children!.Select(DescribeCommand).ToList(),
                    unnested = unnested.SkipWhile(_ => _ != "Properties").ToList(),
                    hidden = form.ActionsBar.Describe().SkipWhile(_ => _ != "Properties").ToList(),
                    fetch = new
                    {
                        button = settings.ShowsAsButton("gitFetch"),
                        nested = settings.NestsButton("gitFetch"),
                        nestedInMenu = settings.NestsInMenu("gitFetch")
                    },
                    pull = new
                    {
                        button = settings.ShowsAsButton("gitPull"),
                        nested = settings.NestsButton("gitPull"),
                        nestedInMenu = settings.NestsInMenu("gitPull")
                    }
                })
            .Snapshot(
                """
                {
                  gitMenu: [
                    Hide button,
                    Un-nest all,
                    Un-nest one,
                    ----,
                    Customize buttons…
                  ],
                  unnestOne: [
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge into current branch,
                    Git merge current branch into,
                    Git squash and merge into current branch,
                    Git rebase current branch,
                    Git clean up branches,
                    Git push,
                    Git tag,
                    Git discard,
                    Git purge
                  ],
                  unnested: [
                    Properties,
                    ----,
                    Git pull (disabled),
                    Git (disabled),
                    ----,
                    See more
                  ],
                  hidden: [
                    Properties,
                    ----,
                    Git pull (disabled),
                    ----,
                    See more
                  ],
                  fetch: {
                    button: false,
                    nested: true,
                    nestedInMenu: true
                  },
                  pull: {
                    button: true,
                    nested: false,
                    nestedInMenu: true
                  }
                }
                """);
    }

    // Of a parent's actions, those that aren't nested are before its drop-down, in their order,
    // wherever those that are come among them: the first, the last, or some in the middle. With
    // none nested there is no drop-down, and each is where it was.
    [Test]
    [Arguments("gitPull gitPush gitTag", "Git pull, Git push, Git tag, Git")]
    [Arguments("gitFetch gitPull", "Git fetch, Git pull, Git")]
    [Arguments("gitDiscard gitPurge", "Git discard, Git purge, Git")]
    [Arguments("gitFetch gitMerge gitPurge", "Git fetch, Git merge into current branch, Git purge, Git")]
    [Arguments("", "Git")]
    public async Task ButtonsNotNestedAreBeforeTheirParentsDropDown(string unnested, string expected)
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        foreach (var id in unnested.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            settings.SetButtonPlacement(id, true, false);
        }

        using var form = await Show(fixture, settings, fixture.Root);
        Widen(form, 2400);

        var bar = form.ActionsBar
            .Describe()
            .Select(_ => _.Replace(" (disabled)", ""))
            .SkipWhile(_ => _ != "Properties")
            .Skip(2)
            .TakeWhile(_ => _ != "----");
        await Assert.That(string.Join(", ", bar)).IsEqualTo(expected);
    }

    // Those of a later group come out of it, to be before the drop-down, and a group left with
    // none has no separator of its own: Clipboard, of the second group, with Copy as path of the
    // fourth, and nothing else there.
    [Test]
    public async Task ButtonsOfALaterGroupAreBeforeTheirParentsDropDown()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        settings.SetButtonPlacement("cut", true, true);
        settings.SetButtonPlacement("compress", false, false);
        settings.SetButtonPlacement("properties", false, false);

        using var form = await Show(fixture, settings, fixture.Root);
        Widen(form, 2400);

        await Verify(form.ActionsBar.Describe())
            .Snapshot(
                """
                [
                  New,
                  ----,
                  Undo (disabled),
                  Redo (disabled),
                  Copy (disabled),
                  Paste,
                  Copy as path,
                  Clipboard (disabled),
                  Rename (disabled),
                  Delete (disabled),
                  ----,
                  Edit (disabled),
                  Open with (disabled),
                  Terminal,
                  Terminal (admin),
                  AI,
                  ----,
                  Git (disabled),
                  ----,
                  See more
                ]
                """);
    }

    // Un-nest all puts each of a drop-down's actions back as a button of its own, where it was.
    [Test]
    public async Task RightClickingADropDownUnnestsAll()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        foreach (var id in new[]
                 {
                     "cut",
                     "copy"
                 })
        {
            settings.SetPlacement(id, button: true, menu: true, buttonNested: true);
        }

        using var form = await Show(fixture, settings, fixture.Root);
        var nested = form.ActionsBar.Describe().ToList();

        Choose(form.ActionsBar.MenuCommands("Clipboard"), "Un-nest all");

        await Verify(
                new
                {
                    nested = nested.Take(7).ToList(),
                    unnested = form.ActionsBar.Describe().Take(7).ToList()
                })
            .Snapshot(
                """
                {
                  nested: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Paste,
                    Copy as path,
                    Clipboard (disabled)
                  ],
                  unnested: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut (disabled),
                    Copy (disabled),
                    Paste
                  ]
                }
                """);
    }

    // Right-clicking an action in its parent's drop-down closes it and opens the action's
    // options, rather than running the action: un-nested, a button of its own before the
    // drop-down, or hidden, under See more, still nested there for when it is a button again.
    // With Fetch hidden, the drop-down stands where Sync fork does, after Pull. Outside the code
    // folder none of them applies, greyed out, which can still be right-clicked, and greyed out
    // they are still called what the Git submenu calls them.
    [Test]
    public async Task RightClickingANestedActionOpensItsOptions()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        // Room for the button un-nested, so it doesn't go under See more.
        settings.SetPlacement("openWith", button: false, menu: true);
        using var form = await Show(fixture, settings, fixture.Root);
        using var dialogs = new OptionsDialogs();

        var pullOpen = await RightClickInDropDown(form, "Git", "Pull", dialogs, _ => _.Tick("buttonNested").Checked = false);
        var fetchOpen = await RightClickInDropDown(form, "Git", "Fetch", dialogs, _ => _.Tick("button").Checked = false);

        await Verify(
                new
                {
                    opened = dialogs.Opened,
                    dropDownOpen = new[]
                    {
                        pullOpen,
                        fetchOpen
                    },
                    buttons = form.ActionsBar.Describe().SkipWhile(_ => _ != "Properties").ToList(),
                    git = form.ActionsBar.ParentEntries("Git").Select(_ => _!.Text).ToList(),
                    fetch = new
                    {
                        button = settings.ShowsAsButton("gitFetch"),
                        nested = settings.NestsButton("gitFetch"),
                        nestedInMenu = settings.NestsInMenu("gitFetch")
                    }
                })
            .Snapshot(
                """
                {
                  opened: [
                    {
                      Title: Git pull,
                      Said: [
                        Button options,
                        [x] Show,
                        [x] Nested under Git,
                        Menu options,
                        [x] Show,
                        [x] Nested under Git
                      ]
                    },
                    {
                      Title: Git fetch,
                      Said: [
                        Button options,
                        [x] Show,
                        [x] Nested under Git,
                        Menu options,
                        [x] Show,
                        [x] Nested under Git
                      ]
                    }
                  ],
                  dropDownOpen: [
                    false,
                    false
                  ],
                  buttons: [
                    Properties,
                    ----,
                    Git pull (disabled),
                    Git (disabled),
                    ----,
                    See more
                  ],
                  git: [
                    Sync fork,
                    Switch branch…,
                    Switch to default branch,
                    Update from default branch,
                    Merge into current branch…,
                    Merge current branch into…,
                    Squash and merge into current branch…,
                    Rebase current branch…,
                    Clean up branches…,
                    Push…,
                    Tag…,
                    Discard…,
                    Purge…
                  ],
                  fetch: {
                    button: false,
                    nested: true,
                    nestedInMenu: true
                  }
                }
                """);
    }

    // An action in See more, Sort by, never a button, right-clicked, opens its options there too,
    // and OK with Show ticked makes it a button.
    [Test]
    public async Task RightClickingAnActionInSeeMoreOpensItsOptions()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root);
        using var dialogs = new OptionsDialogs();

        var open = await RightClickInDropDown(form, "See more", "Sort by", dialogs, _ => _.Tick("button").Checked = true);

        await Assert.That(dialogs.Opened.Single().Title).IsEqualTo("Sort by");
        await Assert.That(open).IsFalse();
        await Assert.That(settings.ShowsAsButton("sortBy")).IsTrue();
        await Assert.That(form.ActionsBar.Describe()).Contains("Sort by");
    }

    // Right-clicks the entry <paramref name="entry"/> in the bar's drop-down
    // <paramref name="dropDown"/>, opened for it, as the user does, then ticks the options that
    // opens with <paramref name="tick"/> and presses OK. Whether the drop-down was still open as
    // they opened.
    static async Task<bool> RightClickInDropDown(MainForm form, string dropDown, string entry, OptionsDialogs dialogs, Action<ActionOptionsForm> tick)
    {
        var button = (ToolStripDropDownItem) form.ActionsBar.Item(dropDown);
        button.ShowDropDown();
        Application.DoEvents();
        var item = button.DropDownItems.Cast<ToolStripItem>().Single(_ => _.Text == entry);
        var opened = dialogs.Opened.Count;
        var stillOpen = true;
        dialogs.Answer = dialog =>
        {
            stillOpen = button.DropDown.Visible;
            tick(dialog);
            return DialogResult.OK;
        };
        RightClick(button.DropDown, item);
        await Pump.Until(() => dialogs.Opened.Count > opened);
        return stillOpen;
    }

    // Right-clicks the item, returning where, in the strip.
    static Point RightClick(ToolStrip strip, ToolStripItem item)
    {
        const int rightButtonDown = 0x0204;
        const int rightButtonUp = 0x0205;
        var point = new Point(item.Bounds.Left + 10, item.Bounds.Top + 5);
        var packed = (point.Y << 16) | (point.X & 0xFFFF);
        NativeMethods.SendMessage(strip.Handle, rightButtonDown, 2, packed);
        NativeMethods.SendMessage(strip.Handle, rightButtonUp, 0, packed);
        return point;
    }

    // Right-clicking anywhere on the bar but a button, See more say, offers only the Button
    // actions page of Options.
    [Test]
    public async Task RightClickingSeeMore()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);

        await Assert.That(form.ActionsBar.MenuCommands("See more").Select(DescribeCommand)).IsEquivalentTo(["Customize buttons…"]);
    }

    static void Choose(IEnumerable<QuickMenu.Command?> commands, string text) =>
        commands.Single(_ => _?.Text == text)!.Action();

    // See more, at the end of the bar, lists the actions that are not buttons, greyed where
    // they do not apply: here, to a file.
    [Test]
    public async Task SeeMoreListsTheOtherActions()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);

        await Verify(form.ActionsBar.OverflowCommands(Point.Empty).Select(DescribeCommand))
            .Snapshot(
                """
                [
                  Customize buttons…,
                  ----,
                  Sort by,
                  ----,
                  Open,
                  Open in new tab (disabled),
                  Open file location (disabled),
                  Run (disabled),
                  ----,
                  Pin to Quick access (disabled),
                  Create shortcut,
                  Extract All (disabled),
                  Extract here (disabled),
                  Extract to… (disabled),
                  ----,
                  Update NuGets (disabled),
                  Update NuGets and build (disabled),
                  Preview NuGet updates (disabled),
                  Update npm packages (disabled),
                  Update npm packages and build (disabled),
                  Exclude from package updates (disabled),
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // An action Options nests under its parent is in that parent's submenu under See more, by what
    // it is called there, where its first member would have been, shown as a button or not.
    [Test]
    public async Task SeeMoreNestsActionsUnderTheirParent()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings();
        settings.SetButtonPlacement("openInNewTab", false, true);
        settings.SetButtonPlacement("run", false, true);
        settings.SetButtonPlacement("pin", false, true);
        using var form = await Show(fixture, settings, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);

        await Verify(form.ActionsBar.OverflowCommands(Point.Empty).Select(Describe))
            .Snapshot(
                """
                [
                  Customize buttons…,
                  ----,
                  Sort by: Name, Date modified, Age, Type, Size, ----, Ascending, Descending,
                  ----,
                  Open,
                  Open (disabled): Open in new tab (disabled), Run (disabled),
                  Open file location (disabled),
                  ----,
                  File (disabled): Pin to Quick access (disabled),
                  Create shortcut,
                  Extract All (disabled),
                  Extract here (disabled),
                  Extract to… (disabled),
                  ----,
                  Update NuGets (disabled),
                  Update NuGets and build (disabled),
                  Preview NuGet updates (disabled),
                  Update npm packages (disabled),
                  Update npm packages and build (disabled),
                  Exclude from package updates (disabled),
                  ----,
                  Windows Explorer menu
                ]
                """);

        // A submenu with what it holds.
        static string Describe(QuickMenu.Command? command)
        {
            if (command?.Children is { } children)
            {
                return $"{DescribeCommand(command)}: {string.Join(", ", children.Select(DescribeCommand))}";
            }

            return DescribeCommand(command);
        }
    }

    // Customize buttons…, first under See more, opens the Button actions page of Options, once the
    // click is over: the bar made again by a change there disposes of See more.
    [Test]
    public async Task CustomizeButtonsOpensOptions()
    {
        using var window = new Form();
        var pages = new List<string>();
        ActionsBar? bar = null;
        bar = new(
            window,
            new(),
            () => null,
            () => null,
            page =>
            {
                pages.Add(page);
                bar!.Rebuild();
            },
            _ =>
            {
            });
        window.Controls.Add(bar.Strip);
        _ = window.Handle;
        _ = bar.Strip.Handle;
        var seeMore = (ToolStripDropDownButton) bar.Item("See more");
        seeMore.ShowDropDown();

        seeMore.DropDownItems[0].PerformClick();
        var duringClick = pages.Count;
        await Pump.Until(() => pages.Count > 0);

        await Assert.That(duringClick).IsEqualTo(0);
        await Assert.That(pages).IsEquivalentTo(["Button actions"]);
    }

    // In a window too narrow for every button, those that don't fit go under See more, from the
    // end of the bar, in their places among the actions that aren't buttons, and come back as
    // the window widens.
    [Test]
    public async Task ButtonsThatDontFitAreUnderSeeMore()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);
        form.ActionsBar.Update();
        var wide = form.ActionsBar.Describe().ToList();
        var width = form.Width;

        form.Width = 700;
        var buttons = form.ActionsBar.Describe().ToList();
        var seeMore = form.ActionsBar.OverflowCommands(Point.Empty).Select(DescribeCommand).ToList();
        Widen(form, width);

        await Assert.That(form.ActionsBar.Describe().ToList()).IsEquivalentTo(wide);
        await Verify(
                new
                {
                    buttons,
                    seeMore
                })
            .Snapshot(
                """
                {
                  buttons: [
                    New,
                    ----,
                    Undo (disabled),
                    Redo (disabled),
                    Cut,
                    Copy,
                    Paste,
                    Rename,
                    Delete,
                    ----,
                    Edit (disabled),
                    Open with,
                    ----,
                    See more
                  ],
                  seeMore: [
                    Customize buttons…,
                    ----,
                    Sort by,
                    ----,
                    Open,
                    Open in new tab (disabled),
                    Open file location (disabled),
                    Run (disabled),
                    Terminal,
                    Terminal (admin),
                    AI,
                    ----,
                    Pin to Quick access (disabled),
                    Create shortcut,
                    Compress to ZIP file,
                    Extract All (disabled),
                    Extract here (disabled),
                    Extract to… (disabled),
                    Copy as path,
                    Properties,
                    ----,
                    Git (disabled),
                    Update NuGets (disabled),
                    Update NuGets and build (disabled),
                    Preview NuGet updates (disabled),
                    Update npm packages (disabled),
                    Update npm packages and build (disabled),
                    Exclude from package updates (disabled),
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    // Once a window is open, WinForms keeps it no wider than the screen, maximum size or not, so
    // on CI's 1024 wide screen setting Width back to what Show opened it at gives one too narrow
    // for every button.
    static void Widen(Form form, int width) =>
        WindowSize.Set(form, width, form.Height);

    // Without the Claude desktop app or a coding agent, neither See more nor the palette offers
    // Open in Claude or Coding agent, even greyed out.
    [Test]
    public async Task NothingForAppsThatAreNotInstalled()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        form.ActiveView!.Reveal(fixture.At("Docs"));
        await Pump.Loaded(form.ActiveView);
        var claude = ClaudeDesktop.IsInstalled;
        var agents = CodingAgents.Installed;
        ClaudeDesktop.IsInstalled = () => false;
        CodingAgents.Installed = () => [];
        try
        {
            List<string> offered =
            [
                .. form.ActionsBar.OverflowCommands(Point.Empty).Select(DescribeCommand),
                .. form.Commands.Palette().Select(_ => _.Name)
            ];

            await Assert.That(offered.Where(_ => _.Contains("Claude") || _.Contains("Coding agent"))).IsEmpty();
        }
        finally
        {
            ClaudeDesktop.IsInstalled = claude;
            CodingAgents.Installed = agents;
        }
    }

    // The palette sorts the list by any column, a hidden one too, with something selected as
    // with nothing, which the right-click menu only offers for.
    [Test]
    public async Task PaletteSorts()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            HiddenColumns = ["Size"]
        };
        using var form = await Show(fixture, settings, fixture.Root);
        var view = form.ActiveView!;
        var nothingSelected = form.Commands.Palette().Where(_ => _.Name.StartsWith("Sort by: ", StringComparison.Ordinal)).Select(_ => _.Name).ToList();
        view.Reveal(fixture.At("Docs"));
        await Pump.Loaded(view);

        form.Commands.Palette().Single(_ => _.Name == "Sort by: Size").Action();

        await Assert.That(nothingSelected).IsEquivalentTo(["Sort by: Name", "Sort by: Date modified", "Sort by: Age", "Sort by: Type", "Sort by: Size", "Sort by: Ascending", "Sort by: Descending"], CollectionOrdering.Matching);
        await Assert.That(view.Sort).IsEqualTo((8, true));
        await Assert.That(view.ColumnTitles).Contains("Size");
    }

    // From the palette, Terminal, Terminal (admin), Open in Claude and Coding agent open in the
    // folder selected, as the right-click menu and the actions bar do, and in the tab's folder
    // with a file selected, which has none of its own.
    [Test]
    public async Task PaletteOpensInTheFolderSelected()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("notes.txt"), "notes");
        using var form = await Show(fixture, fixture.Root);
        var claude = ClaudeDesktop.IsInstalled;
        var agents = CodingAgents.Installed;
        var startTerminal = FileOperations.StartTerminal;
        var startLink = ClaudeDesktop.StartLink;
        var opened = new List<string>();
        ClaudeDesktop.IsInstalled = () => true;
        CodingAgents.Installed = () => [new("Agent", @"C:\Tools\agent.exe")];
        FileOperations.StartTerminal = (tabs, admin) =>
            opened.AddRange(tabs.Select(_ => $"{(admin ? "admin " : "")}terminal {fixture.Relative(_.Directory)} {string.Join(' ', _.Command)}".TrimEnd()));
        ClaudeDesktop.StartLink = opened.Add;
        try
        {
            async Task<List<string>> Run(string selected)
            {
                opened.Clear();
                form.ActiveView!.Reveal(fixture.At(selected));
                await Pump.Loaded(form.ActiveView);
                var commands = form.Commands.Palette();
                foreach (var name in new[]
                         {
                             "Terminal",
                             "Terminal (admin)",
                             "Open in Claude",
                             "Coding agent: Agent"
                         })
                {
                    commands.Single(_ => _.Name == name).Action();
                }

                return opened
                    .Select(_ => _.Replace(Uri.EscapeDataString(fixture.Root), "{Root}"))
                    .ToList();
            }

            var folder = await Run("Docs");
            var file = await Run("notes.txt");

            await Verify(
                    new
                    {
                        folder,
                        file
                    })
                .Snapshot(
                    """
                    {
                      folder: [
                        terminal Projects/Docs,
                        admin terminal Projects/Docs,
                        claude://code/new?folder={Root}%5CDocs,
                        terminal Projects/Docs C:\Tools\agent.exe
                      ],
                      file: [
                        terminal Projects,
                        admin terminal Projects,
                        claude://code/new?folder={Root},
                        terminal Projects C:\Tools\agent.exe
                      ]
                    }
                    """);
        }
        finally
        {
            ClaudeDesktop.IsInstalled = claude;
            CodingAgents.Installed = agents;
            FileOperations.StartTerminal = startTerminal;
            ClaudeDesktop.StartLink = startLink;
        }
    }

    // The ⋯ menu at the right of the address bar: Lode's own commands, none of the actions.
    [Test]
    public async Task WindowMenu()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);

        await Verify(form.Commands.Menu().Select(DescribeCommand))
            .Snapshot(
                """
                [
                  New tab,
                  New window,
                  Reopen closed tab (disabled),
                  Recently closed (disabled),
                  Command palette,
                  Find in files,
                  Clone a repository…,
                  Open NuGet cache,
                  Purge NuGet cache,
                  Open npm cache,
                  Purge npm cache,
                  ----,
                  Large icons,
                  Details,
                  Show hidden items,
                  Show system files,
                  Unpin this folder from Quick access,
                  ----,
                  Options…,
                  About Lode,
                  ----,
                  Exit Lode
                ]
                """);
    }

    // Ctrl+Shift+2 and Ctrl+Shift+6, Explorer's keys for Large icons and Details, switch the
    // list of the tab showing, from anywhere in the window, and the ⋯ menu ticks the view it is
    // in.
    [Test]
    public async Task TheViewKeysSwitchTheList()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var view = form.ActiveView!;
        var before = TickedView(form);

        var largeHandled = form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.D2);
        var large = (view.LargeIcons, TickedView(form));
        var detailsHandled = form.Commands.RunKey(Keys.Control | Keys.Shift | Keys.D6);
        var details = (view.LargeIcons, TickedView(form));

        await Assert.That((largeHandled, detailsHandled)).IsEqualTo((true, true));
        await Assert.That(before).IsEqualTo("Details");
        await Assert.That(large).IsEqualTo((true, "Large icons"));
        await Assert.That(details).IsEqualTo((false, "Details"));

        static string TickedView(MainForm form) =>
            form.Commands.Menu()
                .Single(_ => _ is {Text: "Large icons" or "Details", Checked: true})!
                .Text;
    }

    // Purge NuGet cache, from the ⋯ menu, runs in the Actions panel, as Update NuGets does,
    // naming where restore puts packages. Dotnet is replaced, so this machine's caches are left
    // alone.
    [Test]
    public async Task PurgeNugetCacheFromTheMenu()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var run = NuGetCache.Run;
        var folders = NuGetCache.Folders;
        var find = BuildProcesses.Find;
        var started = new List<string>();
        NuGetCache.Folders = () => [];
        BuildProcesses.Find = () => [];
        NuGetCache.Run = startInfo =>
        {
            started.Add(string.Join(' ', startInfo.ArgumentList));
            return (0, "Local resources cleared.");
        };
        ActionLog.Reset();
        try
        {
            form.Commands.Menu().Single(_ => _?.Text == "Purge NuGet cache")!.Action();
            await Pump.Until(() => ActionLog.Entries is [{State: not ActionLog.State.Running}]);

            var entry = ActionLog.Entries.Single();
            await Assert.That(entry.Title).IsEqualTo("Purge NuGet cache");
            await Assert.That(entry.Where).IsEqualTo(NuGetCache.PackagesFolder());
            await Assert.That(entry.Summary).IsEqualTo("Cleared");
            await Assert.That(started).IsEquivalentTo(["nuget locals all --clear"]);
        }
        finally
        {
            NuGetCache.Run = run;
            NuGetCache.Folders = folders;
            BuildProcesses.Find = find;
            ActionLog.Reset();
        }
    }

    // With MSBuild left running by a build, Purge NuGet cache asks whether to end it first: yes
    // ends it then purges, no purges without ending it, cancel does neither.
    [Test]
    public async Task PurgeNugetCacheOffersToEndMsBuild()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);
        var run = NuGetCache.Run;
        var folders = NuGetCache.Folders;
        var find = BuildProcesses.Find;
        var end = BuildProcesses.End;
        var showing = MessageBoxes.Showing;
        var asked = new List<string>();
        var ended = new List<int>();
        var cleared = 0;
        var answer = DialogResult.Yes;
        var started = DateTime.Now;
        NuGetCache.Folders = () => [];
        NuGetCache.Run = _ =>
        {
            cleared++;
            return (0, "Local resources cleared.");
        };
        BuildProcesses.Find = () =>
        [
            new(1, started, "MSBuild"),
            new(2, started, "MSBuild"),
            new(3, started, "VBCSCompiler")
        ];
        BuildProcesses.End = running => ended.AddRange(running.Select(_ => _.Id));
        MessageBoxes.Showing = (_, text, _, _, _, _) =>
        {
            asked.Add(text);
            return answer;
        };
        ActionLog.Reset();
        try
        {
            Task Purge()
            {
                var before = ActionLog.Entries.Count;
                form.Commands.Menu().Single(_ => _?.Text == "Purge NuGet cache")!.Action();
                if (answer != DialogResult.Cancel)
                {
                    return Pump.Until(() => ActionLog.Entries.Count > before && ActionLog.Entries.All(_ => _.State != ActionLog.State.Running));
                }

                return Task.CompletedTask;
            }

            await Purge();
            await Assert.That(ended).IsEquivalentTo([1, 2, 3]);
            await Assert.That(cleared).IsEqualTo(1);

            answer = DialogResult.No;
            await Purge();
            await Assert.That(ended.Count).IsEqualTo(3);
            await Assert.That(cleared).IsEqualTo(2);

            answer = DialogResult.Cancel;
            await Purge();
            await Assert.That(ended.Count).IsEqualTo(3);
            await Assert.That(cleared).IsEqualTo(2);
            await Assert.That(ActionLog.Entries.Count).IsEqualTo(2);

            await Assert.That(asked[0]).IsEqualTo("Still running from a build: MSBuild (2), VBCSCompiler. They hold the packages they loaded open, which the purge then can't delete.\n\nEnd them first?");
            await Assert.That(asked.Count).IsEqualTo(3);
        }
        finally
        {
            NuGetCache.Run = run;
            NuGetCache.Folders = folders;
            BuildProcesses.Find = find;
            BuildProcesses.End = end;
            MessageBoxes.Showing = showing;
            ActionLog.Reset();
        }
    }

    static string DescribeCommand(QuickMenu.Command? command)
    {
        if (command == null)
        {
            return "----";
        }

        if (command.Enabled)
        {
            return command.Text;
        }

        return $"{command.Text} (disabled)";
    }

    // Right-clicking a tab: Unpin for the fixture's folder, which is pinned, and Pin for Docs,
    // which is not, whichever tab is selected.
    [Test]
    public async Task TabMenu()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root, fixture.At("Docs"));
        var pages = form.Views.Select(_ => (TabPage) _.Parent!).ToList();

        await Verify(
                new
                {
                    pinned = DescribeMenu(form.TabMenu(pages[0])),
                    notPinned = DescribeMenu(form.TabMenu(pages[1]))
                })
            .Snapshot(
                """
                {
                  pinned: [
                    Duplicate tab,
                    Unpin from Quick access,
                    ----,
                    Close tab,
                    Close other tabs,
                    Close tabs to the left (disabled),
                    Close tabs to the right,
                    Close all tabs,
                    ----,
                    Reopen closed tab (disabled),
                    Recently closed (disabled)
                  ],
                  notPinned: [
                    Duplicate tab,
                    Pin to Quick access,
                    ----,
                    Close tab,
                    Close other tabs,
                    Close tabs to the left,
                    Close tabs to the right (disabled),
                    Close all tabs,
                    ----,
                    Reopen closed tab (disabled),
                    Recently closed (disabled)
                  ]
                }
                """);
    }

    static List<string> DescribeMenu(ToolStripDropDown menu)
    {
        using (menu)
        {
            return menu.Items.Cast<ToolStripItem>().Select(DescribeItem).ToList();
        }
    }

    static string DescribeItem(ToolStripItem item)
    {
        if (item is ToolStripSeparator)
        {
            return "----";
        }

        if (item.Enabled)
        {
            return item.Text!;
        }

        return $"{item.Text} (disabled)";
    }

    // What Ctrl+Shift+P lists with nothing selected.
    [Test]
    public async Task PaletteCommands()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root, fixture.At("Docs"));

        // New's file types depend on what is installed.
        var commands = form.Commands.Palette()
            .Where(_ => !_.Name.StartsWith("New: ") || _.Name == "New: Folder")
            .Select(_ => _.Shortcut.Length == 0 ? _.Name : $"{_.Name} ({_.Shortcut})");
        await Verify(commands)
            .Snapshot(
                """
                [
                  Up (Alt+Up),
                  Refresh (F5),
                  Go to address (Ctrl+L),
                  Search this folder (Ctrl+F),
                  New tab (Ctrl+T),
                  New window (Ctrl+N),
                  Find in files (Ctrl+Shift+F),
                  Clone a repository… (Ctrl+Shift+O),
                  Open NuGet cache,
                  Purge NuGet cache,
                  Open npm cache,
                  Purge npm cache,
                  Duplicate tab,
                  Close tab (Ctrl+W),
                  Close other tabs,
                  Close tabs to the left,
                  Close all tabs,
                  Next tab (Ctrl+Tab),
                  Previous tab (Ctrl+Shift+Tab),
                  Hide hidden items (Ctrl+H),
                  Show system files,
                  Large icons (Ctrl+Shift+2),
                  Details (Ctrl+Shift+6),
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent: Claude Code,
                  Coding agent: Codex CLI,
                  Pin this folder to Quick access,
                  Sort by: Name,
                  Sort by: Date modified,
                  Sort by: Age,
                  Sort by: Type,
                  Sort by: Size,
                  Sort by: Ascending,
                  Sort by: Descending,
                  New: Folder (Ctrl+Shift+N),
                  Copy as path,
                  Properties (Alt+Enter),
                  Options…,
                  About Lode,
                  Exit Lode
                ]
                """);
    }

    // The tabs from last time, less one whose folder has gone since. The tab that was active
    // still is, a place earlier than it was.
    [Test]
    public async Task RestoresTheActiveTabWhenAnEarlierOneHasGone()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            Tabs = [fixture.At("Gone"), fixture.At("Source"), fixture.At("Docs")],
            ActiveTab = 1
        };
        using var form = await Show(fixture, settings);

        await Assert.That(form.Views.Select(_ => _.CurrentPath)).IsEquivalentTo(
            [fixture.At("Source"), fixture.At("Docs")],
            CollectionOrdering.Matching);
        await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(fixture.At("Source"));
    }

    // A tab that was inside a zip opens inside it again. A zip launched with is a file, shown
    // selected in its folder.
    [Test]
    public async Task TabsInsideAZipAreRestored()
    {
        using var fixture = Fixture.Create();
        var zip = fixture.At("Bundle.zip");
        await using (var archive = await ZipFile.OpenAsync(zip, ZipArchiveMode.Create))
        {
            archive.CreateEntry("Inner/deep.aleph");
        }

        var settings = new Settings
        {
            Tabs = [zip, Path.Combine(zip, "Inner")]
        };
        using var restored = await Show(fixture, settings);
        using var launched = await Show(fixture, new Settings(), zip);

        await Assert.That(restored.Views.Select(_ => _.CurrentPath)).IsEquivalentTo(
            [zip, Path.Combine(zip, "Inner")],
            CollectionOrdering.Matching);
        await Assert.That(launched.ActiveView!.CurrentPath).IsEqualTo(fixture.Root);
    }

    // Closing the selected tab goes straight to the one that takes its place, once: not by way
    // of the first tab, which would show and read its folder. Closing others with the selected
    // one among them goes straight to the nearest that stays, not through each going in turn.
    [Test]
    public async Task ClosingTheSelectedTabGoesStraightToTheNext()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source"), fixture.At("Cache"));
        var synced = new List<string>();
        form.Synced += _ => synced.Add(Path.GetFileName(_.CurrentPath));

        TabPage Page(int index) =>
            (TabPage) form.Views.ElementAt(index).Parent!;

        // Cache, the last, selected.
        form.CloseTab(Page(3));
        var closingTheLast = synced.ToList();
        synced.Clear();

        // Docs selected, and closed with Source by Close tabs to the right of Archive.
        ((TabControl) Page(1).Parent!).SelectedTab = Page(1);
        synced.Clear();
        form.CloseTabsToTheRight(Page(0));
        var closingOthers = synced.ToList();

        await Assert.That(closingTheLast).IsEquivalentTo(["Source"]);
        await Assert.That(closingOthers).IsEquivalentTo(["Archive"]);
        await Assert.That(form.Views.Select(_ => Path.GetFileName(_.CurrentPath))).IsEquivalentTo(["Archive"]);
    }

    // Close all tabs, the first selected, shows only the last, the one the window closes with,
    // rather than each in turn as the one before it closes, its folder read.
    [Test]
    public async Task ClosingAllTabsShowsOnlyTheLast()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source"), fixture.At("Cache"));
        var first = (TabPage) form.Views.First().Parent!;
        ((TabControl) first.Parent!).SelectedTab = first;
        var synced = new List<string>();
        form.Synced += _ => synced.Add(Path.GetFileName(_.CurrentPath));

        form.CloseAllTabs();

        await Assert.That(synced).IsEquivalentTo(["Cache"]);
    }

    // A drive plugged in or taken out is in the tree, or gone from it, without F5, as Windows
    // tells every window: once, a little after the last of a burst. A device that isn't a drive,
    // a mouse say, reads nothing.
    [Test]
    public async Task DrivesComeAndGoWithoutRefresh()
    {
        using var fixture = Fixture.Create();
        var drive = Path.GetDirectoryName(fixture.Root)!;
        var drives = new List<string>
        {
            drive
        };
        var places = new Places([], [], ShowComputer: true, _ => "", drives);
        using var form = new QuietForm([fixture.Root], new(), places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        await Pump.Loaded(form.ActiveView!);

        List<string> Drives() =>
            form.Tree.Nodes.Cast<TreeNode>().Last().Nodes.Cast<TreeNode>().Select(_ => (string) _.Tag!).ToList();

        void Tell(int change, int deviceType)
        {
            // DEV_BROADCAST_VOLUME: size, device type, reserved, unit mask, flags.
            var broadcast = Marshal.AllocHGlobal(18);
            try
            {
                Marshal.WriteInt32(broadcast, 0, 18);
                Marshal.WriteInt32(broadcast, 4, deviceType);
                Marshal.WriteInt32(broadcast, 8, 0);
                Marshal.WriteInt32(broadcast, 12, 1 << 25);
                Marshal.WriteInt16(broadcast, 16, 0);
                NativeMethods.SendMessage(form.Handle, 0x0219, change, broadcast);
            }
            finally
            {
                Marshal.FreeHGlobal(broadcast);
            }
        }

        const int arrival = 0x8000;
        const int removed = 0x8004;
        const int volume = 2;
        const int deviceInterface = 5;

        drives.Add(fixture.At("Docs"));
        Tell(arrival, volume);
        Tell(arrival, volume);
        var atOnce = Drives();
        await Pump.Until(() => Drives().Count == 2);

        drives.RemoveAt(1);
        Tell(removed, deviceInterface);
        await Pump.For(TimeSpan.FromMilliseconds(700));
        var notADrive = Drives();
        Tell(removed, volume);
        await Pump.Until(() => Drives().Count == 1);

        await Assert.That(atOnce).IsEquivalentTo([drive]);
        await Assert.That(notADrive).IsEquivalentTo([drive, fixture.At("Docs")]);
    }

    // Ctrl+1 to Ctrl+8 go to the tab at that place, on the top row or the number pad, and Ctrl+9
    // to the last, as in Explorer and the browsers. A number past the last tab does nothing.
    [Test]
    public async Task CtrlAndANumberGoToTheTabThere()
    {
        using var fixture = Fixture.Create();
        using var form = (QuietForm) await Show(fixture, fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source"), fixture.At("Cache"));
        var shown = new List<string>();

        void Press(Keys keys)
        {
            form.Press(keys);
            shown.Add(Path.GetFileName(form.ActiveView!.CurrentPath));
        }

        Press(Keys.Control | Keys.D2);
        Press(Keys.Control | Keys.NumPad3);
        Press(Keys.Control | Keys.D9);
        Press(Keys.Control | Keys.D1);
        Press(Keys.Control | Keys.D5);

        await Assert.That(string.Join(", ", shown)).IsEqualTo("Docs, Source, Cache, Archive, Archive");
    }

    // Twenty tabs from last time ask the shell for each one's icon once, not every tab's again as
    // each opens, two hundred and ten times. Moving between them asks for none again.
    [Test]
    public async Task TabIconsAreAskedForOnceEach()
    {
        using var fixture = Fixture.Create();
        var folders = Enumerable.Range(1, 20)
            .Select(_ => fixture.At($"Tab{_}"))
            .ToList();
        foreach (var folder in folders)
        {
            Directory.CreateDirectory(folder);
        }

        var settings = new Settings
        {
            Tabs = folders
        };
        var before = ShellIcons.PlaceIconsRead;
        using var form = await Show(fixture, settings);
        var opening = ShellIcons.PlaceIconsRead - before;

        form.ActiveView!.Navigate(fixture.At("Tab2"));
        await Pump.Loaded(form.ActiveView!);
        form.ActiveView!.Navigate(fixture.At("Tab1"));
        await Pump.Loaded(form.ActiveView!);

        await Assert.That(form.Views.Count()).IsEqualTo(20);
        // The tabs', and Pinned's, which is the fixture's folder.
        await Assert.That(opening).IsLessThanOrEqualTo(21);
        await Assert.That(ShellIcons.PlaceIconsRead - before).IsEqualTo(opening);
    }

    // As in Explorer: the folder a tab shows going takes the tab up to the folder it was in,
    // and the tab and the window are named for that.
    [Test]
    public async Task ATabWhoseFolderIsDeletedGoesUp()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Docs"));
        var before = Describe(form);

        Directory.Delete(fixture.At("Docs"), true);
        await Pump.Until(() => form.ActiveView!.CurrentPath == fixture.Root);
        await Pump.Loaded(form.ActiveView!);

        await Verify(
                new
                {
                    before,
                    after = Describe(form)
                })
            .Snapshot(
                """
                {
                  before: {
                    title: Docs,
                    tabs: [
                      Docs
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ATabWhoseFolderIsDeletedGoesUp\Projects\Docs
                  },
                  after: {
                    title: Projects,
                    tabs: [
                      Projects
                    ],
                    active: {TempPath}LodeTests\WindowsTests.ATabWhoseFolderIsDeletedGoesUp\Projects
                  }
                }
                """);
    }

    // As in Explorer: the folder a tab shows renamed, the tab follows it, and the tab and the
    // window are named for its new name.
    [Test]
    public async Task ATabWhoseFolderIsRenamedFollowsIt()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.At("Docs"));

        FileOperations.Rename(IntPtr.Zero, fixture.At("Docs"), "Documents");
        await Pump.Until(() => form.ActiveView!.CurrentPath == fixture.At("Documents"));
        await Pump.Loaded(form.ActiveView!);

        await Verify(Describe(form))
            .Snapshot(
                """
                {
                  title: Documents,
                  tabs: [
                    Documents
                  ],
                  active: {TempPath}LodeTests\WindowsTests.ATabWhoseFolderIsRenamedFollowsIt\Projects\Documents
                }
                """);
    }

    // The buttons that show only an icon, a glyph a screen reader can't say, are named, by what
    // their tooltips say, the keys for them left to their descriptions.
    [Test]
    public async Task IconButtonsAreNamed()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, fixture.Root);

        static IEnumerable<Control> All(Control control) =>
            control.Controls.Cast<Control>().SelectMany(_ => All(_).Prepend(_));

        var buttons = All(form)
            .OfType<GlyphButton>()
            .Select(_ => $"{_.AccessibleName} | {_.AccessibleDescription}")
            .ToList();

        await Assert.That(buttons).IsEquivalentTo(
        [
            "Back | Back (Alt+Left)",
            "Forward | Forward (Alt+Right)",
            "Up | Up (Alt+Up)",
            "Refresh | Refresh (F5)",
            "New tab | New tab (Ctrl+T)",
            "Menu | Menu",
            "Filter changed files | Filter the files by name",
            "Add a description | Add a description",
            "Add co-authors | Add co-authors",
            "Show the date | Show the date each commit, stash and branch was made, rather than how long ago",
            "Show the date | Show the date each commit, stash and branch was made, rather than how long ago",
            "Copy the full SHA | Copy the full SHA",
            "Close | Close (Esc)"
        ]);
    }

    // A repository cloned from the Clone dialog opens in a tab of its own once it is there, the
    // tab showing, and the tab open before stays.
    [Test]
    public async Task CloneOpensTheCloneInANewTab()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        using var fixture = Fixture.Create();
        // In the scratch folder, which takes git's read-only objects away, as the fixture can't.
        var destination = code.At("Cloned");
        var list = HostedRepos.ListGitHub;
        HostedRepos.ListGitHub = (_, _) => Task.FromResult(
            new HostedListing(
                [new(HostedRepos.GitHub, HostedRepos.YourRepositories, "octo/Repo", code.Origin("Repo"), "https://github.com/octo/Repo", false, false)],
                []));
        CloneDialog.Forget();
        try
        {
            using var form = await Show(fixture, new Settings
            {
                CodeDirectory = fixture.Root
            }, fixture.Root);
            form.Commands.ShowCloneDialog = dialog =>
            {
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new(-20000, -20000);
                ShowWithRepos(dialog);
                dialog.List.SelectedIndex = 1;
                dialog.PathBox.Text = destination;
                dialog.CloneButton.PerformClick();
                return dialog.DialogResult;
            };

            form.Commands.ShowClone();
            await Pump.Until(() => form.Views.Count() == 2);

            await Assert.That(Directory.Exists(Path.Combine(destination, ".git"))).IsTrue();
            await Assert.That(form.Views.Select(_ => _.CurrentPath).ToList()).IsEquivalentTo(new List<string>
            {
                fixture.Root,
                destination
            }, CollectionOrdering.Matching);
            await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(destination);
        }
        finally
        {
            HostedRepos.ListGitHub = list;
        }
    }

    // A repository cloned from the Clone dialog brings its submodules, without asking, as the
    // repository was picked or typed in Lode. One that can't be fetched, here a file:// one, which
    // git refuses unless told it may, as the update never is, fails the clone in the Actions
    // panel, saying so and why; but the clone stays, and opens in its tab all the same.
    [Test]
    public async Task ACloneWhoseSubmoduleCanNotBeFetchedStillOpens()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        code.CreateRepo("Library");
        CodeCommandsTests.Scratch.Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", code.Origin("Library").Replace('\\', '/'), "Library");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-m", "Library");
        CodeCommandsTests.Scratch.Git(repo, "push", "origin", "main");
        using var fixture = Fixture.Create();
        var destination = code.At("Cloned");
        var list = HostedRepos.ListGitHub;
        HostedRepos.ListGitHub = (_, _) => Task.FromResult(
            new HostedListing(
                [new(HostedRepos.GitHub, HostedRepos.YourRepositories, "octo/Repo", code.Origin("Repo"), "https://github.com/octo/Repo", false, false)],
                []));
        CloneDialog.Forget();
        ActionLog.Reset();
        try
        {
            using var form = await Show(fixture, new Settings
            {
                CodeDirectory = fixture.Root
            }, fixture.Root);
            form.Commands.ShowCloneDialog = dialog =>
            {
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new(-20000, -20000);
                ShowWithRepos(dialog);
                dialog.List.SelectedIndex = 1;
                dialog.PathBox.Text = destination;
                dialog.CloneButton.PerformClick();
                return dialog.DialogResult;
            };

            form.Commands.ShowClone();
            await Pump.Until(() => form.Views.Count() == 2);
            var entry = ActionLog.Entries.Single(_ => _.Title == "Git clone");

            await Assert.That(entry.State).IsEqualTo(ActionLog.State.Failed);
            await Assert.That(entry.Details).Contains("Cloned, but couldn't fetch its submodules");
            await Assert.That(entry.Details).Contains("transport 'file' not allowed");
            await Assert.That(File.Exists(Path.Combine(destination, "tracked.txt"))).IsTrue();
            await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(destination);
        }
        finally
        {
            HostedRepos.ListGitHub = list;
            ActionLog.Reset();
        }
    }

    // A fork cancelled once it is cloned, as its upstream is set up, opens all the same, as it
    // is there: cloning it again would only say so. What is done stops there, so the Actions
    // panel says Cancelled, and what was done, the clone, and what wasn't, upstream, which the
    // next fetch or Sync fork sets up. GitHub is answered for, and only for this clone's origin.
    [Test]
    [NotInParallel(["windows", "forkParent"])]
    public async Task AForkCancelledOnceItIsClonedStillOpens()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateFork("Repo");
        var parent = code.Origin("RepoUpstream");
        using var fixture = Fixture.Create();
        var destination = code.At("Cloned");
        var list = HostedRepos.ListGitHub;
        HostedRepos.ListGitHub = (_, _) => Task.FromResult(
            new HostedListing(
                [new(HostedRepos.GitHub, HostedRepos.YourRepositories, "octo/Repo", code.Origin("Repo"), "https://github.com/octo/Repo", false, true)],
                []));
        var parentOf = HostedRepos.ParentOf;
        using var askedForParent = new ManualResetEventSlim();
        HostedRepos.ParentOf = (remote, cancel) =>
        {
            if (remote != code.Origin("Repo"))
            {
                return parentOf(remote, cancel);
            }

            // Cloned by now: held here till Cancel is clicked.
            askedForParent.Set();
            cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(20));
            return new(parent, "main");
        };
        CloneDialog.Forget();
        ActionLog.Reset();
        try
        {
            using var form = await Show(fixture, new Settings
            {
                CodeDirectory = fixture.Root
            }, fixture.Root);
            form.Commands.ShowCloneDialog = dialog =>
            {
                dialog.ShowInTaskbar = false;
                dialog.StartPosition = FormStartPosition.Manual;
                dialog.Location = new(-20000, -20000);
                ShowWithRepos(dialog);
                dialog.List.SelectedIndex = 1;
                dialog.PathBox.Text = destination;
                dialog.CloneButton.PerformClick();
                return dialog.DialogResult;
            };

            form.Commands.ShowClone();
            await Pump.Until(() => askedForParent.IsSet);
            var entry = ActionLog.Entries.Single(_ => _.Title == "Git clone");
            entry.Cancel();
            await Pump.Until(() => entry.State != ActionLog.State.Running);
            await Pump.Until(() => form.Views.Count() == 2);

            await Assert.That(entry.Summary).IsEqualTo("Cancelled");
            await Assert.That(entry.Details).Contains("Cloning into");
            await Assert.That(entry.Details).Contains($"Couldn't add {parent} as upstream");
            await Assert.That(File.Exists(Path.Combine(destination, "tracked.txt"))).IsTrue();
            await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(destination);
        }
        finally
        {
            HostedRepos.ListGitHub = list;
            HostedRepos.ParentOf = parentOf;
            ActionLog.Reset();
        }
    }

    // The status bar has the most recent tag right after the branch, a dot between, and the
    // commits ahead after it, with Show the most recent tag on. A repository with no tag has
    // none, nor its dot.
    [Test]
    public async Task StatusBarShowsTheMostRecentTag()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.ShowTag = true;

        await Assert.That(await Shown("0.25.0")).IsEquivalentTo(["main", "·", "0.25.0", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(await Shown(null)).IsEquivalentTo(["main", "·", "1 ahead"], CollectionOrdering.Matching);

        // The git items the bar shows, in order.
        async Task<List<string>> Shown(string? tag)
        {
            GitCache.Reset();
            FolderView.ReadGit = (_, _) => new("main", PaneStubs.History[0].Sha, 1, 0, [])
            {
                UpstreamName = "origin/main",
                Tag = tag
            };
            using var form = await Show(fixture, settings, fixture.Root);
            await PaneStubs.Settled(form);
            var items = form.StatusBar.Strip.Items.Cast<ToolStripItem>().ToList();
            var start = items.IndexOf(form.StatusBar.Strip.Items["git"]!);
            var end = items.IndexOf(form.StatusBar.Strip.Items["site"]!);
            return items[start..end]
                .Where(_ => _.Available)
                .Select(_ => _.Text ?? "")
                .ToList();
        }
    }

    // Show the most recent tag off, as it is by default, the bar has the branch alone. Hide tag,
    // on the tag's right-click menu, turns it off, and the tag goes from the bar at once.
    [Test]
    public async Task StatusBarHidesTheTag()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        settings.ShowTag = true;
        GitCache.Reset();
        FolderView.ReadGit = (_, _) => new("main", PaneStubs.History[0].Sha, 1, 0, [])
        {
            UpstreamName = "origin/main",
            Tag = "0.25.0"
        };
        using var form = await Show(fixture, settings, fixture.Root);
        await PaneStubs.Settled(form);
        var before = Shown();

        var hide = form.StatusBar.CommandsFor(form.StatusBar.Strip.Items["gitTag"]!).Single(_ => _?.Text == "Hide tag");
        hide!.Action();
        var hidden = Shown();

        settings.ShowTag = true;
        form.ApplySettings(SettingsChange.StatusBar);
        var shownAgain = Shown();

        settings.ShowTag = false;
        form.ApplySettings(SettingsChange.StatusBar);

        await Assert.That(before).IsEquivalentTo(["main", "·", "0.25.0", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(hidden).IsEquivalentTo(["main", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(shownAgain).IsEquivalentTo(["main", "·", "0.25.0", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(Shown()).IsEquivalentTo(["main", "·", "1 ahead"], CollectionOrdering.Matching);

        // The git items the bar shows, in order.
        List<string> Shown()
        {
            var items = form.StatusBar.Strip.Items.Cast<ToolStripItem>().ToList();
            var start = items.IndexOf(form.StatusBar.Strip.Items["git"]!);
            var end = items.IndexOf(form.StatusBar.Strip.Items["site"]!);
            return items[start..end]
                .Where(_ => _.Available)
                .Select(_ => _.Text ?? "")
                .ToList();
        }
    }

    // Show the version on, the bar has the repository's version after the tag, a dot between,
    // with a v. Right-clicked, it offers to copy the version, and Hide version, which turns it off
    // and takes it from the bar at once. Off by default.
    [Test]
    public async Task StatusBarShowsTheVersion()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        GitCache.Reset();
        FolderView.ReadGit = (_, _) => new("main", PaneStubs.History[0].Sha, 1, 0, [])
        {
            UpstreamName = "origin/main",
            Tag = "nightly",
            Version = "1.2.3"
        };
        using var form = await Show(fixture, settings, fixture.Root);
        await PaneStubs.Settled(form);
        var byDefault = Shown();

        settings.ShowTag = true;
        settings.ShowVersion = true;
        form.ApplySettings(SettingsChange.StatusBar);
        var shown = Shown();
        var copied = new List<string>();
        var setClipboardText = FolderView.SetClipboardText;
        FolderView.SetClipboardText = copied.Add;
        try
        {
            var commands = form.StatusBar.CommandsFor(form.StatusBar.Strip.Items["gitVersion"]!);
            commands.Single(_ => _?.Text == "Copy version")!.Action();
            commands.Single(_ => _?.Text == "Hide version")!.Action();
        }
        finally
        {
            FolderView.SetClipboardText = setClipboardText;
        }

        await Assert.That(byDefault).IsEquivalentTo(["main", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(shown).IsEquivalentTo(["main", "·", "nightly", "·", "v1.2.3", "·", "1 ahead"], CollectionOrdering.Matching);
        await Assert.That(copied).IsEquivalentTo(["1.2.3"], CollectionOrdering.Matching);
        await Assert.That(settings.ShowVersion).IsFalse();
        await Assert.That(Shown()).IsEquivalentTo(["main", "·", "nightly", "·", "1 ahead"], CollectionOrdering.Matching);

        // The git items the bar shows, in order.
        List<string> Shown()
        {
            var items = form.StatusBar.Strip.Items.Cast<ToolStripItem>().ToList();
            var start = items.IndexOf(form.StatusBar.Strip.Items["git"]!);
            var end = items.IndexOf(form.StatusBar.Strip.Items["site"]!);
            return items[start..end]
                .Where(_ => _.Available)
                .Select(_ => _.Text ?? "")
                .ToList();
        }
    }

    // Right-clicked, the branch on the status bar offers to copy its name, to view it on the
    // site origin is on, and to create a pull request from it there, and the tag to copy and view
    // its own. Detached, the branch's place offers the commit, and a branch tracking none, not on
    // the site yet, its name, and to create a pull request once it is pushed.
    [Test]
    public async Task StatusBarMenusCopyAndViewTheBranchAndTag()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        await File.WriteAllTextAsync(fixture.At(".git", "config"), "[remote \"origin\"]\n\turl = https://github.com/octo/Lode.git\n");
        var sha = PaneStubs.History[0].Sha;
        var done = new List<string>();
        var setClipboardText = FolderView.SetClipboardText;
        FolderView.SetClipboardText = _ => done.Add($"copied {_}");
        var ask = GitStatusActions.Ask;
        GitStatusActions.Ask = (_, question) =>
        {
            done.Add($"asked {question.Heading}");
            return null;
        };
        try
        {
            await Assert.That(await Run("main", "origin/main", "git")).IsEquivalentTo(
                ["Copy branch name: copied main", "View on GitHub: opened https://github.com/octo/Lode/tree/main", "Create pull request: opened https://github.com/octo/Lode/compare/main?expand=1"],
                CollectionOrdering.Matching);
            await Assert.That(await Run("main", "origin/main", "gitTag")).IsEquivalentTo(
                ["Copy tag name: copied 0.25.0", "View on GitHub: opened https://github.com/octo/Lode/releases/tag/0.25.0"],
                CollectionOrdering.Matching);
            await Assert.That(await Run(null, null, "git")).IsEquivalentTo(
                [$"Copy SHA: copied {sha}", $"View on GitHub: opened https://github.com/octo/Lode/commit/{sha}"],
                CollectionOrdering.Matching);
            await Assert.That(await Run("local-only", null, "git")).IsEquivalentTo(
                ["Copy branch name: copied local-only", "Create pull request…: asked local-only isn't on origin yet"],
                CollectionOrdering.Matching);
        }
        finally
        {
            FolderView.SetClipboardText = setClipboardText;
            GitStatusActions.Ask = ask;
        }

        // Each entry of the item's right-click menu, run, with what it did.
        async Task<List<string>> Run(string? branch, string? upstream, string item)
        {
            GitCache.Reset();
            FolderView.ReadGit = (_, _) => new(branch, sha, 0, 0, [])
            {
                UpstreamName = upstream,
                Tag = "0.25.0"
            };
            using var form = await Show(fixture, settings, fixture.Root);
            await PaneStubs.Settled(form);
            form.OpenSite = _ => done.Add($"opened {_}");
            var ran = new List<string>();
            // Up to the Git menu's entries, which ask in dialogs: see
            // StatusBarMenusHaveTheGitMenusBranchActions.
            foreach (var command in form.StatusBar.CommandsFor(form.StatusBar.Strip.Items[item]!).TakeWhile(_ => _ != null))
            {
                command!.Action();
                ran.Add($"{command.Text}: {done[^1]}");
            }

            return ran;
        }
    }

    // After a separator, the branch has the Git menu's entries about it, called as the Git
    // drop-down calls them; detached, there is no branch to merge, so only switching and Tag.
    // The fixture records no default branch, so isn't on it.
    // The tag has only Hide tag.
    [Test]
    public async Task StatusBarMenusHaveTheGitMenusBranchActions()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        var sha = PaneStubs.History[0].Sha;
        await Assert.That(await Entries("main", "git")).IsEquivalentTo(
            ["Switch branch…", "Switch to default branch", "Update from default branch", "Merge into current branch…", "Merge current branch into…", "Squash and merge into current branch…", "Rebase current branch…", "Tag…"],
            CollectionOrdering.Matching);
        await Assert.That(await Entries(null, "git")).IsEquivalentTo(
            ["Switch branch…", "Switch to default branch", "Tag…"],
            CollectionOrdering.Matching);
        await Assert.That(await Entries("main", "gitTag")).IsEquivalentTo(["Hide tag"], CollectionOrdering.Matching);

        // What follows the item's separator.
        async Task<List<string>> Entries(string? branch, string item)
        {
            GitCache.Reset();
            FolderView.ReadGit = (_, _) => new(branch, sha, 0, 0, [])
            {
                Tag = "0.25.0"
            };
            using var form = await Show(fixture, settings, fixture.Root);
            await PaneStubs.Settled(form);
            return
            [
                .. form.StatusBar.CommandsFor(form.StatusBar.Strip.Items[item]!)
                    .SkipWhile(_ => _ != null)
                    .Skip(1)
                    .Select(_ => _!.Text)
            ];
        }
    }

    // The branch is viewed on the site as origin has it, by the name it has there: one tracking
    // origin's main under a name of its own is viewed at main. One whose branch on origin has
    // gone, merged and deleted say, one tracking a branch of the repository's own, and one
    // tracking another remote's, as a fork's tracks upstream's, aren't on origin as they are, so
    // offer only their names. Create pull request, and Ctrl+R, open the page that creates one
    // from the branch origin has, wherever it is viewed there; one tracking none asks to push it
    // first, and Ctrl+R on the others says why there is none to create.
    [Test]
    public async Task StatusBarViewsTheBranchOriginHas()
    {
        using var stubs = new PaneStubs();
        using var fixture = Fixture.Create();
        var settings = PaneStubs.InRepository(fixture);
        await File.WriteAllTextAsync(fixture.At(".git", "config"), "[remote \"origin\"]\n\turl = https://github.com/octo/Lode.git\n");
        using var code = new CodeCommandsTests.Scratch();
        var fork = code.CreateFork("Repo");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "feature/x");
        CodeCommandsTests.Scratch.Git(fork, "push", "-u", "origin", "feature/x");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "fix", "--track", "origin/main");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "local", "--track", "main");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "synced", "--track", "upstream/main");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "unpushed");
        CodeCommandsTests.Scratch.Git(fork, "switch", "-c", "merged");
        CodeCommandsTests.Scratch.Git(fork, "push", "-u", "origin", "merged");
        CodeCommandsTests.Scratch.Git(fork, "push", "origin", "--delete", "merged");
        CodeCommandsTests.Scratch.Git(fork, "fetch", "--prune", "origin");
        var done = new List<string>();
        var setClipboardText = FolderView.SetClipboardText;
        FolderView.SetClipboardText = _ => done.Add($"copied {_}");
        var ask = GitStatusActions.Ask;
        GitStatusActions.Ask = (_, question) =>
        {
            done.Add($"asked {question.Heading}");
            return null;
        };
        try
        {
            await Verify(
                    new
                    {
                        main = await Run("main"),
                        sameName = await Run("feature/x"),
                        otherName = await Run("fix"),
                        local = await Run("local"),
                        otherRemote = await Run("synced"),
                        unpushed = await Run("unpushed"),
                        gone = await Run("merged")
                    })
                .Snapshot(
                    """
                    {
                      main: [
                        Copy branch name: copied main,
                        View on GitHub: opened https://github.com/octo/Lode/tree/main,
                        Create pull request: opened https://github.com/octo/Lode/compare/main?expand=1,
                        Ctrl+R: opened https://github.com/octo/Lode/compare/main?expand=1
                      ],
                      sameName: [
                        Copy branch name: copied feature/x,
                        View on GitHub: opened https://github.com/octo/Lode/tree/feature/x,
                        Create pull request: opened https://github.com/octo/Lode/compare/feature/x?expand=1,
                        Ctrl+R: opened https://github.com/octo/Lode/compare/feature/x?expand=1
                      ],
                      otherName: [
                        Copy branch name: copied fix,
                        View on GitHub: opened https://github.com/octo/Lode/tree/main,
                        Create pull request: opened https://github.com/octo/Lode/compare/main?expand=1,
                        Ctrl+R: opened https://github.com/octo/Lode/compare/main?expand=1
                      ],
                      local: [
                        Copy branch name: copied local,
                        Ctrl+R: told local tracks main, not a branch on origin, so there is none there to create a pull request from.
                      ],
                      otherRemote: [
                        Copy branch name: copied synced,
                        Ctrl+R: told synced tracks upstream/main, not a branch on origin, so there is none there to create a pull request from.
                      ],
                      unpushed: [
                        Copy branch name: copied unpushed,
                        Create pull request…: asked unpushed isn't on origin yet,
                        Ctrl+R: asked unpushed isn't on origin yet
                      ],
                      gone: [
                        Copy branch name: copied merged,
                        Ctrl+R: told merged tracks origin/merged, which has gone from origin, deleted once it was merged say, so there is no branch there to create a pull request from.
                      ]
                    }
                    """);
        }
        finally
        {
            FolderView.SetClipboardText = setClipboardText;
            GitStatusActions.Ask = ask;
        }

        // The branch's right-click entries, each run, with what it did, then Ctrl+R, the branch
        // checked out and its state read from the repository as Lode reads it.
        async Task<List<string>> Run(string branch)
        {
            CodeCommandsTests.Scratch.Git(fork, "switch", branch);
            GitCache.Reset();
            FolderView.ReadGit = (_, cancel) => InProcessState.FromFaster(fork, cancel);
            using var form = await Show(fixture, settings, fixture.Root);
            await PaneStubs.Settled(form);
            form.OpenSite = _ => done.Add($"opened {_}");
            form.StatusBar.Tell = (_, text) => done.Add($"told {text}");
            var ran = new List<string>();
            foreach (var command in form.StatusBar.CommandsFor(form.StatusBar.Strip.Items["git"]!).TakeWhile(_ => _ != null))
            {
                command!.Action();
                ran.Add($"{command.Text}: {done[^1]}");
            }

            var before = done.Count;
            form.Commands.RunKey(Keys.Control | Keys.R);
            ran.Add($"Ctrl+R: {string.Join(", ", done[before..])}");
            return ran;
        }
    }

    // The background fetch fetches the repositories the tabs of every window showing are in,
    // read yet or not, each once, a tab in a folder inside one counting as one in it, and the
    // repository selected in a folder of them, but not those of a window gone to the tray, nor
    // a folder in no repository.
    [Test]
    public async Task TheBackgroundFetchFetchesTheRepositoriesOfTheTabsShowing()
    {
        using var code = new CodeCommandsTests.Scratch();
        var first = code.CreateRepo("First");
        var second = code.CreateRepo("Second");
        var selected = code.CreateRepo("Selected");
        var hidden = code.CreateRepo("Hidden");
        var inside = Path.Combine(first, "src");
        Directory.CreateDirectory(inside);
        Directory.CreateDirectory(code.At("Plain"));
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var form = await Show(fixture, settings, inside, second, first, code.At("Plain"), code.Root);
        using var gone = await Show(fixture, settings, hidden);
        gone.Hide();
        var listing = form.ActiveView!;
        await Pump.Until(() => listing.GitReading.IsCompleted);
        listing.List.SelectedIndices.Add(listing.Entries.ToList().FindIndex(_ => _.FullPath == selected));
        await Pump.Until(() => listing.GitRepo == selected);
        var fetched = new List<string>();
        using var fetcher = new BackgroundFetch(
            settings,
            MainForm.OpenFolders,
            new Clock(DateTimeOffset.UtcNow),
            () => [],
            _ =>
            {
            },
            (repo, _) =>
            {
                lock (fetched)
                {
                    fetched.Add(repo);
                }

                return new(repo, true, "");
            });

        await fetcher.Tick();

        await Assert.That(fetched).IsEquivalentTo([first, second, selected]);
    }

    // A branch tracking none isn't on origin yet, so Create pull request asks to push it first,
    // as GitHub Desktop asks to publish one. Pushed, as Push publishes it, to a branch of its name
    // on origin, the page that creates one from it opens. Declined, nothing is pushed or opened.
    [Test]
    public async Task StatusBarPushesABranchBeforeCreatingItsPullRequest()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        // On GitHub as Lode reads origin, while git goes to the scratch origin in its place.
        CodeCommandsTests.Scratch.Git(repo, "remote", "set-url", "origin", "https://github.com/octo/Repo.git");
        CodeCommandsTests.Scratch.Git(repo, "config", $"url.{code.Origin("Repo").Replace('\\', '/')}.insteadOf", "https://github.com/octo/Repo.git");
        CodeCommandsTests.Scratch.Git(repo, "switch", "-c", "feature");
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new Settings
        {
            CodeDirectory = code.Root
        }, repo);
        await Pump.Until(() => form.StatusBar.PullRequestCommand() != null);
        var opened = new List<string>();
        form.OpenSite = opened.Add;
        var asked = new List<string>();
        GitStatusActions.Answer? answer = null;
        var ask = GitStatusActions.Ask;
        GitStatusActions.Ask = (_, question) =>
        {
            asked.Add($"{question.Heading}: {string.Join(", ", question.Options.Select(option => option.Text))}");
            return answer;
        };
        string declined;
        try
        {
            form.StatusBar.PullRequestCommand()!.Action();
            declined = CodeCommandsTests.Scratch.Git(repo, "ls-remote", "--heads", "origin", "feature");
            answer = new(GitStatusActions.Choice.Push);
            form.Commands.RunKey(Keys.Control | Keys.R);
            await Pump.Until(() => opened.Count > 0);
        }
        finally
        {
            GitStatusActions.Ask = ask;
            ActionLog.Reset();
        }

        await Assert.That(declined).IsEmpty();
        await Assert.That(asked).IsEquivalentTo(
        [
            "feature isn't on origin yet: Push, then create the pull request",
            "feature isn't on origin yet: Push, then create the pull request"
        ]);
        await Assert.That(opened).IsEquivalentTo(["https://github.com/octo/Repo/compare/feature?expand=1"]);
        await Assert.That(CodeCommandsTests.Scratch.Git(repo, "ls-remote", "--heads", "origin", "feature")).EndsWith("refs/heads/feature");
        await Assert.That(CodeCommandsTests.Scratch.Git(repo, "rev-parse", "--abbrev-ref", "feature@{upstream}")).IsEqualTo("origin/feature");
    }

    // Shows the Clone dialog modelessly, from ShowCloneDialog, and pumps it till it lists the
    // repositories. The list fills only once the code folder is read for what is cloned already,
    // which the dialog awaits on the thread's synchronization context. A test thread's is TUnit's,
    // whose work runs only when the test awaits, never while this pumps messages, so a read not
    // done by the time the dialog showed never came back to fill the list, however long this
    // waited: a busy runner timed out on a read of a few folders. So the dialog is shown with
    // WinForms' own context, as Lode's UI thread has, whose work the pumping runs. Should the list
    // still not fill, this says what it saw rather than leave the caller to pick from an empty list.
    static void ShowWithRepos(CloneDialog dialog)
    {
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            dialog.Show();
            var waited = Stopwatch.StartNew();
            while (!(dialog.Rows.Count > 1 && dialog.Loaded.IsCompleted))
            {
                if (waited.Elapsed > TimeSpan.FromMinutes(1))
                {
                    throw new TimeoutException($"Clone dialog didn't list the repositories in a minute: {dialog.Rows.Count} rows, Loaded {dialog.Loaded.Status}");
                }

                Application.DoEvents();
                Thread.Sleep(10);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    static Task<MainForm> Show(Fixture fixture, params string[] paths) =>
        Show(fixture, new(), paths);

    static Task<MainForm> Show(Fixture fixture, Settings settings, params string[] paths) =>
        Show(new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB"), settings, paths);

    static async Task<MainForm> Show(Places places, Settings settings, params string[] paths)
    {
        var form = new QuietForm(paths, settings, places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            // WinForms keeps a window no wider than the screen unless it has a maximum size of
            // its own, and CI's screen is 1024 wide, where the actions bar would fit fewer
            // buttons. So the window is given one, then the size it opens at again, which it was
            // kept from: as wide on every machine.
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

    static object Describe(MainForm form) =>
        new
        {
            title = form.Text,
            tabs = form.Views.Select(_ => ((TabPage) _.Parent!).Text).ToList(),
            active = form.ActiveView?.CurrentPath
        };

    sealed class QuietForm(string[] arguments, Settings settings, Places places) :
        MainForm(arguments, settings, places)
    {
        protected override bool ShowWithoutActivation => true;

        // As the keys would: the modifiers of a real key press come from the keyboard.
        public void Press(Keys keys)
        {
            var message = new Message();
            ProcessCmdKey(ref message, keys);
            Application.DoEvents();
        }

        // As Windows has it when the window comes to the front, which a test's never does.
        public void ComeToTheFront() =>
            OnActivated(EventArgs.Empty);
    }

    // Pinned and Recent from what Quick access is read as, which is a folder pinned in Explorer
    // or a file dialog once it has been, each read counted and the thread it was read on kept.
    // The tree has the fixture's drive alone under This PC.
    sealed class QuickAccess(Fixture fixture)
    {
        List<string> pinned = [fixture.Root];
        List<Thread> readOn = [];

        public Places Make(TimeProvider? time = null) =>
            Places.Remembering(
                new()
                {
                    PinnedFolders = [fixture.Root]
                },
                () =>
                {
                    lock (readOn)
                    {
                        readOn.Add(Thread.CurrentThread);
                        return (pinned.ToList(), []);
                    }
                },
                time,
                [Path.GetDirectoryName(fixture.Root)!]);

        public void Pin(string folder)
        {
            lock (readOn)
            {
                pinned.Add(folder);
            }
        }

        public List<Thread> ReadOn
        {
            get
            {
                lock (readOn)
                {
                    return readOn.ToList();
                }
            }
        }
    }

    static List<string> PinnedInTheTree(MainForm form) =>
        form.Tree.Nodes
            .Cast<TreeNode>()
            .Where(_ => _.Text == "Pinned")
            .SelectMany(_ => _.Nodes.Cast<TreeNode>())
            .Select(_ => (string) _.Tag!)
            .ToList();

    // F5 reads Quick access again, off the UI thread, as it reads everything else again: a
    // folder pinned in Explorer or a file dialog since shows in Pinned.
    [Test]
    public async Task F5ReadsQuickAccessAgain()
    {
        using var fixture = Fixture.Create();
        var uiThread = Thread.CurrentThread;
        var quickAccess = new QuickAccess(fixture);
        var places = quickAccess.Make();
        await Pump.Until(() => quickAccess.ReadOn.Count == 1);
        using var form = (QuietForm) await Show(places, new(), fixture.Root);
        quickAccess.Pin(fixture.At("Docs"));

        form.Press(Keys.F5);
        await Pump.Until(() => PinnedInTheTree(form).Contains(fixture.At("Docs")));

        await Assert.That(quickAccess.ReadOn.Count).IsEqualTo(2);
        await Assert.That(quickAccess.ReadOn).DoesNotContain(uiThread);
    }

    // Coming to the front reads Quick access again, for what was pinned or used in Explorer
    // meanwhile, once a few minutes have passed since it was last read, and not before.
    [Test]
    public async Task ComingToTheFrontReadsQuickAccessAgain()
    {
        using var fixture = Fixture.Create();
        var clock = new Clock(new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero));
        var quickAccess = new QuickAccess(fixture);
        var places = quickAccess.Make(clock);
        await Pump.Until(() => quickAccess.ReadOn.Count == 1);
        using var form = (QuietForm) await Show(places, new(), fixture.Root);
        quickAccess.Pin(fixture.At("Docs"));

        form.ComeToTheFront();
        await Pump.For(TimeSpan.FromMilliseconds(300));
        var tooSoon = quickAccess.ReadOn.Count;
        clock.Now += Places.FreshFor;
        form.ComeToTheFront();
        await Pump.Until(() => PinnedInTheTree(form).Contains(fixture.At("Docs")));

        await Assert.That(tooSoon).IsEqualTo(1);
        await Assert.That(quickAccess.ReadOn.Count).IsEqualTo(2);
    }
}
