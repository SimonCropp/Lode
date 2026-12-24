/// <summary>
/// A tab strip drawn as Explorer's: each tab carries a cross that closes it, and the selected
/// one, its top corners rounded, joins the page below it. A tab dragged along the row moves
/// along it; dragged off the row, it is handed over (<see cref="TabDraggedOff"/>).
/// </summary>
sealed class ClosableTabControl : TabControl
{
    const int leftButtonDownMessage = 0x0201;
    const int leftButtonDoubleClickMessage = 0x0203;

    // What the arrows at the end of the row send it, with the tab to start the row at.
    const int horizontalScrollMessage = 0x0114;
    const int scrollToPosition = 4;

    // Pixels at 100% scale.
    const int crossBoxSize = 20;
    const int crossSize = 8;
    const int crossMargin = 5;
    const int textMargin = 8;
    const int horizontalPadding = 17;
    const int verticalPadding = 5;
    const int cornerRadius = 8;
    const int footRadius = 3;
    const int dividerHeight = 16;
    const int iconGap = 8;

    // Each tab's icon, from the system image list, drawn before its name as Explorer's tabs
    // have their folder's. Each icon is drawn to a bitmap once.
    Dictionary<TabPage, int> icons = [];
    Dictionary<int, Bitmap> iconImages = [];

    int hoveredTab = -1;
    int hoveredCross = -1;

    // The tab under a left button press, and where it was pressed, until the button is
    // released. Moving far enough with the button down turns the press into a drag. The page,
    // not its index, so a tab closed meanwhile, by Ctrl+W say, doesn't move the drag onto
    // another. Its index is where it goes back to if the drag is given up.
    TabPage? pressedTab;
    int pressedIndex;
    Point pressedAt;
    bool dragging;

    // While tabs are being put in another order: a tab taken out is going straight back in.
    bool moving;

    public event Action<TabPage>? CloseRequested;

    /// <summary>
    /// A tab was dragged and released away from the row of tabs. The point is on the screen.
    /// </summary>
    public event Action<TabPage, Point>? TabDraggedOff;

    /// <summary>
    /// Where on the screen a tab being dragged off the row is, as it moves, for what it would be
    /// dropped on to show it; null once it is back on the row, dropped or given up on.
    /// </summary>
    public event Action<Point?>? TabDraggingOff;

    public ClosableTabControl()
    {
        // Painted here rather than by Windows, so the cross can be part of each tab. Windows
        // still places the tabs, at the size FitTabs gives them.
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        ApplyPadding();
        SizeMode = TabSizeMode.Normal;
        ShowToolTips = true;

        // Files dragged over a tab switch to it, and dropped on one go into its folder. See
        // DraggedOver.
        AllowDrop = true;
    }

    // Set again when the screen's scale changes, so the room left for the cross scales with it.
    void ApplyPadding() =>
        Padding = new(LogicalToDeviceUnits(horizontalPadding), LogicalToDeviceUnits(verticalPadding));

    /// <summary>
    /// Shows the icon at <paramref name="systemIcon"/> in the system image list before the
    /// tab's name.
    /// </summary>
    public void SetIcon(TabPage page, int systemIcon)
    {
        if (icons.TryGetValue(page, out var current) &&
            current == systemIcon)
        {
            return;
        }

        icons[page] = systemIcon;

        // The first icon makes every tab wider, so they are fitted again once this is done,
        // rather than once they have been painted at their old width.
        QueueFit();
        Invalidate();
    }

    // Fitted before the tabs are first painted, which may be well after: a window off screen
    // isn't painted at all.
    protected override void OnHandleCreated(EventArgs args)
    {
        // A window made again, as Padding is set, has Padding's room again.
        sidePadding = -1;
        base.OnHandleCreated(args);
        SetWindowFont();
        QueueFit();
    }

    // A tab that comes, or goes, can change which name is widest; its name changing too, which
    // it does without a layout, as its folder is renamed or gone into. One moving along the row
    // changes none of that.
    protected override void OnControlAdded(ControlEventArgs args)
    {
        base.OnControlAdded(args);
        if (args.Control is not TabPage page)
        {
            return;
        }

        page.TextChanged += OnTabTextChanged;
        if (!moving)
        {
            QueueFit();
        }
    }

    protected override void OnControlRemoved(ControlEventArgs args)
    {
        base.OnControlRemoved(args);
        if (args.Control is not TabPage page)
        {
            return;
        }

        page.TextChanged -= OnTabTextChanged;
        if (moving)
        {
            return;
        }

        icons.Remove(page);
        nameWidths.Remove(page);
        QueueFit();
    }

    void OnTabTextChanged(object? sender, EventArgs args) =>
        QueueFit();

    // Each name drawn in another font is as wide again only once it is measured in it.
    protected override void OnFontChanged(EventArgs args)
    {
        base.OnFontChanged(args);
        nameWidths.Clear();
        SetWindowFont();
        QueueFit();
    }

    const int setFontMessage = 0x0030;

    // The font Windows has, as made from Font, kept for as long as Windows has it.
    IntPtr windowFont;

    // The scale Windows started at, which TextRenderer sizes fonts at.
    static int systemDpi = (int) GetDpiForSystem();

    // Windows Forms gives a window its font only where the control doesn't paint itself, so
    // Windows measured each name, to lay its tab out, in the system's old bitmap font: some
    // wider, some narrower, than drawn here in Font. Given Font, it measures them as they are
    // drawn.
    // As high as TextRenderer draws it, its size in pixels rounded up at the scale Windows
    // started at, rather than as Font.ToHfont makes it, rounded to the nearest pixel: at 125%,
    // 10.5pt is 17.5 pixels, drawn 18 high and measured 17. Each name was then measured short,
    // by more the longer it was, and the room every tab had was what the longest needed, so the
    // others widened and narrowed as the Diff tab's file changed.
    void SetWindowFont()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        var previous = windowFont;
        var pixels = (int) Math.Ceiling(systemDpi * Font.SizeInPoints / 72);
        using (var drawn = new Font(Font.Name, pixels, Font.Style, GraphicsUnit.Pixel, Font.GdiCharSet))
        {
            windowFont = drawn.ToHfont();
        }

        SendMessage(Handle, setFontMessage, windowFont, IntPtr.Zero);
        if (previous != IntPtr.Zero)
        {
            DeleteObject(previous);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            foreach (var image in iconImages.Values)
            {
                image.Dispose();
            }

            iconImages.Clear();
        }

        base.Dispose(disposing);
        if (windowFont != IntPtr.Zero)
        {
            DeleteObject(windowFont);
            windowFont = IntPtr.Zero;
        }
    }

    Bitmap IconImage(int icon)
    {
        if (!iconImages.TryGetValue(icon, out var image))
        {
            image = ShellIcons.Render(icon, ShellIcons.SmallIconSize, Point.Empty);
            iconImages[icon] = image;
        }

        return image;
    }

    // The room an icon takes before a tab's name, its gap included. None while no tab has one.
    int IconRoom
    {
        get
        {
            if (icons.Count == 0)
            {
                return 0;
            }

            return ShellIcons.SmallIconSize.Width + LogicalToDeviceUnits(iconGap);
        }
    }

    /// <summary>
    /// How wide a tab's name is drawn, in pixels. Tests wrap it, to count the names measured.
    /// </summary>
    internal Func<string, Font, int> MeasureName = static (text, font) =>
        TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix).Width;

    // How wide each tab's name is drawn, for the name it had when it was measured, so fitting
    // the tabs again measures only those renamed since. Forgotten as the font changes.
    Dictionary<TabPage, (string Text, int Width)> nameWidths = [];

    const int setPaddingMessage = 0x1300 + 43;
    const int setMinTabWidthMessage = 0x1300 + 49;

    const int sizeMessage = 0x0005;

    // Windows lays the tabs out again, with the room round each name it has been told of, only
    // later, or as the strip is sized: so it is told it was, as it is, for the tabs to be where
    // they are going to be when they are next asked after.
    void Relayout()
    {
        SendMessage(Handle, sizeMessage, 0, (ClientSize.Height << 16) | (ClientSize.Width & 0xFFFF));
        Invalidate();
    }

    // The room Windows is told to leave either side of each name, past what it measures, as it
    // was last told: Padding's until the tabs are first fitted.
    int sidePadding = -1;

    // How wide a tab is to be: its name as drawn here, its icon, and the room round them and
    // for the cross.
    int TabWidth(TabPage page) =>
        NameWidth(page) + IconRoom + LogicalToDeviceUnits(textMargin * 2 + crossBoxSize + crossMargin);

    /// <summary>
    /// How wide <paramref name="page"/>'s tab is to be. For tests.
    /// </summary>
    internal int TabWidthOf(TabPage page) =>
        TabWidth(page);

    // Each tab is as wide as its own name, as Explorer's are, and Windows lays them out so. But
    // it knows nothing of the icon or the cross, and may measure a name a pixel or so off how it
    // is drawn here. So the room it leaves either side of each name is set to what makes the
    // tab it leaves shortest just wide enough: any other is then a pixel or two wider than it
    // needs, rather than any too narrow. Windows' widths change by two pixels for each one of
    // room, so one setting fits.
    // Depends only on the names, the font, the scale and whether there are icons, so setting it
    // never makes it need setting again, and it is done again only when one of them changes,
    // never as the tabs are painted, which the pointer moving along them has them be over and
    // over.
    void FitTabs()
    {
        if (!IsHandleCreated || TabCount == 0)
        {
            return;
        }

        var height = Font.Height + LogicalToDeviceUnits(verticalPadding) * 2;
        if (ItemSize.Height != height)
        {
            ItemSize = new(0, height);
        }

        if (sidePadding < 0)
        {
            sidePadding = Padding.X;

            // No tab is held wider than its name, as Windows holds a short one by default.
            SendMessage(Handle, setMinTabWidthMessage, IntPtr.Zero, IntPtr.Zero);
            Relayout();
        }

        // Once is enough, but for Windows rounding a measure: then again, a few times at most.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var shortest = int.MinValue;
            for (var index = 0; index < TabCount; index++)
            {
                shortest = Math.Max(shortest, TabWidth(TabPages[index]) - GetTabRect(index).Width);
            }

            // Half the shortfall each side, rounded up, so the tab short of the most fits.
            var padding = Math.Max(0, sidePadding + (int) Math.Ceiling(shortest / 2.0));
            if (padding == sidePadding)
            {
                break;
            }

            sidePadding = padding;
            SendMessage(Handle, setPaddingMessage, IntPtr.Zero, (padding & 0xFFFF) | (Padding.Y << 16));
            Relayout();
        }

        ScrollToSelected();
    }

    int NameWidth(TabPage page)
    {
        var text = page.Text;
        if (nameWidths.TryGetValue(page, out var known) &&
            known.Text == text)
        {
            return known.Width;
        }

        var width = MeasureName(text, Font);
        nameWidths[page] = (text, width);
        return width;
    }

    protected override void OnSizeChanged(EventArgs args)
    {
        base.OnSizeChanged(args);
        ScrollToSelected();
    }

    // Windows brings the tab selected into view as it is selected, and not again: wider tabs, as
    // a longer name makes them all, or a narrower row, can leave it off past the arrows at the
    // end of the row. The Diff tab, named for its file once it is selected, was. The row is
    // scrolled as the arrows scroll it, and as Windows scrolls it to a tab selected: a tab past
    // the arrows comes in at the end of the row, one off to the left at its start.
    void ScrollToSelected()
    {
        var selected = SelectedIndex;
        if (!IsHandleCreated ||
            selected < 0 ||
            selected >= TabCount)
        {
            return;
        }

        var arrows = FindWindowEx(Handle, IntPtr.Zero, "msctls_updown32", null);
        if (arrows == IntPtr.Zero ||
            (GetWindowLong(arrows, WindowStyle) & WindowStyleVisible) == 0)
        {
            return;
        }

        GetWindowRect(arrows, out var bounds);
        var end = PointToClient(new(bounds.Left, bounds.Top)).X;
        var tab = GetTabRect(selected);
        if (tab.Left >= 0 &&
            tab.Right <= end)
        {
            return;
        }

        // The first tab in view, unless the tab selected is before it. Tabs scrolled off to the
        // left are left of the row's start.
        var first = 0;
        while (first < selected &&
               GetTabRect(first).Left < 0)
        {
            first++;
        }

        var start = GetTabRect(first).Left;
        var target = first;
        while (target < selected &&
               tab.Right - (GetTabRect(target).Left - start) > end)
        {
            target++;
        }

        SendMessage(Handle, horizontalScrollMessage, (target << 16) | scrollToPosition, IntPtr.Zero);
    }

    // Fitted once whatever changed it is done, once for a run of changes, such as a start
    // putting its tabs back: not from inside a paint, or a change part way through, as resizing
    // tabs then is asking for trouble.
    bool fitQueued;

    void QueueFit()
    {
        if (fitQueued || !IsHandleCreated)
        {
            return;
        }

        fitQueued = true;
        BeginInvoke(
            () =>
            {
                fitQueued = false;
                FitTabs();
            });
    }

    // At another scale the room round each name, and its icon, are another size, and so, with
    // the window's font scaled for the monitor, is each name.
    protected override void OnDpiChangedAfterParent(EventArgs args)
    {
        base.OnDpiChangedAfterParent(args);
        ApplyPadding();
        nameWidths.Clear();
        QueueFit();
    }

    Rectangle CrossBounds(int index)
    {
        var tab = GetTabRect(index);
        var size = LogicalToDeviceUnits(crossBoxSize);
        return new(
            tab.Right - size - LogicalToDeviceUnits(crossMargin),
            tab.Top + (tab.Height - size) / 2,
            size,
            size);
    }

    int TabAt(Point location)
    {
        for (var index = 0; index < TabCount; index++)
        {
            if (GetTabRect(index).Contains(location))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Where the tab at <paramref name="dragged"/> goes among <paramref name="tabs"/>, the
    /// bounds of each, with the pointer dragging it <paramref name="pointer"/> pixels along the
    /// row: past the tabs the pointer has crossed, and past the one it is over once the tab,
    /// put there, would be under the pointer, first or last beyond them all. Each tab is as
    /// wide as its name, so a narrow one put past a wide one as the pointer comes onto it lands
    /// beyond the pointer, the wide one under the pointer in its place, and the next move puts
    /// it back: the two swapped at every move across the wide one. Tabs scrolled off to the
    /// left are left of every point.
    /// </summary>
    internal static int DragIndex(IReadOnlyList<Rectangle> tabs, int dragged, int pointer)
    {
        var over = tabs.Count - 1;
        for (var index = 0; index < tabs.Count; index++)
        {
            if (pointer < tabs[index].Right)
            {
                over = index;
                break;
            }
        }

        // Put where the tab the pointer is over is, the tab ends where that one ends, coming
        // from before it, and starts where that one starts, coming from after it.
        var width = tabs[dragged].Width;
        if (over > dragged &&
            pointer < tabs[over].Right - width)
        {
            return over - 1;
        }

        if (over < dragged &&
            pointer >= tabs[over].Left + width)
        {
            return over + 1;
        }

        return over;
    }

    List<Rectangle> TabBounds()
    {
        var bounds = new List<Rectangle>(TabCount);
        for (var index = 0; index < TabCount; index++)
        {
            bounds.Add(GetTabRect(index));
        }

        return bounds;
    }

    /// <summary>
    /// Puts a tab at <paramref name="index"/>, the rest keeping their order. Taken out while
    /// selected, a tab would have Windows Forms select the first, which would show, read its
    /// folder and have the tree walk to it. So the tab selected stays in, and the tabs it passes
    /// go round to its other side.
    /// </summary>
    public void MoveTab(TabPage page, int index)
    {
        var from = TabPages.IndexOf(page);
        if (from < 0 ||
            from == index)
        {
            return;
        }

        moving = true;
        try
        {
            if (page != SelectedTab)
            {
                Reinsert(page, index);
            }
            else
            {
                for (; from < index; from++)
                {
                    Reinsert(TabPages[from + 1], from);
                }

                for (; from > index; from--)
                {
                    Reinsert(TabPages[from - 1], from);
                }
            }
        }
        finally
        {
            moving = false;
        }

        Invalidate();
    }

    void Reinsert(TabPage page, int index)
    {
        TabPages.Remove(page);
        TabPages.Insert(index, page);
    }

    /// <summary>
    /// Where a tab from another window, dropped at a point on the screen, goes among these:
    /// on the row, before the first tab whose middle is past the point; anywhere else, at the
    /// end.
    /// </summary>
    public int DropIndex(Point screen)
    {
        var location = PointToClient(screen);
        if (TabRow.Contains(location))
        {
            for (var index = 0; index < TabCount; index++)
            {
                var tab = GetTabRect(index);
                if (location.X < tab.Left + tab.Width / 2)
                {
                    return index;
                }
            }
        }

        return TabCount;
    }

    /// <summary>
    /// The icon a tab shows, or null for none. For tests.
    /// </summary>
    internal int? IconOf(TabPage page)
    {
        if (icons.TryGetValue(page, out var icon))
        {
            return icon;
        }

        return null;
    }

    // The pages fill the control below the row of tabs, edge to edge, as Explorer's folder fills
    // its window below the address bar. The tab strip's own frame left a margin round them,
    // which showed as a gray border left of, right of and below the folder.
    public override Rectangle DisplayRectangle
    {
        get
        {
            var top = base.DisplayRectangle.Top;
            return new(0, top, ClientSize.Width, Math.Max(0, ClientSize.Height - top));
        }
    }

    protected override void OnPaint(PaintEventArgs args) =>
        PaintTabs(args.Graphics);

    /// <summary>
    /// Paints the row of tabs, and the line they sit on.
    /// </summary>
    internal void PaintTabs(Graphics graphics)
    {
        graphics.Clear(SystemColors.Control);
        if (TabCount == 0)
        {
            return;
        }

        // The line the tabs sit on, along the top of the page. The selected tab is painted over
        // it, so it reads as joined to the page below.
        using var border = PaintWith.Pen(ExplorerStyle.TabBorder);
        var baseline = DisplayRectangle.Top - 1;
        graphics.DrawLine(border, 0, baseline, Width, baseline);

        // Windows Forms counts a tab taken out gone before it tells the window, so a paint
        // between the two, as the selected tab is dragged to another window say, finds the window
        // still selecting it, past the tabs counted. Then none is painted as selected.
        var selected = SelectedIndex;
        if (selected >= TabCount)
        {
            selected = -1;
        }

        for (var index = 0; index < TabCount; index++)
        {
            if (index != selected)
            {
                PaintTab(graphics, border, index, baseline);
            }
        }

        PaintDividers(graphics, border, baseline);
        if (selected >= 0)
        {
            PaintTab(graphics, border, selected, baseline);
        }
    }

    void PaintTab(Graphics graphics, Pen border, int index, int baseline)
    {
        var tab = GetTabRect(index);
        var background = SystemColors.Control;
        var radius = LogicalToDeviceUnits(cornerRadius);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (index == SelectedIndex)
        {
            background = ExplorerStyle.Window;
            using var outline = SelectedOutline(tab, baseline, radius);

            // Filled down over the line the tabs sit on, which the outline only reaches.
            using var body = (GraphicsPath) outline.Clone();
            var foot = LogicalToDeviceUnits(footRadius);
            body.AddLine(tab.Right + foot, baseline + 1, tab.Left - foot, baseline + 1);
            body.CloseFigure();
            using var window = PaintWith.Brush(ExplorerStyle.Window);
            graphics.FillPath(window, body);
            graphics.DrawPath(border, outline);
        }
        else if (index == hoveredTab)
        {
            background = ExplorerStyle.Hover(SystemColors.Control);
            using var brush = PaintWith.Brush(background);
            using var shape = TopRounded(Rectangle.FromLTRB(tab.Left, tab.Top, tab.Right, baseline), radius);
            graphics.FillPath(brush, shape);
        }

        graphics.SmoothingMode = SmoothingMode.Default;
        var cross = CrossBounds(index);
        var left = tab.Left + LogicalToDeviceUnits(textMargin);
        if (icons.TryGetValue(TabPages[index], out var icon))
        {
            var size = ShellIcons.SmallIconSize;
            graphics.DrawImage(IconImage(icon), new Rectangle(new(left, tab.Top + (tab.Height - size.Height) / 2), size));
            left += IconRoom;
        }

        TextRenderer.DrawText(
            graphics,
            TabPages[index].Text,
            Font,
            Rectangle.FromLTRB(left, tab.Top, cross.Left, tab.Bottom),
            SystemColors.ControlText,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        PaintCross(graphics, cross, index == hoveredCross, background);
    }

    // The selected tab's outline: up from a foot that curves out into the line the tabs sit on,
    // round the top corners, and down to a foot on the other side. Open along the bottom, where
    // the tab joins the page. Through the middle of the pixels it is drawn on, so it is crisp.
    GraphicsPath SelectedOutline(Rectangle tab, int baseline, int radius)
    {
        var left = tab.Left + 0.5f;
        var right = tab.Right - 0.5f;
        var top = tab.Top + 0.5f;
        var bottom = baseline + 0.5f;
        var corner = radius * 2f;
        var foot = LogicalToDeviceUnits(footRadius) * 2f;
        var path = new GraphicsPath();
        path.AddArc(left - foot, bottom - foot, foot, foot, 90, -90);
        path.AddArc(left, top, corner, corner, 180, 90);
        path.AddArc(right - corner, top, corner, corner, 270, 90);
        path.AddArc(right, bottom - foot, foot, foot, 180, -90);
        return path;
    }

    // A tab under the mouse: its top corners rounded as the selected tab's are.
    static GraphicsPath TopRounded(Rectangle bounds, int radius)
    {
        var corner = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, corner, corner, 180, 90);
        path.AddArc(bounds.Right - corner, bounds.Top, corner, corner, 270, 90);
        path.AddLine(bounds.Right, bounds.Bottom, bounds.Left, bounds.Bottom);
        path.CloseFigure();
        return path;
    }

    // A short line between two tabs where neither is selected or under the mouse, which have a
    // shape of their own to tell them apart.
    void PaintDividers(Graphics graphics, Pen border, int baseline)
    {
        for (var index = 0; index < TabCount - 1; index++)
        {
            if (index == SelectedIndex ||
                index + 1 == SelectedIndex ||
                index == hoveredTab ||
                index + 1 == hoveredTab)
            {
                continue;
            }

            var tab = GetTabRect(index);
            var height = LogicalToDeviceUnits(dividerHeight);
            var top = tab.Top + (baseline - tab.Top - height) / 2;
            graphics.DrawLine(border, tab.Right - 1, top, tab.Right - 1, top + height);
        }
    }

    // Under the mouse, a shade darker than the tab behind it, its corners rounded, as Explorer's
    // close button is.
    void PaintCross(Graphics graphics, Rectangle box, bool hovered, Color background)
    {
        if (hovered)
        {
            ExplorerStyle.FillButton(graphics, box, ExplorerStyle.Hover(background), LogicalToDeviceUnits(ExplorerStyle.ButtonRadius));
        }

        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var inset = (box.Width - LogicalToDeviceUnits(crossSize)) / 2f;
        var left = box.Left + inset;
        var top = box.Top + inset;
        var right = box.Right - inset;
        var bottom = box.Bottom - inset;
        using var pen = PaintWith.Pen(SystemColors.ControlText, LogicalToDeviceUnits(10) / 8f);
        graphics.DrawLine(pen, left, top, right, bottom);
        graphics.DrawLine(pen, left, bottom, right, top);
        graphics.SmoothingMode = SmoothingMode.Default;
    }

    protected override void WndProc(ref Message message)
    {
        // Caught before the tab strip sees it, so clicking the cross of a background tab
        // closes that tab without first switching to it. A second click soon after the first,
        // on the cross of the tab that took the closed one's place, comes as a double click.
        if (message.Msg is leftButtonDownMessage or leftButtonDoubleClickMessage)
        {
            var packed = unchecked((int)message.LParam.ToInt64());
            var location = new Point((short)(packed & 0xFFFF), (short)((packed >> 16) & 0xFFFF));
            var index = TabAt(location);
            if (index >= 0 &&
                CrossBounds(index).Contains(location))
            {
                SetHovered(-1, -1);
                CloseRequested?.Invoke(TabPages[index]);
                return;
            }
        }

        base.WndProc(ref message);
    }

    protected override void OnSelectedIndexChanged(EventArgs args)
    {
        base.OnSelectedIndexChanged(args);
        Invalidate();
    }

    // The strip the tabs sit in, above the pages.
    Rectangle TabRow => new(0, 0, Width, DisplayRectangle.Top);

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        if (args.Button != MouseButtons.Left)
        {
            return;
        }

        pressedTab = null;
        var index = TabAt(args.Location);
        if (index >= 0)
        {
            pressedTab = TabPages[index];
        }

        pressedIndex = index;
        pressedAt = args.Location;
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (args.Button != MouseButtons.Left)
        {
            return;
        }

        var page = pressedTab;
        var wasDragging = dragging;
        EndDrag();
        if (wasDragging &&
            page != null &&
            TabPages.Contains(page) &&
            !TabRow.Contains(args.Location))
        {
            TabDraggedOff?.Invoke(page, PointToScreen(args.Location));
        }
    }

    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        base.OnMouseCaptureChanged(args);

        // Another window took the mouse (Alt+Tab, say): give up on the drag.
        if (dragging &&
            !Capture)
        {
            CancelDrag();
        }
    }

    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        if (!dragging ||
            args.KeyCode != Keys.Escape)
        {
            return;
        }

        args.Handled = true;
        CancelDrag();
    }

    // Given up on, a drag puts its tab back where it was, as near as the tabs closed meanwhile
    // allow.
    void CancelDrag()
    {
        var page = pressedTab;
        EndDrag();
        if (page != null)
        {
            MoveTab(page, Math.Min(pressedIndex, TabCount - 1));
        }
    }

    void EndDrag()
    {
        var wasDragging = dragging;
        dragging = false;
        pressedTab = null;
        if (!wasDragging)
        {
            return;
        }

        Capture = false;
        Cursor = Cursors.Default;
        TabDraggingOff?.Invoke(null);
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        // A press lasts until its release (see OnMouseUp), or until the pointer leaves before a
        // drag starts, so the button needs no checking here.
        if (pressedTab != null)
        {
            if (!dragging)
            {
                var threshold = SystemInformation.DragSize;
                var still = new Rectangle(
                    pressedAt.X - threshold.Width / 2,
                    pressedAt.Y - threshold.Height / 2,
                    threshold.Width,
                    threshold.Height);
                if (still.Contains(args.Location))
                {
                    return;
                }

                // Captured, so the release arrives here even when it happens over another window.
                dragging = true;
                Capture = true;
                SetHovered(-1, -1);
            }

            if (!TabRow.Contains(args.Location))
            {
                Cursor = Cursors.SizeAll;
                TabDraggingOff?.Invoke(PointToScreen(args.Location));
                return;
            }

            // Along the row, the tab goes where the pointer is, past the tabs it crosses, once
            // it would be under the pointer there, and so stays put until the pointer moves on.
            // One closed meanwhile is no longer among the tabs, and goes nowhere.
            Cursor = Cursors.Default;
            TabDraggingOff?.Invoke(null);
            var from = TabPages.IndexOf(pressedTab);
            if (from >= 0)
            {
                MoveTab(pressedTab, DragIndex(TabBounds(), from, args.X));
            }

            return;
        }

        var tab = TabAt(args.Location);
        var overCross = tab >= 0 &&
                        CrossBounds(tab).Contains(args.Location);
        SetHovered(tab, overCross ? tab : -1);
    }

    protected override void OnMouseLeave(EventArgs args)
    {
        base.OnMouseLeave(args);
        SetHovered(-1, -1);
        if (!dragging)
        {
            pressedTab = null;
        }
    }

    /// <summary>
    /// The folder a drop on a tab goes into, or null for a tab that takes none: Find Results,
    /// the Diff tab, or a folder nothing can be dropped in, This PC or inside a zip. The window
    /// says, as it knows what each tab shows.
    /// </summary>
    internal Func<TabPage, string?> DropFolder = _ => null;

    /// <summary>
    /// The time, which tests set.
    /// </summary>
    internal TimeProvider Time = TimeProvider.System;

    // How long a drag is held over a tab before it switches to it, as Explorer's does: as long
    // as the tree holds one over a folder before opening it.
    static TimeSpan switchAfter = TimeSpan.FromMilliseconds(800);

    // The tab a drag is over, and since when, to switch to it once it has been held there.
    int draggedOverTab = -1;
    DateTimeOffset draggedOverSince;

    // Whether what is being dragged over the tabs is dragged with the right button, which is up
    // by the drop.
    bool rightDrag;

    protected override void OnDragEnter(DragEventArgs args)
    {
        base.OnDragEnter(args);
        draggedOverTab = -1;
        DraggedOver(args);
    }

    protected override void OnDragOver(DragEventArgs args)
    {
        base.OnDragOver(args);
        DraggedOver(args);
    }

    protected override void OnDragLeave(EventArgs args)
    {
        base.OnDragLeave(args);
        draggedOverTab = -1;
        SetHovered(-1, -1);
    }

    protected override void OnDragDrop(DragEventArgs args)
    {
        base.OnDragDrop(args);
        Dropped(args);
    }

    /// <summary>
    /// Follows a drag over the tabs, as Explorer's do: held over a tab for a moment, it switches
    /// to it, whatever is dragged, so it can go on to a folder in that tab's list; and what a
    /// drop on the tab would do, into the folder it shows, is said beside the drag's picture,
    /// the tab shaded as the pointer shades it. Windows tells the tabs of the drag over and over
    /// while it is held still, so the switch needs no timer.
    /// </summary>
    internal void DraggedOver(DragEventArgs args)
    {
        rightDrag = FileOperations.RightButton(args);
        var index = TabAt(PointToClient(new(args.X, args.Y)));
        var now = Time.GetUtcNow();
        if (index != draggedOverTab)
        {
            draggedOverTab = index;
            draggedOverSince = now;
        }
        else if (index >= 0 &&
                 index != SelectedIndex &&
                 now - draggedOverSince >= switchAfter)
        {
            SelectedIndex = index;
        }

        var folder = DropFolderAt(index);
        args.Effect = FileOperations.GetDropEffect(args, folder);
        string? into = null;
        if (args.Effect != DragDropEffects.None)
        {
            into = Locations.DisplayName(folder!);
        }

        SetHovered(index, -1);
        DragImage.Describe(args, args.Effect, into);
    }

    /// <summary>
    /// Drops what was dragged into the folder of the tab it was let go over, as the list drops
    /// into its folder: copied or moved as the drive and the keys held say, asking which with
    /// the right button, and undoable.
    /// </summary>
    internal void Dropped(DragEventArgs args)
    {
        var folder = DropFolderAt(TabAt(PointToClient(new(args.X, args.Y))));
        draggedOverTab = -1;
        SetHovered(-1, -1);
        FileOperations.Drop(FindForm()?.Handle ?? Handle, args, folder, rightDrag);
    }

    string? DropFolderAt(int index)
    {
        if (index < 0)
        {
            return null;
        }

        return DropFolder(TabPages[index]);
    }

    void SetHovered(int tab, int cross)
    {
        if (tab == hoveredTab &&
            cross == hoveredCross)
        {
            return;
        }

        // Only the tab the pointer left and the one it is over look any different, so only they
        // are painted again, not the whole row at every tab the pointer crosses.
        InvalidateTab(hoveredTab);
        if (tab != hoveredTab)
        {
            InvalidateTab(tab);
        }

        hoveredTab = tab;
        hoveredCross = cross;
    }

    // A tab's part of the row, and the divider either side of it, which shows only while neither
    // tab beside it is under the pointer.
    void InvalidateTab(int index)
    {
        if (index < 0 ||
            index >= TabCount)
        {
            return;
        }

        var tab = GetTabRect(index);
        Invalidate(Rectangle.FromLTRB(tab.Left - 1, 0, tab.Right + 1, TabRow.Bottom));
    }
}
