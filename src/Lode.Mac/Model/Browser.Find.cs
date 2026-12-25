/// <summary>
/// What a Find in Files search found, for the tab that shows it: the results as they come in,
/// the search still running, and where the keyboard and the scrollbar are in them.
/// </summary>
sealed class Found(FindResults results)
{
    public FindResults Results { get; set; } = results;

    public ConcurrentQueue<FileResult> Queue { get; } = new();

    public CancelSource Cancel { get; } = new();

    /// <summary>
    /// The search, done once everything it found is in <see cref="Results"/>.
    /// </summary>
    public Task Running { get; set; } = Task.CompletedTask;

    public SearchWhere? Where { get; init; }

    public Matcher? Matcher { get; init; }

    /// <summary>
    /// The row the keyboard is on, or -1 for none yet.
    /// </summary>
    public int Row { get; set; } = -1;

    public float Scroll { get; set; }

    /// <summary>
    /// How many files had been searched when the window was last told of it.
    /// </summary>
    public int Seen { get; set; }

    /// <summary>
    /// What Replace wrote, to take back, while the results are of that.
    /// </summary>
    public ReplaceInFiles.Replaced? Undo { get; set; }
}

// Find in Files: its strip along the bottom, the tab its results show in, and Replace.
sealed partial class Browser
{
    const int foundScroller = 8;
    const float findHeight = 110;
    const float foundRowHeight = 20;
    const int mostHistory = 20;

    // The marker's yellow, see-through, behind each match.
    const uint matchColor = 0x66FFC400;

    bool findShown;
    string findText = "";
    string whereText = "";
    string replaceText = "";
    bool replacing;

    // How far back in a box's history Up has gone, and which box: -1 is what was typed.
    int recalled = -1;
    Typing recalledIn;

    enum FindToggle
    {
        Regex,
        Case,
        Word,
        Ignored,
        PreserveCase
    }

    enum FoundAction
    {
        Stop,
        Again,
        Undo
    }

    float FindHeight
    {
        get
        {
            if (findShown)
            {
                return findHeight;
            }

            return 0;
        }
    }

    // What is under the rows, over the status line: the strip, over the Actions panel.
    float BottomHeight => ActionsHeight + FindHeight;

    internal RectangleF FindStrip =>
        new(ListLeft, Size.Height - statusHeight - ActionsHeight - FindHeight, Math.Max(0, Size.Width - ListLeft), FindHeight);

    // Where the results are drawn: all the rows have, and their header's.
    internal RectangleF FoundArea =>
        new(ListLeft, Top, Math.Max(0, Size.Width - ListLeft), Math.Max(0, Size.Height - Top - statusHeight - BottomHeight));

    /// <summary>
    /// The search under way or last run, done once what it found is all in the results: for a
    /// test to wait on.
    /// </summary>
    internal Task FindDone =>
        Tabs.Select(_ => _.Found?.Running).FirstOrDefault(_ => _ != null) ?? Task.CompletedTask;

    /// <summary>
    /// What the strip's three boxes say.
    /// </summary>
    internal (string Find, string Where, string Replace) FindBoxes => (findText, whereText, replaceText);

    bool Toggled(FindToggle toggle) =>
        toggle switch
        {
            FindToggle.Regex => settings.FindRegex,
            FindToggle.Case => settings.FindCaseSensitive,
            FindToggle.Word => settings.FindWholeWord,
            FindToggle.Ignored => settings.FindIgnored,
            _ => settings.FindPreserveCase
        };

    void Toggle(FindToggle toggle)
    {
        switch (toggle)
        {
            case FindToggle.Regex:
                settings.FindRegex = !settings.FindRegex;
                break;
            case FindToggle.Case:
                settings.FindCaseSensitive = !settings.FindCaseSensitive;
                break;
            case FindToggle.Word:
                settings.FindWholeWord = !settings.FindWholeWord;
                break;
            case FindToggle.Ignored:
                settings.FindIgnored = !settings.FindIgnored;
                break;
            case FindToggle.PreserveCase:
                settings.FindPreserveCase = !settings.FindPreserveCase;
                PreviewAgain();
                break;
        }
    }

    List<string> HistoryOf(Typing box) =>
        box switch
        {
            Typing.Find => settings.FindHistory,
            Typing.Where => settings.WhereHistory,
            _ => settings.ReplaceHistory
        };

    static void Remember(List<string> history, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        history.Remove(text);
        history.Insert(0, text);
        if (history.Count > mostHistory)
        {
            history.RemoveRange(mostHistory, history.Count - mostHistory);
        }
    }

    // Up goes back through what a box has said before, and Down forward again, to what was
    // typed.
    void Recall(Typing box, int by)
    {
        var history = HistoryOf(box);
        if (recalledIn != box)
        {
            recalled = -1;
            recalledIn = box;
        }

        var to = Math.Clamp(recalled + by, -1, history.Count - 1);
        if (to == recalled)
        {
            return;
        }

        recalled = to;
        if (to < 0)
        {
            SetText(box, "");
            return;
        }

        SetText(box, history[to]);
    }

    void NextBox(bool back)
    {
        Typing[] boxes = [Typing.Find, Typing.Where, Typing.Replace];
        var at = Array.IndexOf(boxes, TypingIn);
        var step = 1;
        if (back)
        {
            step = boxes.Length - 1;
        }

        TypingIn = boxes[(at + step) % boxes.Length];
    }

    /// <summary>
    /// Opens the strip, for the folder shown, with the keyboard in Find. Where keeps its
    /// patterns from last time, and searches the folder now shown.
    /// </summary>
    void FindInFiles()
    {
        ShowingOptions = false;
        findShown = true;
        whereText = SearchWhere.WithFolder(whereText, Tab.Folder);
        TypingIn = Typing.Find;
        ClampScrolls();
    }

    void CloseFind()
    {
        findShown = false;
        TypingIn = Typing.Rows;
        ClampScrolls();
    }

    void ClampScrolls()
    {
        foreach (var tab in Tabs)
        {
            ClampScroll(tab);
        }
    }

    // From the search box: the same, looked for inside the files of the tab's folder.
    void FindInside(string text)
    {
        FindInFiles();
        findText = text;
        RunFind();
    }

    FindQuery Query()
    {
        var context = 0;
        if (settings.FindContext)
        {
            context = settings.FindContextLines;
        }

        return new(findText, whereText, settings.FindRegex, settings.FindCaseSensitive, settings.FindWholeWord, context, settings.FindHidden, settings.FindIgnored);
    }

    // The tab the results show in, in front: the one there is, or one made for them, after
    // the rest. It keeps the folder searched from, which a search from it searches again.
    BrowserTab ResultsTab(string folder)
    {
        var at = Tabs.FindIndex(_ => _.Found != null);
        if (at < 0)
        {
            Tabs.Add(new(folder));
            at = Tabs.Count - 1;
        }

        Tabs[at].Folder = folder;
        Show(at);
        return Tabs[at];
    }

    /// <summary>
    /// What the strip says, searched for, off the main thread, in the Find Results tab, which
    /// is shown. What it finds comes in as it is found, taken up at each <see cref="Tick"/>.
    /// </summary>
    void RunFind()
    {
        // Not while a Replace is writing files: its results, shown as it ends, would write
        // over this search's.
        if (replacing)
        {
            return;
        }

        var query = Query();
        Remember(settings.FindHistory, findText);
        Remember(settings.WhereHistory, whereText);
        recalled = -1;
        var folder = Tab.Folder;
        var open = Tabs
            .Where(_ => _.Found == null)
            .Select(_ => _.Folder)
            .Distinct()
            .ToList();
        var where = SearchWhere.Parse(query.Where, folder, open, out var error);
        Matcher? matcher = null;
        if (where != null)
        {
            matcher = Matcher.Create(query, out error);
        }

        var tab = ResultsTab(folder);
        tab.Found?.Cancel.Cancel();
        var results = new FindResults(query);
        var found = new Found(results)
        {
            Where = where,
            Matcher = matcher
        };
        tab.Found = found;
        if (error != null ||
            where == null ||
            matcher == null)
        {
            results.Error = error ?? "Nothing to search for.";
            results.Done = true;
            return;
        }

        results.Counts = new();
        results.Report = new();
        var cancel = found.Cancel.Token;
        var search = Task.Run(
            () => ContentSearch.Run(query, where, matcher, null, top => GitCache.Searchable(top, () => GitScope.List(top, cancel)), found.Queue, results.Counts, results.Report, cancel),
            cancel);
        found.Running = Searched(found, results, search);
    }

    async Task Searched(Found found, FindResults results, Task search)
    {
        try
        {
            await search;
        }
        catch (OperationCanceledException)
        {
            results.Stopped = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            results.Stopped = true;
            results.Error = exception.Message;
        }

        Take(found, results);
        results.Done = true;
        Dirty = true;
    }

    // Adds what a search has found since it was last looked at. Nothing once the tab's results
    // are another search's, or what a Replace left.
    static bool Take(Found found, FindResults results)
    {
        if (found.Results != results)
        {
            return false;
        }

        var added = false;
        while (found.Queue.TryDequeue(out var result))
        {
            results.Add(result);
            added = true;
        }

        return added;
    }

    // Each turn of the loop while a search runs: what it has found since, and how far it has
    // got, which the status line says.
    void TickFound()
    {
        foreach (var tab in Tabs)
        {
            if (tab.Found is not {Results.Done: false} found)
            {
                continue;
            }

            var searched = found.Results.Counts.Searched;
            if (Take(found, found.Results) ||
                searched != found.Seen)
            {
                found.Seen = searched;
                Dirty = true;
            }
        }
    }

    static void StopFind(Found found)
    {
        if (!found.Results.Done)
        {
            found.Cancel.Cancel();
        }
    }

    static string FoundStatus(Found found)
    {
        var results = found.Results;
        if (!results.Done)
        {
            return $"Searching… {results.Counts.Searched:N0} files searched";
        }

        if (results.SummaryLines() is [var first, ..])
        {
            return first;
        }

        return "";
    }

    static string Plural(int count, string one, string many)
    {
        if (count == 1)
        {
            return $"1 {one}";
        }

        return $"{count:N0} {many}";
    }

    /// <summary>
    /// Replace: in what Find Results shows, where that is of what the strip says now and the
    /// search finished. Asks first, saying how many, then runs as an action, and Find Results
    /// then shows each line as replaced, with Undo Replace to put the files back.
    /// </summary>
    void ReplaceAll()
    {
        // One at a time: pressed again while the first is writing, a second pass replaced in
        // what the first had replaced.
        if (replacing)
        {
            return;
        }

        var query = Query();
        var tab = Tabs.FirstOrDefault(_ => _.Found != null);
        if (tab?.Found is not
            {
                Matcher: { } matcher,
                Results:
                {
                    Done: true,
                    Stopped: false,
                    Error: null,
                    Replaced: null
                } results
            } found ||
            !results.Query.FindsWhat(query))
        {
            Tell("Find first", "Replace replaces in what Find Results shows. Search for what the strip says, look over what it found, then replace.");
            return;
        }

        var files = results.Files.ToList();
        var matches = files.Sum(_ => _.MatchCount);
        if (matches == 0)
        {
            Tell("Nothing to replace", $"“{query.Find}” was not found.");
            return;
        }

        var replacement = replaceText;
        var asked = head.Ask(
            $"Replace {Plural(matches, "occurrence", "occurrences")} in {Plural(files.Count, "file", "files")}?",
            $"Each “{query.Find}” becomes “{replacement}”, in the files as they are now. Undo Replace, over the results, puts them back.",
            ["Replace", "Cancel"],
            true);
        if (asked != 0)
        {
            return;
        }

        Remember(settings.ReplaceHistory, replacement);
        var preserve = settings.FindPreserveCase;
        IReadOnlyList<string> roots = [tab.Folder];
        if (found.Where is { } where)
        {
            roots = where.Roots;
        }

        ReplaceInFiles.Outcome? done = null;
        replacing = true;
        Act(
            $"Replace \"{query.Find}\"",
            roots,
            (progress, cancel) => Task.Run(
                () =>
                {
                    done = ReplaceInFiles.Run(files, matcher, replacement, preserve, query.ContextLines, progress, cancel);
                    return ReplaceInFiles.Summary(done);
                },
                Cancel.None),
            entry =>
            {
                replacing = false;
                Finished(entry, null);
                if (done == null ||
                    tab.Found != found)
                {
                    return;
                }

                var shown = new FindResults(query)
                {
                    Done = true,
                    Replaced = (replacement, done.Replaced, done.Changed.Count, done.Failed.Count)
                };
                foreach (var file in done.Changed)
                {
                    shown.Add(file);
                }

                found.Results = shown;
                found.Undo = done.Undo;
                found.Row = -1;
                found.Scroll = 0;
                if (previewOf == found)
                {
                    ClosePreview();
                }
            });
    }

    // Puts back what Replace wrote, each file still as Replace left it, off the main thread,
    // then searches again, so the results are of the files as they now are.
    void UndoReplace(BrowserTab tab, Found found)
    {
        if (found.Undo is not { } undo)
        {
            return;
        }

        found.Undo = null;
        work.Run(
            undo.Undo,
            put =>
            {
                lastOutcome = "Replace undone";
                if (put.Failure is { } failure)
                {
                    lastOutcome = "Replace undone in part";
                    head.Ask("Not every file was put back", failure, ["OK"], true);
                }

                if (tab.Found == found &&
                    Tabs.Contains(tab))
                {
                    SearchAgain(tab, found);
                }

                Dirty = true;
            },
            static () =>
            {
            });
    }

    // What the tab's results were of, searched for again from the folder it was searched from.
    void SearchAgain(BrowserTab tab, Found found)
    {
        var query = found.Results.Query;
        findText = query.Find;
        whereText = query.Where;
        Show(Tabs.IndexOf(tab));
        RunFind();
    }

    void DrawFind(Canvas canvas)
    {
        if (!findShown)
        {
            return;
        }

        var palette = Palette;
        var strip = FindStrip;
        canvas.Fill(strip, palette.Chrome);
        canvas.Fill(new(strip.X, strip.Y, strip.Width, 1), palette.Edge);

        const float line = 26;
        const float label = 62;
        var left = strip.X + 12;
        var right = strip.Right - 10;
        var y = strip.Y + 10;

        // Find, with how it is looked for and what looks for it at its right.
        var close = new RectangleF(right - 22, y + 2, 22, 22);
        if (Hovered(close))
        {
            canvas.Fill(close, palette.Hover, 5);
        }

        canvas.Symbol(RectangleF.Inflate(close, -6, -6), "xmark", palette.Dim);
        canvas.Tip(close, "Close (Esc)");
        hits.Add(new(close, HitKind.FindClose));
        var run = new RectangleF(close.X - 8 - 64, y, 64, line);
        PaneButton(canvas, run, "Find", true, true, new(run, HitKind.FindRun));
        var x = run.X - 8;
        x = FindToggleAt(canvas, x, y, 88, "Git-ignored", FindToggle.Ignored, "Search what git ignores too");
        x = FindToggleAt(canvas, x, y, 32, "ab", FindToggle.Word, "Whole words only");
        x = FindToggleAt(canvas, x, y, 32, "Aa", FindToggle.Case, "In the case typed");
        x = FindToggleAt(canvas, x, y, 32, ".*", FindToggle.Regex, "A regular expression");
        canvas.Text(new(left, y, label, line), "Find", palette.Dim, FontRole.Small);
        DrawBox(canvas, new(left + label, y, Math.Max(60, x - 4 - left - label), line), Typing.Find, "Text to look for");

        // Where: folders, files and patterns.
        y += line + 6;
        canvas.Text(new(left, y, label, line), "Where", palette.Dim, FontRole.Small);
        DrawBox(canvas, new(left + label, y, Math.Max(60, right - left - label), line), Typing.Where, "Folders and patterns: *.cs, -bin/");

        // Replace, with its own toggle and button.
        y += line + 6;
        var replace = new RectangleF(right - 108, y, 108, line);
        PaneButton(canvas, replace, "Replace All…", false, true, new(replace, HitKind.FindReplace));
        x = FindToggleAt(canvas, replace.X - 8, y, 108, "Preserve case", FindToggle.PreserveCase, "Each replacement takes its match's case");
        canvas.Text(new(left, y, label, line), "Replace", palette.Dim, FontRole.Small);
        DrawBox(canvas, new(left + label, y, Math.Max(60, x - 4 - left - label), line), Typing.Replace, "What each match becomes");

        // The strip itself, under everything on it.
        hits.Add(new(strip, HitKind.FindStrip));
    }

    // One of the strip's toggles, ending at x: lit while it is on. Returns where it starts.
    float FindToggleAt(Canvas canvas, float x, float y, float width, string text, FindToggle toggle, string tip)
    {
        var palette = Palette;
        var bounds = new RectangleF(x - width, y, width, 26);
        if (Toggled(toggle))
        {
            canvas.Fill(bounds, palette.Accent, 6);
            canvas.Text(bounds, text, palette.SelectedText, FontRole.Small, ItemFlags.Center);
        }
        else
        {
            if (Hovered(bounds))
            {
                canvas.Fill(bounds, palette.Hover, 6);
            }

            canvas.Stroke(bounds, palette.Edge, 6);
            canvas.Text(bounds, text, palette.Dim, FontRole.Small, ItemFlags.Center);
        }

        canvas.Tip(bounds, tip);
        hits.Add(new(bounds, HitKind.FindToggle, (int) toggle));
        return bounds.X - 4;
    }

    // A found file's path as the results show it: from the folder searched, where it is in it.
    static string FoundPath(BrowserTab tab, string path)
    {
        if (IsWithin(path, tab.Folder) &&
            !Locations.Same(path, tab.Folder))
        {
            return Path.GetRelativePath(tab.Folder, path);
        }

        return path;
    }

    // A tab is as wide as four spaces: drawn as a tab, it would be as wide as AppKit says.
    static string Spaced(string text) =>
        text.Replace("\t", "    ");

    static bool CanPick(FindResults.Row row) =>
        row.Kind is FindResults.RowKind.File or FindResults.RowKind.Line;

    void ClampFound(Found found)
    {
        var area = FoundArea;
        found.Scroll = Math.Clamp(found.Scroll, 0, Math.Max(0, found.Results.RowCount * foundRowHeight + 8 - area.Height));
    }

    void DrawFound(Canvas canvas, BrowserTab tab, Found found)
    {
        var palette = Palette;
        var area = FoundArea;
        var results = found.Results;
        var count = results.RowCount;
        ClampFound(found);
        var total = count * foundRowHeight + 8;
        var scroller = 0f;
        if (total > area.Height)
        {
            scroller = head.ScrollerWidth;
        }

        const float gutter = 64;
        var first = Math.Max(0, (int) (found.Scroll / foundRowHeight));
        var last = Math.Min(count - 1, (int) ((found.Scroll + area.Height) / foundRowHeight));
        for (var index = first; index <= last; index++)
        {
            var row = results.RowAt(index);
            var bounds = new RectangleF(area.X, area.Y + 4 + index * foundRowHeight - found.Scroll, area.Width - scroller, foundRowHeight);
            var picked = index == found.Row;
            var lit = RectangleF.Inflate(bounds, -6, 0);
            if (picked)
            {
                canvas.Fill(lit, palette.Selection, 4);
            }
            else if (CanPick(row) && Hovered(bounds))
            {
                canvas.Fill(lit, palette.Hover, 4);
            }

            var ink = palette.Text;
            var dim = palette.Dim;
            if (picked)
            {
                ink = palette.SelectedText;
                dim = palette.SelectedText;
            }

            var text = new RectangleF(bounds.X + 14, bounds.Y, bounds.Width - 28, foundRowHeight);
            switch (row.Kind)
            {
                case FindResults.RowKind.Heading:
                    canvas.Text(text, results.Heading, ink, FontRole.Bold);
                    break;
                case FindResults.RowKind.File:
                {
                    var file = results.FileAt(row.File);
                    var path = FoundPath(tab, file.Path);
                    var said = Plural(file.MatchCount, "match", "matches");
                    if (file.LinesLeftOut)
                    {
                        said += ", not shown";
                    }

                    var wide = Math.Min(head.Width(path, FontRole.Bold) + 4, text.Width - 110);
                    canvas.Icon(new(text.X, bounds.Y + 2, 16, 16), file.Path, false);
                    canvas.Text(new(text.X + 22, bounds.Y, wide, foundRowHeight), path, ink, FontRole.Bold, ItemFlags.TruncateMiddle);
                    canvas.Text(new(text.X + 30 + wide, bounds.Y, 110, foundRowHeight), said, dim, FontRole.Small);
                    canvas.Tip(bounds, file.Path);
                    break;
                }
                case FindResults.RowKind.Line:
                {
                    var line = results.FileAt(row.File).Lines[row.Line];
                    var number = dim;
                    if (!line.IsContext && !picked)
                    {
                        number = palette.Accent;
                    }

                    var body = new RectangleF(bounds.X + gutter, bounds.Y, bounds.Width - gutter - 14, foundRowHeight);
                    if (!picked)
                    {
                        foreach (var (start, length) in line.Matches)
                        {
                            var from = head.Width(Spaced(line.Text[..start]), FontRole.Body);
                            var wide = head.Width(Spaced(line.Text.Substring(start, length)), FontRole.Body);
                            if (from < body.Width)
                            {
                                canvas.Fill(new(body.X + from, bounds.Y + 2, Math.Min(wide, body.Width - from), foundRowHeight - 4), matchColor, 3);
                            }
                        }
                    }

                    canvas.Text(new(bounds.X + 8, bounds.Y, gutter - 16, foundRowHeight), line.Number.ToString(CultureInfo.InvariantCulture), number, FontRole.Small, ItemFlags.Right);
                    canvas.Text(body, Spaced(line.Text), line.IsContext ? dim : ink);
                    break;
                }
                case FindResults.RowKind.Gap:
                    canvas.Text(new(bounds.X + gutter, bounds.Y, 40, foundRowHeight), "…", dim);
                    break;
                case FindResults.RowKind.Summary:
                    canvas.Text(text, results.SummaryLines()[row.Summary], dim);
                    break;
            }

            if (CanPick(row))
            {
                hits.Add(new(RectangleF.Intersect(bounds, area), HitKind.FoundRow, index, Tab: tab, Item: results));
            }
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                foundScroller,
                new(area.Right - scroller, area.Y, scroller, area.Height),
                (int) found.Scroll,
                (int) area.Height,
                (int) total));
        }

        hits.Add(new(area, HitKind.FoundArea, Tab: tab));
    }

    // The toolbar over the results: what was searched for, and what can be done about it.
    void DrawFoundBar(Canvas canvas, BrowserTab tab, Found found, RectangleF bar)
    {
        var palette = Palette;
        var results = found.Results;
        var y = bar.Y + 7;
        var x = Size.Width - 10;

        void Button(string text, float width, FoundAction action)
        {
            var bounds = new RectangleF(x - width, y, width, toolbarHeight - 14);
            PaneButton(canvas, bounds, text, false, true, new(bounds, HitKind.FoundButton, (int) action, Tab: tab));
            x = bounds.X - 8;
        }

        if (!results.Done)
        {
            Button("Stop", 60, FoundAction.Stop);
        }
        else if (found.Undo != null)
        {
            Button("Undo Replace", 110, FoundAction.Undo);
        }
        else if (found.Where != null)
        {
            Button("Search Again", 106, FoundAction.Again);
        }

        canvas.Symbol(new(16, bar.Y + 12, 16, 16), "magnifyingglass", palette.Dim);
        canvas.Text(new(42, bar.Y, Math.Max(0, x - 50), toolbarHeight), results.Heading, palette.Text, FontRole.Bold);
    }

    void ClickFound(Hit hit, InputEvent input)
    {
        if (Tab.Found is not { } found ||
            hit.Tab != Tab)
        {
            return;
        }

        switch (hit.Kind)
        {
            case HitKind.FoundButton:
                switch ((FoundAction) hit.Index)
                {
                    case FoundAction.Stop:
                        StopFind(found);
                        break;
                    case FoundAction.Again:
                        SearchAgain(Tab, found);
                        break;
                    case FoundAction.Undo:
                        UndoReplace(Tab, found);
                        break;
                }

                break;
            case HitKind.FoundRow when hit.Item == found.Results && hit.Index < found.Results.RowCount:
                found.Row = hit.Index;
                if (input.Clicks >= 2)
                {
                    OpenFound(found);
                }

                break;
            case HitKind.FoundArea:
                found.Row = -1;
                break;
        }
    }

    // The file the keyboard's row is of, or is a line of.
    static FileResult? FileOf(Found found)
    {
        if (found.Row < 0 ||
            found.Row >= found.Results.RowCount)
        {
            return null;
        }

        var row = found.Results.RowAt(found.Row);
        if (!CanPick(row))
        {
            return null;
        }

        return found.Results.FileAt(row.File);
    }

    // What Replace would make of a file of Find Results, shown in the diff view in the results'
    // place: the results it is of, the folder the file is in, where a diff's repository would
    // be, and the diff itself, kept as a repository's panes keep theirs.
    Found? previewOf;
    string previewFolder = "";
    RepoPanes previewPanes = new();

    // What is found can be previewed until it has been replaced, with what the Replace box
    // says: of what the results are of, rather than what the strip says now, as it is a file
    // of them.
    static bool CanPreview(Found found) =>
        found is {Matcher: not null, Results: {Replaced: null, Error: null}};

    /// <summary>
    /// Shows the file the keyboard's row is of as it is against the file as Replace would leave
    /// it, the lines taken out of the results left as they are, before anything is replaced.
    /// </summary>
    void PreviewReplace(Found found)
    {
        if (!CanPreview(found) ||
            found.Matcher is not { } matcher ||
            FileOf(found) is not { } file)
        {
            return;
        }

        var preview = new ReplacePreview(file, matcher, replaceText, settings.FindPreserveCase);
        var source = preview.ToSource();
        var shown = new DiffShown
        {
            File = source.File,
            Preview = preview
        };
        previewOf = found;
        previewFolder = source.Repo;
        previewPanes.Diff = shown;
        diffFinding = false;
        ReadDiff(previewFolder, previewPanes, shown);
    }

    // The Replace box, or whether case is kept, changed with a preview showing: it is of what
    // Replace would now write.
    void PreviewAgain()
    {
        if (previewOf is not {Matcher: { } matcher} ||
            previewPanes.Diff is not {Preview: ReplacePreview before} shown)
        {
            return;
        }

        shown.Preview = before with
        {
            Matcher = matcher,
            Replacement = replaceText,
            PreserveCase = settings.FindPreserveCase
        };
        ReadDiff(previewFolder, previewPanes, shown);
    }

    // The results are no longer what the preview was of: replaced, or put back.
    void ClosePreview()
    {
        previewOf = null;
        previewPanes.Diff = null;
    }

    // A line's file is opened in the editor at the line, and a file's at the first line of it
    // that matched.
    void OpenFound(Found found)
    {
        if (FileOf(found) is not { } file)
        {
            return;
        }

        var row = found.Results.RowAt(found.Row);
        var line = file.Lines.FirstOrDefault(_ => !_.IsContext);
        if (row.Kind == FindResults.RowKind.Line)
        {
            line = file.Lines[row.Line];
        }

        if (line == null)
        {
            EditAt(file.Path, 1, 1);
            return;
        }

        EditAt(file.Path, line.Number, line.Column);
    }

    // The keyboard's row moved by a number of rows that can be picked, stopping at either end.
    void MoveFound(Found found, int by)
    {
        var results = found.Results;
        var count = results.RowCount;
        var step = Math.Sign(by);
        var at = found.Row;
        var to = at;
        for (var left = Math.Abs(by); left > 0;)
        {
            at += step;
            if (at < 0 ||
                at >= count)
            {
                break;
            }

            if (CanPick(results.RowAt(at)))
            {
                to = at;
                left--;
            }
        }

        // With nothing under the keyboard yet, up starts from the bottom.
        if (found.Row < 0 &&
            by < 0)
        {
            for (to = count - 1; to >= 0 && !CanPick(results.RowAt(to)); to--)
            {
            }
        }

        if (to >= 0)
        {
            found.Row = to;
            RevealFound(found);
        }
    }

    void RevealFound(Found found)
    {
        var area = FoundArea;
        var top = found.Row * foundRowHeight;
        if (top < found.Scroll)
        {
            found.Scroll = top;
        }
        else if (top + foundRowHeight + 8 > found.Scroll + area.Height)
        {
            found.Scroll = top + foundRowHeight + 8 - area.Height;
        }

        ClampFound(found);
    }

    // The next line that matches, or the one before, from the keyboard's row.
    void NextMatch(bool forward)
    {
        if (Tab.Found is not { } found)
        {
            return;
        }

        // From the row after the keyboard's, or the one before it: with the keyboard on none,
        // from the top, or going back from the bottom.
        var from = found.Row + 1;
        if (!forward)
        {
            from = found.Row - 1;
            if (found.Row < 0)
            {
                from = found.Results.RowCount - 1;
            }
        }

        var to = found.Results.NextMatchRow(from, forward);
        if (to >= 0)
        {
            found.Row = to;
            RevealFound(found);
        }
    }

    // Takes the keyboard's row out of the results, and so out of what Replace replaces: a
    // line, or on a file's own row the whole file.
    void RemoveFound(Found found)
    {
        var results = found.Results;
        if (found.Row < 0 ||
            found.Row >= results.RowCount ||
            results.Replaced != null)
        {
            return;
        }

        var row = results.RowAt(found.Row);
        switch (row.Kind)
        {
            case FindResults.RowKind.File:
                results.Remove(row.File);
                break;
            case FindResults.RowKind.Line:
                if (!results.RemoveLine(row.File, row.Line))
                {
                    return;
                }

                break;
            default:
                return;
        }

        // The keyboard stays where it was, on what moved up into the row, or the last there is.
        var count = results.RowCount;
        var at = Math.Min(found.Row, count - 1);
        while (at >= 0 &&
               !CanPick(results.RowAt(at)))
        {
            at--;
        }

        found.Row = at;
        ClampFound(found);
    }

    void FoundKey(Found found, InputEvent input)
    {
        var page = Math.Max(1, (int) (FoundArea.Height / foundRowHeight) - 1);
        switch (input.Id)
        {
            case KeyCodes.Up:
                MoveFound(found, -1);
                break;
            case KeyCodes.Down:
                MoveFound(found, 1);
                break;
            case KeyCodes.PageUp:
                MoveFound(found, -page);
                break;
            case KeyCodes.PageDown:
                MoveFound(found, page);
                break;
            case KeyCodes.Home:
                found.Row = -1;
                MoveFound(found, 1);
                break;
            case KeyCodes.End:
                found.Row = -1;
                MoveFound(found, -1);
                break;
            case KeyCodes.Return:
            case KeyCodes.Enter:
                OpenFound(found);
                break;
            case KeyCodes.Delete:
                RemoveFound(found);
                break;
            case KeyCodes.Space:
                PreviewReplace(found);
                break;
            case KeyCodes.F4:
                NextMatch(!input.Modifiers.HasFlag(InputModifiers.Shift));
                break;
            case KeyCodes.Escape:
                found.Row = -1;
                break;
        }
    }

    void FoundMenu(Hit hit, InputEvent input)
    {
        if (Tab.Found is not { } found ||
            hit.Item != found.Results ||
            hit.Index >= found.Results.RowCount)
        {
            return;
        }

        found.Row = hit.Index;
        if (FileOf(found) is not { } file)
        {
            return;
        }

        var row = found.Results.RowAt(found.Row);
        var items = new List<MenuEntry>
        {
            new(1, "Open"),
            new(2, "Show in Folder"),
            new(3, "Reveal in Finder"),
            MenuEntry.Line(),
            new(4, "Copy Path")
        };
        if (row.Kind == FindResults.RowKind.Line)
        {
            items.Add(new(5, "Copy Line"));
        }

        items.Add(new(6, "Copy All Results"));
        items.Add(MenuEntry.Line());
        items.Add(new(8, "Preview Replace", Disabled: !CanPreview(found)));
        items.Add(new(7, "Remove from Results", Disabled: found.Results.Replaced != null));
        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case 1:
                OpenFound(found);
                break;
            case 2:
                if (Path.GetDirectoryName(file.Path) is { } folder)
                {
                    Show(AddTab(folder, select: file.Path));
                }

                break;
            case 3:
                head.Reveal(file.Path);
                break;
            case 4:
                head.CopyText(file.Path);
                break;
            case 5:
                head.CopyText(file.Lines[row.Line].Text);
                break;
            case 6:
                head.CopyText(found.Results.ToText());
                break;
            case 7:
                RemoveFound(found);
                break;
            case 8:
                PreviewReplace(found);
                break;
        }
    }
}
