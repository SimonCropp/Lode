using System.Reflection;

/// <summary>
/// The Find Results tab on its own, in a window of its own, as the keys, the mouse and the
/// search reach it: a row opened, F4 and Shift+F4 going round the matches, Delete, Space and
/// Ctrl+C on each kind of row, the right-click menu shown and each of its items, the rows drawn,
/// and a search stopped, searched again, overtaken by another, failing or with nothing to do.
/// Most tests are given results made up here, so each kind of row is where they put it; the
/// text editor is a stand-in that writes down where it was asked to open.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class FindResultsViewTests
{
    // The rows of Made: the heading and a blank, then
    //   a.txt: its row, 1 matching, 2 context, a gap, 9 matching, a blank;
    //   b.txt: its row, 4 context, a blank;
    //   c.txt: its row, 5 matching, a blank;
    // then the summary.
    const int aRow = 2;
    const int aFirst = 3;
    const int aContext = 4;
    const int aGap = 5;
    const int aLast = 6;
    const int aBlank = 7;
    const int bRow = 8;
    const int cRow = 11;
    const int cLine = 12;

    // A line opens at its line and column, a line of context too; a file's row, and the blank
    // under its lines, at its first match, or at the top for a file with none left showing; the
    // heading, the blank under it, and rows past the end, nowhere. Enter, or a double-click,
    // opens the row with the focus.
    [Test]
    public async Task ARowOpened()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;

        foreach (var index in new[] { aFirst, aLast, aContext, aRow, aBlank, bRow, 0, 1, -1, view.Results.RowCount })
        {
            view.OpenRow(index);
        }

        view.Select(cLine);
        Raise(view.List, "OnItemActivate", EventArgs.Empty);

        await Assert.That(window.Opened).IsEquivalentTo(
            [
                "a.txt 1:1",
                "a.txt 9:3",
                "a.txt 2:1",
                "a.txt 1:1",
                "a.txt 1:1",
                "b.txt 1:1",
                "c.txt 5:1"
            ],
            CollectionOrdering.Matching);
    }

    // F4 goes to the next match and opens it, from the first with none picked, round to the
    // first after the last; Shift+F4 to the one before, round to the last before the first.
    // Both are taken before the window's own keys. With no match at all, neither goes anywhere.
    [Test]
    public async Task F4GoesRoundTheMatches()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var picked = new List<int>();

        foreach (var keys in new[] { Keys.F4, Keys.F4, Keys.F4, Keys.F4, Keys.Shift | Keys.F4, Keys.Shift | Keys.F4 })
        {
            await Assert.That(Command(view, keys)).IsTrue();
            picked.Add(Focused(view));
        }

        var opened = window.Opened.Count;
        view.Run(new("alpha", fixture.Root), null, null, "Nothing to search in.", null);
        Command(view, Keys.F4);
        Command(view, Keys.Shift | Keys.F4);

        await Assert.That(picked).IsEquivalentTo([aFirst, aLast, cLine, aFirst, cLine, aLast], CollectionOrdering.Matching);
        await Assert.That(window.Opened.Take(4)).IsEquivalentTo(["a.txt 1:1", "a.txt 9:3", "c.txt 5:1", "a.txt 1:1"], CollectionOrdering.Matching);
        await Assert.That(window.Opened.Count).IsEqualTo(opened);
        await Assert.That(Command(view, Keys.F5)).IsFalse();
    }

    // Delete on a line that matches takes the line out, the context shown for it alone going
    // too; on a file's row, the file; on the heading, nothing. The row where it was keeps the
    // focus. The list's key, being the results', goes no further.
    [Test]
    public async Task DeleteTakesOutALineOrAFile()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;

        view.Select(aLast);
        var handled = Press(view, Keys.Delete);
        var afterLine = (Lines(view, 0), Names(view), Focused(view));
        // b.txt's row is now where a.txt's last line's blank was.
        view.Select(6);
        view.Key(Keys.Delete);
        var afterFile = (Names(view), Focused(view));
        view.Select(0);
        view.Key(Keys.Delete);
        view.RemoveFileAt(-1);
        view.RemoveFileAt(view.Results.RowCount);
        view.RemoveAt(view.Results.RowCount);

        await Assert.That(handled).IsEqualTo((true, true));
        await Assert.That(afterLine.Item1).IsEquivalentTo([1, 2], CollectionOrdering.Matching);
        await Assert.That(afterLine.Item2).IsEquivalentTo(["a.txt", "b.txt", "c.txt"], CollectionOrdering.Matching);
        await Assert.That(afterLine.Item3).IsEqualTo(aLast);
        await Assert.That(afterFile.Item1).IsEquivalentTo(["a.txt", "c.txt"], CollectionOrdering.Matching);
        await Assert.That(afterFile.Item2).IsEqualTo(6);
        await Assert.That(Names(view)).IsEquivalentTo(["a.txt", "c.txt"], CollectionOrdering.Matching);
        await Assert.That(Press(view, Keys.A)).IsEqualTo((false, false));
    }

    // Space previews the file of a file's row or one of its lines; on the heading, or past the
    // rows, nothing; nor once there is nothing searched for.
    [Test]
    public async Task SpacePreviewsTheFile()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var previewed = new List<string>();
        view.PreviewRequested += _ => previewed.Add(Path.GetFileName(_.Path));

        view.Select(aFirst);
        view.Key(Keys.Space);
        view.Select(cRow);
        view.Key(Keys.Space);
        view.Select(0);
        view.Key(Keys.Space);
        view.PreviewAt(-1);
        view.PreviewAt(view.Results.RowCount);
        view.Run(new("alpha", fixture.Root), null, null, null, null);
        view.Select(0);
        view.Key(Keys.Space);

        await Assert.That(previewed).IsEquivalentTo(["a.txt", "c.txt"], CollectionOrdering.Matching);
        await Assert.That(view.Results.Error).IsEqualTo("Nothing to search for.");
    }

    // Ctrl+C copies a file's row as its path, a line as its text without its number, the
    // heading as it reads; a blank row, or no row with the focus, copies nothing.
    [Test]
    public async Task CtrlCCopiesTheRow()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;

        view.Key(Keys.Control | Keys.C);
        foreach (var index in new[] { aRow, aFirst, 0, 1 })
        {
            view.Select(index);
            view.Key(Keys.Control | Keys.C);
        }

        await Assert.That(window.Copied).IsEquivalentTo(
            [
                fixture.At("Docs", "a.txt"),
                "alpha one",
                view.Results.Heading
            ],
            CollectionOrdering.Matching);
    }

    // Each item of a line's menu, and of a file's, does as its key would, Show in folder asking
    // for the file's folder, Copy all results copying the rows as they read; below the rows,
    // the menu has only Copy all results.
    [Test]
    public async Task TheMenusItems()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var shown = new List<string>();
        view.ShowInFolderRequested += _ => shown.Add(Path.GetFileName(_));
        var previewed = new List<string>();
        view.PreviewRequested += _ => previewed.Add(Path.GetFileName(_.Path));
        var all = view.Results.ToText();

        Click(view, aFirst, "Open");
        Click(view, aFirst, "Show in folder");
        Click(view, aFirst, "Copy path");
        Click(view, aFirst, "Copy line");
        Click(view, aFirst, "Copy all results");
        Click(view, aFirst, "Preview replace");
        Click(view, aLast, "Remove line from results");
        // c.txt's line, now two rows up for a.txt's line taken out, and a.txt's file row.
        Click(view, cLine - 2, "Remove file from results");
        Click(view, aRow, "Remove from results");
        using var below = view.MenuAt(-1);

        await Assert.That(window.Opened).IsEquivalentTo(["a.txt 1:1"]);
        await Assert.That(shown).IsEquivalentTo(["a.txt"]);
        await Assert.That(window.Copied).IsEquivalentTo([fixture.At("Docs", "a.txt"), "alpha one", all], CollectionOrdering.Matching);
        await Assert.That(previewed).IsEquivalentTo(["a.txt"]);
        await Assert.That(Names(view)).IsEquivalentTo(["b.txt"]);
        await Assert.That(below.Items.Cast<ToolStripItem>().Select(_ => _.Text ?? "")).IsEquivalentTo(["Copy all results"]);
    }

    // The menu key, or Shift+F10, shows the menu of the row with the focus, under it; with none,
    // the menu of no row. A right click picks the row under it and shows its menu there; below
    // the rows, the menu of none; a left click shows none. A menu closed is put away.
    [Test]
    public async Task TheMenuShown()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;

        view.Key(Keys.Apps);
        var ofNone = TakeMenu();
        view.Select(aFirst);
        view.Key(Keys.Shift | Keys.F10);
        var ofLine = TakeMenu();
        var fileRow = view.List.GetItemRect(cRow);
        Raise(view.List, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, fileRow.Left + 20, fileRow.Top + 2, 0));
        var afterLeft = ShownMenu();
        Raise(view.List, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, fileRow.Left + 20, fileRow.Top + 2, 0));
        var focusedAfterRight = Focused(view);
        var ofFile = TakeMenu();
        var last = view.List.GetItemRect(view.Results.RowCount - 1);
        Raise(view.List, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, last.Left + 20, last.Bottom + 10, 0));
        var belowRows = TakeMenu();

        await Assert.That(last.Bottom + 10).IsLessThan(view.List.ClientSize.Height);
        await Assert.That(ofNone).IsEquivalentTo(["Copy all results"]);
        await Assert.That(ofLine).Contains("Copy line");
        await Assert.That(afterLeft).IsNull();
        await Assert.That(focusedAfterRight).IsEqualTo(cRow);
        await Assert.That(ofFile).Contains("Remove from results");
        await Assert.That(ofFile).DoesNotContain("Copy line");
        await Assert.That(belowRows).IsEquivalentTo(["Copy all results"]);
    }

    // Each kind of row drawn: a row picked, the list not having the focus, on the shade a row
    // under the pointer has; one not picked, on the window's own. A match past the end of a cut
    // line has no mark, and rows past the end draw nothing.
    [Test]
    public async Task TheRowsDrawn()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        view.Select(aFirst);
        var draw = typeof(FindResultsView).GetMethod("DrawRow", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var rowBounds = new Rectangle(0, 0, 400, 20);
        var corners = new List<Color>();

        for (var index = 0; index <= view.Results.RowCount; index++)
        {
            using var bitmap = new Bitmap(rowBounds.Width, rowBounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.Magenta);
                draw.Invoke(view, [graphics, rowBounds, index]);
            }

            corners.Add(bitmap.GetPixel(rowBounds.Width - 1, rowBounds.Height - 1));
        }

        if (SystemInformation.HighContrast)
        {
            return;
        }

        await Assert.That(corners[aFirst].ToArgb()).IsEqualTo(ExplorerStyle.Hover(ExplorerStyle.Window).ToArgb());
        await Assert.That(corners[aGap].ToArgb()).IsEqualTo(ExplorerStyle.Window.ToArgb());
        await Assert.That(corners[cLine].ToArgb()).IsEqualTo(ExplorerStyle.Window.ToArgb());
        await Assert.That(corners[^1].ToArgb()).IsEqualTo(Color.Magenta.ToArgb());
    }

    // Giving the results the focus picks the first match where no row is picked, though the list,
    // taking the focus, gives it to its first row, the heading; a row picked stays picked. A row
    // past the end, or before the first, isn't picked.
    [Test]
    public async Task TheFirstMatchPickedOnFocus()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;

        view.Select(-1);
        view.Select(view.Results.RowCount);
        var none = view.List.SelectedIndices.Count;
        view.FocusList();
        var first = Focused(view);
        view.Select(cRow);
        view.FocusList();

        await Assert.That(none).IsEqualTo(0);
        await Assert.That(first).IsEqualTo(aFirst);
        await Assert.That(Focused(view)).IsEqualTo(cRow);
    }

    // With something wrong with the search, it says so in place of searching, and the tab is
    // told; with nothing said, there was nothing to search for.
    [Test]
    public async Task NothingToSearch()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var changes = 0;
        view.StateChanged += () => changes++;

        view.Run(new("alpha", fixture.Root), null, null, "Can't find C:\\Nowhere.", null);
        var said = (view.Results.Error, view.Results.Done, view.IsSearching, view.Results.RowCount);
        view.Run(new("alpha", fixture.Root), null, null, null, null);

        await Assert.That(said).IsEqualTo(("Can't find C:\\Nowhere.", true, false, view.Results.RowCount));
        await Assert.That(view.Results.Error).IsEqualTo("Nothing to search for.");
        await Assert.That(changes).IsEqualTo(2);
    }

    // A search stopped keeps what it found, says it was stopped, and is no longer running. What
    // it finds is looked at every tenth of a second while it runs.
    [Test]
    public async Task ASearchStopped()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var repo = Repository(fixture);
        view.ListGit = Waiting;
        var changes = 0;
        view.StateChanged += () => changes++;

        Search(view, repo);
        var searching = view.IsSearching;
        await Pump.Until(() => changes >= 3);
        view.Stop();
        var stopped = (view.Results.Stopped, view.Results.Done, view.IsSearching);
        await view.Searching;
        view.Stop();

        await Assert.That(searching).IsTrue();
        await Assert.That(stopped).IsEqualTo((true, true, false));
        await Assert.That(view.Results.Stopped).IsTrue();
    }

    // Searched again, what was last searched for is searched for once more, git asked again;
    // with nothing searched for yet, or something wrong with what was, nothing is.
    [Test]
    public async Task SearchedAgain()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var repo = Repository(fixture);
        var asked = 0;
        view.ListGit = (_, _) =>
        {
            asked++;
            return null;
        };
        var changes = 0;
        view.StateChanged += () => changes++;

        view.SearchAgain();
        var beforeAny = changes;
        Search(view, repo);
        await view.Searching;
        view.SearchAgain();
        await view.Searching;
        var again = (asked, view.Results.FileCount, view.Results.Done);
        view.Run(new("alpha", repo), null, null, "Nothing to search in.", null);
        view.SearchAgain();

        await Assert.That(beforeAny).IsEqualTo(0);
        await Assert.That(again).IsEqualTo((2, 1, true));
        await Assert.That(view.Results.Error).IsEqualTo("Nothing to search in.");
    }

    // A search overtaken by another, stopped for it, leaves the results to the one that
    // overtook it.
    [Test]
    public async Task ASearchOvertaken()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var repo = Repository(fixture);
        view.ListGit = Waiting;

        Search(view, repo);
        var first = view.Searching;
        var firstResults = view.Results;
        await Pump.For(TimeSpan.FromMilliseconds(50));
        view.ListGit = (_, _) => null;
        Search(view, repo);
        await first;
        await view.Searching;

        await Assert.That(firstResults.Stopped).IsTrue();
        await Assert.That(view.Results).IsNotSameReferenceAs(firstResults);
        await Assert.That((view.Results.Done, view.Results.Stopped, view.Results.FileCount)).IsEqualTo((true, false, 1));
    }

    // A search that fails, which is Lode's own failing, offers to open an issue, and ends,
    // stopped, with what it had found.
    [Test]
    public async Task ASearchFailing()
    {
        using var fixture = Fixture.Create();
        using var window = new Window(fixture);
        var view = window.View;
        var repo = Repository(fixture);
        view.ListGit = (_, _) => throw new InvalidOperationException("Broken");
        var declined = IssueLauncher.Declined;
        var asked = new List<string>();
        IssueLauncher.Declined = text =>
        {
            asked.Add(text);
            return true;
        };

        try
        {
            Search(view, repo);
            await view.Searching;
        }
        finally
        {
            IssueLauncher.Declined = declined;
        }

        await Assert.That((view.Results.Done, view.Results.Stopped, view.IsSearching)).IsEqualTo((true, true, false));
        await Assert.That(asked.All(_ => _.Contains("Find in Files failed"))).IsTrue();
    }

    // A folder git keeps, so the search asks ListGit what to look at, with a file to find, apart
    // from Made's.
    static string Repository(Fixture fixture)
    {
        var repo = fixture.At("Searched");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        File.WriteAllText(Path.Combine(repo, "found.txt"), "alpha\n");
        return repo;
    }

    static void Search(FindResultsView view, string folder)
    {
        var query = new FindQuery("alpha", folder);
        var where = SearchWhere.Parse(folder, null, [], out _);
        var matcher = Matcher.Create(query, out _);
        view.Run(query, where, matcher, null, null);
    }

    // Git asked, and not answering until the search is stopped.
    static GitScope? Waiting(string top, Cancel cancel)
    {
        cancel.WaitHandle.WaitOne();
        cancel.ThrowIfCancellationRequested();
        return null;
    }

    static int Focused(FindResultsView view) =>
        view.List.FocusedItem?.Index ?? -1;

    static List<string> Names(FindResultsView view) =>
        view.Results.Files.Select(_ => Path.GetFileName(_.Path)).ToList();

    static List<int> Lines(FindResultsView view, int file) =>
        view.Results.FileAt(file).Lines.Select(_ => _.Number).ToList();

    // A key the window takes first, as Windows Forms hands it on.
    static bool Command(FindResultsView view, Keys keys)
    {
        var message = new Message();
        return (bool) typeof(FindResultsView)
            .GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(view, [message, keys])!;
    }

    // A key pressed in the list: whether it was taken, and kept from going further.
    static (bool Handled, bool Suppressed) Press(FindResultsView view, Keys keys)
    {
        var args = new KeyEventArgs(keys);
        Raise(view.List, "OnKeyDown", args);
        return (args.Handled, args.SuppressKeyPress);
    }

    static void Click(FindResultsView view, int index, string text)
    {
        using var menu = view.MenuAt(index);
        menu.Items.Cast<ToolStripItem>().Single(_ => _.Text == text).PerformClick();
    }

    // Raises the event as Windows Forms does on input, through the control's own handler of it.
    static void Raise(Control control, string handler, EventArgs args) =>
        control.GetType()
            .GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic, [args.GetType()])!
            .Invoke(control, [args]);

    // The items of the menu showing, which is closed, and put away once the closing is done.
    static List<string> TakeMenu()
    {
        var menu = ShownMenu();
        if (menu == null)
        {
            return [];
        }

        var items = menu.Items.Cast<ToolStripItem>().Select(_ => _.Text ?? "-").ToList();
        menu.Close();
        Application.DoEvents();
        if (!menu.IsDisposed)
        {
            throw new("The menu wasn't put away once closed.");
        }

        return items;
    }

    // The menu showing on this thread, if any.
    static ToolStripDropDown? ShownMenu()
    {
        ToolStripDropDown? found = null;
        EnumThreadWindows(
            GetCurrentThreadId(),
            (window, _) =>
            {
                if (Control.FromHandle(window) is ToolStripDropDown { Visible: true } menu)
                {
                    found = menu;
                    return false;
                }

                return true;
            },
            IntPtr.Zero);
        return found;
    }

    // The results made up: three files, one with two lines that match and context between them
    // far enough apart for a gap, one showing only context, one whose line has a match past
    // the end of what was kept of it.
    static FindResults Made(Fixture fixture)
    {
        var results = new FindResults(new("alpha", fixture.Root))
        {
            Done = true
        };
        results.Add(
            new(
                Written(fixture, "a.txt"),
                2,
                [
                    new(1, "alpha one", [(0, 5)], 1, 0, 0),
                    new(2, "context", [], 1),
                    new(9, "x alpha", [(2, 5)], 3, 1, 1)
                ]));
        results.Add(new(Written(fixture, "b.txt"), 0, [new(4, "only context", [], 1)]));
        results.Add(new(Written(fixture, "c.txt"), 2, [new(5, "alpha…", [(0, 5), (50, 5)], 1, 0, 1)]));
        return results;
    }

    static string Written(Fixture fixture, string name)
    {
        var path = fixture.At("Docs", name);
        File.WriteAllText(path, "alpha\n");
        return path;
    }

    // The view in a window of its own, off the screen, showing Made, the editor and the
    // clipboard stood in for.
    sealed class Window : IDisposable
    {
        QuietForm form = new()
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            Size = new(500, 700)
        };

        Action<string> setClipboardText = FindResultsView.SetClipboardText;

        public FindResultsView View { get; } = new(new())
        {
            Dock = DockStyle.Fill
        };

        public List<string> Opened { get; } = [];
        public List<string> Copied { get; } = [];

        public Window(Fixture fixture)
        {
            FindResultsView.SetClipboardText = Copied.Add;
            View.OpenAt = (path, line, column) => Opened.Add($"{Path.GetFileName(path)} {line}:{column}");
            form.Controls.Add(View);
            form.Show();
            View.ShowReplaced(Made(fixture));
            Application.DoEvents();
        }

        public void Dispose()
        {
            FindResultsView.SetClipboardText = setClipboardText;
            form.Dispose();
        }
    }

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern bool EnumThreadWindows(uint thread, WindowVisitor visit, IntPtr parameter);
}
