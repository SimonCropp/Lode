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

    public string Root { get; }

    public FakeHead Head { get; } = new();

    public Settings Settings { get; } = new();

    public Browser Browser { get; }

    public DateTime Clock { get; set; } = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The commands taken to have been started, which the status line reads. The test's own,
    /// rather than the log every window in the process shares, which another test may be
    /// drawing from.
    /// </summary>
    public List<ActionLog.Entry> Actions { get; } = [];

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

    TestWindow(string holder, string? name, IHead? head, Work? work)
    {
        this.holder = holder;
        if (Directory.Exists(holder))
        {
            Directory.Delete(holder, true);
        }

        var root = name == null ? holder : Path.Combine(holder, name);
        Root = root;
        Build();
        Browser = new(
            head ?? Head,
            work ?? Work.Inline,
            Settings,
            [
                Place.Heading("Favourites"),
                new("Home", root, "house"),
                new("docs", Path.Combine(root, "docs"), "doc"),
                Place.Heading("Locations"),
                new("repo", Path.Combine(root, "repo"), "externaldrive")
            ],
            root,
            (_, _) => State,
            () => Clock,
            () => Actions);
        Browser.Open([root]);
    }

    /// <param name="head">
    /// The platform, where it is not to be the test's own: the renderer, for a picture of the
    /// window with text as wide as AppKit draws it.
    /// </param>
    /// <param name="name">
    /// What the folder shown is called, which its tab reads. The test's own name where it is not
    /// given, which is as good as any to a test that only reads the rows.
    /// </param>
    /// <param name="work">
    /// How a folder is read, where it is not to be where the test stands: held until the test
    /// says, for one that is about a folder still being read.
    /// </param>
    public static TestWindow Open(IHead? head = null, string? name = null, Work? work = null, [CallerFilePath] string file = "", [CallerMemberName] string member = "") =>
        new(Path.Combine(Path.GetTempPath(), "LodeMacTests", $"{Path.GetFileNameWithoutExtension(file)}.{member}"), name, head, work);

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
        Browser.Draw().Items[^1] is { Kind: ItemKind.Text, Flags: ItemFlags.Right } last ? last.Text : "";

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
        var items = Browser.Draw().Items.Where(_ => _.Text == text && _.Kind is ItemKind.Text or ItemKind.Symbol).ToList();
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
    }

    public void RightClick(string text)
    {
        var point = Find(text);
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

    public void Key(int code, InputModifiers modifiers = InputModifiers.None, string text = "")
    {
        Browser.Draw();
        Browser.Handle(new(InputKind.Key, code, Modifiers: modifiers, Text: text));
    }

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

    public void Dispose()
    {
        try
        {
            Directory.Delete(holder, true);
        }
        catch (IOException)
        {
            // Left for the next run of the test, which starts by deleting it.
        }
    }
}
