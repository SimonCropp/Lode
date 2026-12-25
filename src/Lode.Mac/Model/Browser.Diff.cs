// The diff of a file picked in Changes, or of one changed by the commit picked in History, drawn
// in place of the folder's rows, beside the pane it was picked in: its lines one above the other,
// each with the number it has on either side, what was added and deleted in their colours, and,
// of a change not yet committed, a box by each to say whether it goes in the commit.

sealed partial class Browser
{
    const int diffScroller = 9;
    const float diffRowHeight = 18;
    const float diffHeadHeight = 30;

    sealed class DiffShown
    {
        public required Change File { get; set; }

        /// <summary>
        /// The commit the diff is of what it changed. Null for a change not yet committed.
        /// </summary>
        public GitCommit? Commit { get; init; }

        /// <summary>
        /// Null until it is read.
        /// </summary>
        public FileDiff? Diff { get; set; }

        public DiffLayout? Layout { get; set; }

        // A picture as it was and as it is, each in a file for the renderer to draw from.
        public string? Before { get; set; }

        public string? After { get; set; }

        /// <summary>
        /// The first row shown: whole rows are scrolled, so none is cut.
        /// </summary>
        public int First { get; set; }

        public float Wheel { get; set; }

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
            if (Pane == GitPane.None ||
                ShowingOptions ||
                Tabs.Count == 0 ||
                Tab.Found != null ||
                Tab.Git.Repo is not { } repo ||
                !repoPanes.TryGetValue(repo, out var state) ||
                state.Diff is not { } diff ||
                Body.Width < 1)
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
    // commits everything.
    static bool CanPick(RepoPanes state, DiffShown shown) =>
        shown.Commit == null &&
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
        var source = new DiffSource(repo, shown.File, shown.Commit, state.Changes.HasCommits, state.Changes.Merging);
        Read(
            () => ReadDiffOf(source, evenIfLarge),
            read =>
            {
                if (state.Diff != shown ||
                    shown.Asked != asked)
                {
                    return;
                }

                shown.Diff = read.Diff;
                shown.Layout = read.Layout;
                shown.Before = read.Before;
                shown.After = read.After;
                Dirty = true;
            });
    }

    static (FileDiff Diff, DiffLayout? Layout, string? Before, string? After) ReadDiffOf(DiffSource source, bool evenIfLarge)
    {
        var diff = GitFileDiff.Read(source, false, evenIfLarge, Cancel.None);
        switch (diff)
        {
            case TextDiff text:
                return (diff, DiffLayout.Of(text, null, false), null, null);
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
        if (Tab.Git.Repo is { } repo &&
            repoPanes.TryGetValue(repo, out var state))
        {
            state.Diff = null;
        }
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
        canvas.Tip(close, "Back to the files (Esc)");
        hits.Add(new(close, HitKind.DiffClose, Tab: tab));

        var right = close.X - 8;
        if (shown.Diff is TextDiff counted)
        {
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

    void DrawDiffRows(Canvas canvas, BrowserTab tab, string repo, RepoPanes state, DiffShown shown, TextDiff diff, DiffLayout layout, RectangleF area)
    {
        var palette = Palette;
        var rows = layout.Rows;
        var visible = Math.Max(0, (int) (area.Height / diffRowHeight));
        shown.First = Math.Clamp(shown.First, 0, Math.Max(0, rows.Count - visible));
        var scroller = rows.Count > visible ? head.ScrollerWidth : 0;
        var right = area.Right - scroller;

        // Every character of the font is as wide as every other, so where a part of a line is
        // comes from how many columns are before it.
        var character = head.Width("0", FontRole.Mono);
        var digits = Math.Max(2, TextDiff.MaxLineNumberOf(layout.Hunks).ToString(CultureInfo.InvariantCulture).Length);
        var number = digits * character + 10;
        LinePicks? picks = null;
        float gutter = 0;
        if (CanPick(state, shown))
        {
            picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
            gutter = 24;
        }

        var numbers = area.X + gutter;
        var sign = numbers + number * 2 + 6;
        var content = sign + character * 2;
        var dark = Dark;
        for (var index = shown.First; index < Math.Min(rows.Count, shown.First + visible); index++)
        {
            var row = rows[index];
            var line = new RectangleF(area.X, area.Y + (index - shown.First) * diffRowHeight, right - area.X, diffRowHeight);
            var tick = new RectangleF(line.X + 6, line.Y + 3, 12, 12);
            if (row.Kind == DiffRowKind.Hunk)
            {
                var hunk = layout.Hunks[row.HunkIndex];
                canvas.Fill(line, palette.Chrome);
                canvas.Text(new(numbers + 8, line.Y, Math.Max(0, line.Right - numbers - 12), line.Height), hunk.Heading, palette.Dim, FontRole.Mono);
                if (picks != null)
                {
                    var lines = PickableOf(hunk);
                    var picked = lines.Count(picks.IsPicked);
                    if (lines.Count > 0)
                    {
                        DrawTick(canvas, tick, picked == lines.Count, picked > 0 && picked < lines.Count, false);
                        hits.Add(new(new(line.X, line.Y, gutter, line.Height), HitKind.DiffTick, index, Tab: tab));
                    }
                }

                hits.Add(new(line, HitKind.DiffRow, index, Tab: tab));
                continue;
            }

            var added = row.Kind == DiffRowKind.Added;
            var deleted = row.Kind == DiffRowKind.Deleted;
            var shownLine = row.After ?? row.Before;
            if (deleted)
            {
                shownLine = row.Before;
            }

            if (shownLine == null)
            {
                continue;
            }

            var changed = added ? row.AfterChanged : row.BeforeChanged;
            var text = shownLine.Content;
            if (added || deleted)
            {
                canvas.Fill(line, DiffColors.Line(added, dark));
                if (changed is { } range &&
                    range.Start + range.Length <= text.Length)
                {
                    var from = DiffRows.Columns(text.AsSpan(0, range.Start));
                    var to = DiffRows.Columns(text.AsSpan(range.Start, range.Length), from);
                    var lit = new RectangleF(content + from * character, line.Y, (to - from) * character, line.Height);
                    lit = RectangleF.Intersect(lit, new(content, line.Y, Math.Max(0, line.Right - content), line.Height));
                    if (lit.Width > 0)
                    {
                        canvas.Fill(lit, DiffColors.Changed(added, dark));
                    }
                }

                canvas.Text(new(sign, line.Y, character * 2, line.Height), added ? "+" : "-", added ? palette.Added : palette.Deleted, FontRole.Mono);
                if (picks != null &&
                    shownLine.Index is { } pickable)
                {
                    DrawTick(canvas, tick, picks.IsPicked(pickable), false, false);
                    hits.Add(new(new(line.X, line.Y, gutter, line.Height), HitKind.DiffTick, index, Tab: tab));
                }
            }

            if (!added &&
                shownLine.OldNumber is { } old)
            {
                canvas.Text(new(numbers, line.Y, number - 4, line.Height), old.ToString(CultureInfo.InvariantCulture), palette.Dim, FontRole.Mono, ItemFlags.Right);
            }

            if (!deleted &&
                shownLine.NewNumber is { } now)
            {
                canvas.Text(new(numbers + number, line.Y, number - 4, line.Height), now.ToString(CultureInfo.InvariantCulture), palette.Dim, FontRole.Mono, ItemFlags.Right);
            }

            // The numbers set off from the line, which a hunk's heading runs across.
            canvas.Fill(new(sign - 4, line.Y, 1, line.Height), palette.Edge);
            canvas.Text(new(content, line.Y, Math.Max(0, line.Right - content - 4), line.Height), Expanded(text), palette.Text, FontRole.Mono);
            hits.Add(new(line, HitKind.DiffRow, index, Tab: tab));
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                diffScroller,
                new(area.Right - scroller, area.Y, scroller, visible * diffRowHeight),
                (int) (shown.First * diffRowHeight),
                (int) (visible * diffRowHeight),
                (int) (rows.Count * diffRowHeight)));
        }
    }

    // A line with each tab taken up to the next column that is a multiple of four, as it is
    // counted where a part of a line is lit.
    static string Expanded(string text)
    {
        if (!text.Contains('\t'))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length + 8);
        foreach (var character in text)
        {
            if (character == '\t')
            {
                builder.Append(' ', 4 - builder.Length % 4);
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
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
    // was added or deleted.
    static List<int> LinesOf(DiffLayout layout, int rowIndex)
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

        var line = row.After;
        if (row.Kind == DiffRowKind.Deleted)
        {
            line = row.Before;
        }

        if (line is {IsChange: true, Index: { } index})
        {
            return [index];
        }

        return [];
    }

    void ClickDiff(Hit hit)
    {
        if (Tab.Git.Repo is not { } repo ||
            ShownDiff is not { } shown)
        {
            return;
        }

        var state = PanesOf(repo);
        switch (hit.Kind)
        {
            case HitKind.DiffClose:
                state.Diff = null;
                return;
            case HitKind.DiffButton:
                shown.EvenIfLarge = true;
                ReadDiff(repo, state, shown);
                return;
            case HitKind.DiffTick:
                TogglePicks(repo, state, shown, hit.Index);
                return;
        }
    }

    // A line's box ticks it into the commit or leaves it out, and a hunk's every line of the
    // hunk: all of them picked leaves them all out, and anything less picks the rest.
    static void TogglePicks(string repo, RepoPanes state, DiffShown shown, int rowIndex)
    {
        if (shown.Diff is not TextDiff diff ||
            shown.Layout is not { } layout ||
            !CanPick(state, shown))
        {
            return;
        }

        var lines = LinesOf(layout, rowIndex);
        if (lines.Count == 0)
        {
            return;
        }

        var picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
        CommitDrafts.SetPicks(repo, shown.File.Path, picks.With(lines, !lines.All(picks.IsPicked)));
    }

    const int diffCopyLine = 1;
    const int diffDiscardLine = 2;
    const int diffDiscardHunk = 3;

    void DiffMenu(Hit hit, InputEvent input)
    {
        if (Tab.Git.Repo is not { } repo ||
            ShownDiff is not {Diff: TextDiff diff, Layout: { } layout} shown ||
            hit.Index < 0 ||
            hit.Index >= layout.Rows.Count)
        {
            return;
        }

        var state = PanesOf(repo);
        var row = layout.Rows[hit.Index];
        var hunk = layout.Hunks[row.HunkIndex];
        var line = row.After;
        if (row.Kind == DiffRowKind.Deleted)
        {
            line = row.Before;
        }

        // Lines are discarded of a change not yet committed, where git can take them out of
        // the file: not of one new to git, which has nothing to put back.
        var discardable = CanPick(state, shown) && LinePatch.CanDiscard(diff);
        var own = LinesOf(layout, hit.Index);
        var items = new List<MenuEntry>();
        if (row.Kind != DiffRowKind.Hunk)
        {
            items.Add(new(diffCopyLine, "Copy Line"));
            if (shown.Commit == null)
            {
                items.Add(MenuEntry.Line());
                items.Add(new(diffDiscardLine, DiscardLineText(row.Kind), Disabled: !discardable || own.Count == 0));
            }
        }

        if (shown.Commit == null)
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
                DiscardLines(repo, state, shown, diff, own, row.Kind == DiffRowKind.Added ? "the added line" : "the deleted line");
                break;
            case diffDiscardHunk:
                DiscardLines(repo, state, shown, diff, PickableOf(hunk), "the hunk");
                break;
        }
    }

    static string DiscardLineText(DiffRowKind kind)
    {
        if (kind == DiffRowKind.Added)
        {
            return "Discard Added Line…";
        }

        if (kind == DiffRowKind.Deleted)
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
                CloseDiff();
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

    static uint For(bool dark, uint inDark, uint inLight)
    {
        if (dark)
        {
            return inDark;
        }

        return inLight;
    }
}
