// The diff of a file picked in Changes, or of one changed by the commit picked in History, drawn
// in place of the folder's rows, beside the pane it was picked in: its lines one above the other
// or the old beside the new, each with the number it has on either side, what was added and
// deleted in their colours, the code in its language's, and, of a change not yet committed, a
// box by each to say whether it goes in the commit. Its rows are drawn in Browser.DiffRows.cs.

sealed partial class Browser
{
    const int diffScroller = 9;
    const float diffRowHeight = 18;
    const float diffHeadHeight = 30;
    const float diffHintHeight = 22;

    // How far the arrow keys, and a notch of a wheel turned sideways, take the lines across.
    const int diffColumnsAcross = 4;

    sealed class DiffShown
    {
        public required Change File { get; set; }

        /// <summary>
        /// The commit the diff is of what it changed. Null for a change not yet committed.
        /// </summary>
        public GitCommit? Commit { get; init; }

        /// <summary>
        /// What the diff is read from in place of git: what Find in Files' Replace would make
        /// of a file, before anything is replaced. Null for a change of a repository's.
        /// </summary>
        public IDiffPreview? Preview { get; set; }

        /// <summary>
        /// Null until it is read.
        /// </summary>
        public FileDiff? Diff { get; set; }

        /// <summary>
        /// The diff laid out as it was read: its hunks alone, with no more of the file shown
        /// around them.
        /// </summary>
        public DiffLayout? AsRead { get; set; }

        /// <summary>
        /// The diff laid out as it is shown: as it was read, or with more of the file around
        /// its hunks.
        /// </summary>
        public DiffLayout? Layout
        {
            get;
            set
            {
                // Rows come or gone, those picked are not the ones that were.
                if (value?.Rows.Count != field?.Rows.Count)
                {
                    Run = null;
                    Ticked = null;
                }

                field = value;
            }
        }

        /// <summary>
        /// The rows picked, for what is done to several lines at once. Null with none.
        /// </summary>
        public DiffRun? Run { get; set; }

        /// <summary>
        /// The row whose tick was clicked last, which a tick clicked with Shift is for the run
        /// from.
        /// </summary>
        public DiffRun? Ticked { get; set; }

        /// <summary>
        /// Where the rows start, when it was last drawn: what a drag down them is told by.
        /// </summary>
        public float RowsTop { get; set; }

        /// <summary>
        /// Whether it was read with changes in whitespace alone left out. No line of it is
        /// picked or discarded then: git would be handed a patch it didn't make.
        /// </summary>
        public bool HideWhitespace { get; set; }

        // A picture as it was and as it is, each in a file for the renderer to draw from.
        public string? Before { get; set; }

        public string? After { get; set; }

        /// <summary>
        /// The first row shown: whole rows are scrolled, so none is cut.
        /// </summary>
        public int First { get; set; }

        public float Wheel { get; set; }

        /// <summary>
        /// The first column shown, of lines too long for the width: whole columns are scrolled.
        /// </summary>
        public int Left { get; set; }

        public float WheelAcross { get; set; }

        /// <summary>
        /// How many rows, and how many columns of a line, fitted when it was last drawn: what
        /// a match is brought into view by.
        /// </summary>
        public int RowsFit { get; set; }

        public int ColumnsFit { get; set; }

        /// <summary>
        /// What its rows have of what the find bar looks for. Null with nothing looked for.
        /// </summary>
        public DiffFound? Found { get; set; }

        /// <summary>
        /// Whether it was asked to be shown though it is too big to show straight away.
        /// </summary>
        public bool EvenIfLarge { get; set; }

        // Counts the reads asked for, so what one found is dropped where another was asked
        // for since.
        public int Asked { get; set; }
    }

    /// <summary>
    /// The diff drawn in place of the tab in front's rows, if one is: that of the pane showing,
    /// where the rows have any room beside it.
    /// </summary>
    DiffShown? ShownDiff
    {
        get
        {
            if (ShowingOptions ||
                Tabs.Count == 0 ||
                Body.Width < 1)
            {
                return null;
            }

            // Over Find Results, what Replace would make of one of the files found.
            if (Tab.Found is { } found)
            {
                if (found == previewOf)
                {
                    return previewPanes.Diff;
                }

                return null;
            }

            if (Pane == GitPane.None ||
                Tab.Git.Repo is not { } repo ||
                !repoPanes.TryGetValue(repo, out var state) ||
                state.Diff is not { } diff)
            {
                return null;
            }

            // One of a commit is History's, and one of what is uncommitted Changes'.
            if (diff.Commit == null != (Pane == GitPane.Changes))
            {
                return null;
            }

            return diff;
        }
    }

    internal bool ShowingDiff => ShownDiff != null;

    // Where the diff shown is kept: with a repository's panes, or, what Replace would make of a
    // file found, with the results it is of, the file's folder in the repository's place.
    (string Repo, RepoPanes State)? DiffHome
    {
        get
        {
            if (Tab.Found is { } found)
            {
                if (found == previewOf)
                {
                    return (previewFolder, previewPanes);
                }

                return null;
            }

            if (Tab.Git.Repo is { } repo)
            {
                return (repo, PanesOf(repo));
            }

            return null;
        }
    }

    internal RectangleF DiffBounds
    {
        get
        {
            var body = Body;
            return new(body.X, Top, body.Width, body.Bottom - Top);
        }
    }

    static RectangleF DiffRowsArea(RectangleF bounds) =>
        new(bounds.X, bounds.Y + diffHeadHeight, bounds.Width, Math.Max(0, bounds.Height - diffHeadHeight));

    // Lines are picked of a change not yet committed, but part way through a merge, when git
    // commits everything, and with whitespace changes hidden, when the lines shown are not the
    // patch git would be handed.
    static bool CanPick(RepoPanes state, DiffShown shown) =>
        shown.Commit == null &&
        shown.Preview == null &&
        !shown.HideWhitespace &&
        !state.Changes.Merging;

    void ShowDiff(string repo, RepoPanes state, Change file, GitCommit? commit)
    {
        if (state.Diff is { } already &&
            already.File.Path == file.Path &&
            already.Commit?.Sha == commit?.Sha)
        {
            return;
        }

        var shown = new DiffShown
        {
            File = file,
            Commit = commit
        };
        state.Diff = shown;
        ReadDiff(repo, state, shown);
    }

    // What is shown stays until what is read takes its place: read again as the file changes,
    // the diff is not emptied to say it is being read.
    void ReadDiff(string repo, RepoPanes state, DiffShown shown)
    {
        var asked = ++shown.Asked;
        var evenIfLarge = shown.EvenIfLarge;
        var hideWhitespace = settings.DiffHideWhitespace;
        var split = settings.DiffSplit;
        var source = new DiffSource(repo, shown.File, shown.Commit, state.Changes.HasCommits, state.Changes.Merging)
        {
            Preview = shown.Preview
        };

        // A preview is of two texts, with no git to leave the whitespace out.
        if (source.Preview != null)
        {
            hideWhitespace = false;
        }

        Read(
            () => ReadDiffOf(source, hideWhitespace, split, evenIfLarge),
            read =>
            {
                if (state.Diff != shown ||
                    shown.Asked != asked)
                {
                    return;
                }

                // Shown more of the file than its hunks, it is shown as much of it again: read
                // again as the file changes, the lines brought in would otherwise go.
                var layout = read.Layout;
                if (layout is {Lines: { } lines} &&
                    shown is {AsRead: { } before, Layout: { } expanded} &&
                    !ReferenceEquals(before.Hunks, expanded.Hunks))
                {
                    layout = Relaid(layout, DiffExpansion.ExpandAsShown(layout.Hunks, expanded.Hunks, lines), layout.Split);
                }

                shown.Diff = read.Diff;
                shown.AsRead = read.Layout;
                shown.Layout = layout;
                shown.HideWhitespace = hideWhitespace;
                shown.Before = read.Before;
                shown.After = read.After;
                Dirty = true;
            });
    }

    // Everything that takes as long as the diff is big, off the main thread: reading it, laying
    // it out, and going through the file for its code's colours. The file's lines are read with
    // it, for the arrows that show more of it, where it is small enough to.
    static (FileDiff Diff, DiffLayout? Layout, string? Before, string? After) ReadDiffOf(DiffSource source, bool hideWhitespace, bool split, bool evenIfLarge)
    {
        FileDiff diff;
        IReadOnlyList<string>? previewed = null;
        if (source.Preview is { } preview)
        {
            (diff, previewed) = preview.Read(evenIfLarge);
        }
        else
        {
            diff = GitFileDiff.Read(source, hideWhitespace, evenIfLarge, Cancel.None);
        }

        switch (diff)
        {
            case TextDiff text:
                var lines = previewed;
                if (source.Preview == null)
                {
                    lines = GitFileDiff.NewLines(source);
                }

                var layout = DiffLayout.Of(text, lines, split);
                layout = layout with
                {
                    Syntax = DiffSyntax.Of(source.File.Path, layout.Hunks, layout.Lines)
                };
                return (diff, layout, null, null);
            case ImageDiff image:
                try
                {
                    return (diff, null, PictureFile(image.Old, source.File.Path), PictureFile(image.New, source.File.Path));
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    return (new FailedDiff(exception.Message), null, null, null);
                }
        }

        return (diff, null, null, null);
    }

    // A picture's bytes in a file, which is what the renderer draws one from, named for what is
    // in it: the same picture is written once, and one that changed is another file, so
    // nothing kept of the one before is drawn for it.
    static string? PictureFile(byte[]? bytes, string path)
    {
        if (bytes == null)
        {
            return null;
        }

        var folder = Path.Combine(Path.GetTempPath(), "Lode", "Pictures");
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes), 0, 8)}{Path.GetExtension(path)}");
        if (!File.Exists(file))
        {
            File.WriteAllBytes(file, bytes);
        }

        return file;
    }

    // What is uncommitted was read again: the diff of a file no longer among it is put away,
    // and that of one still there read again, as the file may have changed.
    void ChangesRead(string repo, RepoPanes state)
    {
        if (state.Diff is not {Commit: null} shown)
        {
            return;
        }

        var file = state.Changes.Files.FirstOrDefault(_ => _.Path == shown.File.Path);
        if (file == null)
        {
            state.Diff = null;
            return;
        }

        shown.File = file;
        ReadDiff(repo, state, shown);
    }

    void CloseDiff()
    {
        if (DiffHome is var (_, state))
        {
            state.Diff = null;
        }

        diffFinding = false;

        // Back at the files, the keys are for them.
        paneKeys = false;
    }

    void DrawDiff(Canvas canvas, BrowserTab tab, string repo, RepoPanes state, DiffShown shown)
    {
        var palette = Palette;
        var bounds = DiffBounds;
        canvas.Fill(bounds, palette.Background);

        var area = DiffRowsArea(bounds);
        switch (shown.Diff)
        {
            case null:
                Say(canvas, area, "Reading the diff…");
                break;
            case TextDiff text when shown.Layout is { } layout:
                if (diffFinding)
                {
                    area = DrawDiffFind(canvas, tab, shown, layout, area);
                }

                // Why no line has a box to pick it, where one would expect them.
                if (shown is {Commit: null, Preview: null, HideWhitespace: true} &&
                    !state.Changes.Merging)
                {
                    var hint = new RectangleF(area.X, area.Y, area.Width, diffHintHeight);
                    canvas.Fill(hint, palette.Chrome);
                    canvas.Fill(new(hint.X, hint.Bottom - 1, hint.Width, 1), palette.Edge);
                    canvas.Text(new(hint.X + 12, hint.Y, Math.Max(0, hint.Width - 24), hint.Height - 1), "Lines can’t be picked with whitespace changes hidden.", palette.Dim, FontRole.Small);
                    area = new(area.X, hint.Bottom, area.Width, Math.Max(0, area.Bottom - hint.Bottom));
                }

                DrawDiffRows(canvas, tab, repo, state, shown, text, layout, area);
                break;
            case ImageDiff:
                DrawPictures(canvas, shown, area);
                break;
            case BinaryDiff:
                Say(canvas, area, "A binary file: none of it can be shown as lines.");
                break;
            case LargeDiff:
                Say(canvas, area, "The diff is too big to show straight away.");
                var show = "Show It Anyway";
                var width = head.Width(show, FontRole.Body) + 24;
                PaneButton(canvas, new(area.X + (area.Width - width) / 2, area.Y + 64, width, 26), show, false, true, new(default, HitKind.DiffButton, Tab: tab));
                break;
            case UnrenderableDiff:
                Say(canvas, area, "The diff is too big to show.");
                break;
            case EmptyDiff:
                Say(canvas, area, "Nothing to show: an empty file, a rename alone, or a change of mode.");
                break;
            case FailedDiff failed:
                DrawParagraph(canvas, new(area.X + 16, area.Y + 14, area.Width - 32, area.Height - 14), failed.Error);
                break;
        }

        // The bar over it: the file, how much of it changed, and the way back to the rows.
        var bar = new RectangleF(bounds.X, bounds.Y, bounds.Width, diffHeadHeight);
        canvas.Fill(bar, palette.Chrome);
        canvas.Fill(new(bar.X, bar.Bottom - 1, bar.Width, 1), palette.Edge);
        var close = new RectangleF(bar.Right - 28, bar.Y + 5, 20, 20);
        if (Hovered(close))
        {
            canvas.Fill(close, palette.Hover, 4);
        }

        canvas.Symbol(RectangleF.Inflate(close, -5, -5), "xmark", palette.Dim);
        var back = "Back to the files (Esc)";
        if (shown.Preview != null)
        {
            back = "Back to the results (Esc)";
        }

        canvas.Tip(close, back);
        hits.Add(new(close, HitKind.DiffClose, Tab: tab));

        var right = close.X - 8;
        if (shown.Diff is TextDiff counted)
        {
            // How a diff of text is shown, which is how every one is from then on.
            var options = new RectangleF(right - 20, bar.Y + 5, 20, 20);
            if (Hovered(options))
            {
                canvas.Fill(options, palette.Hover, 4);
            }

            canvas.Symbol(RectangleF.Inflate(options, -3, -3), "ellipsis.circle", palette.Dim);
            canvas.Tip(options, "How the diff is shown");
            hits.Add(new(options, HitKind.DiffOptions, Tab: tab));
            right = options.X - 8;
            var deleted = $"−{counted.Deleted:N0}";
            var added = $"+{counted.Added:N0}";
            var deletedWidth = head.Width(deleted, FontRole.Small) + 2;
            var addedWidth = head.Width(added, FontRole.Small) + 2;
            canvas.Text(new(right - deletedWidth, bar.Y, deletedWidth, bar.Height), deleted, palette.Deleted, FontRole.Small, ItemFlags.Right);
            right -= deletedWidth + 8;
            canvas.Text(new(right - addedWidth, bar.Y, addedWidth, bar.Height), added, palette.Added, FontRole.Small, ItemFlags.Right);
            right -= addedWidth + 10;
        }

        DrawChangeMark(canvas, bar, bar.X + 10, shown.File, false);
        var title = PathText(shown.File);
        if (shown.Commit is { } commit)
        {
            title = $"{title} · {commit.ShortSha}";
        }

        if (shown.Preview != null)
        {
            title = $"{title} · as Replace would leave it";
        }

        canvas.Text(new(bar.X + 32, bar.Y, Math.Max(0, right - bar.X - 32), bar.Height), title, palette.Text, FontRole.Bold, ItemFlags.TruncateMiddle);
        hits.Add(new(bounds, HitKind.DiffArea, Tab: tab));
    }

    void Say(Canvas canvas, RectangleF area, string text) =>
        canvas.Text(new(area.X + 16, area.Y + 30, area.Width - 32, 24), text, Palette.Dim, flags: ItemFlags.Center);

    // A picture as it was beside it as it is, or the one there is of one added or deleted.
    void DrawPictures(Canvas canvas, DiffShown shown, RectangleF area)
    {
        var sides = new List<(string Label, string File)>();
        if (shown.Before is { } before)
        {
            sides.Add((shown.After == null ? "Deleted" : "Before", before));
        }

        if (shown.After is { } after)
        {
            sides.Add((shown.Before == null ? "Added" : "After", after));
        }

        if (sides.Count == 0)
        {
            Say(canvas, area, "A picture that can’t be read.");
            return;
        }

        var width = area.Width / sides.Count;
        for (var index = 0; index < sides.Count; index++)
        {
            var side = new RectangleF(area.X + index * width, area.Y, width, area.Height);
            canvas.Text(new(side.X + 12, side.Y + 8, side.Width - 24, 18), sides[index].Label, Palette.Dim, FontRole.Small, ItemFlags.Center);
            var picture = new RectangleF(side.X + 16, side.Y + 34, Math.Max(0, side.Width - 32), Math.Max(0, side.Height - 50));
            canvas.Image(picture, sides[index].File);
        }
    }

    static List<int> PickableOf(DiffHunk hunk)
    {
        var lines = new List<int>();
        foreach (var line in hunk.Lines)
        {
            if (line is {IsChange: true, Index: { } index})
            {
                lines.Add(index);
            }
        }

        return lines;
    }

    // The lines a row stands for: its own, or, a hunk's heading, every one of the hunk's that
    // was added or deleted. Side by side a row can have a line on each side, and stands for the
    // one on the side asked for.
    static List<int> LinesOf(DiffLayout layout, int rowIndex, bool old)
    {
        if (rowIndex < 0 ||
            rowIndex >= layout.Rows.Count)
        {
            return [];
        }

        var row = layout.Rows[rowIndex];
        if (row.Kind == DiffRowKind.Hunk)
        {
            return PickableOf(layout.Hunks[row.HunkIndex]);
        }

        if (LineOf(row, old) is {IsChange: true, Index: { } index})
        {
            return [index];
        }

        return [];
    }

    // A row's line on a side: the old file's or the new one's, and the one it has where it
    // has none on that side.
    static DiffLine? LineOf(DiffRow row, bool old)
    {
        if (old &&
            row.Before != null)
        {
            return row.Before;
        }

        return row.After ?? row.Before;
    }

    void ClickDiff(Hit hit, InputEvent input)
    {
        if (DiffHome is not var (repo, state) ||
            ShownDiff is not { } shown)
        {
            return;
        }

        switch (hit.Kind)
        {
            case HitKind.DiffClose:
                CloseDiff();
                return;
            case HitKind.DiffButton:
                shown.EvenIfLarge = true;
                ReadDiff(repo, state, shown);
                return;
            case HitKind.DiffTick:
                PressDiffTick(repo, state, shown, hit, input);
                return;
            case HitKind.DiffRow:
                PressDiffRow(shown, hit, input);
                return;
            case HitKind.DiffOptions:
                DiffOptions(repo, state, shown, hit);
                return;
            case HitKind.DiffFindButton:
                ClickDiffFind(hit.Index);
                return;
            case HitKind.DiffExpandUp:
                ExpandDiff(shown, hit.Index, true);
                return;
            case HitKind.DiffExpandDown:
                ExpandDiff(shown, hit.Index, false);
                return;
        }
    }

    const int diffHideWhitespace = 1;
    const int diffUnified = 2;
    const int diffSideBySide = 3;
    const int diffWholeFile = 4;
    const int diffChangesOnly = 5;

    // How a diff is shown, from the button in its bar: each is kept, for every diff after.
    void DiffOptions(string repo, RepoPanes state, DiffShown shown, Hit hit)
    {
        var split = settings.DiffSplit;
        List<MenuEntry> items =
        [
            new(diffHideWhitespace, "Hide Whitespace Changes", Checked: settings.DiffHideWhitespace, Disabled: shown.Preview != null),
            MenuEntry.Line(),
            new(diffUnified, "Unified", Checked: !split),
            new(diffSideBySide, "Side by Side", Checked: split),
            MenuEntry.Line(),
            new(diffWholeFile, "Show the Whole File", Disabled: !CanExpand(shown)),
            new(diffChangesOnly, "Show Only the Changes", Disabled: !IsExpanded(shown))
        ];
        DrawNow?.Invoke();
        switch (head.Menu(items, hit.Bounds.X, hit.Bounds.Bottom + 2))
        {
            case diffHideWhitespace:
                // Read again: it is git that leaves them out.
                settings.DiffHideWhitespace = !settings.DiffHideWhitespace;
                settings.Save();
                ReadDiff(repo, state, shown);
                break;
            case diffUnified:
                SplitDiff(shown, false);
                break;
            case diffSideBySide:
                SplitDiff(shown, true);
                break;
            case diffWholeFile:
                if (shown.Layout is {Lines: { } lines} layout &&
                    DiffExpansion.ExpandWhole(layout.Hunks, lines) is { } whole)
                {
                    Reshow(shown, Relaid(layout, whole, layout.Split));
                }

                break;
            case diffChangesOnly:
                if (shown is {Layout: { } expanded, AsRead: { } read})
                {
                    Reshow(shown, Relaid(expanded, read.Hunks, expanded.Split));
                }

                break;
        }
    }

    void SplitDiff(DiffShown shown, bool split)
    {
        if (settings.DiffSplit == split)
        {
            return;
        }

        settings.DiffSplit = split;
        settings.Save();
        if (shown.Layout is { } layout)
        {
            Reshow(shown, Relaid(layout, layout.Hunks, split));
        }
    }

    // More of the file can be shown where its lines were read, and there is any of it the hunks
    // leave out: between two of them, or above the only one.
    static bool CanExpand(DiffShown shown) =>
        shown.Layout is {Lines: not null} layout &&
        (layout.Hunks.Count > 1 || layout.Hunks is [{Expansion: HunkExpansion.Up}]);

    static bool IsExpanded(DiffShown shown) =>
        shown is {AsRead: { } read, Layout: { } layout} &&
        !ReferenceEquals(read.Hunks, layout.Hunks);

    // Shows more of the file at a hunk's heading: above the hunk, or below the one before it.
    // The rows above the heading are as they were, so what is at the top stays there.
    static void ExpandDiff(DiffShown shown, int rowIndex, bool up)
    {
        if (shown.Layout is not {Lines: { } lines} layout ||
            rowIndex < 0 ||
            rowIndex >= layout.Rows.Count ||
            layout.Rows[rowIndex].Kind != DiffRowKind.Hunk)
        {
            return;
        }

        var hunkIndex = layout.Rows[rowIndex].HunkIndex;
        IReadOnlyList<DiffHunk>? expanded = null;
        if (up)
        {
            expanded = DiffExpansion.Expand(layout.Hunks, hunkIndex, true, lines);
        }
        else if (layout.Hunks[hunkIndex].Expansion is HunkExpansion.Down or HunkExpansion.Both)
        {
            expanded = DiffExpansion.Expand(layout.Hunks, hunkIndex - 1, false, lines);
        }

        if (expanded != null)
        {
            shown.Layout = Relaid(layout, expanded, layout.Split);
        }
    }

    // A diff laid out another way, with the line that was at the top still there: rows come
    // and go above it, so the row it is on is not the row it was.
    static void Reshow(DiffShown shown, DiffLayout layout)
    {
        int? oldNumber = null;
        int? newNumber = null;
        var heading = false;
        if (shown.Layout is { } before)
        {
            for (var index = Math.Max(0, shown.First); index < before.Rows.Count; index++)
            {
                var row = before.Rows[index];
                if (row.Kind != DiffRowKind.Hunk)
                {
                    oldNumber = row.Before?.OldNumber;
                    newNumber = row.After?.NewNumber;
                    break;
                }

                // A heading was at the top, over that line.
                heading = true;
            }
        }

        shown.Layout = layout;
        for (var index = 0; index < layout.Rows.Count; index++)
        {
            var row = layout.Rows[index];
            if (row.Kind == DiffRowKind.Hunk)
            {
                continue;
            }

            if (newNumber != null && row.After?.NewNumber == newNumber ||
                oldNumber != null && row.Before?.OldNumber == oldNumber)
            {
                // Still over it, where the line still starts a hunk.
                if (heading &&
                    index > 0 &&
                    layout.Rows[index - 1].Kind == DiffRowKind.Hunk)
                {
                    index--;
                }

                shown.First = index;
                return;
            }
        }
    }

    const int diffCopyLine = 1;
    const int diffDiscardLine = 2;
    const int diffDiscardHunk = 3;

    void DiffMenu(Hit hit, InputEvent input)
    {
        if (DiffHome is not var (repo, state) ||
            ShownDiff is not {Diff: TextDiff diff, Layout: { } layout} shown ||
            hit.Index < 0 ||
            hit.Index >= layout.Rows.Count)
        {
            return;
        }

        // On one of several lines picked the menu is for them all, and on another for it alone.
        if (shown.Run is {Several: true} run &&
            run.Has(hit.Index))
        {
            DiffRunMenu(repo, state, shown, diff, layout, run, input);
            return;
        }

        var row = layout.Rows[hit.Index];
        var hunk = layout.Hunks[row.HunkIndex];

        // Side by side, the line of the side that was clicked.
        var old = hit.Item is true;
        shown.Run = new(hit.Index, hit.Index, old);
        var line = LineOf(row, old);

        // Lines are discarded of a change not yet committed, where git can take them out of
        // the file: not of one new to git, which has nothing to put back.
        var discardable = CanPick(state, shown) && LinePatch.CanDiscard(diff);
        var own = LinesOf(layout, hit.Index, old);
        // Only what git has yet to commit has lines to discard: not a commit's, nor those of
        // what Replace would write, which is in no file yet.
        var uncommitted = shown is {Commit: null, Preview: null};
        var items = new List<MenuEntry>();
        if (row.Kind != DiffRowKind.Hunk)
        {
            items.Add(new(diffCopyLine, "Copy Line"));
            if (uncommitted)
            {
                items.Add(MenuEntry.Line());
                items.Add(new(diffDiscardLine, DiscardLineText(line), Disabled: !discardable || own.Count == 0));
            }
        }

        if (uncommitted)
        {
            items.Add(new(diffDiscardHunk, "Discard Hunk…", Disabled: !discardable || PickableOf(hunk).Count == 0));
        }

        if (items.Count == 0)
        {
            return;
        }

        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case diffCopyLine when line != null:
                head.CopyText(line.Content);
                break;
            case diffDiscardLine:
                DiscardLines(repo, state, shown, diff, own, line is {Kind: DiffLineKind.Add} ? "the added line" : "the deleted line");
                break;
            case diffDiscardHunk:
                DiscardLines(repo, state, shown, diff, PickableOf(hunk), "the hunk");
                break;
        }
    }

    static string DiscardLineText(DiffLine? line)
    {
        if (line is {Kind: DiffLineKind.Add})
        {
            return "Discard Added Line…";
        }

        if (line is {Kind: DiffLineKind.Delete})
        {
            return "Discard Deleted Line…";
        }

        return "Discard Line…";
    }

    // Having asked, the file as it is goes to the Trash first, and the lines are taken out of
    // it on disk: an added line taken away, a deleted one put back. Lines of the file left out
    // of the commit stay left out, which the file changed would otherwise forget, ticking it
    // whole again.
    void DiscardLines(string repo, RepoPanes state, DiffShown shown, TextDiff diff, IReadOnlyList<int> lines, string what)
    {
        if (lines.Count == 0 ||
            Busy("Discard", [repo]))
        {
            return;
        }

        var path = shown.File.Path;
        if (head.Ask(
                $"Discard {what} in {path}?",
                "The file as it is now goes to the Trash first, so it can be got back.",
                ["Cancel", "Discard"],
                true) != 1)
        {
            return;
        }

        var source = new DiffSource(repo, shown.File, null, state.Changes.HasCommits, state.Changes.Merging);
        var patchHash = diff.PatchHash;
        CommitDrafts.Of(repo).Picks.TryGetValue(path, out var picked);
        Git(
            "Discard",
            new([repo], repo),
            async (_, cancel) =>
            {
                var discarded = await GitChanges.DiscardLines(source, patchHash, lines, ToTrash, cancel);
                if (discarded.Succeeded &&
                    picked is {State: null} &&
                    picked.PatchHash == patchHash)
                {
                    var after = await Task.Run(() => GitFileDiff.Read(source, false, true, cancel), cancel);
                    if (after is TextDiff afterDiff &&
                        picked.AfterDiscarding(diff, lines.ToHashSet(), afterDiff) is { } kept)
                    {
                        CommitDrafts.KeepPicks(repo, path, kept);
                    }
                }

                List<CodeCommands.RepoResult> results = [discarded];
                return results;
            });
    }

    // The keys while a diff is shown in place of the rows are the diff's: the rows can't be
    // seen, so no key picks one, or sends one to the Trash.
    void DiffKey(DiffShown shown, InputEvent input)
    {
        var page = Math.Max(1, (int) (DiffRowsArea(DiffBounds).Height / diffRowHeight) - 1);
        switch (input.Id)
        {
            case KeyCodes.Escape:
                // The find bar first, then the diff.
                if (diffFinding)
                {
                    CloseDiffFind();
                    return;
                }

                CloseDiff();
                return;
            case KeyCodes.Up when input.Modifiers.HasFlag(InputModifiers.Shift) && ExtendDiffRun(shown, -1):
            case KeyCodes.Down when input.Modifiers.HasFlag(InputModifiers.Shift) && ExtendDiffRun(shown, 1):
            case KeyCodes.Space when ToggleDiffRun(shown):
                return;
            case KeyCodes.Up:
                shown.First--;
                return;
            case KeyCodes.Down:
                shown.First++;
                return;
            case KeyCodes.PageUp:
                shown.First -= page;
                return;
            case KeyCodes.PageDown or KeyCodes.Space:
                shown.First += page;
                return;
            case KeyCodes.Home:
                shown.First = 0;
                return;
            case KeyCodes.End:
                shown.First = int.MaxValue / 2;
                return;
            case KeyCodes.Left:
                // Held to what there is across when it is next drawn, as the rows are.
                shown.Left = Math.Max(0, shown.Left - diffColumnsAcross);
                return;
            case KeyCodes.Right:
                shown.Left += diffColumnsAcross;
                return;
        }
    }

    // A wheel over the diff scrolls it, by whole rows.
    bool WheelDiff(InputEvent input, float lines)
    {
        if (ShownDiff is not { } shown ||
            !DiffBounds.Contains(input.X, input.Y))
        {
            return false;
        }

        shown.Wheel += lines;
        var rows = (int) (shown.Wheel / diffRowHeight);
        shown.Wheel -= rows * diffRowHeight;
        shown.First = Math.Max(0, shown.First + rows);
        return true;
    }

    // Across, by whole columns: a trackpad's points make columns as they add up, and a wheel's
    // line is a row's worth of them. Held to what there is across when the diff is next drawn.
    void WheelDiffAcross(InputEvent input)
    {
        if (ShownDiff is not {Layout: not null} shown ||
            !DiffBounds.Contains(input.X, input.Y))
        {
            return;
        }

        var points = input.Amount;
        if (!input.Precise)
        {
            points *= rowHeight;
        }

        var character = CodeCharacter(head);
        shown.WheelAcross += points;
        var columns = (int) (shown.WheelAcross / character);
        shown.WheelAcross -= columns * character;
        shown.Left = Math.Max(0, shown.Left + columns);
    }
}

/// <summary>
/// What is behind an added and a deleted line of a diff, and, stronger, behind the part of one
/// that changed, as 0xAARRGGBB: GitHub's, for each appearance.
/// </summary>
static class DiffColors
{
    public static uint Line(bool added, bool dark)
    {
        if (added)
        {
            return For(dark, 0xFF12261E, 0xFFE6FFEC);
        }

        return For(dark, 0xFF2D1619, 0xFFFFEBE9);
    }

    public static uint Changed(bool added, bool dark)
    {
        if (added)
        {
            return For(dark, 0xFF1D572D, 0xFFABF2BC);
        }

        return For(dark, 0xFF792E2D, 0xFFFFC1BA);
    }

    /// <summary>
    /// Behind what the find bar found, and behind the match it went to: github.com's yellows.
    /// </summary>
    public static uint Match(bool current, bool dark)
    {
        if (current)
        {
            return For(dark, 0xFF9E6A03, 0xFFFFD33D);
        }

        return For(dark, 0xFF5C4813, 0xFFFFF5B1);
    }

    /// <summary>
    /// The half of a row with no line, beside a line added or deleted.
    /// </summary>
    public static uint Empty(bool dark) =>
        For(dark, 0xFF262626, 0xFFFAFBFC);

    /// <summary>
    /// Code's colours, as github.com draws it, light and dark: keywords red, strings navy,
    /// comments grey, constants blue, tags green, attributes purple, variables orange. What is
    /// none of those is the line's own <paramref name="plain"/>.
    /// </summary>
    public static uint Syntax(SyntaxKind kind, bool dark, uint plain) =>
        kind switch
        {
            SyntaxKind.Keyword => For(dark, 0xFFF97583, 0xFFD73A49),
            SyntaxKind.String => For(dark, 0xFF9ECBFF, 0xFF032F62),
            SyntaxKind.Comment => For(dark, 0xFF959DA5, 0xFF6A737D),
            SyntaxKind.Constant => For(dark, 0xFF79B8FF, 0xFF005CC5),
            SyntaxKind.Tag => For(dark, 0xFF85E89D, 0xFF22863A),
            SyntaxKind.Attribute => For(dark, 0xFFB392F0, 0xFF6F42C1),
            SyntaxKind.Variable => For(dark, 0xFFFFAB70, 0xFFE36209),
            _ => plain
        };

    static uint For(bool dark, uint inDark, uint inLight)
    {
        if (dark)
        {
            return inDark;
        }

        return inLight;
    }
}
