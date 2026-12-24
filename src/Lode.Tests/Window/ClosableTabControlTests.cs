[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public partial class ClosableTabControlTests
{
    const int leftButtonDown = 0x0201;
    const int leftButtonUp = 0x0202;
    const int mouseMove = 0x0200;

    [Test]
    public Task DraggingATabOffTheRowHandsItOver() =>
        VerifyDrag(tab => new(tab.Left + 10, 250));

    // Over the tab after it, it goes after that tab, and is handed nowhere.
    [Test]
    public Task DraggingATabAlongTheRowMovesIt() =>
        VerifyDrag(tab => new(tab.Right + 40, tab.Top + tab.Height / 2));

    // Less than the system's drag distance: a click that wobbled, not a drag.
    [Test]
    public Task AWobbleIsNotADrag() =>
        VerifyDrag(tab => new(tab.Left + 11, tab.Top + tab.Height / 2 + 1));

    static async Task VerifyDrag(Func<Rectangle, Point> releaseAt)
    {
        using var tabs = Create(out _);
        var draggedOff = new List<string>();
        tabs.TabDraggedOff += (page, _) => draggedOff.Add(page.Text);
        var tab = tabs.GetTabRect(1);
        var release = releaseAt(tab);

        Send(tabs, leftButtonDown, tab.Left + 10, tab.Top + tab.Height / 2);
        Send(tabs, mouseMove, release.X, release.Y);
        Send(tabs, leftButtonUp, release.X, release.Y);

        await Verify(
            new
            {
                draggedOff,
                tabs = tabs.TabPages.Cast<TabPage>().Select(_ => _.Text)
            });
    }

    // A tab before the one dragged, closed by Ctrl+W meanwhile, leaves the drag with the tab it
    // started on. One closed itself hands nothing over.
    [Test]
    public async Task ADragKeepsItsTabWhenAnotherCloses()
    {
        using var tabs = Create(out _);
        var draggedOff = new List<string>();
        tabs.TabDraggedOff += (page, _) => draggedOff.Add(page.Text);

        var second = tabs.GetTabRect(1);
        Send(tabs, leftButtonDown, second.Left + 10, second.Top + second.Height / 2);
        Send(tabs, mouseMove, second.Left + 10, 250);
        tabs.TabPages.RemoveAt(0);
        Send(tabs, leftButtonUp, second.Left + 10, 250);

        var third = tabs.GetTabRect(1);
        Send(tabs, leftButtonDown, third.Left + 10, third.Top + third.Height / 2);
        Send(tabs, mouseMove, third.Left + 10, 250);
        tabs.TabPages.RemoveAt(1);
        Send(tabs, leftButtonUp, third.Left + 10, 250);

        await Assert.That(draggedOff).IsEquivalentTo(["Second"]);
    }

    // Dragged along the row, the tab moves past each it crosses, right to the start, beyond the
    // first. It stays the tab selected all the while, with nothing saying the selection changed,
    // which would have the window show another tab, and every tab keeps its icon.
    [Test]
    public async Task DraggingATabAlongTheRowKeepsItSelected()
    {
        using var tabs = Create(out _);
        for (var index = 0; index < tabs.TabCount; index++)
        {
            tabs.SetIcon(tabs.TabPages[index], index + 1);
        }

        var third = tabs.GetTabRect(2);
        var middle = third.Top + third.Height / 2;
        Send(tabs, leftButtonDown, third.Left + 10, middle);
        var selectionChanges = 0;
        tabs.SelectedIndexChanged += (_, _) => selectionChanges++;
        tabs.Selecting += (_, _) => selectionChanges++;

        Send(tabs, mouseMove, tabs.GetTabRect(1).Left + 10, middle);
        var past = Texts(tabs);
        Send(tabs, mouseMove, 2, middle);
        Send(tabs, leftButtonUp, 2, middle);

        await Assert.That(past).IsEquivalentTo(["First", "Third", "Second"], CollectionOrdering.Matching);
        await Assert.That(Texts(tabs)).IsEquivalentTo(["Third", "First", "Second"], CollectionOrdering.Matching);
        await Assert.That(tabs.SelectedTab!.Text).IsEqualTo("Third");
        await Assert.That(selectionChanges).IsEqualTo(0);
        await Assert.That(tabs.TabPages.Cast<TabPage>().Select(tabs.IconOf)).IsEquivalentTo(new int?[] { 3, 1, 2 }, CollectionOrdering.Matching);
    }

    // Escape gives up on the drag, and the tab goes back where it was.
    [Test]
    public async Task EscapePutsTheTabBack()
    {
        const int keyDown = 0x0100;
        const int escape = 0x1B;
        using var tabs = Create(out _);
        var first = tabs.GetTabRect(0);
        var middle = first.Top + first.Height / 2;
        Send(tabs, leftButtonDown, first.Left + 10, middle);
        Send(tabs, mouseMove, tabs.GetTabRect(2).Left + 10, middle);
        var dragged = Texts(tabs);

        NativeMethods.SendMessage(tabs.Handle, keyDown, escape, IntPtr.Zero);
        Send(tabs, leftButtonUp, tabs.GetTabRect(2).Left + 10, middle);

        await Assert.That(dragged).IsEquivalentTo(["Second", "Third", "First"], CollectionOrdering.Matching);
        await Assert.That(Texts(tabs)).IsEquivalentTo(["First", "Second", "Third"], CollectionOrdering.Matching);
        await Assert.That(tabs.SelectedTab!.Text).IsEqualTo("First");
    }

    // A narrow tab dragged across a wide one moves past it once, when the pointer is far enough
    // across to be over the narrow one where it is put, and back once on the way back. Moved as
    // the pointer came onto the wide one, it was put beyond where the pointer was, the wide one
    // under the pointer in its place, and the next pixel moved it back: the two swapped at
    // every pixel across.
    [Test]
    public async Task DraggingANarrowTabAcrossAWideOneMovesItOnce()
    {
        using var tabs = Create(out _);
        tabs.TabPages[1].Text = "Second, named at length";
        Application.DoEvents();
        var narrow = tabs.GetTabRect(0);
        var wide = tabs.GetTabRect(1);
        var middle = narrow.Top + narrow.Height / 2;
        var orders = new List<string>();
        void MoveTo(int left)
        {
            Send(tabs, mouseMove, left, middle);
            var order = string.Join(", ", Texts(tabs));
            if (orders.Count == 0 ||
                orders[^1] != order)
            {
                orders.Add(order);
            }
        }

        Send(tabs, leftButtonDown, narrow.Left + 10, middle);
        for (var left = narrow.Left + 10; left < wide.Right; left++)
        {
            MoveTo(left);
        }

        for (var left = wide.Right - 1; left >= narrow.Left + 10; left--)
        {
            MoveTo(left);
        }

        Send(tabs, leftButtonUp, narrow.Left + 10, middle);

        await Assert.That(wide.Width).IsGreaterThan(narrow.Width * 2);
        await Assert.That(orders).IsEquivalentTo(
            [
                "First, Second, named at length, Third",
                "Second, named at length, First, Third",
                "First, Second, named at length, Third"
            ],
            CollectionOrdering.Matching);
    }

    // Where a tab dragged goes, a pixel at a time along a row of a narrow tab, 50 wide, a wide
    // one and another, and back: past each tab once, at the pixel where, put past it, the narrow
    // one is under the pointer, and nowhere else while the pointer stays where it is.
    [Test]
    public async Task ADraggedTabMovesOnceThePointerWouldBeOverIt()
    {
        List<int> widths = [50, 300, 80];
        var dragged = 0;
        var moves = new List<string>();
        var movedAgain = new List<int>();
        void MoveTo(int pointer)
        {
            var index = ClosableTabControl.DragIndex(Row(widths), dragged, pointer);
            if (index != dragged)
            {
                widths.RemoveAt(dragged);
                widths.Insert(index, 50);
                dragged = index;
                moves.Add($"{pointer}: {string.Join(' ', widths)}");
            }

            if (ClosableTabControl.DragIndex(Row(widths), dragged, pointer) != dragged)
            {
                movedAgain.Add(pointer);
            }
        }

        for (var pointer = 25; pointer < 430; pointer++)
        {
            MoveTo(pointer);
        }

        for (var pointer = 429; pointer >= 0; pointer--)
        {
            MoveTo(pointer);
        }

        await Assert.That(movedAgain).IsEmpty();
        await Assert.That(moves).IsEquivalentTo(
            [
                "300: 300 50 80",
                "380: 300 80 50",
                "349: 300 50 80",
                "49: 50 300 80"
            ],
            CollectionOrdering.Matching);
    }

    // A pointer that jumps, as a quick one does, takes the tab past every tab it has crossed,
    // but past the one it lands on only where the tab would then be under it; beyond them all,
    // the tab goes last, or first. A wide tab is under the pointer as soon as it comes onto a
    // narrower one.
    [Test]
    public async Task WhereADraggedTabGoes()
    {
        var row = Row([50, 300, 80]);

        await Assert.That(ClosableTabControl.DragIndex(row, 0, 49)).IsEqualTo(0);
        await Assert.That(ClosableTabControl.DragIndex(row, 0, 299)).IsEqualTo(0);
        await Assert.That(ClosableTabControl.DragIndex(row, 0, 300)).IsEqualTo(1);
        await Assert.That(ClosableTabControl.DragIndex(row, 0, 360)).IsEqualTo(1);
        await Assert.That(ClosableTabControl.DragIndex(row, 0, 380)).IsEqualTo(2);
        await Assert.That(ClosableTabControl.DragIndex(row, 0, 1000)).IsEqualTo(2);
        await Assert.That(ClosableTabControl.DragIndex(row, 2, 130)).IsEqualTo(2);
        await Assert.That(ClosableTabControl.DragIndex(row, 2, 129)).IsEqualTo(1);
        await Assert.That(ClosableTabControl.DragIndex(row, 2, 60)).IsEqualTo(1);
        await Assert.That(ClosableTabControl.DragIndex(row, 2, 49)).IsEqualTo(0);
        await Assert.That(ClosableTabControl.DragIndex(row, 2, -5)).IsEqualTo(0);
        await Assert.That(ClosableTabControl.DragIndex(row, 1, 49)).IsEqualTo(0);
        await Assert.That(ClosableTabControl.DragIndex(row, 1, 350)).IsEqualTo(2);
    }

    // The bounds of tabs side by side from the start of the row, each as wide as given.
    static List<Rectangle> Row(IEnumerable<int> widths)
    {
        var row = new List<Rectangle>();
        var left = 0;
        foreach (var width in widths)
        {
            row.Add(new(left, 0, width, 24));
            left += width;
        }

        return row;
    }

    // Painted while the selected tab, the last, is being taken out, dragged to another window
    // say: Windows Forms counts it gone before the window is told, so the window still has it
    // selected, past the tabs counted. Here the paint comes just as the window is told.
    [Test]
    public async Task PaintingWhileTheSelectedTabGoes()
    {
        using var tabs = Create(out _);
        tabs.SelectedIndex = 2;
        using var spy = new PaintOnDelete(tabs);

        tabs.TabPages.RemoveAt(2);

        await Assert.That(spy.Thrown).IsNull();
        await Assert.That(spy.Painted).IsTrue();
    }

    // Paints the tabs as the window is told to delete one, before it does.
    sealed class PaintOnDelete : NativeWindow, IDisposable
    {
        const int deleteItem = 0x1308;
        ClosableTabControl tabs;

        public PaintOnDelete(ClosableTabControl tabs)
        {
            this.tabs = tabs;
            AssignHandle(tabs.Handle);
        }

        public Exception? Thrown { get; private set; }
        public bool Painted { get; private set; }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == deleteItem)
            {
                try
                {
                    using var bitmap = new Bitmap(tabs.Width, tabs.Height);
                    using var graphics = Graphics.FromImage(bitmap);
                    tabs.PaintTabs(graphics);
                    Painted = true;
                }
                catch (Exception exception)
                {
                    Thrown = exception;
                }
            }

            base.WndProc(ref message);
        }

        public void Dispose() =>
            ReleaseHandle();
    }

    // A tab that isn't the one selected moves itself, and the selection stays where it was.
    [Test]
    public async Task MovingATabNotSelected()
    {
        using var tabs = Create(out _);
        tabs.SelectedIndex = 1;

        tabs.MoveTab(tabs.TabPages[0], 2);

        await Assert.That(Texts(tabs)).IsEquivalentTo(["Second", "Third", "First"], CollectionOrdering.Matching);
        await Assert.That(tabs.SelectedTab!.Text).IsEqualTo("Second");
    }

    // A tab from another window goes in between the two it was dropped between, on the row, and
    // at the end beyond the last, or anywhere off the row.
    [Test]
    public async Task WhereADroppedTabGoes()
    {
        using var tabs = Create(out _);
        var first = tabs.GetTabRect(0);
        var last = tabs.GetTabRect(2);
        var middle = first.Top + first.Height / 2;
        Point Screen(int left, int top) =>
            tabs.PointToScreen(new(left, top));

        await Assert.That(tabs.DropIndex(Screen(first.Left + 2, middle))).IsEqualTo(0);
        await Assert.That(tabs.DropIndex(Screen(first.Right - 2, middle))).IsEqualTo(1);
        await Assert.That(tabs.DropIndex(Screen(last.Left + 2, middle))).IsEqualTo(2);
        await Assert.That(tabs.DropIndex(Screen(last.Right + 40, middle))).IsEqualTo(3);
        await Assert.That(tabs.DropIndex(Screen(first.Left + 2, 250))).IsEqualTo(3);
    }

    // Renamed once it is selected, as the Diff tab is for the file it shows, a tab widens,
    // which can push it off past the arrows at the end of a row about full.
    [Test]
    public async Task ATabWidenedOutOfViewIsScrolledTo()
    {
        using var tabs = Create(out _);
        var diff = new TabPage("Diff");
        tabs.TabPages.Add(diff);
        tabs.SelectedTab = diff;
        Application.DoEvents();
        tabs.Width = tabs.GetTabRect(tabs.TabCount - 1).Right + 20;

        diff.Text = "Diff: Directory.Packages.props";
        Application.DoEvents();

        await AssertSelectedInView(tabs);
    }

    // Each tab is as wide as its own name needs, as Explorer's are: a long one, the Diff tab's
    // say, leaves the others as they were. None is too narrow for its name and the cross, and
    // the one shortest of room has but a pixel to spare.
    [Test]
    public async Task EachTabIsAsWideAsItsName()
    {
        using var tabs = Create(out _);
        await AssertEachTabIsAsWideAsItsName(tabs);
    }

    // So too in a font whose size in pixels isn't whole, as 10.5pt is at 125%, which is drawn
    // rounded up: Windows, laying the tabs out, measures the names as high as they are drawn,
    // rather than a pixel lower, each short by more the longer it is, every tab then given the
    // room the longest is short by.
    [Test]
    public async Task EachTabIsAsWideAsItsNameInAFontOfPartPixels()
    {
        // A third of a pixel over a whole one, at the scale Windows started at.
        using var font = new Font("Segoe UI", (13 + 1 / 3f) * 72 / NativeMethods.GetDpiForSystem());
        using var tabs = Create(out _);
        tabs.Font = font;
        await AssertEachTabIsAsWideAsItsName(tabs);
    }

    static async Task AssertEachTabIsAsWideAsItsName(ClosableTabControl tabs)
    {
        Application.DoEvents();
        var first = tabs.GetTabRect(0).Width;
        tabs.TabPages.Add("Diff: src/Excelsior.Benchmarks/BookReaderBenchmark.cs");
        Application.DoEvents();

        await Assert.That(tabs.GetTabRect(0).Width).IsLessThanOrEqualTo(first + 2);
        await Assert.That(tabs.GetTabRect(3).Width).IsGreaterThan(first * 3);
        var spare = Enumerable.Range(0, tabs.TabCount)
            .Select(_ => tabs.GetTabRect(_).Width - tabs.TabWidthOf(tabs.TabPages[_]))
            .ToList();
        await Assert.That(spare.Min()).IsBetween(0, 1);
    }

    // Narrowed, the row can leave the tab selected off past the arrows too.
    [Test]
    public async Task ATabNarrowedOutOfViewIsScrolledTo()
    {
        using var tabs = Create(out _);
        Application.DoEvents();
        tabs.SelectedIndex = 2;

        tabs.Width = tabs.GetTabRect(2).Right - 10;

        await AssertSelectedInView(tabs);
    }

    // The tab selected is whole between the start of the row and the arrows, and the row is
    // scrolled no further than that takes, as Windows scrolls it to a tab selected: one more tab
    // before it would push it past them.
    static async Task AssertSelectedInView(ClosableTabControl tabs)
    {
        var arrows = NativeMethods.FindWindowEx(tabs.Handle, IntPtr.Zero, "msctls_updown32", null);
        await Assert.That(arrows).IsNotEqualTo(IntPtr.Zero);
        await Assert.That(NativeMethods.GetWindowLong(arrows, NativeMethods.WindowStyle) & NativeMethods.WindowStyleVisible).IsNotEqualTo(0);

        NativeMethods.GetWindowRect(arrows, out var bounds);
        var end = tabs.PointToClient(new(bounds.Left, bounds.Top)).X;
        var tab = tabs.GetTabRect(tabs.SelectedIndex);
        await Assert.That(tab.Left).IsGreaterThanOrEqualTo(0);
        await Assert.That(tab.Right).IsLessThanOrEqualTo(end);
        var first = 0;
        while (tabs.GetTabRect(first).Left < 0)
        {
            first++;
        }

        if (first > 0)
        {
            await Assert.That(tab.Right + tabs.GetTabRect(first - 1).Width).IsGreaterThan(end);
        }
    }

    static List<string> Texts(TabControl tabs) =>
        tabs.TabPages.Cast<TabPage>().Select(_ => _.Text).ToList();

    static void Send(Control control, int message, int left, int top) =>
        NativeMethods.SendMessage(control.Handle, message, 1, (top << 16) | (left & 0xFFFF));

    [Test]
    public async Task ClickingACrossAsksToCloseThatTabWithoutSelectingIt()
    {
        using var tabs = Create(out var closed);
        var tab = tabs.GetTabRect(1);

        // The cross sits at the right-hand end of the tab.
        Click(tabs, tab.Right - 12, tab.Top + tab.Height / 2);

        await Verify(
            new
            {
                closed,
                selected = tabs.SelectedTab!.Text
            })
            .Snapshot(
                """
                {
                  closed: [
                    Second
                  ],
                  selected: First
                }
                """);
    }

    // Closing one tab after another by clicking where the cross is, each tab coming under the
    // pointer as the one before it goes: Windows makes the second of two quick clicks a double
    // click, which closes its tab as a click does.
    [Test]
    public async Task ASecondQuickClickOnACrossClosesItsTabToo()
    {
        const int leftButtonDoubleClick = 0x0203;
        using var tabs = Create(out var closed);
        var tab = tabs.GetTabRect(1);

        Send(tabs, leftButtonDoubleClick, tab.Right - 12, tab.Top + tab.Height / 2);

        await Assert.That(closed).IsEquivalentTo(["Second"]);
        await Assert.That(tabs.SelectedTab!.Text).IsEqualTo("First");
    }

    [Test]
    public async Task ClickingATabTitleSelectsIt()
    {
        using var tabs = Create(out var closed);
        var tab = tabs.GetTabRect(1);

        Click(tabs, tab.Left + 10, tab.Top + tab.Height / 2);

        await Verify(
            new
            {
                closed,
                selected = tabs.SelectedTab!.Text
            })
            .Snapshot(
                """
                {
                  selected: Second
                }
                """);
    }

    // Each tab is fitted to its name, measured once as a tab comes and again only when
    // its own name changes: not as the strip is painted, which the pointer moving along it has
    // it do at every tab crossed, measuring every name each time. Nor is the whole strip painted
    // again for that: only the tab the pointer left and the one it is over.
    [Test]
    public async Task MovingAlongTheTabsMeasuresNoName()
    {
        using var tabs = Create(out _);
        for (var index = 0; index < 27; index++)
        {
            tabs.TabPages.Add($"Tab {index}");
        }

        using var form = Shown(tabs);
        var measured = new List<string>();
        var measure = tabs.MeasureName;
        tabs.MeasureName = (text, font) =>
        {
            measured.Add(text);
            return measure(text, font);
        };
        // From the first tab to the second, with nothing between, as the pointer is off screen:
        // let the window have its messages, and it would hear that the pointer has left it.
        var first = tabs.GetTabRect(0);
        var second = tabs.GetTabRect(1);
        var third = tabs.GetTabRect(2);
        Send(tabs, mouseMove, first.Left + 10, first.Top + first.Height / 2);
        ValidateRect(tabs.Handle, IntPtr.Zero);
        Send(tabs, mouseMove, second.Left + 10, second.Top + second.Height / 2);
        GetUpdateRect(tabs.Handle, out var repainting, false);
        ValidateRect(tabs.Handle, IntPtr.Zero);

        // Painted after each move, as Windows paints a strip on screen, which one off screen
        // isn't: to a bitmap.
        using var bitmap = new Bitmap(tabs.Width, tabs.Height);
        void MoveTo(Rectangle tab)
        {
            Send(tabs, mouseMove, tab.Left + 10, tab.Top + tab.Height / 2);
            tabs.DrawToBitmap(bitmap, new(Point.Empty, tabs.Size));
            Application.DoEvents();
        }

        for (var index = 0; index < tabs.TabCount; index++)
        {
            var tab = tabs.GetTabRect(index);
            if (tab.Right > tabs.Width)
            {
                break;
            }

            MoveTo(tab);
        }

        var whileMoving = measured.ToList();
        var width = tabs.GetTabRect(1).Width;
        tabs.TabPages[1].Text = "Second, named at length";
        Application.DoEvents();

        await Assert.That(whileMoving).IsEmpty();

        // The two tabs, and the dividers beside them, give or take the pixel Windows rounds the
        // region out by for a process unaware of the screen's scale, as tests are, but none of
        // the third.
        await Assert.That(repainting.Left).IsLessThanOrEqualTo(first.Left);
        await Assert.That(repainting.Right).IsGreaterThanOrEqualTo(second.Right);
        await Assert.That(repainting.Right).IsLessThan(third.Left + third.Width / 2);
        await Assert.That(measured).IsEquivalentTo(["Second, named at length"]);
        await Assert.That(tabs.GetTabRect(1).Width).IsGreaterThan(width);
    }

    // Held over a tab for a moment, a drag switches to it, as Explorer's tabs do, so it can go
    // on into a folder in that tab's list: not before, and not to a tab only passed over on the
    // way.
    [Test]
    public async Task HeldOverATabADragSwitchesToIt()
    {
        using var tabs = Create(out _);
        var clock = new Clock(new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero));
        tabs.Time = clock;
        DragEventArgs Over(int index)
        {
            var tab = tabs.GetTabRect(index);
            var screen = tabs.PointToScreen(new(tab.Left + 10, tab.Top + tab.Height / 2));
            return new(new DataObject(DataFormats.FileDrop, new[] { @"C:\dragged.txt" }), 0, screen.X, screen.Y, DragDropEffects.Copy | DragDropEffects.Move, DragDropEffects.None);
        }

        tabs.DraggedOver(Over(1));
        clock.Now += TimeSpan.FromMilliseconds(500);
        tabs.DraggedOver(Over(2));
        var passedOver = tabs.SelectedIndex;
        clock.Now += TimeSpan.FromMilliseconds(500);
        tabs.DraggedOver(Over(2));
        var beforeThePause = tabs.SelectedIndex;
        clock.Now += TimeSpan.FromMilliseconds(400);
        tabs.DraggedOver(Over(2));

        await Assert.That(passedOver).IsEqualTo(0);
        await Assert.That(beforeThePause).IsEqualTo(0);
        await Assert.That(tabs.SelectedIndex).IsEqualTo(2);
    }

    // RECT, declared here, as LibraryImport hands over as it is only a struct of this project's
    // own, not the app's NativeMethods.NativeRect.
    [StructLayout(LayoutKind.Sequential)]
    struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetUpdateRect(IntPtr window, out Rect rect, [MarshalAs(UnmanagedType.Bool)] bool erase);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ValidateRect(IntPtr window, IntPtr rect);

    // In a window, off screen, so it is painted.
    static Form Shown(ClosableTabControl tabs)
    {
        var form = new QuietForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = tabs.Size
        };
        form.Controls.Add(tabs);
        form.Show();
        Application.DoEvents();
        return form;
    }

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    static ClosableTabControl Create(out List<string> closed)
    {
        var tabs = new ClosableTabControl { Size = new(600, 300) };
        tabs.TabPages.Add("First");
        tabs.TabPages.Add("Second");
        tabs.TabPages.Add("Third");
        var requests = new List<string>();
        tabs.CloseRequested += _ => requests.Add(_.Text);
        closed = requests;

        // Tabs only have positions once the control has a window.
        _ = tabs.Handle;
        return tabs;
    }

    static void Click(Control control, int left, int top) =>
        NativeMethods.SendMessage(control.Handle, leftButtonDown, 1, (top << 16) | (left & 0xFFFF));
}
