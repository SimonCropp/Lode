/// <summary>
/// The Changes and History panes in a window of their own, beside a stand-in for the list: what
/// asking for one does outside a repository and where it has to slide out, Escape, a state read
/// again with no watch on the repository, the widths dragged to kept, a tab hovered, a pane slid
/// out staying out while its window isn't in front, and the slide itself.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class GitPanesPlacingTests
{
    // How wide the window is, at 100% scale, for each place the panes go: none beside the list,
    // one, and both.
    const int narrow = 800;
    const int medium = 1100;
    const int wide = 1500;

    // Outside a repository, asking for a pane, by its keys, from elsewhere or slid out, shows none.
    [Test]
    public async Task NothingAskedForOutsideARepository()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);

        window.Panes.Toggle(GitPane.Changes);
        window.Panes.Show(GitPane.History, focus: true);
        window.Panes.Float(GitPane.Changes, focus: false);

        await Assert.That(window.Panes.Describe()).IsEqualTo("No repository");
        await Assert.That(window.Panes.Floating).IsNull();
        await Assert.That(window.Panes.ChangesPane.Visible).IsFalse();
        await Assert.That(window.Panes.HistoryPane.Visible).IsFalse();
    }

    // With no room beside the list, a pane asked for slides out, and asked for again stays out
    // where it is. Escape in it slides it back; Escape in a pane beside the list gives the focus
    // back to the list.
    [Test]
    public async Task ShownWhereThereIsNoRoomAndEscaped()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var history = panes.HistoryPane;

        panes.Show(GitPane.History, focus: false);
        var shown = panes.Describe();
        var outAt = history.Left;
        var edge = window.Host.Width - history.Width;
        panes.Float(GitPane.History, focus: false);
        var again = (panes.Describe(), history.Left);
        Escape(history);
        var escaped = panes.Describe();
        window.Resize(medium);
        panes.Show(GitPane.Changes, focus: false);
        Escape(panes.ChangesPane);

        await Assert.That(shown).IsEqualTo("Docs: narrow, Changes hidden, History slid out, strip Changes (6) and History");
        await Assert.That(outAt).IsEqualTo(edge);
        await Assert.That(again).IsEqualTo((shown, outAt));
        await Assert.That(escaped).IsEqualTo("Docs: narrow, Changes hidden, History hidden, strip Changes (6) and History");
        await Assert.That(panes.Describe()).IsEqualTo("Docs: medium, Changes showing, History hidden, strip hidden");
        await Assert.That(window.ListFocused).IsEqualTo(1);
    }

    // With room beside the list, a pane asked to slide out shows there instead, its tab chosen;
    // with room for both, there are no tabs to choose, so choosing one changes nothing.
    [Test]
    public async Task SlidOutWhereThereIsRoom()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(medium);
        await window.ShowRepo("Docs");
        var panes = window.Panes;

        panes.Float(GitPane.History, focus: false);
        var chosen = panes.Describe();
        window.Resize(wide);
        window.Settings.SetPaneTab(window.Repo("Docs"), GitPane.Changes);
        panes.ChooseTab(GitPane.History);

        await Assert.That(chosen).IsEqualTo("Docs: medium, Changes hidden, History showing, strip hidden");
        await Assert.That(panes.Floating).IsNull();
        await Assert.That(panes.Describe()).IsEqualTo("Docs: wide, Changes beside, History beside, strip hidden");
        await Assert.That(window.Settings.PaneTabOf(window.Repo("Docs"))).IsEqualTo(GitPane.Changes);
    }

    // With no watch on the repository, a state read again that differs, after F5 say, is what
    // says it changed: Changes reads it again, and History too where the commit, the branch or
    // how far it is ahead or behind differ. The same state again reads nothing.
    [Test]
    public async Task AStateReadAgainWithNoWatch()
    {
        using var stubs = new PaneStubs();
        var changesRead = 0;
        var historyRead = 0;
        ChangesPane.Read = (_, _) =>
        {
            Interlocked.Increment(ref changesRead);
            return new("main", true, false, PaneStubs.Files);
        };
        HistoryPane.ReadCommits = (_, skip, count, _, _) =>
        {
            Interlocked.Increment(ref historyRead);
            return PaneStubs.History.Skip(skip).Take(count).ToList();
        };
        using var window = new Window(wide);
        var state = State(ahead: 1, files: 6);
        await window.ShowRepo("Docs", state);
        var reads = new List<(int Changes, int History)>();

        foreach (var next in (GitState[]) [state, state with { Files = Files(5) }, state with { Files = Files(5), Ahead = 2 }])
        {
            var (changesBefore, historyBefore) = (changesRead, historyRead);
            window.Panes.ShowRepo(window.Repo("Docs"), next);
            await window.Read();
            reads.Add((changesRead - changesBefore, historyRead - historyBefore));
        }

        await Assert.That(reads).IsEquivalentTo([(0, 0), (1, 0), (1, 1)], CollectionOrdering.Matching);
        await Assert.That(window.Panes.Strip.Changes).IsEqualTo(5);
        await Assert.That(window.Panes.HistoryPane.Header.ChangesCount).IsEqualTo(5);
    }

    // A repository outside the code folder is never heard, though the code folder is watched: a
    // state read again that differs says it changed, as with no watch at all, rather than the
    // panes waiting on a watch that never tells them.
    [Test]
    public async Task AStateReadAgainOfARepositoryOutsideTheCodeFolder()
    {
        using var stubs = new PaneStubs();
        var changesRead = 0;
        ChangesPane.Read = (_, _) =>
        {
            Interlocked.Increment(ref changesRead);
            return new("main", true, false, PaneStubs.Files);
        };
        using var code = Fixture.Create();
        using var window = new Window(wide);
        window.Settings.CodeDirectory = code.Root;
        GitCache.Watch(code.Root);
        try
        {
            var state = State(ahead: 1, files: 6);
            await window.ShowRepo("Docs", state);
            var before = changesRead;
            var changed = state with
            {
                Files = Files(5)
            };

            window.Panes.ShowRepo(window.Repo("Docs"), changed);
            await window.Read();

            await Assert.That(GitCache.IsWatching(code.Root)).IsTrue();
            await Assert.That(changesRead - before).IsEqualTo(1);
        }
        finally
        {
            GitCache.LetGo(code.Root);
        }
    }

    // The window narrowed past room for the pane the focus is in gives the focus back to the list.
    [Test]
    public async Task NarrowedWithTheFocusInAPane()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(medium);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        panes.Show(GitPane.Changes, focus: true);
        await Pump.Until(() => panes.ChangesPane.ContainsFocus);

        window.Resize(narrow);

        await Assert.That(panes.Describe()).IsEqualTo("Docs: narrow, Changes hidden, History hidden, strip Changes (6) and History");
        await Assert.That(window.ListFocused).IsEqualTo(1);
    }

    // From both beside the list to one, as a maximized window is snapped to half the screen, the
    // one left fills the column: its part kept the width it had beside the other, the pane running
    // past the window's edge, its commit button cut off.
    [Test]
    public async Task FromBothBesideToOneFillsTheColumn()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(2400);
        window.Settings.PaneWidth = 600;
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var changes = panes.ChangesPane;

        window.Settings.PaneWidth = 380;
        window.Resize(medium);

        var column = panes.ColumnSplit.Panel1;
        var right = window.Host.RectangleToClient(changes.RectangleToScreen(changes.ClientRectangle)).Right;
        await Assert.That(panes.Describe()).IsEqualTo("Docs: medium, Changes showing, History hidden, strip hidden");
        await Assert.That((changes.Bounds, right)).IsEqualTo((column.ClientRectangle, window.Host.Width));
    }

    // Left alone beside the list after both were, the pane still fills the column as the line
    // beside the list is dragged narrower: the least sizes of the two side by side kept the part
    // it is in at its width, the pane running past the window's edge, its commit button cut off.
    [Test]
    public async Task FromBothBesideToOneDraggedNarrowerFillsTheColumn()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(wide);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var changes = panes.ChangesPane;

        window.Resize(medium);
        Drag(panes.PaneSplit, 100);

        var column = panes.ColumnSplit.Panel1;
        var right = window.Host.RectangleToClient(changes.RectangleToScreen(changes.ClientRectangle)).Right;
        await Assert.That(panes.Describe()).IsEqualTo("Docs: medium, Changes showing, History hidden, strip hidden");
        await Assert.That(column.Width).IsEqualTo(panes.ColumnSplit.Width);
        await Assert.That((changes.Bounds, right)).IsEqualTo((column.ClientRectangle, window.Host.Width));
    }

    // The line beside the list dragged keeps the width it leaves a pane, half of it with the two
    // side by side; the line between them dragged keeps the share of the room it leaves Changes.
    // Both kept at 100% scale.
    [Test]
    public async Task WidthsDraggedToAreKept()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(wide);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var settings = window.Settings;

        Drag(panes.PaneSplit, -60);
        var bothWidth = settings.PaneWidth;
        var bothExpected = Logical(panes.PaneSplit, (panes.PaneSplit.Panel2.Width - panes.ColumnSplit.SplitterWidth) / 2);
        Drag(panes.ColumnSplit, 40);
        var column = panes.ColumnSplit;
        var share = Math.Round((double) column.SplitterDistance / (column.Width - column.SplitterWidth), 3);
        window.Resize(medium);
        Drag(panes.PaneSplit, 30);
        var oneExpected = Logical(panes.PaneSplit, panes.PaneSplit.Panel2.Width);

        await Assert.That(bothWidth).IsEqualTo(bothExpected);
        await Assert.That(settings.PaneSplit).IsEqualTo(share);
        await Assert.That(settings.PaneSplit).IsNotEqualTo(0.5);
        await Assert.That(settings.PaneWidth).IsEqualTo(oneExpected);
    }

    // The pointer passing over a tab, on its way to the window's edge say, doesn't slide its pane
    // out: only resting on it does, once the hover time has passed with the pointer still there,
    // which here it never is. The tab of the pane already out does nothing.
    [Test]
    public async Task ATabPassedOver()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var strip = panes.Strip;

        RaiseMouse(strip, "OnMouseMove", Middle(strip, GitPane.Changes));
        await Pump.For(TimeSpan.FromMilliseconds(SystemInformation.MouseHoverTime * 2 + 100));
        var passedOver = panes.Floating;
        RaiseMouse(strip, "OnMouseMove", Middle(strip, GitPane.History));
        RaiseMouse(strip, "OnMouseMove", new(strip.Width / 2, strip.Height - 2));
        panes.Float(GitPane.History, focus: false);
        RaiseMouse(strip, "OnMouseMove", Middle(strip, GitPane.History));
        await Pump.For(TimeSpan.FromMilliseconds(SystemInformation.MouseHoverTime * 2 + 100));

        await Assert.That(passedOver).IsNull();
        await Assert.That(panes.Floating).IsEqualTo(GitPane.History);
    }

    // A pane slid out stays out while its window isn't the one in front, as behind its Discard
    // question, however long the pointer is away from it.
    [Test]
    public async Task StaysOutWhileItsWindowIsNotInFront()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);
        await window.ShowRepo("Docs");
        var delay = GitPanes.RetractDelay;
        GitPanes.RetractDelay = TimeSpan.FromMilliseconds(1);
        try
        {
            window.Panes.Float(GitPane.Changes, focus: false);
            await Pump.For(TimeSpan.FromMilliseconds(400));

            await Assert.That(window.Panes.Floating).IsEqualTo(GitPane.Changes);
        }
        finally
        {
            GitPanes.RetractDelay = delay;
        }
    }

    // A pane slides out from the window's edge, fast then slowing, to where it stays out, and
    // back. The other slid out while one slides back ends that slide where it was going.
    [Test]
    public async Task ThePaneSlides()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);
        await window.ShowRepo("Docs");
        var panes = window.Panes;
        var changes = panes.ChangesPane;
        var history = panes.HistoryPane;
        var edge = window.Host.Width;
        GitPanes.SlideDuration = TimeSpan.FromMilliseconds(300);

        var lefts = new List<int>();
        panes.Float(GitPane.Changes, focus: false);
        var target = edge - changes.Width;
        await Pump.Until(
            () =>
            {
                lefts.Add(changes.Left);
                return changes.Left == target;
            });
        panes.Retract(animate: true);
        var retracting = changes.Left;
        panes.Float(GitPane.History, focus: false);
        var changesEnded = (changes.Left, changes.Visible);
        await Pump.Until(() => history.Left == edge - history.Width);

        if (SystemInformation.UIEffectsEnabled)
        {
            await Assert.That(lefts.Any(_ => _ > target && _ < edge)).IsTrue();
            await Assert.That(retracting).IsLessThan(edge);
        }

        await Assert.That(lefts).IsEquivalentTo(lefts.OrderDescending(), CollectionOrdering.Matching);
        await Assert.That(changesEnded).IsEqualTo((edge, false));
        await Assert.That(panes.Describe()).IsEqualTo("Docs: narrow, Changes hidden, History slid out, strip Changes (6) and History");
    }

    // The strip's labels chosen as they already are are neither saved nor told to other windows.
    [Test]
    public async Task StripLabelsChosenAsTheyAre()
    {
        using var stubs = new PaneStubs();
        using var window = new Window(narrow);
        var told = 0;
        window.Panes.StripLabelsChanged += () => told++;

        window.Panes.SetStripLabels(window.Settings.StripLabels);

        await Assert.That(told).IsEqualTo(0);
    }

    static GitState State(int ahead, int files) =>
        new("main", PaneStubs.History[0].Sha, ahead, 0, Files(files));

    static List<GitFile> Files(int count) =>
        PaneStubs.Files.Take(count).Select(_ => new GitFile(_.Path, _.Kind)).ToList();

    // Escape pressed in a pane, as its own keys take it.
    static void Escape(Control pane)
    {
        var method = pane.GetType().GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
        method.Invoke(pane, [new Message(), Keys.Escape]);
    }

    // The splitter dragged across by so many pixels, as the mouse drags it.
    static void Drag(SplitContainer split, int by)
    {
        var splitter = split.SplitterRectangle;
        var grip = new Point(splitter.Left + splitter.Width / 2, splitter.Top + splitter.Height / 2);
        var moved = grip with { X = grip.X + by };
        Send(split, 0x0201, grip);
        Send(split, 0x0200, moved);
        Send(split, 0x0202, moved);
        Application.DoEvents();
    }

    static void Send(Control control, int message, Point point) =>
        NativeMethods.SendMessage(control.Handle, message, 1, (point.Y << 16) | (point.X & 0xFFFF));

    static int Logical(Control control, int pixels) =>
        (int) Math.Round(pixels * 96.0 / control.DeviceDpi);

    static Point Middle(EdgeStrip strip, GitPane pane)
    {
        var bounds = strip.Tabs().Single(_ => _.Pane == pane).Bounds;
        return new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    // Raises the event as Windows Forms does on input, through the control's own handler of it.
    static void RaiseMouse(Control control, string handler, Point at) =>
        typeof(Control)
            .GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic, [typeof(MouseEventArgs)])!
            .Invoke(control, [new MouseEventArgs(MouseButtons.None, 0, at.X, at.Y, 0)]);

    // A window with the panes in it, beside a box standing in for the list, which the focus goes
    // back to, two folders of a fixture repositories, and git answered by PaneStubs.
    sealed class Window : IDisposable
    {
        Fixture fixture = Fixture.Create();
        QuietForm form;

        public GitPanes Panes { get; }
        public Settings Settings { get; }
        public Panel Host { get; } = new()
        {
            Dock = DockStyle.Fill
        };

        public int ListFocused { get; private set; }

        public Window(int width)
        {
            foreach (var name in (string[]) ["Docs", "Source"])
            {
                var git = fixture.At(name, ".git");
                Directory.CreateDirectory(git);
                File.SetAttributes(git, FileAttributes.Directory | FileAttributes.Hidden);
            }

            Settings = new()
            {
                CodeDirectory = fixture.Root
            };
            form = new()
            {
                ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual,
                Location = new(-20000, -20000),
                FormBorderStyle = FormBorderStyle.None,
                MaximumSize = new(10_000, 10_000)
            };
            Panes = new(form, Settings);
            var list = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true
            };
            Panes.FocusList = () =>
            {
                ListFocused++;
                list.Focus();
            };
            form.Controls.Add(Host);
            form.Controls.Add(Panes.Strip);
            Panes.Attach(Host, list);
            Resize(width);
            form.Show();
            Application.DoEvents();
        }

        public string Repo(string name) =>
            fixture.At(name);

        public Task ShowRepo(string name, GitState? state = null)
        {
            Panes.ShowRepo(Repo(name), state ?? State(ahead: 1, files: PaneStubs.Files.Count));
            return Read();
        }

        // The panes showing done reading.
        public async Task Read()
        {
            await Pump.Until(() => Panes.ChangesPane.Reading.IsCompleted && Panes.HistoryPane.Reading.IsCompleted);
            Application.DoEvents();
        }

        // As Windows sizes it, by its maximum size, so as wide as asked on CI's 1024 wide screen,
        // which WinForms would keep it to once it has a handle. With no border, its size is its
        // client area's.
        public void Resize(int width)
        {
            WindowSize.Set(form, form.LogicalToDeviceUnits(width), form.LogicalToDeviceUnits(600));
            Application.DoEvents();
        }

        public void Dispose()
        {
            Panes.Dispose();
            form.Dispose();
            fixture.Dispose();
        }
    }

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
