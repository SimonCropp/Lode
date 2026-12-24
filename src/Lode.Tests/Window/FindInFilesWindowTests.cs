/// <summary>
/// Find in Files in a window: the strip, the Find Results tab, and Replace from it.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class FindInFilesWindowTests
{
    // Ctrl+Shift+F opens the strip on the folder open, keeping Where's patterns.
    [Test]
    public async Task OpeningTheStripPutsTheFolderInWhere()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Panel.WhereBox.Text = @"C:\Elsewhere, *.aleph";

        form.FindHost.Open();

        await Assert.That(form.FindHost.Panel.Visible).IsTrue();
        await Assert.That(form.FindHost.Panel.WhereBox.Text).IsEqualTo($"{fixture.Root}, *.aleph");
    }

    // What Find in Files lists of each repository is kept while the strip is open, in this
    // window or another, as a search starts again from there: once every strip is closed, or
    // its window is, it is let go of.
    [Test]
    public async Task WhatIsListedIsKeptWhileAStripIsOpen()
    {
        using var fixture = Fixture.Create();
        using var one = await Show(fixture, new(), fixture.Root);
        using var other = await Show(fixture, new(), fixture.Root);
        var before = GitCache.SearchableKept;

        one.FindHost.Open();
        one.FindHost.Open();
        var whileOpen = GitCache.SearchableKept;
        other.FindHost.Open();
        one.FindHost.Panel.Close();
        var whileOpenInTheOther = GitCache.SearchableKept;
        other.FindHost.Panel.Close();
        var bothClosed = GitCache.SearchableKept;
        one.FindHost.Open();
        var openAgain = GitCache.SearchableKept;
        one.Close();
        var itsWindowClosed = GitCache.SearchableKept;

        await Assert.That(before).IsFalse();
        await Assert.That(whileOpen).IsTrue();
        await Assert.That(whileOpenInTheOther).IsTrue();
        await Assert.That(bothClosed).IsFalse();
        await Assert.That(openAgain).IsTrue();
        await Assert.That(itsWindowClosed).IsFalse();
    }

    // Where with no folder in it is of the folder showing as Find is pressed, the strip left
    // open from one tab to the next, and of that folder still when searched again from Find
    // Results, which has none. It was of the folder the strip was opened on, whichever showed:
    // Find Results was shown before the folder was asked for, and has none.
    [Test]
    public async Task WhereWithNoFolderIsOfTheFolderShowing()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "notes.txt"), "alpha\n");
        await File.WriteAllTextAsync(fixture.At("Archive", "old.txt"), "alpha\n");
        using var form = await Show(fixture, new(), fixture.At("Docs"), fixture.At("Archive"));
        var docs = form.Views.ElementAt(0);
        var archive = form.Views.ElementAt(1);
        await Pick(form, docs);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.WhereBox.Text = "*.txt";

        async Task<List<string>> Found()
        {
            form.FindHost.Find();
            await form.FindHost.ResultsView!.Searching;
            return form.FindHost.ResultsView.Results.Files.Select(_ => Path.GetRelativePath(fixture.Root, _.Path)).ToList();
        }

        var fromDocs = await Found();
        await Pick(form, archive);
        var fromArchive = await Found();
        var fromItsResults = await Found();

        await Assert.That(fromDocs).IsEquivalentTo([@"Docs\notes.txt"]);
        await Assert.That(fromArchive).IsEquivalentTo([@"Archive\old.txt"]);
        await Assert.That(fromItsResults).IsEquivalentTo([@"Archive\old.txt"]);
    }

    // Results go in a tab of their own, which isn't a folder's: it isn't saved with the tabs,
    // closed it isn't offered to reopen, and the tab before it is the one to open on.
    [Test]
    public async Task FindResultsIsATabOfItsOwn()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "notes.txt"), "alpha\nbeta\n");
        var settings = new Settings();
        using var form = await Show(fixture, settings, fixture.Root, fixture.At("Docs"));
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";

        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        var results = form.FindHost.ResultsView.Results.ToText().Replace(fixture.Root, "{root}");
        var title = form.Text;
        var addressEnabled = form.Controls.Find("address", true)[0].Parent!.Enabled;
        form.Close();

        await Verify(
            new
            {
                title,
                addressEnabled,
                results,
                savedTabs = settings.Tabs.Select(fixture.Relative),
                settings.ActiveTab,
                findHistory = settings.FindHistory
            })
            .Snapshot(
                """
                {
                  title: Find Results,
                  addressEnabled: false,
                  results:
                Searched 2 files for "alpha"

                {root}\Docs\notes.txt:
                    1: alpha
                    2  beta

                1 match across 1 file
                Left out: 1 binary file
                ,
                  savedTabs: [
                    Projects,
                    Projects/Docs
                  ],
                  ActiveTab: 1,
                  findHistory: [
                    alpha
                  ]
                }
                """);
    }

    // Find Results has no folder: the address says what the tab is, in place of the folder the
    // tab before it showed, and Ctrl+L has no folder's path to type over. The folder's tab,
    // showing again, has its folder back.
    [Test]
    public async Task TheAddressSaysFindResultsInPlaceOfTheFolder()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.At("Docs"));
        var breadcrumb = (Breadcrumb) form.Controls.Find("address", true)[0].Parent!;
        var folder = breadcrumb.Reads;

        await Find(form);
        var overResults = breadcrumb.Reads;
        form.AddressBar.FocusAddress();
        var editing = breadcrumb.Editing;
        await Pick(form, form.Views.Single());

        await Assert.That(folder).EndsWith(" › Projects › Docs");
        await Assert.That(overResults).IsEqualTo("Find Results");
        await Assert.That(editing).IsFalse();
        await Assert.That(breadcrumb.Reads).IsEqualTo(folder);
    }

    // Replace replaces in what was found, asking first, and the results then show each line as
    // it now is.
    [Test]
    public async Task ReplaceFromTheStrip()
    {
        using var fixture = Fixture.Create();
        var file = fixture.At("Docs", "notes.txt");
        await File.WriteAllTextAsync(file, "alpha\nAlpha beta\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.ReplaceBox.Text = "omega";
        var asked = new List<string>();
        form.FindHost.ConfirmReplace = (matches, files, find, replacement) =>
        {
            asked.Add($"{matches} in {files}: {find} -> {replacement}");
            return true;
        };

        try
        {
            await form.FindHost.Replace();
        }
        finally
        {
            // Replace runs in the Actions panel: cleared, so windows captured after this in the
            // same run don't show its entry.
            ActionLog.Reset();
        }

        await Verify(
            new
            {
                asked,
                file = await File.ReadAllTextAsync(file),
                results = form.FindHost.ResultsView!.Results.ToText().Replace(fixture.Root, "{root}")
            })
            .Snapshot(
                """
                {
                  asked: [
                    2 in 1: alpha -> omega
                  ],
                  file:
                omega
                omega beta
                ,
                  results:
                Replaced "alpha" with "omega"

                {root}\Docs\notes.txt:
                    1: omega
                    2: omega beta

                2 occurrences replaced across 1 file

                }
                """);
    }

    // A line that matches taken out of the results with Delete is left as it is by Replace,
    // which asks to replace one fewer.
    [Test]
    public async Task ReplaceLeavesALineTakenOut()
    {
        using var fixture = Fixture.Create();
        var file = fixture.At("Docs", "notes.txt");
        await File.WriteAllTextAsync(file, "alpha\nbeta alpha\ngamma alpha\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.ReplaceBox.Text = "omega";
        form.FindHost.Find();
        var view = form.FindHost.ResultsView!;
        await view.Searching;
        view.Select(view.Results.RowOfFile(0) + 2);
        view.Key(Keys.Delete);
        var asked = new List<string>();
        form.FindHost.ConfirmReplace = (matches, files, find, replacement) =>
        {
            asked.Add($"{matches} in {files}: {find} -> {replacement}");
            return true;
        };

        try
        {
            await form.FindHost.Replace();
        }
        finally
        {
            // Replace runs in the Actions panel: cleared, so windows captured after this in the
            // same run don't show its entry.
            ActionLog.Reset();
        }

        await Verify(
            new
            {
                asked,
                file = await File.ReadAllTextAsync(file)
            })
            .Snapshot(
                """
                {
                  asked: [
                    2 in 1: alpha -> omega
                  ],
                  file:
                omega
                beta alpha
                gamma omega

                }
                """);
    }

    // Context switched on or off since the search, which changes what the results show and
    // nothing of what was searched for, or where: a line taken out of them is still left by
    // Replace. The results were taken for another search's, searched again, the line back
    // among them, and replaced.
    [Test]
    public async Task ReplaceLeavesALineTakenOutWithContextSwitchedSince()
    {
        using var fixture = Fixture.Create();
        var file = fixture.At("Docs", "notes.txt");
        await File.WriteAllTextAsync(file, "alpha\nbeta alpha\ngamma alpha\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.ReplaceBox.Text = "omega";
        form.FindHost.Find();
        var view = form.FindHost.ResultsView!;
        await view.Searching;
        view.Select(view.Results.RowOfFile(0) + 2);
        view.Key(Keys.Delete);
        form.FindHost.Panel.ContextToggle.Checked = !form.FindHost.Panel.ContextToggle.Checked;
        form.FindHost.ConfirmReplace = (_, _, _, _) => true;

        try
        {
            await form.FindHost.Replace();
        }
        finally
        {
            ActionLog.Reset();
        }

        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("omega\nbeta alpha\ngamma omega\n");
    }

    // Replace pressed again, or Find, while a Replace is still writing files, waits for
    // nothing and does nothing: a second pass over the files the first had written made
    // alpha, replaced with alphabet, alphabetbet, and a search begun meanwhile was written over
    // by the first's results as it ended.
    [Test]
    public async Task ReplaceWhileOneRunsDoesNothing()
    {
        using var fixture = Fixture.Create();
        var file = fixture.At("Docs", "notes.txt");
        await File.WriteAllTextAsync(file, "alpha\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.ReplaceBox.Text = "alphabet";
        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        var asked = 0;
        form.FindHost.ConfirmReplace = (_, _, _, _) =>
        {
            asked++;
            return true;
        };

        try
        {
            var first = form.FindHost.Replace();
            var second = form.FindHost.Replace();
            form.FindHost.Find();
            await first;
            await second;
        }
        finally
        {
            ActionLog.Reset();
        }

        await Assert.That(asked).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(file)).IsEqualTo("alphabet\n");
        await Assert.That(form.FindHost.ResultsView!.Results.Replaced).IsNotNull();
    }

    // Preview replace, from Find Results, by Space or its menu: in the Diff tab beside it, the
    // file as it is against the file as Replace would leave it, with what the Replace box says,
    // a line taken out of the results left as it is. Nothing is written. A line that matches
    // offers to take it out, a file's row the file.
    [Test]
    public async Task PreviewFromTheResults()
    {
        using var fixture = Fixture.Create();
        var file = fixture.At("Docs", "notes.txt");
        const string text = "alpha\nbeta alpha\ngamma alpha\n";
        await File.WriteAllTextAsync(file, text);
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Panel.ReplaceBox.Text = "omega";
        form.FindHost.Find();
        var view = form.FindHost.ResultsView!;
        await view.Searching;
        var fileRow = view.Results.RowOfFile(0);
        var lineMenu = MenuAt(view, fileRow + 2);
        var fileMenu = MenuAt(view, fileRow);
        view.RemoveAt(fileRow + 2);
        view.Select(fileRow);

        view.Key(Keys.Space);
        var diff = form.DiffHost.TabView!;
        await Pump.Until(() => diff.Reading.IsCompleted);
        await diff.Reading;

        await Verify(
            new
            {
                lineMenu,
                fileMenu,
                tab = form.DiffHost.Page!.Text,
                title = form.Text,
                rows = diff.Canvas.Rows.Select(_ => $"{_.Kind} {_.Before?.Content}|{_.After?.Content}"),
                written = await File.ReadAllTextAsync(file) != text,
                findResults = form.FindHost.ResultsView != null
            })
            .Snapshot(
                """
                {
                  lineMenu: [
                    Open (Enter),
                    Show in folder,
                    Copy path,
                    Copy line (Ctrl+C),
                    Copy all results,
                    -,
                    Preview replace (Space),
                    Remove line from results (Delete),
                    Remove file from results
                  ],
                  fileMenu: [
                    Open (Enter),
                    Show in folder,
                    Copy path,
                    Copy all results,
                    -,
                    Preview replace (Space),
                    Remove from results (Delete)
                  ],
                  tab: Preview: notes.txt,
                  title: Diff,
                  rows: [
                    Hunk |,
                    Deleted alpha|,
                    Added |omega,
                    Context beta alpha|beta alpha,
                    Deleted gamma alpha|,
                    Added |gamma omega
                  ],
                  written: false,
                  findResults: true
                }
                """);
    }

    static List<string> MenuAt(FindResultsView view, int index)
    {
        using var menu = view.MenuAt(index);
        return menu.Items
            .Cast<ToolStripItem>()
            .Select(_ => _ switch
            {
                ToolStripSeparator => "-",
                ToolStripMenuItem { ShortcutKeyDisplayString: { } keys } item => $"{item.Text} ({keys})",
                // ReSharper disable once InlineTemporaryVariable
                var other => other.Text ?? ""
            })
            .ToList();
    }

    // A filter matching no names offers to search inside the files instead, which runs Find in
    // Files on the tab's folder for it, as text, whatever the strip had.
    [Test]
    public async Task AFilterMatchingNothingSearchesInsideTheFiles()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "notes.txt"), "version \"11.0\" here\n");
        using var form = await Show(fixture, new() {FindRegex = true}, fixture.Root);
        var view = form.ActiveView!;
        form.Controls.Find("filter", true)[0].Text = "\"11.0";
        await Pump.Loaded(view);
        var emptyText = view.EmptyText;

        view.SearchInsideTheFiles();
        await form.FindHost.ResultsView!.Searching;

        await Verify(
            new
            {
                emptyText,
                find = form.FindHost.Panel.FindBox.Text,
                where = form.FindHost.Panel.WhereBox.Text.Replace(fixture.Root, "{root}"),
                form.FindHost.Panel.ReadQuery().Regex,
                results = form.FindHost.ResultsView.Results.ToText().Replace(fixture.Root, "{root}")
            })
            .Snapshot(
                """
                {
                  emptyText: No items match your search. [Search inside the files],
                  find: "11.0,
                  where: {root},
                  Regex: false,
                  results:
                Searched 10 files for ""11.0"

                {root}\Docs\notes.txt:
                    1: version "11.0" here

                1 match across 1 file
                Left out: 8 binary files

                }
                """);
    }

    // The strip stays where it is while a search goes on. The status bar under it, emptied for
    // a moment each time it said how far the search had got, was shorter, and the strip went
    // up and down with it.
    [Test]
    public async Task TheStripStaysPutWhileSearching()
    {
        using var fixture = Fixture.Create();
        for (var index = 0; index < 200; index++)
        {
            await File.WriteAllTextAsync(fixture.At("Docs", $"note{index}.txt"), "alpha\n");
        }

        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        Application.DoEvents();
        var moves = new List<Rectangle>();
        form.FindHost.Panel.LocationChanged += (_, _) => moves.Add(form.FindHost.Panel.Bounds);
        form.FindHost.Panel.SizeChanged += (_, _) => moves.Add(form.FindHost.Panel.Bounds);

        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        Application.DoEvents();

        await Assert.That(moves).IsEmpty();
    }

    // While the search box has found names, the status bar offers to search for it inside the
    // files instead. Not with nothing in the box, nor on Find Results.
    [Test]
    public async Task TheStatusBarOffersToSearchInsideTheFiles()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "notes.txt"), "the aleph is here\n");
        using var form = await Show(fixture, new(), fixture.Root);
        var view = form.ActiveView!;
        var link = form.Controls.OfType<StatusStrip>().Single().Items["searchInside"]!;
        var withoutFilter = link.Visible;
        form.Controls.Find("filter", true)[0].Text = "*aleph";
        await Pump.Loaded(view);
        Application.DoEvents();
        var withFilter = link.Visible;
        var found = view.Entries.Count;

        link.PerformClick();
        await form.FindHost.ResultsView!.Searching;
        Application.DoEvents();

        await Verify(
            new
            {
                withoutFilter,
                withFilter,
                found,
                onResults = link.Visible,
                find = form.FindHost.Panel.FindBox.Text,
                results = form.FindHost.ResultsView.Results.ToText().Replace(fixture.Root, "{root}")
            })
            .Snapshot(
                """
                {
                  withoutFilter: false,
                  withFilter: true,
                  found: 5,
                  onResults: false,
                  find: aleph,
                  results:
                Searched 10 files for "aleph"

                {root}\Docs\notes.txt:
                    1: the aleph is here

                1 match across 1 file
                Left out: 8 binary files

                }
                """);
    }

    // What was found is as wide as the room it has, with no scrollbar along the bottom, as the
    // tab strip fits its tabs to the Find Results tab, and whenever the list is made a pixel
    // wider and back, as the strip does to itself as it fits them: its one column was set to
    // the width the list had then, which left it a pixel too wide, and the scrollbar along the
    // bottom.
    [Test]
    public async Task NoScrollbarAlongTheBottomOfWhatWasFound()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("Docs", "guide.aleph"), "The alpha release\nSee alpha notes.\n");
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        Application.DoEvents();
        var list = form.FindHost.ResultsView.List;
        var onceFound = ScrollsAlongTheBottom(list);

        var size = list.Size;
        list.Size = size with { Width = size.Width + 1 };
        list.Size = size;
        Application.DoEvents();

        await Assert.That(onceFound).IsFalse();
        await Assert.That(ScrollsAlongTheBottom(list)).IsFalse();
        await Assert.That(list.Columns[0].Width).IsEqualTo(list.ClientSize.Width);
    }

    // More found than fits, the list scrolls down, and its column leaves room for that
    // scrollbar, so none comes along the bottom with it.
    [Test]
    public async Task MoreFoundThanFitsScrollsOnlyDown()
    {
        const int verticalScrollbar = 0x00200000;
        using var fixture = Fixture.Create();
        await File.WriteAllLinesAsync(fixture.At("Docs", "guide.aleph"), Enumerable.Range(1, 100).Select(_ => $"alpha {_}"));
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        Application.DoEvents();
        var list = form.FindHost.ResultsView.List;

        await Assert.That(NativeMethods.GetWindowLong(list.Handle, NativeMethods.WindowStyle) & verticalScrollbar).IsNotEqualTo(0);
        await Assert.That(ScrollsAlongTheBottom(list)).IsFalse();
        await Assert.That(list.Columns[0].Width).IsEqualTo(list.ClientSize.Width);
    }

    static bool ScrollsAlongTheBottom(Control control)
    {
        const int horizontalScrollbar = 0x00100000;
        return (NativeMethods.GetWindowLong(control.Handle, NativeMethods.WindowStyle) & horizontalScrollbar) != 0;
    }

    // Closing Find Results lets go of it; the next search makes it again.
    [Test]
    public async Task ClosingFindResults()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root);
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        await form.FindHost.ResultsView!.Searching;
        var page = (TabPage) form.FindHost.ResultsView.Parent!;

        form.CloseTab(page);

        await Assert.That(form.FindHost.ResultsView).IsNull();
        await Assert.That(form.ActiveView!.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(form.CanReopenClosedTab).IsFalse();
    }

    // A folder picked in the tree while Find Results shows, which has no folder: the folder's tab
    // that showed before it goes there, and shows in its place, rather than the tab beside it.
    // Find Results stays open behind.
    [Test]
    public async Task TheTreeGoesToTheTabFindResultsWasOpenedOver()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.At("Docs"), fixture.At("Archive"));
        var docs = form.Views.ElementAt(0);
        var archive = form.Views.ElementAt(1);
        await Pick(form, docs);
        await Find(form);

        PickRootInTree(form);
        await Pump.Loaded(docs);

        await Assert.That(form.ActiveView).IsEqualTo(docs);
        await Assert.That(docs.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(archive.CurrentPath).IsEqualTo(fixture.At("Archive"));
        await Assert.That(form.FindHost.ResultsView).IsNotNull();
    }

    // With the tab Find Results was opened over closed since, the tree goes to the folder's tab
    // looked at last, not the one beside Find Results; and with no folder's tab left, to a new
    // one.
    [Test]
    public async Task TheTreeFromFindResultsOnceTheTabBeforeItHasClosed()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.At("Docs"), fixture.At("Archive"), fixture.At("Source"));
        var docs = form.Views.ElementAt(0);
        var archive = form.Views.ElementAt(1);
        var source = form.Views.ElementAt(2);
        await Pick(form, archive);
        await Pick(form, docs);
        await Find(form);
        form.CloseTab((TabPage)docs.Parent!);

        PickRootInTree(form);
        await Pump.Loaded(archive);

        await Assert.That(form.ActiveView).IsEqualTo(archive);
        await Assert.That(archive.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(source.CurrentPath).IsEqualTo(fixture.At("Source"));

        form.CloseTab((TabPage)archive.Parent!);
        form.CloseTab((TabPage)source.Parent!);
        await Assert.That(form.FindHost.ResultsShowing).IsTrue();

        PickRootInTree(form);
        var made = form.ActiveView!;
        await Pump.Loaded(made);

        await Assert.That(made.CurrentPath).IsEqualTo(fixture.Root);
        await Assert.That(form.Views.Count()).IsEqualTo(1);
        await Assert.That(form.FindHost.ResultsView).IsNotNull();
    }

    // New on the tree's right-click menu while Find Results shows: made in the folder's tab that
    // showed before it.
    [Test]
    public async Task NewInTheTreeFromFindResults()
    {
        using var fixture = Fixture.Create();
        using var form = await Show(fixture, new(), fixture.Root);
        var view = form.ActiveView!;
        await Find(form);

        await form.CreateFromTree(fixture.At("Docs"), null);
        await Pump.Loaded(view);

        await Assert.That(form.ActiveView).IsEqualTo(view);
        await Assert.That(view.CurrentPath).IsEqualTo(fixture.At("Docs"));
        await Assert.That(Directory.Exists(fixture.At("Docs", "New folder"))).IsTrue();
    }

    static Task Pick(MainForm form, FolderView view)
    {
        form.Tabs.SelectedTab = (TabPage)view.Parent!;
        return Pump.Loaded(view);
    }

    static Task Find(MainForm form)
    {
        form.FindHost.Open();
        form.FindHost.Panel.FindBox.Text = "alpha";
        form.FindHost.Find();
        return form.FindHost.ResultsView!.Searching;
    }

    // Pinned's one folder, the fixture's, clicked.
    static void PickRootInTree(MainForm form) =>
        form.Tree.SelectByUser(form.Tree.Nodes[0].Nodes[0]);

    static async Task<MainForm> Show(Fixture fixture, Settings settings, params string[] paths)
    {
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "120 GB free of 500 GB");
        var form = new QuietForm(paths, settings, places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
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
