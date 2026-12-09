#if DEBUG
/// <summary>
/// The menus and the command palette, drawn: the readme shows these. Pixels depend on the
/// Windows version, theme and fonts of the machine that captured them, so, as with
/// <see cref="MainFormTests"/>, these only run in Debug builds.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public partial class MenuTests
{
    static readonly Places noPlaces = new([], [], ShowComputer: false, _ => "");

    // In place of this machine's New types, which depend on what is installed.
    static readonly ShellNew.Entry[] newTypes =
    [
        new(".bmp", "Bitmap image"),
        new(".rtf", "Rich Text Document"),
        new(".txt", "Text Document"),
        new(".zip", "Compressed (zipped) Folder")
    ];

    // A folder's right-click menu, in the code folder, so with the Git and NuGet commands.
    [Test]
    public async Task FolderMenu()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root
        };
        using var view = await Open(fixture.Root, settings);
        var docs = view.Entries.Single(_ => _.Name == "Docs");

        await Verify(QuickMenu.Build(LodeActions.ForMenu(view.ItemCommands([docs]), settings), () => { }, _ => { }));
    }

    // A branch right-clicked in the status bar's branches, with main checked out: what GitHub
    // Desktop offers there, then merging it in, rebasing onto it, and comparing with it.
    [Test]
    public async Task BranchMenu()
    {
        using var owner = new Control();

        static GitBranches.Branch Branch(string name) =>
            new(name, false, null, false);
        var feature = Branch("feature/pin-network-folders");
        var listing = new GitBranches.Listing("main", Branch("main"), [], [feature], []);

        await Verify(QuickMenu.Build(CodeMenu.BranchCommands(owner, @"C:\Code\Lode", listing, feature, _ => { }), null, _ => { }));
    }

    // New, from the right-click menu on empty space: Folder, then each file type with its icon.
    // A type's own icon is whichever program is installed to open it, so each is drawn with
    // one of Windows' own for its kind instead, the same on every machine.
    [Test]
    public async Task NewMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(
            fixture.Root,
            new()
            {
                ShowHidden = false
            });
        var children = view.BackgroundCommands(canPaste: true, newTypes).Single(_ => _?.Id == "new")!.Children!
            .Select(_ =>
            {
                if (_?.ShellIcon == null)
                {
                    return _;
                }

                return _ with
                {
                    ShellIcon = StockIcon(_.Text)
                };
            })
            .ToList();

        await Verify(QuickMenu.Build(children, null, _ => { }));
    }

    // SIID_ values, for the system image list.
    const uint documentIcon = 1;
    const uint imageIcon = 72;
    const uint zipIcon = 105;
    const uint systemIndexFlag = 0x4000;

    static int StockIcon(string label)
    {
        var id = label switch
        {
            "Bitmap image" => imageIcon,
            "Compressed (zipped) Folder" => zipIcon,
            _ => documentIcon
        };
        var info = new StockIconInfo
        {
            Size = (uint)Marshal.SizeOf<StockIconInfo>()
        };
        Marshal.ThrowExceptionForHR(SHGetStockIconInfo(id, systemIndexFlag, ref info));
        return info.SystemImageIndex;
    }

    // SHSTOCKICONINFO. The path is a fixed buffer of UTF-16 units, so the struct is blittable.
    [StructLayout(LayoutKind.Sequential)]
    struct StockIconInfo
    {
        public uint Size;
        public IntPtr Icon;
        public int SystemImageIndex;
        public int IconIndex;
        public PathBuffer Path;

        [InlineArray(260)]
        public struct PathBuffer
        {
            ushort first;
        }
    }

    [LibraryImport("shell32.dll")]
    private static partial int SHGetStockIconInfo(uint id, uint flags, ref StockIconInfo info);

    // This PC's right-click menu in the folder tree: Explorer's entries for it, less Delete and
    // Rename.
    [Test]
    public async Task ThisPCMenu()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false
        };
        var drive = Path.GetDirectoryName(fixture.Root)!;
        using var tree = new FolderTree(settings, new([], [], ShowComputer: true, _ => "", [drive]));
        _ = tree.Handle;
        var thisPC = tree.Nodes.Cast<TreeNode>().Last();

        await Verify(QuickMenu.Build(LodeActions.ForMenu(tree.ThisPCCommands(thisPC), settings), () => { }, _ => { }));
    }

    // See more, at the end of the actions bar, with a file selected.
    [Test]
    public async Task SeeMore()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture);
        form.ActiveView!.Reveal(fixture.At("notes.aleph"));
        await Pump.Loaded(form.ActiveView);

        await Verify(QuickMenu.Build(form.ActionsBar.OverflowCommands(Point.Empty), null, _ => { }));
    }

    // Right-clicking the actions bar's Git drop-down, which has every git action nested in it.
    [Test]
    public async Task BarMenu()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture);

        await Verify(QuickMenu.Build(form.ActionsBar.MenuCommands("Git"), null, _ => { }));
    }

    // The ⋯ menu at the right of the address bar.
    [Test]
    public async Task WindowMenu()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture);

        await Verify(QuickMenu.Build(form.Commands.Menu(), null, _ => { }));
    }

    // The ⋯ menu in dark, its shortcuts in their gray: Windows Forms' toolbar drawing darkened a
    // light colour that isn't one of the system's there, as though for a light menu, which drew
    // them in a gray that barely read on the dark menu.
    [Test]
    public async Task WindowMenuDark()
    {
        using var dark = new DarkMode();
        using var fixture = Fixture.Create();
        using var form = await Show(fixture);

        await Verify(QuickMenu.Build(form.Commands.Menu(), null, _ => { }));
    }

    // Right-clicking a column header, with Size hidden.
    [Test]
    public async Task ColumnMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(
            fixture.Root,
            new()
            {
                ShowHidden = false,
                HiddenColumns = ["Size"]
            });

        await Verify(view.HeaderMenu(clickedColumn: 1));
    }

    // Ctrl+Shift+P, with "close" typed, on the middle of three tabs.
    [Test]
    public async Task CommandPalette()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture);
        form.AddTab(fixture.At("Docs"), true);
        form.AddTab(fixture.At("Source"), false);
        using var palette = new CommandPalette(form.Commands.Palette())
        {
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            Search = "close"
        };
        palette.Show();
        Application.DoEvents();

        await Verify(palette);
    }

    // The status bar's branches, as clicking the branch shows them, each saying how long ago it
    // was committed to.
    [Test]
    public Task BranchPickerTest() =>
        VerifyPicker(BranchPickerTests.Listing, ages: true);

    // As BranchPickerTest, History switched to dates: the date each was committed to.
    [Test]
    public Task BranchPickerDates() =>
        VerifyPicker(BranchPickerTests.Listing, ages: false);

    // A name too long for it even widened, cut short as GitHub Desktop cuts one, how long ago
    // whole beside it.
    [Test]
    public Task BranchPickerLongNames() =>
        VerifyPicker(BranchPickerTests.LongNames, ages: true);

    // As BranchPickerLongNames with dates, which, wider, leave the name less room.
    [Test]
    public Task BranchPickerLongNamesDates() =>
        VerifyPicker(BranchPickerTests.LongNames, ages: false);

    static async Task VerifyPicker(GitBranches.Listing listing, bool ages)
    {
        BranchPicker.Time = new Clock(new(2026, 11, 21, 12, 0, 0, TimeSpan.Zero));
        try
        {
            using var picker = new BranchPicker
            {
                Location = new(-20000, -20000),
                Ages = ages
            };
            picker.Show();
            await picker.Fill(Task.FromResult(listing));
            Application.DoEvents();

            await Verify(picker);
        }
        finally
        {
            BranchPicker.Time = TimeProvider.System;
        }
    }

    // The worktree drop-up, as OfficeHost had it: the main worktree, and one a coding agent added
    // inside it with a change and commits yet to be published, then others beside it.
    [Test]
    public async Task WorktreePickerTest()
    {
        using var picker = new WorktreePicker(WorktreePickerTests.Main)
        {
            Location = new(-20000, -20000)
        };
        picker.Show();
        await picker.Fill(Task.FromResult(WorktreePickerTests.Listing));
        picker.ShowState(WorktreePickerTests.Main, new("main", "ddb0cf9", 0, 0, []));
        picker.ShowState(WorktreePickerTests.Agent, WorktreePickerTests.AgentState);
        picker.ShowState(@"C:\Code\OfficeHost-sharepoint", WorktreePickerTests.SharepointState);
        Application.DoEvents();

        await Verify(picker);
    }

    static async Task<FolderView> Open(string path, Settings settings)
    {
        var view = new FolderView(settings, noPlaces);
        view.Navigate(path);
        await Pump.Loaded(view);
        return view;
    }

    static async Task<MainForm> Show(Fixture fixture)
    {
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var form = new QuietForm([fixture.Root], new(), places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        await Pump.Loaded(form.ActiveView!);
        return form;
    }

    sealed class QuietForm(string[] arguments, Settings settings, Places places) :
        MainForm(arguments, settings, places)
    {
        protected override bool ShowWithoutActivation => true;
    }
}
#endif
