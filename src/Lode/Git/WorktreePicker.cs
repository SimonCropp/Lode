/// <summary>
/// The status bar's worktree drop-up, as GitHub Desktop's Current worktree list is: a box to
/// filter the worktrees by, with New worktree beside it, over the main worktree and those added
/// to it, each with the branch it has checked out and what it has to commit, push and pull.
/// Enter, or a click, goes to the highlighted one's folder; Escape, or clicking elsewhere,
/// closes it.
/// </summary>
sealed class WorktreePicker : Form
{
    /// <summary>
    /// A line of the list: a group's heading, a worktree, or, with no worktree to show, why not.
    /// </summary>
    internal sealed record Row(string Text, GitWorktrees.Worktree? Worktree = null, bool Heading = false);

    // Drawn as the branch drop-up's box is, lined up with New worktree beside it.
    FramedTextBox filterFrame = new()
    {
        Outlined = true,
        BesideButtons = true
    };
    Button newButton = new();
    ListBox list = new();
    GitWorktrees.Listing? listing;
    List<Row> shown = [];
    Font? headingFont;
    bool closing;
    RowTip nameTip;

    // The folder of the worktree the bar is about, which is ticked.
    string current;

    // What each worktree has to commit, push and pull, by its folder, as each is read.
    Dictionary<string, GitState> states = new(StringComparer.OrdinalIgnoreCase);

    // How wide it opens, scaled for the screen, before it widens for long names: see FitWidth.
    int? openWidth;

    // On screen, what opened it: the status bar's worktree. It opens above that, as the branch
    // drop-up does. Empty, it is left where it was put.
    Rectangle opener;

    /// <summary>
    /// What has been typed to filter by. For tests.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Search
    {
        get => filterFrame.Box.Text;
        set => filterFrame.Box.Text = value;
    }

    /// <summary>
    /// The lines shown. For tests.
    /// </summary>
    internal IReadOnlyList<Row> Rows => shown;

    /// <summary>
    /// The line highlighted, or -1. For tests.
    /// </summary>
    internal int SelectedRow => list.SelectedIndex;

    /// <summary>
    /// The worktree picked, once it has closed. Null when it was dismissed, or the worktree the
    /// bar is about was picked.
    /// </summary>
    public GitWorktrees.Worktree? Chosen { get; private set; }

    /// <summary>
    /// Set when a new worktree was asked for, once it has closed: the branch to start from, what
    /// was typed to filter by, which may be nothing.
    /// </summary>
    public string? NewWorktreeName { get; private set; }

    /// <summary>
    /// The right-click entries for a worktree: copy its name or folder, rename it, delete it.
    /// None without.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<GitWorktrees.Listing, GitWorktrees.Worktree, IReadOnlyList<QuickMenu.Command?>>? MenuFor { get; init; }

    /// <summary>
    /// The right-click entry picked, to run once it has closed, so a dialog it opens has the
    /// window to itself.
    /// </summary>
    public Action? FollowUp { get; private set; }

    /// <param name="current">The folder of the worktree the bar is about, which is ticked.</param>
    public WorktreePicker(string current, Rectangle opener = default)
    {
        this.current = current;
        this.opener = opener;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        ControlBox = false;
        Text = "";
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        KeyPreview = true;
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new(420, 300);
        Padding = new(6);

        filterFrame.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
        filterFrame.Margin = new(0, 0, 6, 0);
        filterFrame.Box.AccessibleName = "Filter worktrees";
        filterFrame.Box.PlaceholderText = "Filter";
        filterFrame.Box.TextChanged += (_, _) => Refill();

        newButton.Text = "New worktree";
        newButton.AutoSize = true;
        newButton.Margin = Padding.Empty;
        newButton.Click += (_, _) => AskForNewWorktree();

        var top = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 1
        };
        top.ColumnStyles.Add(new(SizeType.Percent, 100));
        top.ColumnStyles.Add(new(SizeType.AutoSize));
        top.Controls.Add(filterFrame, 0, 0);
        top.Controls.Add(newButton, 1, 0);

        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.IntegralHeight = false;
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.AccessibleName = "Worktrees";
        list.DrawItem += DrawRow;

        // Its scrollbar drawn as the folder's and tree's are, with arrows that always show.
        list.HandleCreated += (_, _) => SetWindowTheme(list.Handle, ExplorerStyle.ControlTheme, null);
        ScrollCovers.Over(list);

        // A heading clicked on is no worktree to highlight: the worktree under it is.
        list.SelectedIndexChanged += (_, _) =>
        {
            var index = list.SelectedIndex;
            if (index >= 0 &&
                shown[index].Worktree == null)
            {
                list.SelectedIndex = Selectable(index, 1);
            }
        };
        list.MouseClick += (_, args) =>
        {
            var index = list.IndexFromPoint(args.Location);
            if (index >= 0 &&
                shown[index].Worktree is { } worktree)
            {
                Choose(worktree);
            }
        };
        list.MouseUp += (_, args) =>
        {
            if (args.Button == MouseButtons.Right)
            {
                ShowMenu(list.IndexFromPoint(args.Location), args.Location);
            }
        };
        nameTip = new(list, NameTipAt);

        var gap = new Panel
        {
            Dock = DockStyle.Top,
            Height = 6
        };
        Controls.Add(list);
        Controls.Add(gap);
        Controls.Add(top);
        Refill();
    }

    /// <summary>
    /// Shows the worktrees of the repository at <paramref name="current"/> above
    /// <paramref name="opener"/>, finding them, and then what each has to commit, push and pull,
    /// while it is open. Once it has closed it goes to the one picked, asks for a new one, or
    /// runs the right-click entry picked.
    /// </summary>
    public static WorktreePicker Show(
        Form owner,
        Rectangle opener,
        string current,
        Task<GitWorktrees.Listing> worktrees,
        Func<string, Cancel, GitState?> stateOf,
        Action<GitWorktrees.Worktree> goTo,
        Action<string> newWorktree,
        Func<GitWorktrees.Listing, GitWorktrees.Worktree, IReadOnlyList<QuickMenu.Command?>>? menuFor = null)
    {
        var picker = new WorktreePicker(current, opener)
        {
            MenuFor = menuFor
        };
        var reading = new CancellationTokenSource();
        picker.FormClosed += (_, _) =>
        {
            reading.Cancel();
            var chosen = picker.Chosen;
            var name = picker.NewWorktreeName;
            var followUp = picker.FollowUp;
            owner.BeginInvoke(
                () =>
                {
                    picker.Dispose();
                    reading.Dispose();
                    if (chosen != null)
                    {
                        goTo(chosen);
                        return;
                    }

                    if (name != null)
                    {
                        newWorktree(name);
                        return;
                    }

                    followUp?.Invoke();
                });
        };
        picker.Show(owner);
        _ = picker.Fill(worktrees, stateOf, reading.Token);
        return picker;
    }

    /// <summary>
    /// Shows the worktrees once they are found, then what each has to commit, push and pull as
    /// it is read, each off the UI thread, at once. Until they are found it says it is finding
    /// them. A missing one has nothing to read.
    /// </summary>
    internal async Task Fill(Task<GitWorktrees.Listing> worktrees, Func<string, Cancel, GitState?>? stateOf = null, Cancel cancel = default)
    {
        var found = await worktrees;
        if (IsDisposed)
        {
            return;
        }

        listing = found;
        Refill();
        FitWidth();
        if (stateOf == null)
        {
            return;
        }

        await Task.WhenAll(
            found.Worktrees
                .Where(_ => !_.Missing)
                .Select(async worktree =>
                {
                    var state = await Task.Run(() => stateOf(worktree.Path, cancel), Cancel.None);
                    if (state != null &&
                        !IsDisposed &&
                        !cancel.IsCancellationRequested)
                    {
                        ShowState(worktree.Path, state);
                    }
                }));
    }

    /// <summary>
    /// What the worktree at <paramref name="folder"/> has to commit, push and pull, said after
    /// its branch.
    /// </summary>
    internal void ShowState(string folder, GitState state)
    {
        states[folder] = state;
        list.Invalidate();
        FitWidth();
    }

    protected override void OnLoad(EventArgs args)
    {
        base.OnLoad(args);
        list.ItemHeight = Math.Max(list.Font.Height + LogicalToDeviceUnits(8), list.ItemHeight);
        headingFont = new(list.Font, FontStyle.Bold);
        openWidth = Width;

        // Placed once scaled for the screen it is on, so its bottom is where the worktree's top
        // is.
        if (!opener.IsEmpty)
        {
            Location = BranchPicker.Place(opener, Size, Screen.FromRectangle(opener).WorkingArea);
        }

        FitWidth();
    }

    /// <summary>
    /// Widens it for the longest of the worktrees, its name and its note, as the branch
    /// drop-up widens for its branches: from as wide as it opens to
    /// <see cref="BranchPicker.WidestGrowth"/> times that, and the screen's width at most.
    /// </summary>
    void FitWidth()
    {
        if (listing == null ||
            openWidth is not { } open)
        {
            return;
        }

        var tick = LogicalToDeviceUnits(22);
        var gap = LogicalToDeviceUnits(12);
        using var graphics = list.CreateGraphics();
        var longest = 0;
        foreach (var worktree in listing.Worktrees)
        {
            var row = Measure(graphics, worktree.Name);
            var note = Note(worktree, states.GetValueOrDefault(worktree.Path));
            if (note.Length > 0)
            {
                row += gap + Measure(graphics, note);
            }

            longest = Math.Max(longest, row);
        }

        var needed = RowMargin * 2 + tick + longest;
        var widest = (int) (open * BranchPicker.WidestGrowth);
        Rectangle? area = null;
        if (!opener.IsEmpty)
        {
            area = Screen.FromRectangle(opener).WorkingArea;
            widest = Math.Min(widest, area.Value.Width);
        }

        var width = Math.Clamp(Width + needed - list.ClientSize.Width, open, Math.Max(open, widest));
        if (width <= Width)
        {
            return;
        }

        Width = width;
        if (area is { } onScreen)
        {
            Location = BranchPicker.Place(opener, Size, onScreen);
        }
    }

    protected override void OnShown(EventArgs args)
    {
        base.OnShown(args);
        filterFrame.Box.Focus();
    }

    protected override void OnDeactivate(EventArgs args)
    {
        base.OnDeactivate(args);
        CloseOnce();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            headingFont?.Dispose();
            nameTip.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        if (Press(keyData))
        {
            return true;
        }

        return base.ProcessCmdKey(ref message, keyData);
    }

    /// <summary>
    /// Acts on a key pressed anywhere in it, giving whether it did. Enter on New worktree is
    /// left to that button.
    /// </summary>
    internal bool Press(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                CloseOnce();
                return true;
            case Keys.Enter:
                if (newButton.Focused)
                {
                    return false;
                }

                if (list.SelectedIndex >= 0 &&
                    shown[list.SelectedIndex].Worktree is { } worktree)
                {
                    Choose(worktree);
                }

                return true;
            case Keys.Down:
                MoveSelection(1);
                return true;
            case Keys.Up:
                MoveSelection(-1);
                return true;
            case Keys.PageDown:
                MoveSelection(VisibleRows);
                return true;
            case Keys.PageUp:
                MoveSelection(-VisibleRows);
                return true;
            case Keys.Apps:
            case Keys.Shift | Keys.F10:
                if (list.SelectedIndex >= 0)
                {
                    var row = list.GetItemRectangle(list.SelectedIndex);
                    ShowMenu(list.SelectedIndex, new(row.Left + LogicalToDeviceUnits(24), row.Bottom));
                }

                return true;
        }

        return false;
    }

    /// <summary>
    /// The right-click entries for the worktree at <paramref name="index"/>, each closing the
    /// list then running. None for a heading.
    /// </summary>
    internal List<QuickMenu.Command?> MenuAt(int index)
    {
        if (MenuFor == null ||
            listing == null ||
            index < 0 ||
            shown[index].Worktree is not { } worktree)
        {
            return [];
        }

        return MenuFor(listing, worktree)
            .Select(Later)
            .ToList();

        QuickMenu.Command? Later(QuickMenu.Command? command)
        {
            if (command == null)
            {
                return null;
            }

            return command with
            {
                Action = () =>
                {
                    FollowUp = command.Action;
                    CloseOnce();
                }
            };
        }
    }

    // Highlights the worktree right-clicked, as Explorer does, and shows its entries there.
    // What is picked runs once the menu has closed, as QuickMenu does.
    void ShowMenu(int index, Point location)
    {
        var commands = MenuAt(index);
        if (commands.Count == 0)
        {
            return;
        }

        list.SelectedIndex = index;
        Action? chosen = null;
        var strip = QuickMenu.Build(commands, null, _ => chosen = _);
        strip.Closed += (_, _) => strip.BeginInvoke(
            () =>
            {
                strip.Dispose();
                chosen?.Invoke();
            });
        strip.Show(list, location);
    }

    int VisibleRows => Math.Max(1, list.ClientSize.Height / list.ItemHeight);

    void MoveSelection(int offset)
    {
        if (!shown.Any(_ => _.Worktree != null))
        {
            return;
        }

        var target = Math.Clamp(list.SelectedIndex + offset, 0, shown.Count - 1);
        list.SelectedIndex = Selectable(target, Math.Sign(offset));
    }

    // The worktree at index, or the nearest one past it going step's way, or, with none that
    // way, the nearest the other way. -1 with no worktree shown.
    int Selectable(int index, int step)
    {
        if (step == 0)
        {
            step = 1;
        }

        for (var at = index; at >= 0 && at < shown.Count; at += step)
        {
            if (shown[at].Worktree != null)
            {
                return at;
            }
        }

        for (var at = index; at >= 0 && at < shown.Count; at -= step)
        {
            if (shown[at].Worktree != null)
            {
                return at;
            }
        }

        return -1;
    }

    // The worktree the bar is about already is where it is, so picking it only closes.
    void Choose(GitWorktrees.Worktree worktree)
    {
        if (!IsCurrent(worktree))
        {
            Chosen = worktree;
        }

        CloseOnce();
    }

    bool IsCurrent(GitWorktrees.Worktree worktree) =>
        GitWorktrees.SameFolder(worktree.Path, current);

    void AskForNewWorktree()
    {
        NewWorktreeName = filterFrame.Box.Text.Trim();
        CloseOnce();
    }

    // Deactivating while closing would close it again.
    void CloseOnce()
    {
        if (closing)
        {
            return;
        }

        closing = true;
        Close();
    }

    void Refill()
    {
        shown = RowsFor(listing, filterFrame.Box.Text);
        using (list.SuspendPainting())
        {
            list.Items.Clear();
            foreach (var row in shown)
            {
                list.Items.Add(row.Text);
            }

            list.SelectedIndex = FirstSelected();
        }
    }

    // With nothing typed, the worktree the bar is about; otherwise the best match, which is
    // first.
    int FirstSelected()
    {
        if (filterFrame.Box.Text.Trim().Length == 0)
        {
            var at = shown.FindIndex(_ => _.Worktree is { } worktree && IsCurrent(worktree));
            if (at >= 0)
            {
                return at;
            }
        }

        return Selectable(0, 1);
    }

    /// <summary>
    /// The lines for <paramref name="listing"/>, those whose names or branches match
    /// <paramref name="search"/>, under the heading of each group that has any, as GitHub
    /// Desktop groups them: the main worktree, then those added to it.
    /// </summary>
    internal static List<Row> RowsFor(GitWorktrees.Listing? listing, string search)
    {
        if (listing == null)
        {
            return [new("Finding worktrees…")];
        }

        if (listing.Error != null)
        {
            var reason = listing.Error.Split('\n', 2)[0];
            return [new($"Couldn't read the worktrees: {reason}")];
        }

        var rows = new List<Row>();
        AddGroup(rows, "Main worktree", listing.Worktrees.Where(_ => _.Main).ToList(), search);
        AddGroup(rows, "Linked worktrees", listing.Worktrees.Where(_ => !_.Main).ToList(), search);
        if (rows.Count > 0)
        {
            return rows;
        }

        if (search.Trim().Length == 0)
        {
            return [new("No worktrees")];
        }

        return [new("No worktree matches")];
    }

    static void AddGroup(List<Row> rows, string heading, IReadOnlyList<GitWorktrees.Worktree> worktrees, string search)
    {
        var matches = CommandPalette.Match(worktrees, _ => $"{_.Name} {_.Branch}", search);
        if (matches.Count == 0)
        {
            return;
        }

        rows.Add(new(heading, Heading: true));
        rows.AddRange(matches.Select(_ => new Row(_.Name, _)));
    }

    /// <summary>
    /// What is said after a worktree's name: that its folder has gone, or it is locked, then
    /// what it has checked out, and, once read, what it has to commit, publish, push and pull,
    /// as the status bar says them of the repository shown.
    /// </summary>
    internal static string Note(GitWorktrees.Worktree worktree, GitState? state)
    {
        var parts = new List<string>();
        if (worktree.Missing)
        {
            parts.Add("missing");
        }

        if (worktree.Locked)
        {
            parts.Add("locked");
        }

        if (worktree.CheckedOut.Length > 0)
        {
            parts.Add(worktree.CheckedOut);
        }

        if (state != null)
        {
            parts.AddRange(
                state.Parts()
                    .Where(_ => _.Kind != GitState.PartKind.Branch)
                    .Select(_ => _.Text));
        }

        return string.Join(" · ", parts);
    }

    const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    // Each side of a row, between the list's edge and what is drawn in it.
    int RowMargin => LogicalToDeviceUnits(6);

    int Measure(IDeviceContext graphics, string text) =>
        TextRenderer.MeasureText(graphics, text, list.Font, Size.Empty, flags).Width;

    /// <summary>
    /// Where a worktree's row draws its name and its note: the note at the right, as GitHub
    /// Desktop has the branch, no wider than half the row, and the name in the room it leaves,
    /// cut short with an ellipsis where it hasn't enough, <paramref name="NameCut"/>, when
    /// hovering it shows it whole.
    /// </summary>
    internal readonly record struct RowLayout(Rectangle Name, bool NameCut, Rectangle Note, string NoteText);

    internal RowLayout LayoutRow(IDeviceContext graphics, Rectangle row, GitWorktrees.Worktree worktree)
    {
        var bounds = Rectangle.Inflate(row, -RowMargin, 0);

        // A column for the tick the worktree shown has, as a menu has for a ticked entry.
        var tick = LogicalToDeviceUnits(22);
        var gap = LogicalToDeviceUnits(12);
        var space = bounds.Width - tick;
        var nameWidth = Measure(graphics, worktree.Name);
        var note = Note(worktree, states.GetValueOrDefault(worktree.Path));
        var nameRight = bounds.Right;
        var noteWidth = 0;
        if (note.Length > 0)
        {
            noteWidth = Math.Min(Measure(graphics, note), Math.Max(0, Math.Max(space / 2, space - nameWidth - gap)));
            nameRight -= noteWidth + gap;
        }

        var name = Rectangle.FromLTRB(bounds.Left + tick, bounds.Top, Math.Max(bounds.Left + tick, nameRight), bounds.Bottom);
        var noteBounds = Rectangle.FromLTRB(bounds.Right - noteWidth, bounds.Top, bounds.Right, bounds.Bottom);
        return new(name, nameWidth > name.Width, noteBounds, note);
    }

    /// <summary>
    /// The whole name of the worktree whose name is cut short under <paramref name="point"/>,
    /// with its folder. Null elsewhere, and over a name shown whole.
    /// </summary>
    internal string? NameTipAt(Point point)
    {
        var index = list.IndexFromPoint(point);
        if (index < 0 ||
            index >= shown.Count ||
            shown[index].Worktree is not { } worktree)
        {
            return null;
        }

        using var graphics = list.CreateGraphics();
        var layout = LayoutRow(graphics, list.GetItemRectangle(index), worktree);
        if (layout.Name.Contains(point))
        {
            return worktree.Path;
        }

        if (layout.Note.Contains(point) &&
            Measure(graphics, layout.NoteText) > layout.Note.Width)
        {
            return layout.NoteText;
        }

        return null;
    }

    void DrawRow(object? sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 ||
            args.Index >= shown.Count)
        {
            return;
        }

        var row = shown[args.Index];
        var bounds = Rectangle.Inflate(args.Bounds, -RowMargin, 0);
        if (row.Worktree is not { } worktree)
        {
            // A heading or a message: never highlighted, as it can't be picked.
            using var background = new SolidBrush(list.BackColor);
            args.Graphics.FillRectangle(background, args.Bounds);
            var font = list.Font;
            if (row.Heading &&
                headingFont != null)
            {
                font = headingFont;
            }

            TextRenderer.DrawText(args.Graphics, row.Text, font, bounds, ExplorerStyle.SecondaryText, flags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            return;
        }

        args.DrawBackground();
        var selected = args.State.HasFlag(DrawItemState.Selected);
        var color = list.ForeColor;
        var dimmed = SystemColors.GrayText;
        if (selected)
        {
            color = ExplorerStyle.HighlightText;
            dimmed = ExplorerStyle.HighlightText;
        }

        // A missing one's name is dimmed, as there is nothing there to go to.
        var nameColor = color;
        if (worktree.Missing)
        {
            nameColor = dimmed;
        }

        if (IsCurrent(worktree))
        {
            var size = LogicalToDeviceUnits(12);
            var glyph = Icons.Bitmap(Icons.CheckMark, size, color);
            args.Graphics.DrawImage(glyph, bounds.Left, bounds.Top + (bounds.Height - size) / 2, size, size);
        }

        var layout = LayoutRow(args.Graphics, args.Bounds, worktree);
        if (layout.NoteText.Length > 0)
        {
            TextRenderer.DrawText(args.Graphics, layout.NoteText, list.Font, layout.Note, dimmed, flags | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        }

        TextRenderer.DrawText(args.Graphics, worktree.Name, list.Font, layout.Name, nameColor, flags | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}
