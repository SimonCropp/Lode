/// <summary>
/// A window over a folder made for the test, with a head that answers as the test says. The
/// folder stands in for the home folder, so the path shown starts at Home on any machine, and
/// reading it is done where the test stands, so a click's effect is there when the call returns.
/// </summary>
sealed class TestWindow : IDisposable
{
    static readonly DateTime modified = new(2025, 3, 14, 9, 26, 0);

    // The test's own folder, which the one shown is, or is in.
    string holder;

    // How the window reads a folder: where the test stands, unless the test said otherwise.
    Work work;

    // Whether the test's folders are this window's to delete: not those of one opened beside
    // another, which are the first's.
    bool owner = true;

    public string Root { get; }

    public FakeHead Head { get; } = new();

    /// <summary>
    /// Where what the test moves to the Trash goes.
    /// </summary>
    public string Trash => holder + ".trash";

    public Settings Settings { get; } = new();

    public Browser Browser { get; }

    /// <summary>
    /// Where the test's Lode.app is, or would be made, with the head it is a copy of beside it.
    /// </summary>
    public string Apps => holder + ".apps";

    /// <summary>
    /// The shell commands the window left to be run once Lode had gone.
    /// </summary>
    public List<string> AfterExit { get; } = [];

    /// <summary>
    /// Gives the window an app in Applications to make of itself, which is what puts the macOS
    /// page in Settings, with the fake head answering for which app macOS hands things to.
    /// </summary>
    /// <param name="made">Whether the app is there already.</param>
    /// <param name="running">Whether the window is taken to be running from it.</param>
    public LodeApp AddApp(bool made = false, bool running = false)
    {
        if (Directory.Exists(Apps))
        {
            Delete(Apps);
        }

        var source = Path.Combine(Apps, "head");
        Directory.CreateDirectory(source);
        System.IO.File.WriteAllText(Path.Combine(source, "Lode"), "program");
        System.IO.File.WriteAllText(Path.Combine(source, "Lode.dll"), "assembly");
        var bundle = new AppBundle(Path.Combine(Apps, "Lode.app"));
        var app = new LodeApp(bundle, running ? null : source, Head)
        {
            Running = running,
            Shim = Path.Combine(Apps, "lode"),
            AfterExit = AfterExit.Add
        };
        if (made)
        {
            bundle.Make(source, app.Setup([]));
        }

        Browser.App = app;
        return app;
    }

    public DateTime Clock { get; set; } = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The commands taken to have been started, which the status line reads. The test's own,
    /// rather than the log every window in the process shares, which another test may be
    /// drawing from.
    /// </summary>
    public List<ActionLog.Entry> Actions { get; } = [];

    // Whether the window reads the log the process shares, in place of the test's own.
    bool logged;

    /// <summary>
    /// What git is taken to say of the folder named repo, which holds a .git for it to be found by.
    /// </summary>
    public GitState State { get; set; } = new(
        "main",
        "0123456789abcdef",
        1,
        2,
        [
            new("notes.txt", GitChange.Modified),
            new("src/app.cs", GitChange.Untracked),
            new("src/old.cs", GitChange.Deleted)
        ]);

    /// <summary>
    /// What reads a repository in place of <see cref="State"/>, for a test whose repository is a
    /// real one, with git to ask.
    /// </summary>
    public GitState.Reader? Reader { get; set; }

    TestWindow(string holder, string? name, ITextMeasure? measure, Work? work)
    {
        this.holder = holder;
        if (Directory.Exists(holder))
        {
            Delete(holder);
        }

        var root = name == null ? holder : Path.Combine(holder, name);
        Root = root;
        Build();

        // The Trash, beside the test's folder: what goes to it can be put back by an undo.
        Head.TrashFolder = Trash;
        if (Directory.Exists(Trash))
        {
            Delete(Trash);
        }

        Head.Measure = measure;
        this.work = work ?? Work.Inline;
        Browser = Make();
        Browser.Open([root]);
    }

    // Another window of the same test: over the same folders, with the same settings, and the
    // same head to answer for it.
    TestWindow(TestWindow first, Browser browser)
    {
        holder = first.holder;
        Root = first.Root;
        Head = first.Head;
        Settings = first.Settings;
        Actions = first.Actions;
        work = first.work;
        owner = false;
        Browser = browser;
    }

    Browser Make() =>
        new(
            Head,
            work,
            Settings,
            [
                Place.Heading("Favourites"),
                new("Home", Root, "house"),
                new("docs", Path.Combine(Root, "docs"), "doc"),
                Place.Heading("Locations"),
                new("repo", Path.Combine(Root, "repo"), "externaldrive")
            ],
            Root,
            Read,
            () => Clock,
            ReadActions)
        {
            // No editor installed, whatever the machine the tests run on has: a test of them
            // says which there are.
            Editors = new(["/Applications"], static _ => false),
            ListFolder = List
        };

    /// <summary>
    /// Another window over the same folders, with no tabs yet: one of several, for a test of
    /// them. It has this one's settings, its clock and what git is taken to say, and the same
    /// head answers for it.
    /// </summary>
    public TestWindow Another() =>
        new(this, Make());

    /// <param name="measure">
    /// What says how wide text is, where it is not to be the test's own head: the renderer, for a
    /// picture of the window with text as wide as AppKit draws it. The head is the test's own for
    /// all else, whoever measures.
    /// </param>
    /// <param name="name">
    /// What the folder shown is called, which its tab reads. The test's own name where it is not
    /// given, which is as good as any to a test that only reads the rows.
    /// </param>
    /// <param name="work">
    /// How a folder is read, where it is not to be where the test stands: held until the test
    /// says, for one that is about a folder still being read.
    /// </param>
    /// <param name="under">
    /// Where the test's folder is made, for a test that shows a path whole and so needs it to be
    /// the same on every machine. The temp folder where it is not given, which on a Mac is
    /// reached through a link, /var being one to /private/var: git says where a worktree is by
    /// the path with the link followed, and the window has it as the folder is reached.
    /// </param>
    public static TestWindow Open(ITextMeasure? measure = null, string? name = null, Work? work = null, string? under = null, [CallerFilePath] string file = "", [CallerMemberName] string member = "") =>
        new(Path.Combine(under ?? Path.GetTempPath(), "LodeMacTests", $"{Path.GetFileNameWithoutExtension(file)}.{member}"), name, measure, work);

    /// <summary>
    /// Has the window read the log of commands the process shares, in place of
    /// <see cref="Actions"/>, emptied first, as it is again when the window goes: for a test
    /// that runs a command for real, which is in that log and nowhere else. The log is one for
    /// every such test, so they take turns: [NotInParallel(nameof(ActionLog))].
    /// </summary>
    public void ReadTheLog()
    {
        ActionLog.Reset();
        logged = true;
    }

    IReadOnlyList<ActionLog.Entry> ReadActions()
    {
        if (logged)
        {
            return ActionLog.Entries;
        }

        return Actions;
    }

    GitState? Read(string repo, Cancel cancel)
    {
        if (Reader is { } reader)
        {
            return reader(repo, cancel);
        }

        return State;
    }

    /// <summary>
    /// The folders macOS is taken to keep from Lode, as it does the Desktop once asked about it
    /// and told Don't Allow: listing one throws what .NET does for that. One taken out has since
    /// been allowed.
    /// </summary>
    public HashSet<string> Refused { get; } = new(StringComparer.Ordinal);

    IEnumerable<FileSystemInfo> List(string folder)
    {
        if (Refused.Contains(folder))
        {
            throw new UnauthorizedAccessException($"Access to the path '{folder}' is denied.", new IOException("Operation not permitted", 1));
        }

        return FolderListing.Everything(folder);
    }

    // Git's objects are read only, which on Windows is enough to stop a folder being deleted.
    static void Delete(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                System.IO.File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Directory.Delete(folder, true);
    }

    void Build()
    {
        Folder("docs");
        File("docs/guide.md", 2_048);
        Folder("repo");
        Folder("repo/.git");
        Folder("repo/src");
        File("repo/src/app.cs", 300);
        File("repo/notes.txt", 120);
        File("repo/readme.md", 4_096);
        File(".hidden", 10);
        File("build.sh", 512);
        File("notes.txt", 1_536);
        File("photo 2.png", 250_000);
        File("photo 10.png", 1_250_000);
    }

    public string Folder(string relative)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relative));
        Directory.CreateDirectory(path);
        Directory.SetLastWriteTime(path, modified);
        Hide(path);
        return path;
    }

    public string File(string relative, int size)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relative));
        System.IO.File.WriteAllBytes(path, new byte[size]);
        System.IO.File.SetLastWriteTime(path, modified);
        Hide(path);
        // Writing the file changed its folder's date.
        Directory.SetLastWriteTime(Path.GetDirectoryName(path)!, modified);
        return path;
    }

    // A name that starts with a dot is hidden on a Mac by that alone. On Windows it has to be
    // said, for the folder to read the same there.
    static void Hide(string path)
    {
        if (OperatingSystem.IsWindows() &&
            Path.GetFileName(path).StartsWith('.'))
        {
            System.IO.File.SetAttributes(path, System.IO.File.GetAttributes(path) | FileAttributes.Hidden);
        }
    }

    public BrowserTab Tab => Browser.Tab;

    /// <summary>
    /// The names shown, in the order shown.
    /// </summary>
    public string Names => string.Join(", ", Tab.Entries.Select(_ => _.Name));

    public string Selected => string.Join(", ", Tab.Entries.Where(_ => Tab.Selected.Contains(_.FullPath)).Select(_ => _.Name));

    /// <summary>
    /// The folder shown, from the home folder, with / between its parts on any platform.
    /// </summary>
    public string Where => Path.GetRelativePath(Root, Tab.Folder).Replace('\\', '/');

    /// <summary>
    /// What the right of the status line says: the commands under way, or how the last one
    /// ended. It is the last thing drawn, and set against the right, where it says anything.
    /// </summary>
    public string Status =>
        Items()[^1] is {Kind: ItemKind.Text, Flags: ItemFlags.Right} last ? last.Text : "";

    /// <summary>
    /// The picker over the window, as drawn: a line to each line of it, what is on a line set
    /// apart by two spaces, a symbol by its name in brackets, and the row the keyboard is on
    /// marked with an arrow. Empty with none up.
    /// </summary>
    public string Picker()
    {
        var items = Items();
        var scrim = items.FindIndex(_ => _ is {Kind: ItemKind.Fill, Color: 0x59000000});
        if (scrim < 0)
        {
            return "";
        }

        var over = items.Skip(scrim + 1).ToList();
        var lit = over
            .Where(_ => _.Kind == ItemKind.Fill && _.Color == Palette.Light.Selection && _.Bounds.Height < 30)
            .Select(_ => _.Bounds)
            .ToList();
        var lines = over
            .Where(_ => _.Kind is ItemKind.Text or ItemKind.Symbol && _.Text.Length > 0)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(Line);
        return string.Join('\n', lines);

        string Line(IGrouping<int, CanvasItem> line)
        {
            var parts = line
                .OrderBy(_ => _.Bounds.X)
                .Select(Part);
            var mark = "  ";
            if (lit.Any(_ => _.Top <= line.Key && line.Key <= _.Bottom && _.Width > 200))
            {
                mark = "> ";
            }

            return $"{mark}{string.Join("  ", parts)}".TrimEnd();
        }

        static string Part(CanvasItem item)
        {
            if (item.Kind == ItemKind.Symbol)
            {
                return $"[{item.Text}]";
            }

            return item.Text;
        }
    }

    /// <summary>
    /// The git pane at the window's right, as drawn: a line to each line of it, what is on a
    /// line set apart by two spaces, a symbol by its name in brackets, a box not ticked as
    /// empty brackets and one ticked in part as a dash in them, and the line picked marked
    /// with an arrow. Empty with none shown.
    /// </summary>
    public string Pane()
    {
        var items = Items();
        var bounds = Browser.PaneBounds;
        if (bounds.Width < 1)
        {
            return "";
        }

        var within = items
            .Where(_ => bounds.Contains(_.Bounds.X + _.Bounds.Width / 2, _.Bounds.Y + _.Bounds.Height / 2))
            .ToList();
        var lit = within
            .Where(_ => _ is {Kind: ItemKind.Fill, Radius: 5} && _.Color == Palette.Light.Selection && _.Bounds.Width > 100)
            .Select(_ => _.Bounds)
            .ToList();
        var ticks = within
            .Where(_ => _ is {Kind: ItemKind.Symbol, Text: "checkmark"})
            .Select(_ => _.Bounds)
            .ToList();
        var lines = within
            .Where(IsShown)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(Line);
        return string.Join('\n', lines);

        bool IsShown(CanvasItem item) =>
            item.Kind is ItemKind.Text or ItemKind.Symbol && item.Text.Length > 0 ||
            IsBox(item) ||
            IsDashed(item);

        // A box to tick, not ticked: one ticked is filled, with its tick drawn in it.
        static bool IsBox(CanvasItem item) =>
            item is {Kind: ItemKind.Stroke, Bounds: {Width: 14, Height: 14}};

        // One filled with no tick in it has a dash: only some of what it stands for is ticked.
        bool IsDashed(CanvasItem item) =>
            item is {Kind: ItemKind.Fill, Bounds: {Width: 14, Height: 14}} &&
            !ticks.Any(_ => item.Bounds.Contains(_));

        string Line(IGrouping<int, CanvasItem> line)
        {
            var parts = line
                .OrderBy(_ => _.Bounds.X)
                .Select(Part);
            var mark = "  ";
            if (lit.Any(_ => _.Top <= line.Key && line.Key <= _.Bottom))
            {
                mark = "> ";
            }

            return $"{mark}{string.Join("  ", parts)}".TrimEnd();
        }

        string Part(CanvasItem item)
        {
            if (IsBox(item))
            {
                return "[ ]";
            }

            if (IsDashed(item))
            {
                return "[-]";
            }

            if (item.Kind == ItemKind.Symbol)
            {
                return $"[{item.Text}]";
            }

            return item.Text;
        }
    }

    /// <summary>
    /// The diff shown in place of the rows, as drawn: a line to each line of it, what is on a
    /// line set apart by two spaces, a symbol by its name in brackets, a box not ticked as
    /// empty brackets and one ticked in part as a dash in them, and a picture as its side's
    /// name. Empty with none shown.
    /// </summary>
    public string Diff()
    {
        var items = Browser.Draw().Items;
        if (!Browser.ShowingDiff)
        {
            return "";
        }

        var bounds = Browser.DiffBounds;
        var within = items
            .Where(_ => bounds.Contains(_.Bounds.X + _.Bounds.Width / 2, _.Bounds.Y + _.Bounds.Height / 2))
            .ToList();
        var ticks = within
            .Where(_ => _ is {Kind: ItemKind.Symbol, Text: "checkmark"})
            .Select(_ => _.Bounds)
            .ToList();
        var lines = within
            .Where(IsShown)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(line => $"  {string.Join("  ", Joined(line.OrderBy(_ => _.Bounds.X)).Select(Part))}".TrimEnd());
        return string.Join('\n', lines);

        bool IsShown(CanvasItem item) =>
            item.Kind is ItemKind.Text or ItemKind.Symbol && item.Text.Length > 0 ||
            item.Kind == ItemKind.Image ||
            IsBox(item) ||
            IsDashed(item);

        // A line's code is drawn a run at a time, one for each colour, each where the one
        // before it ends or as many columns on as there are spaces between them: read back
        // as the one line they are.
        IEnumerable<CanvasItem> Joined(IEnumerable<CanvasItem> line)
        {
            var character = Browser.CodeCharacter(Head);
            CanvasItem? run = null;
            foreach (var item in line)
            {
                if (run is { } before &&
                    IsCode(before, character) &&
                    IsCode(item, character))
                {
                    var between = (item.Bounds.X - before.Bounds.X) / character - before.Text.Length;
                    var spaces = (int) Math.Round(between);
                    if (spaces >= 0 &&
                        Math.Abs(between - spaces) < 0.05f)
                    {
                        var text = $"{before.Text}{new string(' ', spaces)}{item.Text}";
                        run = before with
                        {
                            Text = text,
                            Bounds = before.Bounds with
                            {
                                Width = (text.Length + 2) * character
                            }
                        };
                        continue;
                    }
                }

                if (run is { } done)
                {
                    yield return done;
                }

                run = item;
            }

            if (run is { } last)
            {
                yield return last;
            }
        }

        // A run of code is left two columns more than its characters take.
        static bool IsCode(CanvasItem item, float character) =>
            item is {Kind: ItemKind.Text, Font: FontRole.Mono, Flags: ItemFlags.None} &&
            Math.Abs(item.Bounds.Width - (item.Text.Length + 2) * character) < 0.05f;

        static bool IsBox(CanvasItem item) =>
            item is {Kind: ItemKind.Stroke, Bounds: {Width: 12, Height: 12}};

        bool IsDashed(CanvasItem item) =>
            item is {Kind: ItemKind.Fill, Bounds: {Width: 12, Height: 12}} &&
            !ticks.Any(_ => item.Bounds.Contains(_));

        string Part(CanvasItem item)
        {
            if (IsBox(item))
            {
                return "[ ]";
            }

            if (IsDashed(item))
            {
                return "[-]";
            }

            if (item.Kind == ItemKind.Image)
            {
                return "[picture]";
            }

            if (item.Kind == ItemKind.Symbol)
            {
                return $"[{item.Text}]";
            }

            return item.Text;
        }
    }

    /// <summary>
    /// The titles of the rows' columns, in the order shown.
    /// </summary>
    public string Headers =>
        string.Join(" | ", Items().Where(_ => _ is {Kind: ItemKind.Text, Font: FontRole.Small, Bounds: {Y: 74, Height: 24}}).OrderBy(_ => _.Bounds.X).Select(_ => _.Text));

    /// <summary>
    /// What each row says in the column with a title, in the order shown.
    /// </summary>
    public string Cells(string title)
    {
        var items = Items();
        var header = items.First(_ => _ is {Kind: ItemKind.Text, Font: FontRole.Small, Bounds: {Y: 74, Height: 24}} && _.Text == title);
        var cells = Tab.Entries.Select((_, index) =>
        {
            var y = 98 + index * 24 - Tab.Scroll;
            return items.FirstOrDefault(item => item.Kind == ItemKind.Text && item.Bounds.Y == y && Math.Abs(item.Bounds.X - header.Bounds.X) < 30).Text ?? "";
        });
        return string.Join(" | ", cells);
    }

    public string Titles => string.Join(", ", Browser.Tabs.Select(_ => _.Title));

    /// <summary>
    /// What the left of the status line says: how many items, or how a search stands.
    /// </summary>
    public string Counted =>
        Items().Last(_ => _ is {Kind: ItemKind.Text, Font: FontRole.Small, Flags: ItemFlags.None, Bounds.X: 14} && _.Bounds.Bottom == Browser.Size.Height).Text;

    /// <summary>
    /// Waits for Find in Files to have searched everything, with what it found in the results.
    /// </summary>
    public async Task Searched()
    {
        await Browser.FindDone;
        Browser.Tick();
    }

    /// <summary>
    /// The sidebar, as drawn: a line to each heading and folder, a folder under another set in
    /// by two spaces a level, a symbol by its name in brackets, and the folder the tab shows
    /// marked with an arrow.
    /// </summary>
    public string Tree()
    {
        var items = Items();
        var bounds = Browser.SidebarBounds;
        var within = items
            .Where(_ => bounds.Contains(_.Bounds.X + _.Bounds.Width / 2, _.Bounds.Y + _.Bounds.Height / 2))
            .ToList();
        var lit = within
            .Where(_ => _ is {Kind: ItemKind.Fill, Radius: 5} && _.Color == Palette.Light.Current)
            .Select(_ => _.Bounds)
            .ToList();
        var lines = within
            .Where(_ => _.Kind is ItemKind.Text or ItemKind.Symbol && _.Text.Length > 0)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(Line);
        return string.Join('\n', lines);

        string Line(IGrouping<int, CanvasItem> line)
        {
            var parts = line
                .OrderBy(_ => _.Bounds.X)
                .ToList();
            var mark = "  ";
            if (lit.Any(_ => _.Top <= line.Key && line.Key <= _.Bottom))
            {
                mark = "> ";
            }

            // A folder's name is 40 points past where its line starts, and each level 14 more.
            var depth = 0;
            if (parts.Any(_ => _.Kind == ItemKind.Symbol && !_.Text.StartsWith("chevron")))
            {
                depth = (int) Math.Round((parts[^1].Bounds.X - 46) / 14);
            }

            return $"{mark}{new string(' ', depth * 2)}{string.Join("  ", parts.Select(Part))}".TrimEnd();
        }

        static string Part(CanvasItem item)
        {
            if (item.Kind == ItemKind.Symbol)
            {
                return $"[{item.Text}]";
            }

            return item.Text;
        }
    }

    /// <summary>
    /// Find in Files' strip, as drawn: a line to each of its lines, what is on a line set apart
    /// by two spaces, and a toggle that is on in brackets. Empty while it is closed.
    /// </summary>
    public string Strip()
    {
        var items = Items();
        var bounds = Browser.FindStrip;
        if (bounds.Height < 1)
        {
            return "";
        }

        var within = items
            .Where(_ => bounds.Contains(_.Bounds.X + _.Bounds.Width / 2, _.Bounds.Y + _.Bounds.Height / 2))
            .ToList();
        var lines = within
            .Where(_ => _.Kind == ItemKind.Text && _.Text.Length > 0)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(line => string.Join("  ", line.OrderBy(_ => _.Bounds.X).Select(Part)));
        return string.Join('\n', lines);

        // On, a toggle's words are in the colour of what is picked, and in small letters,
        // which no button's are.
        static string Part(CanvasItem item)
        {
            if (item.Font == FontRole.Small &&
                item.Color == Palette.Light.SelectedText)
            {
                return $"[{item.Text}]";
            }

            return item.Text;
        }
    }

    /// <summary>
    /// What Find in Files found, as the results tab draws it: a line to each row, what is on
    /// one set apart by two spaces, and the row the keyboard is on marked with an arrow. The
    /// test's own folder is taken out of the paths.
    /// </summary>
    public string Results()
    {
        var items = Items();
        var bounds = Browser.FoundArea;
        var within = items
            .Where(_ => bounds.Contains(_.Bounds.X + 1, _.Bounds.Y + _.Bounds.Height / 2))
            .ToList();
        var lit = within
            .Where(_ => _ is {Kind: ItemKind.Fill, Radius: 4} && _.Color == Palette.Light.Selection)
            .Select(_ => _.Bounds)
            .ToList();
        var lines = within
            .Where(_ => _.Kind == ItemKind.Text && _.Text.Length > 0)
            .GroupBy(_ => (int) Math.Round(_.Bounds.Y + _.Bounds.Height / 2))
            .OrderBy(_ => _.Key)
            .Select(Line);
        return string.Join('\n', lines)
            .Replace(Root, "{root}")
            .Replace('\\', '/');

        string Line(IGrouping<int, CanvasItem> line)
        {
            var mark = "  ";
            if (lit.Any(_ => _.Top <= line.Key && line.Key <= _.Bottom))
            {
                mark = "> ";
            }

            return $"{mark}{string.Join("  ", line.OrderBy(_ => _.Bounds.X).Select(_ => _.Text))}".TrimEnd();
        }
    }

    /// <summary>
    /// Writes a file of the test's with words in it, for what looks inside files.
    /// </summary>
    public string Write(string relative, string text)
    {
        var path = Path.GetFullPath(Path.Combine(Root, relative));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        System.IO.File.SetLastWriteTime(path, modified);
        Directory.SetLastWriteTime(Path.GetDirectoryName(path)!, modified);
        return path;
    }

    /// <summary>
    /// The window drawn, with the test's own folder, which is somewhere else on every machine,
    /// taken out of the paths in it.
    /// </summary>
    public string Svg() =>
        SvgWriter.Write(Browser.Draw(), Head)
            .Replace(Root, "{root}")
            .Replace('\\', '/');

    /// <summary>
    /// The names a drawing of the window shows as picked: those in the colour a picked row's
    /// text is, of the names, which alone are cut short in the middle.
    /// </summary>
    public static string PickedIn(Canvas canvas) =>
        string.Join(", ", canvas.Items.Where(_ => _.Flags == ItemFlags.TruncateMiddle && _.Color == Palette.Light.SelectedText).Select(_ => _.Text));

    // The middle of the first thing drawn with a text: a row's name, a header, a symbol's name.
    // The rows are drawn first, so a file's name finds its row before a tab of the same name.
    public PointF Find(string text, bool last = false)
    {
        var items = Items().Where(_ => _.Text == text && _.Kind is ItemKind.Text or ItemKind.Symbol).ToList();
        if (items.Count == 0)
        {
            throw new InvalidOperationException($"Nothing drawn reads \"{text}\".");
        }

        var bounds = (last ? items[^1] : items[0]).Bounds;
        return new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
    }

    public void Click(string text, int clicks = 1, InputModifiers modifiers = InputModifiers.None, bool last = false)
    {
        var point = Find(text, last);
        Browser.Handle(new(InputKind.MouseDown, X: point.X, Y: point.Y, Clicks: clicks, Modifiers: modifiers));
        Browser.Handle(new(InputKind.MouseUp, X: point.X, Y: point.Y, Modifiers: modifiers));
    }

    /// <summary>
    /// The button pressed on what reads <paramref name="text"/>, and held.
    /// </summary>
    public void Press(string text)
    {
        var point = Find(text);
        Browser.Handle(new(InputKind.MouseDown, X: point.X, Y: point.Y));
    }

    /// <summary>
    /// The files a drag begun now would carry, by their names: what the press held is on.
    /// </summary>
    public string Held => string.Join(", ", Browser.Draw().Drag.Select(Path.GetFileName));

    /// <summary>
    /// Presses on what reads <paramref name="from"/>, drags what that holds over what reads
    /// <paramref name="to"/>, and lets go there, as the renderer reports it. Returns what the
    /// window said letting go there would do, which is nothing where it would take no drop.
    /// </summary>
    public DropKind Drag(string from, string to, InputModifiers modifiers = InputModifiers.None, bool last = false)
    {
        Press(from);
        var carried = string.Join('\0', Browser.Draw().Drag);
        var point = Find(to, last);
        var drop = DragOver(carried, point, modifiers, 1);
        if (drop == DropKind.None)
        {
            Browser.Handle(new(InputKind.DragLeft));
        }
        else
        {
            Browser.Handle(new(InputKind.Drop, (int) drop, point.X, point.Y, Modifiers: modifiers, Value: 1, Text: carried));
        }

        Browser.Handle(new(InputKind.DragEnded));
        return drop;
    }

    /// <summary>
    /// Files dragged in from another app, over what reads <paramref name="to"/>, and let go
    /// there. Returns what the window said letting go there would do.
    /// </summary>
    public DropKind DragIn(IReadOnlyList<string> paths, string to, InputModifiers modifiers = InputModifiers.None, bool last = false)
    {
        var carried = string.Join('\0', paths);
        var point = Find(to, last);
        var drop = DragOver(carried, point, modifiers);
        if (drop == DropKind.None)
        {
            Browser.Handle(new(InputKind.DragLeft));
            return drop;
        }

        Browser.Handle(new(InputKind.Drop, (int) drop, point.X, point.Y, Modifiers: modifiers, Value: 0, Text: carried));
        return drop;
    }

    /// <summary>
    /// Files dragged to a point and held there. Returns what letting go would do.
    /// </summary>
    public DropKind DragOver(string carried, PointF point, InputModifiers modifiers = InputModifiers.None, int own = 0)
    {
        Browser.Handle(new(InputKind.DragOver, X: point.X, Y: point.Y, Modifiers: modifiers, Value: own, Text: carried));
        return Browser.Draw().Drop;
    }

    /// <summary>
    /// Rests the pointer on the middle of what reads <paramref name="text"/>, which is lit for it.
    /// </summary>
    public void Hover(string text, bool last = false) =>
        Browser.Pointer = Find(text, last);

    public void RightClick(string text, bool last = false)
    {
        var point = Find(text, last);
        Browser.Handle(new(InputKind.RightDown, X: point.X, Y: point.Y));
    }

    /// <summary>
    /// A click at a point found earlier, with the window not drawn again for it, so it is looked
    /// up in what was drawn before whatever the test has changed since.
    /// </summary>
    public void ClickAt(PointF point, int clicks = 1) =>
        Browser.Handle(new(InputKind.MouseDown, X: point.X, Y: point.Y, Clicks: clicks));

    public void RightClickAt(PointF point) =>
        Browser.Handle(new(InputKind.RightDown, X: point.X, Y: point.Y));

    /// <summary>
    /// A key, which goes to the box the keyboard is in where it is in one, as it does in the
    /// window, and otherwise to the window.
    /// </summary>
    public void Key(int code, InputModifiers modifiers = InputModifiers.None, string text = "")
    {
        var focused = Browser.Draw().Fields.Where(_ => _.Focused).ToList();
        if (focused.Count > 0)
        {
            TypeIn(focused[0], code, modifiers, text);
            return;
        }

        Browser.Handle(new(InputKind.Key, code, Modifiers: modifiers, Text: text));
    }

    // What the platform's own box makes of a key, as far as the window is told of it: what it
    // types or deletes is reported as all the box then says, and the keys a box has no use for
    // are handed on as keys, with no text. Escape and Tab from any box, and from one of a
    // single line Return, the arrows up and down, the page keys, Home and End.
    void TypeIn(CanvasField field, int code, InputModifiers modifiers, string text)
    {
        var command = modifiers.HasFlag(InputModifiers.Command);
        var said = field.Text;
        switch (code)
        {
            case KeyCodes.Delete:
                if (command)
                {
                    said = "";
                }
                else if (said.Length > 1 &&
                         char.IsLowSurrogate(said[^1]))
                {
                    said = said[..^2];
                }
                else if (said.Length > 0)
                {
                    said = said[..^1];
                }

                Changed(field, said);
                return;
            case KeyCodes.Escape or KeyCodes.Tab:
                Browser.Handle(new(InputKind.Key, code, Modifiers: modifiers));
                return;
            case KeyCodes.Return or KeyCodes.Enter:
                if (field.Multiline)
                {
                    Changed(field, $"{said}\n");
                    return;
                }

                Browser.Handle(new(InputKind.Key, KeyCodes.Return, Modifiers: modifiers));
                return;
            case KeyCodes.Up or KeyCodes.Down or KeyCodes.PageUp or KeyCodes.PageDown or KeyCodes.Home or KeyCodes.End:
                if (!field.Multiline)
                {
                    Browser.Handle(new(InputKind.Key, code, Modifiers: modifiers));
                }

                return;
        }

        if (text.Length > 0 &&
            !command &&
            !text.Any(char.IsControl))
        {
            Changed(field, said + text);
        }
    }

    void Changed(CanvasField field, string said)
    {
        if (said != field.Text)
        {
            Browser.Handle(new(InputKind.FieldChanged, field.Id, Text: said));
        }
    }

    /// <summary>
    /// A click into a box, as the platform reports one: the box is its own, and no press
    /// reaches the window.
    /// </summary>
    public void ClickInto(Browser.Typing box)
    {
        Browser.Draw();
        Browser.Handle(new(InputKind.FieldFocused, (int) box));
    }

    /// <summary>
    /// What a box to type in says, as the window was last told or last said. Null where it is
    /// not drawn.
    /// </summary>
    public string? Said(Browser.Typing box)
    {
        foreach (var field in Browser.Draw().Fields)
        {
            if (field.Id == (int) box)
            {
                return field.Text;
            }
        }

        return null;
    }

    // Everything drawn, with what each box to type in says as the text it is in the window,
    // where the box is the platform's own, over the content.
    List<CanvasItem> Items()
    {
        var canvas = Browser.Draw();
        var items = canvas.Items.ToList();
        foreach (var field in canvas.Fields)
        {
            if (field.Text.Length == 0)
            {
                continue;
            }

            if (!field.Multiline)
            {
                items.Add(new(ItemKind.Text, field.Bounds, field.Color, field.Text, field.Font));
                continue;
            }

            var lines = field.Text.Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                items.Add(new(ItemKind.Text, new(field.Bounds.X, field.Bounds.Y + index * 17, field.Bounds.Width, 17), field.Color, lines[index], field.Font));
            }
        }

        return items;
    }

    /// <summary>
    /// What each box to type in says, in the order they are drawn: the search box first.
    /// </summary>
    public IReadOnlyList<string> Fields() =>
        Browser.Draw().Fields.Select(_ => _.Text).ToList();

    public void Type(string text)
    {
        foreach (var character in text)
        {
            Key(0, text: character.ToString());
        }
    }

    public void Run(Browser.Command command)
    {
        Browser.Draw();
        Browser.Handle(new(InputKind.Command, (int) command));
    }

    /// <summary>
    /// Waits for the git command a test started to end, and any it led to, as a push origin
    /// refused leads to a pull.
    /// </summary>
    public async Task GitDone()
    {
        Task done;
        do
        {
            done = Browser.GitDone;
            await done.WaitAsync(TimeSpan.FromMinutes(2));
        } while (done != Browser.GitDone);
    }

    /// <summary>
    /// Waits for every command in the log to end, one started from the Actions panel among
    /// them, which <see cref="GitDone"/> knows nothing of, and for the window to have been told
    /// of one it started, then has the window look at the log, as its loop does each turn.
    /// </summary>
    public async Task ActionsDone()
    {
        var until = DateTime.UtcNow.AddMinutes(2);
        while (ActionLog.Entries.Any(_ => _.State == ActionLog.State.Running))
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("A command was still running after two minutes.");
            }

            await Task.Delay(20);
        }

        // The log has a command as ended before the window is told it has, and what the window
        // does once told is what a test goes on to look at: Replace puts what it replaced in
        // Find Results only after the folders it wrote to are read again.
        await GitDone();
        Browser.Tick();
    }

    public void Dispose()
    {
        if (!owner)
        {
            return;
        }

        if (logged)
        {
            ActionLog.Reset();
        }

        try
        {
            if (Directory.Exists(Trash))
            {
                Delete(Trash);
            }

            if (Directory.Exists(Apps))
            {
                Delete(Apps);
            }

            Delete(holder);
        }
        catch (IOException)
        {
            // Left for the next run of the test, which starts by deleting it.
        }
    }
}
