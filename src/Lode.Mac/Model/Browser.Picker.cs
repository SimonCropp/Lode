// A picker: a list over the window to pick from, narrowed by what is typed, as the Windows head's
// branches, worktrees and command palette are. One at a time, with the window behind it dimmed
// and not answering until it has gone. What is typed is typed in a box of the renderer's, over
// the list, which hands on the keys that move through the list.

sealed partial class Browser
{
    const float pickRowHeight = 26;
    const int pickerScroller = 3;

    // The most rows shown at once, where the window has room for them: the rest are scrolled to.
    const int pickRowsShown = 12;

    Picker? picker;

    // Whether the window is being drawn under a picker, where nothing is lit for the pointer.
    bool covered;

    /// <summary>
    /// Whether a picker is up, over the window.
    /// </summary>
    public bool Picking => picker != null;

    /// <summary>
    /// One line of a picker: something to pick, or a heading over those after it.
    /// </summary>
    sealed class PickRow(string title)
    {
        public string Title { get; } = title;

        /// <summary>
        /// What is said of it after its name, greyed: why a branch looks done with, say.
        /// </summary>
        public string Note { get; init; } = "";

        /// <summary>
        /// What is said of it at the line's right: how long ago a branch was committed to.
        /// </summary>
        public string Detail { get; init; } = "";

        public string Symbol { get; init; } = "";

        public bool Heading { get; init; }

        public bool Ticked { get; set; }

        /// <summary>
        /// What it stands for: the branch, the worktree, the command.
        /// </summary>
        public object? Value { get; init; }

        public bool Matches(string word) =>
            Title.Contains(word, StringComparison.CurrentCultureIgnoreCase) ||
            Note.Contains(word, StringComparison.CurrentCultureIgnoreCase) ||
            Detail.Contains(word, StringComparison.CurrentCultureIgnoreCase);
    }

    sealed record PickButton(string Text, Action Run)
    {
        /// <summary>
        /// What it says where that changes with how things stand: whether to build afterwards.
        /// <see cref="Text"/> where it is not given.
        /// </summary>
        public Func<string>? Says { get; init; }

        public string Shown => Says?.Invoke() ?? Text;
    }

    sealed class Picker
    {
        public required string Title { get; init; }

        /// <summary>
        /// What the box to type in says while nothing is typed.
        /// </summary>
        public string Placeholder { get; init; } = "Filter";

        public string Filter { get; set; } = "";

        /// <summary>
        /// Everything there is to pick from, with its headings.
        /// </summary>
        public List<PickRow> Rows { get; set; } = [];

        /// <summary>
        /// Those of <see cref="Rows"/> that what is typed leaves.
        /// </summary>
        public List<PickRow> Shown { get; set; } = [];

        /// <summary>
        /// The row the keyboard is on.
        /// </summary>
        public PickRow? Focus { get; set; }

        /// <summary>
        /// The first row shown, of <see cref="Shown"/>: whole rows are scrolled, so none is cut.
        /// </summary>
        public int First { get; set; }

        /// <summary>
        /// Whether each row has a tick, and what is picked is those ticked, rather than one row.
        /// </summary>
        public bool Ticks { get; init; }

        /// <summary>
        /// Said under the rows: that they are being read, why there are none, or what picking
        /// the row the keyboard is on would do. A line to each line of it.
        /// </summary>
        public string? Message { get; set; }

        /// <summary>
        /// What the button that picks says: Switch, Merge, Delete.
        /// </summary>
        public string Accept { get; init; } = "";

        /// <summary>
        /// Whether the row the keyboard is on can be picked. Any can, where this is not given.
        /// </summary>
        public Func<PickRow, bool>? CanAccept { get; init; }

        public Action<PickRow>? Picked { get; init; }

        /// <summary>
        /// Called with the rows ticked, of all there are and not only those shown.
        /// </summary>
        public Action<List<PickRow>>? Accepted { get; init; }

        /// <summary>
        /// Called where it goes with nothing picked: Escape, Cancel, a click outside it, or
        /// another command run over it.
        /// </summary>
        public Action? Dismissed { get; init; }

        /// <summary>
        /// Called as a row is ticked or unticked.
        /// </summary>
        public Action? TicksChanged { get; init; }

        /// <summary>
        /// The buttons at the left, for what isn't picking a row: New Branch….
        /// </summary>
        public List<PickButton> Buttons { get; init; } = [];

        /// <summary>
        /// A row's right-click menu, and what picking an item of it does.
        /// </summary>
        public Func<PickRow, List<MenuEntry>>? Menu { get; init; }

        public Action<PickRow, int>? MenuPicked { get; init; }

        /// <summary>
        /// A row for what is typed itself, put first, where it is something to pick: an address
        /// to clone from.
        /// </summary>
        public Func<string, PickRow?>? Typed { get; init; }

        /// <summary>
        /// Called as the keyboard goes to another row, to say what picking it would do.
        /// </summary>
        public Action<PickRow?>? Focused { get; init; }

        /// <summary>
        /// How far a wheel has turned short of a whole row, which a trackpad turns it by a
        /// little at a time.
        /// </summary>
        public float Wheel { get; set; }

        public List<PickRow> Ticked() =>
            Rows.Where(_ => _.Ticked).ToList();
    }

    readonly record struct PickerLayout(RectangleF Panel, RectangleF Field, RectangleF Rows, int Count, RectangleF Message, RectangleF Buttons);

    /// <summary>
    /// Puts a picker up, over the window.
    /// </summary>
    void Pick(Picker opened)
    {
        var before = picker;
        picker = opened;
        Refilter(opened);
        Dirty = true;
        if (before != opened)
        {
            before?.Dismissed?.Invoke();
        }
    }

    void ClosePicker(bool picked = false)
    {
        var before = picker;
        picker = null;
        Dirty = true;
        if (!picked)
        {
            before?.Dismissed?.Invoke();
        }
    }

    /// <summary>
    /// The rows of a picker that is up, once they have been read, or read again. Nothing where
    /// it has gone, or another is up in its place.
    /// </summary>
    void Fill(Picker filled, List<PickRow> rows, string? message = null)
    {
        if (picker != filled)
        {
            return;
        }

        filled.Rows = rows;
        filled.Message = message;
        Refilter(filled);
        Dirty = true;
    }

    // What is typed narrows the rows to those with every word of it, in what they are called or
    // what is said of them. A heading stays while any row under it does.
    void Refilter(Picker shown)
    {
        var words = shown.Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rows = new List<PickRow>();
        PickRow? heading = null;
        foreach (var row in shown.Rows)
        {
            if (row.Heading)
            {
                heading = row;
                continue;
            }

            if (!words.All(row.Matches))
            {
                continue;
            }

            if (heading != null)
            {
                rows.Add(heading);
                heading = null;
            }

            rows.Add(row);
        }

        if (shown.Typed?.Invoke(shown.Filter.Trim()) is { } typed)
        {
            rows.Insert(0, typed);
        }

        shown.Shown = rows;
        var before = shown.Focus;
        if (before == null ||
            !rows.Contains(before) ||
            words.Length > 0)
        {
            shown.Focus = rows.FirstOrDefault(_ => !_.Heading);
        }

        shown.First = 0;
        RevealPick(shown);
        if (shown.Focus != before)
        {
            shown.Focused?.Invoke(shown.Focus);
        }
    }

    PickerLayout LayoutOf(Picker shown)
    {
        const float top = 52;
        const float title = 36;
        const float field = 30;
        const float buttons = 46;
        const float line = 18;
        var width = Math.Min(640, Math.Max(240, Size.Width - 80));
        var x = (float) Math.Round((Size.Width - width) / 2);
        var lines = MessageLines(shown).Count;
        var message = lines == 0 ? 0 : lines * line + 12;

        // As many rows as there are, up to what reads well at once and what the window has room
        // for under the panel's own parts. Room for one where there are none, which the message
        // says why.
        var room = Size.Height - top - 24 - title - field - 8 - message - buttons;
        var count = Math.Clamp(Math.Min(shown.Shown.Count, pickRowsShown), 1, Math.Max(1, (int) (room / pickRowHeight)));
        var rows = new RectangleF(x, top + title + field + 8, width, count * pickRowHeight);
        return new(
            new(x, top, width, title + field + 8 + rows.Height + message + buttons),
            new(x + 14, top + title, width - 28, field),
            rows,
            count,
            new(x + 16, rows.Bottom + 6, width - 32, Math.Max(0, message - 12)),
            new(x, rows.Bottom + message, width, buttons));
    }

    static List<string> MessageLines(Picker shown)
    {
        if (shown.Message is not {Length: > 0} message)
        {
            return [];
        }

        // No more than the panel has room to say: the rest is what the command reports.
        return message
            .Split('\n')
            .Select(_ => _.TrimEnd())
            .Where(_ => _.Length > 0)
            .Take(5)
            .ToList();
    }

    static void ClampPick(Picker shown, int count) =>
        shown.First = Math.Clamp(shown.First, 0, Math.Max(0, shown.Shown.Count - count));

    // Scrolls no further than brings the row the keyboard is on into view, with a heading over
    // it, the first's say, in view too where there is room.
    void RevealPick(Picker shown)
    {
        var count = LayoutOf(shown).Count;
        var index = shown.Focus == null ? -1 : shown.Shown.IndexOf(shown.Focus);
        if (index >= 0)
        {
            if (index < shown.First)
            {
                shown.First = index;
                if (index > 0 &&
                    shown.Shown[index - 1].Heading)
                {
                    shown.First = index - 1;
                }
            }
            else if (index >= shown.First + count)
            {
                shown.First = index - count + 1;
            }
        }

        ClampPick(shown, count);
    }

    void DrawPicker(Canvas canvas, Picker shown)
    {
        var palette = Palette;
        var layout = LayoutOf(shown);
        ClampPick(shown, layout.Count);
        var over = new List<Hit>();
        var panel = layout.Panel;

        // The window behind it dimmed, and a click there closes it.
        canvas.Fill(new(0, 0, Size.Width, Size.Height), 0x59000000);
        canvas.Fill(panel, palette.Background, 10);
        canvas.Stroke(panel, palette.Edge, 10);
        canvas.Text(new(panel.X + 16, panel.Y + 4, panel.Width - 32, 32), shown.Title, palette.Text, FontRole.Bold);

        var field = layout.Field;
        canvas.Fill(field, palette.Chrome, 6);
        canvas.Stroke(field, palette.Accent, 6);
        canvas.Symbol(new(field.X + 8, field.Y + 8, 14, 14), "magnifyingglass", palette.Dim);
        var text = new RectangleF(field.X + 30, field.Y, field.Width - 38, field.Height);
        if (shown.Filter.Length == 0)
        {
            canvas.Text(text, shown.Placeholder, palette.Dim);
        }

        // The one box of the window's while a picker is up, and where the keyboard is.
        Field(canvas, Typing.Picker, text, shown.Filter);

        var rows = layout.Rows;
        var scroller = shown.Shown.Count > layout.Count ? head.ScrollerWidth : 0;
        for (var index = shown.First; index < Math.Min(shown.Shown.Count, shown.First + layout.Count); index++)
        {
            var row = new RectangleF(rows.X, rows.Y + (index - shown.First) * pickRowHeight, rows.Width - scroller, pickRowHeight);
            DrawPickRow(canvas, shown, shown.Shown[index], row, over);
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                pickerScroller,
                new(rows.Right - scroller - 2, rows.Y, scroller, rows.Height),
                (int) (shown.First * pickRowHeight),
                (int) rows.Height,
                (int) (shown.Shown.Count * pickRowHeight)));
        }

        var y = layout.Message.Y;
        foreach (var line in MessageLines(shown))
        {
            canvas.Text(new(layout.Message.X, y, layout.Message.Width, 18), line, palette.Dim, FontRole.Small);
            y += 18;
        }

        DrawPickButtons(canvas, shown, layout.Buttons, over);
        over.Add(new(rows, HitKind.PickPanel));
        over.Add(new(panel, HitKind.PickPanel));
        over.Add(new(new(0, 0, Size.Width, Size.Height), HitKind.PickOutside));

        // Over everything else drawn, so before it where a click is looked up.
        hits.InsertRange(0, over);
    }

    void DrawPickRow(Canvas canvas, Picker shown, PickRow row, RectangleF bounds, List<Hit> over)
    {
        var palette = Palette;
        if (row.Heading)
        {
            canvas.Text(new(bounds.X + 16, bounds.Y + 4, bounds.Width - 32, bounds.Height - 4), row.Title, palette.Dim, FontRole.Small);
            return;
        }

        var focused = row == shown.Focus;
        var lit = RectangleF.Inflate(bounds, -8, -1);
        if (focused)
        {
            canvas.Fill(lit, palette.Selection, 5);
        }
        else if (Hovered(bounds))
        {
            canvas.Fill(lit, palette.Hover, 5);
        }

        var name = focused ? palette.SelectedText : palette.Text;
        var dim = focused ? palette.SelectedText : palette.Dim;
        var x = bounds.X + 18;
        if (shown.Ticks)
        {
            var box = new RectangleF(x, bounds.Y + 6, 14, 14);
            if (row.Ticked)
            {
                canvas.Fill(box, focused ? palette.SelectedText : palette.Accent, 3);
                canvas.Symbol(RectangleF.Inflate(box, -3, -3), "checkmark", focused ? palette.Selection : palette.SelectedText);
            }
            else
            {
                canvas.Stroke(box, dim, 3);
            }

            x += 24;
        }
        else if (row.Symbol.Length > 0)
        {
            canvas.Symbol(new(x, bounds.Y + 6, 14, 14), row.Symbol, focused ? palette.SelectedText : palette.Accent);
            x += 24;
        }

        // What is said at the right has the room it needs, up to two fifths of the row, then the
        // name, then what is said after the name in what is left.
        var right = bounds.Right - 18;
        var detail = Math.Min(head.Width(row.Detail, FontRole.Small) + 2, bounds.Width * 0.4f);
        if (row.Detail.Length > 0)
        {
            canvas.Text(new(right - detail, bounds.Y, detail, bounds.Height), row.Detail, dim, FontRole.Small, ItemFlags.Right);
            right -= detail + 12;
        }

        var title = Math.Min(head.Width(row.Title, FontRole.Body) + 2, right - x);
        canvas.Text(new(x, bounds.Y, title, bounds.Height), row.Title, name, flags: ItemFlags.TruncateMiddle);
        canvas.Text(new(x + title + 10, bounds.Y, right - x - title - 10, bounds.Height), row.Note, dim, FontRole.Small);
        over.Add(new(bounds, HitKind.PickRow, Item: row));
    }

    void DrawPickButtons(Canvas canvas, Picker shown, RectangleF bounds, List<Hit> over)
    {
        var y = bounds.Y + 10;
        var x = bounds.X + 16;
        for (var index = 0; index < shown.Buttons.Count; index++)
        {
            var text = shown.Buttons[index].Shown;
            var width = head.Width(text, FontRole.Body) + 24;
            PickButtonAt(canvas, new(x, y, width, 26), text, false, true, new(default, HitKind.PickButton, index), over);
            x += width + 8;
        }

        var right = bounds.Right - 16;
        if (shown.Accept.Length > 0)
        {
            var accept = AcceptText(shown);
            var width = head.Width(accept, FontRole.Body) + 28;
            PickButtonAt(canvas, new(right - width, y, width, 26), accept, true, CanAccept(shown), new(default, HitKind.PickAccept), over);
            right -= width + 8;
        }

        var cancel = head.Width("Cancel", FontRole.Body) + 24;
        PickButtonAt(canvas, new(right - cancel, y, cancel, 26), "Cancel", false, true, new(default, HitKind.PickCancel), over);
    }

    // The button that picks says how many it is for, where rows are ticked.
    static string AcceptText(Picker shown)
    {
        if (!shown.Ticks)
        {
            return shown.Accept;
        }

        var ticked = shown.Rows.Count(_ => _.Ticked);
        if (ticked == 0)
        {
            return shown.Accept;
        }

        return $"{shown.Accept} {ticked}";
    }

    void PickButtonAt(Canvas canvas, RectangleF bounds, string text, bool main, bool enabled, Hit hit, List<Hit> over)
    {
        var palette = Palette;
        var hovered = enabled && Hovered(bounds);
        if (main && enabled)
        {
            canvas.Fill(bounds, hovered ? palette.Selection : palette.Accent, 6);
            canvas.Text(bounds, text, palette.SelectedText, flags: ItemFlags.Center);
        }
        else
        {
            canvas.Fill(bounds, hovered ? palette.Hover : palette.Chrome, 6);
            canvas.Stroke(bounds, palette.Edge, 6);
            canvas.Text(bounds, text, enabled ? palette.Text : palette.Dim, flags: ItemFlags.Center);
        }

        if (enabled)
        {
            over.Add(hit with
            {
                Bounds = bounds
            });
        }
    }

    static bool CanAccept(Picker shown)
    {
        if (shown.Ticks)
        {
            return shown.Rows.Any(_ => _.Ticked);
        }

        if (shown.Focus is not { } focus)
        {
            return false;
        }

        return shown.CanAccept?.Invoke(focus) ?? true;
    }

    // Return, or the button: the rows ticked, or the row the keyboard is on. The picker goes
    // first, as what is picked may put another up.
    void AcceptPick(Picker shown)
    {
        if (!CanAccept(shown))
        {
            return;
        }

        ClosePicker(picked: true);
        if (shown.Ticks)
        {
            shown.Accepted?.Invoke(shown.Ticked());
            return;
        }

        if (shown.Focus is { } focus)
        {
            shown.Picked?.Invoke(focus);
        }
    }

    void ClickPicker(Picker shown, Hit hit, InputEvent input)
    {
        switch (hit.Kind)
        {
            case HitKind.PickOutside:
            case HitKind.PickCancel:
                ClosePicker();
                return;
            case HitKind.PickAccept:
                AcceptPick(shown);
                return;
            case HitKind.PickButton:
                if (hit.Index < shown.Buttons.Count)
                {
                    shown.Buttons[hit.Index].Run();
                }

                return;
            case HitKind.PickRow when hit.Item is PickRow row && shown.Shown.Contains(row):
                FocusPick(shown, row);
                if (shown.Ticks)
                {
                    row.Ticked = !row.Ticked;
                    shown.TicksChanged?.Invoke();
                    return;
                }

                // One click picks, as it does in a menu, where picking is all there is to do.
                // Where the button says what picking would do, a click is to read that first,
                // and a second click, or the button, picks.
                if (shown.CanAccept == null ||
                    input.Clicks >= 2)
                {
                    AcceptPick(shown);
                }

                return;
        }
    }

    void FocusPick(Picker shown, PickRow? row)
    {
        if (shown.Focus == row)
        {
            return;
        }

        shown.Focus = row;
        RevealPick(shown);
        shown.Focused?.Invoke(row);
    }

    void PickerMenu(Picker shown, Hit hit, InputEvent input)
    {
        if (hit is not {Kind: HitKind.PickRow, Item: PickRow row} ||
            !shown.Shown.Contains(row) ||
            shown.Menu?.Invoke(row) is not {Count: > 0} items)
        {
            return;
        }

        FocusPick(shown, row);
        DrawNow?.Invoke();
        var chosen = head.Menu(items, input.X, input.Y);
        if (chosen != 0)
        {
            shown.MenuPicked?.Invoke(row, chosen);
        }
    }

    void PickerKey(Picker shown, InputEvent input)
    {
        var page = Math.Max(1, LayoutOf(shown).Count - 1);
        switch (input.Id)
        {
            case KeyCodes.Escape:
                ClosePicker();
                return;
            case KeyCodes.Return:
            case KeyCodes.Enter:
                AcceptPick(shown);
                return;
            case KeyCodes.Up:
                MovePick(shown, -1);
                return;
            case KeyCodes.Down:
                MovePick(shown, 1);
                return;
            case KeyCodes.PageUp:
                MovePick(shown, -page);
                return;
            case KeyCodes.PageDown:
                MovePick(shown, page);
                return;
            case KeyCodes.Home:
                MovePick(shown, -shown.Shown.Count);
                return;
            case KeyCodes.End:
                MovePick(shown, shown.Shown.Count);
                return;
        }
    }

    // What the picker's box now says. In one with boxes to tick, a space typed at its end ticks
    // the row the keyboard is on, or unticks it, and is not kept: the box is handed back what it
    // said before.
    void PickerTyped(Picker shown, string text)
    {
        if (shown.Ticks &&
            text == $"{shown.Filter} ")
        {
            if (shown.Focus is { } focus)
            {
                focus.Ticked = !focus.Ticked;
                shown.TicksChanged?.Invoke();
            }

            return;
        }

        if (text == shown.Filter)
        {
            return;
        }

        shown.Filter = text;
        Refilter(shown);
    }

    // The keyboard's row moved by a number of rows, over the headings, stopping at either end.
    void MovePick(Picker shown, int by)
    {
        var rows = shown.Shown
            .Where(_ => !_.Heading)
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var from = shown.Focus == null ? -1 : rows.IndexOf(shown.Focus);
        var to = Math.Clamp(from + by, 0, rows.Count - 1);
        FocusPick(shown, rows[to]);
    }

    void ScrollPicker(Picker shown, float lines)
    {
        shown.Wheel += lines;
        var rows = (int) (shown.Wheel / pickRowHeight);
        shown.Wheel -= rows * pickRowHeight;
        ScrollPickerTo(shown, shown.First + rows);
    }

    void ScrollPickerTo(Picker shown, int first)
    {
        shown.First = first;
        ClampPick(shown, LayoutOf(shown).Count);
    }
}
