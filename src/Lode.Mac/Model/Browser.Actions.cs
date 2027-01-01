// The Actions panel: the commands started from Lode, under way and finished, a line each under
// the folder's rows, as the Windows head has them under its folder tree. Hidden while there are
// none. Nothing pops up as a command finishes: a click on its line has everything it reported,
// and what can be done about it, as a right click has. The cross at a line's end cancels one
// under way, and removes one that has finished.

sealed partial class Browser
{
    const int actionsShown = 5;
    const int actionsScroller = 2;

    // How far down the panel's lines are scrolled, where there are more than it shows at once.
    float actionsScroll;

    // What the log said when it was last looked at, and which of its actions have ended and
    // had their folders read again: the window is drawn again once the log says something
    // else, and the folders of an action that has ended since are read again, once.
    int actionsSeen;
    HashSet<ActionLog.Entry> settled = [];

    // The actions in the log when it was last looked at, by which one started since is known.
    HashSet<ActionLog.Entry> actionsListed = [];

    // How tall the panel is: a heading and a line for each action, up to as many as it shows at
    // once. Nothing while there are none.
    float ActionsHeight
    {
        get
        {
            var count = actions().Count;
            if (count == 0)
            {
                return 0;
            }

            return headerHeight + Math.Min(count, actionsShown) * rowHeight;
        }
    }

    // Under the rows, over the status line, beside the sidebar.
    RectangleF ActionsPanel
    {
        get
        {
            var height = ActionsHeight;
            return new(ListLeft, Size.Height - statusHeight - height, Math.Max(0, Size.Width - ListLeft), height);
        }
    }

    // The panel's lines, under its heading.
    RectangleF ActionsLines
    {
        get
        {
            var panel = ActionsPanel;
            return new(panel.X, panel.Y + headerHeight, panel.Width, Math.Max(0, panel.Height - headerHeight));
        }
    }

    void ClampActionsScroll() =>
        actionsScroll = Math.Clamp(actionsScroll, 0, Math.Max(0, actions().Count * rowHeight - ActionsLines.Height));

    /// <summary>
    /// Looks at the log, each turn of the loop, as nothing tells the window of it: a command
    /// reports how far it has got, and ends, on its own, and one can be started by another, as
    /// a push refused starts a pull. The folders an action that has ended was run on are read
    /// again, for what it changed in them, whether or not it was ever seen under way: one over
    /// between two looks has changed them all the same.
    /// </summary>
    void TickActions()
    {
        var entries = actions();
        var seen = Seen(entries);
        if (seen == actionsSeen)
        {
            return;
        }

        actionsSeen = seen;
        Dirty = true;

        // An action just started is scrolled to, at the top. Otherwise, as when one finishes or
        // leaves, the lines stay where they were scrolled to.
        if (!actionsListed.IsSupersetOf(entries))
        {
            actionsScroll = 0;
        }

        actionsListed = [.. entries];
        foreach (var entry in entries)
        {
            if (entry.State != ActionLog.State.Running &&
                settled.Add(entry))
            {
                Reread(entry.Folders);
            }
        }

        // Those gone from the log are let go of with it.
        settled.IntersectWith(entries);
    }

    // What the window shows of the log, as a number that is another once any of it has changed:
    // which actions there are, how each stands, and what it says and offers.
    static int Seen(IReadOnlyList<ActionLog.Entry> entries)
    {
        if (entries.Count == 0)
        {
            return 0;
        }

        var hash = new HashCode();
        foreach (var entry in entries)
        {
            hash.Add(entry);
            hash.Add(entry.State);
            hash.Add(entry.Summary);
            hash.Add(entry.Nexts.Count);
        }

        return hash.ToHashCode();
    }

    // An action started here has ended, and its folders are read again now, rather than at the
    // next look at the log, which is then not to read them a second time.
    void Ended(ActionLog.Entry entry)
    {
        settled.Add(entry);
        Reread(entry.Folders);
        Dirty = true;
    }

    // Reads again each tab showing a folder that is one of these, is in one, or holds one.
    void Reread(IReadOnlyList<string> folders)
    {
        foreach (var tab in Tabs.Where(tab => folders.Any(_ => Overlap(tab.Folder, _))))
        {
            Load(tab);
        }
    }

    /// <summary>
    /// The folder showing, which stands for the repository it is in to the background fetch.
    /// </summary>
    public IReadOnlyList<string> Showing() =>
        [Tab.Folder];

    /// <summary>
    /// Told that repositories were fetched in the background, on the main thread: the tabs in
    /// them are read again, for how far ahead and behind origin each branch is now.
    /// </summary>
    public void Fetched(IReadOnlyList<string> repos) =>
        Reread(repos);

    void DrawActions(Canvas canvas)
    {
        // The newest first, as the Windows head lists them: the one just started is at the top,
        // in view however many there are.
        var entries = actions()
            .Reverse()
            .ToList();
        if (entries.Count == 0)
        {
            return;
        }

        ClampActionsScroll();
        var palette = Palette;
        var panel = ActionsPanel;
        var lines = ActionsLines;
        var scroller = entries.Count * rowHeight > lines.Height ? head.ScrollerWidth : 0;
        canvas.Fill(panel, palette.Background);

        // The lines first, as the folder's rows are: one scrolled part way off the top is drawn
        // over by the heading, and one part way off the bottom by the status line.
        var first = Math.Max(0, (int) (actionsScroll / rowHeight));
        var last = Math.Min(entries.Count - 1, (int) ((actionsScroll + lines.Height) / rowHeight));
        for (var index = first; index <= last; index++)
        {
            var line = new RectangleF(lines.X, lines.Y + index * rowHeight - actionsScroll, lines.Width - scroller, rowHeight);
            DrawAction(canvas, entries[index], line, lines);
        }

        var heading = new RectangleF(panel.X, panel.Y, panel.Width, headerHeight);
        canvas.Fill(heading, palette.Chrome);
        canvas.Fill(new(heading.X, heading.Y, heading.Width, 1), palette.Edge);
        canvas.Fill(new(heading.X, heading.Bottom - 1, heading.Width, 1), palette.Edge);
        canvas.Text(new(heading.X + 14, heading.Y, 120, headerHeight), "Actions", palette.Dim, FontRole.Small);
        if (entries.Any(_ => _.State != ActionLog.State.Running))
        {
            var width = head.Width("Clear", FontRole.Small) + 4;
            var clear = new RectangleF(heading.Right - 14 - width, heading.Y, width, headerHeight);
            canvas.Text(clear, "Clear", palette.Accent, FontRole.Small, ItemFlags.Right);
            canvas.Tip(clear, "Remove the actions that have finished");
            hits.Add(new(clear, HitKind.ClearActions));
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                actionsScroller,
                new(lines.Right - scroller, lines.Y, scroller, lines.Height),
                (int) actionsScroll,
                (int) lines.Height,
                (int) (entries.Count * rowHeight)));
        }

        hits.Add(new(panel, HitKind.Actions));
    }

    void DrawAction(Canvas canvas, ActionLog.Entry entry, RectangleF line, RectangleF lines)
    {
        var palette = Palette;
        var shown = RectangleF.Intersect(line, lines);
        var over = Hovered(shown);
        if (over)
        {
            canvas.Fill(RectangleF.Inflate(line, -6, 0), palette.Hover, 5);
        }

        var (symbol, color) = Mark(entry, palette);
        canvas.Symbol(new(line.X + 15, line.Y + 5, 14, 14), symbol, color);

        // The cross is there only under the pointer, as a tab's is, and only where it would do
        // something: one under way that can't be stopped has none.
        var right = line.Right - 12;
        var finished = entry.State != ActionLog.State.Running;
        if (over && (finished || entry.CanCancel))
        {
            var close = new RectangleF(line.Right - 28, line.Y + 4, 16, 16);
            if (Hovered(close))
            {
                canvas.Fill(close, palette.Hover, 4);
            }

            canvas.Symbol(RectangleF.Inflate(close, -3, -3), "xmark", palette.Dim);
            canvas.Tip(close, finished ? "Remove" : "Cancel");
            hits.Add(new(RectangleF.Intersect(close, lines), HitKind.ActionClose, Action: entry));
            right = close.X - 6;
        }

        // What it is and where, then how it stands, which has what room the first leaves.
        var what = $"{entry.Title} – {entry.FolderName}";
        var left = line.X + 38;
        var width = Math.Min(head.Width(what, FontRole.Body) + 4, (right - left) * 0.6f);
        canvas.Text(new(left, line.Y, width, rowHeight), what, palette.Text);
        var summary = entry is {State: ActionLog.State.Failed, AgesOut: false} ? palette.Deleted : palette.Dim;
        canvas.Text(new(left + width + 12, line.Y, right - left - width - 12, rowHeight), entry.Summary, summary);
        canvas.Tip(shown, entry.Where);
        hits.Add(new(shown, HitKind.Action, Action: entry));
    }

    // The symbol at the start of an action's line, and its colour: under way, gone well, failed,
    // or cancelled, which is neither.
    static (string Symbol, uint Color) Mark(ActionLog.Entry entry, Palette palette)
    {
        if (entry.State == ActionLog.State.Running)
        {
            return ("arrow.triangle.2.circlepath", palette.Accent);
        }

        if (entry.State == ActionLog.State.Succeeded)
        {
            return ("checkmark", palette.Added);
        }

        if (entry.AgesOut)
        {
            return ("slash.circle", palette.Dim);
        }

        return ("exclamationmark.triangle", palette.Deleted);
    }

    // The cross at a line's end: stops an action under way, and takes a finished one off the list.
    static void CloseAction(ActionLog.Entry entry)
    {
        if (entry.CanCancel)
        {
            entry.Cancel();
            return;
        }

        ActionLog.Remove(entry);
    }

    /// <summary>
    /// A click on an action's line: everything it reported, with a button for each thing that
    /// can be done about how it ended, to pull then push where a push was refused say. OK is
    /// first, so it is what Return picks, and nothing is started by a key pressed in passing.
    /// </summary>
    void ShowAction(ActionLog.Entry entry)
    {
        var nexts = entry.Nexts;
        List<string> buttons = ["OK", .. nexts.Select(_ => _.Text)];
        var copy = -1;
        if (entry.Details.Length > 0)
        {
            copy = buttons.Count;
            buttons.Add("Copy Details");
        }

        // Not called Cancel, which an alert takes Escape for: Escape is to close this, not to
        // stop the command.
        var stop = -1;
        if (entry.CanCancel)
        {
            stop = buttons.Count;
            buttons.Add("Stop");
        }

        var failed = entry is {State: ActionLog.State.Failed, AgesOut: false};
        var answer = head.Ask($"{entry.Title} – {entry.FolderName}", Report(entry), buttons, failed);
        if (answer == copy)
        {
            head.CopyText(entry.Details);
        }
        else if (answer == stop)
        {
            entry.Cancel();
        }
        else if (answer > 0 &&
                 answer <= nexts.Count)
        {
            entry.StartNext(nexts[answer - 1]);
        }
    }

    /// <summary>
    /// What an action has to say for itself: how it stands, then all it reported, or where it
    /// is run where it has reported nothing. No more of the report than an alert has room for,
    /// which is one line to a repository for a folder of them: the rest is there to copy.
    /// </summary>
    internal static string Report(ActionLog.Entry entry)
    {
        const int shown = 24;
        if (entry.Details.Length == 0)
        {
            return $"{entry.Summary}\n\n{entry.Where}";
        }

        var lines = entry.Details
            .Split('\n')
            .Select(_ => _.TrimEnd('\r'))
            .ToList();
        var report = string.Join('\n', lines.Take(shown));
        if (lines.Count > shown)
        {
            report += $"\n…\n{lines.Count - shown} more lines, which Copy Details has.";
        }

        return $"{entry.Summary}\n\n{report}";
    }

    // A right click on an action's line: what a click has, and taking it, or all that have
    // finished, off the list.
    void ActionMenu(ActionLog.Entry entry, InputEvent input)
    {
        const int details = 1;
        const int copy = 2;
        const int cancel = 3;
        const int remove = 4;
        const int clear = 5;
        const int next = 100;
        var nexts = entry.Nexts;
        List<MenuEntry> items = [new(details, "Show Details")];
        items.AddRange(nexts.Select((_, index) => new MenuEntry(next + index, _.Text)));
        items.Add(MenuEntry.Line());
        items.Add(new(copy, "Copy Details", Disabled: entry.Details.Length == 0));
        items.Add(new(cancel, "Cancel", Disabled: !entry.CanCancel));
        items.Add(new(remove, "Remove", Disabled: entry.State == ActionLog.State.Running));
        items.Add(MenuEntry.Line());
        items.Add(new(clear, "Clear Finished"));
        var chosen = head.Menu(items, input.X, input.Y);
        switch (chosen)
        {
            case details:
                ShowAction(entry);
                break;
            case copy:
                head.CopyText(entry.Details);
                break;
            case cancel:
                entry.Cancel();
                break;
            case remove:
                ActionLog.Remove(entry);
                break;
            case clear:
                ActionLog.ClearFinished();
                break;
            case >= next when chosen - next < nexts.Count:
                entry.StartNext(nexts[chosen - next]);
                break;
        }
    }

    /// <summary>
    /// Whether the window may close, which ends Lode: asked first while anything is under way,
    /// as that stops it part way. Cancel is first, so it is what Return picks.
    /// </summary>
    bool MayClose()
    {
        var running = actions()
            .Where(_ => _.State == ActionLog.State.Running)
            .ToList();
        if (running.Count == 0)
        {
            return true;
        }

        const int listed = 5;
        var lines = running
            .Take(listed)
            .Select(_ => $"{_.Title} – {_.FolderName}")
            .ToList();
        if (running.Count > listed)
        {
            lines.Add($"and {running.Count - listed} more");
        }

        var title = "Quit Lode with this still under way?";
        if (running.Count > 1)
        {
            title = $"Quit Lode with these {running.Count} still under way?";
        }

        var message = $"{string.Join('\n', lines)}\n\nQuitting now stops it part way, which can leave files half written or half deleted.";
        return head.Ask(title, message, ["Cancel", "Quit"], true) == 1;
    }
}
