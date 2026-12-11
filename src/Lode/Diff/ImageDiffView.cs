/// <summary>
/// An image as it was beside the image as it is, as GitHub Desktop's two-up image diff shows
/// them: each under its label, red for the one deleted, green for the one added, on a checked
/// ground where it is see-through, no bigger than it is, and smaller to fit, with its size in
/// pixels and bytes beneath. One added or deleted shows alone. A right-click has Copy image, of
/// the one on the side clicked.
/// </summary>
sealed class ImageDiffView : Control
{
    // Pixels at 100% scale.
    const int margin = 16;
    const int gap = 24;
    const int border = 1;
    const int check = 8;

    Image? before;
    Image? after;
    long beforeLength;
    long afterLength;
    Font bold;

    public ImageDiffView()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = DiffStyle.Background;
        bold = DesktopStyle.Semibold(Font, Font.SizeInPoints);
        AccessibleName = "Image diff";
        AccessibleRole = AccessibleRole.Graphic;
    }

    /// <summary>
    /// Shows <paramref name="diff"/>. False when neither image could be read as one, which is
    /// then said to be binary.
    /// </summary>
    public bool Show(ImageDiff diff)
    {
        Clear();
        before = Load(diff.Old);
        after = Load(diff.New);
        beforeLength = diff.Old?.LongLength ?? 0;
        afterLength = diff.New?.LongLength ?? 0;
        Invalidate();
        return before != null || after != null;
    }

    // A copy of the image, as GDI+ needs the stream an image is read from kept open for as long
    // as the image is.
    static Bitmap? Load(byte[]? bytes)
    {
        if (bytes == null)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            using var image = Image.FromStream(stream);
            return new(image);
        }
        catch (Exception exception)
            when (exception is ArgumentException or ExternalException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>
    /// Whether it holds a picture, for tests.
    /// </summary>
    internal bool HoldsImages => before != null || after != null;

    /// <summary>
    /// Lets go of the images shown.
    /// </summary>
    internal void Clear()
    {
        before?.Dispose();
        after?.Dispose();
        before = null;
        after = null;
    }

    protected override void OnPaint(PaintEventArgs args)
    {
        var graphics = args.Graphics;
        using (var background = PaintWith.Brush(DiffStyle.Background))
        {
            graphics.FillRectangle(background, ClientRectangle);
        }

        var outer = LogicalToDeviceUnits(margin);
        var room = Rectangle.FromLTRB(outer, outer, ClientSize.Width - outer, ClientSize.Height - outer);
        if (room.Width <= 0 ||
            room.Height <= 0)
        {
            return;
        }

        if (before != null &&
            after != null)
        {
            var between = LogicalToDeviceUnits(gap);
            var half = (room.Width - between) / 2;
            DrawImage(graphics, new(room.Left, room.Top, half, room.Height), before, beforeLength, "Deleted", DiffStyle.DeletedCount);
            DrawImage(graphics, new(room.Left + half + between, room.Top, half, room.Height), after, afterLength, "Added", DiffStyle.AddedCount);
            return;
        }

        if (before != null)
        {
            DrawImage(graphics, room, before, beforeLength, "Deleted", DiffStyle.DeletedCount);
            return;
        }

        if (after != null)
        {
            DrawImage(graphics, room, after, afterLength, "Added", DiffStyle.AddedCount);
        }
    }

    void DrawImage(Graphics graphics, Rectangle room, Image image, long length, string label, Color colour)
    {
        const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis;
        var labelHeight = bold.Height + LogicalToDeviceUnits(8);
        var detailsHeight = Font.Height + LogicalToDeviceUnits(8);
        TextRenderer.DrawText(graphics, label, bold, new Rectangle(room.Left, room.Top, room.Width, labelHeight), colour, flags);

        var thickness = LogicalToDeviceUnits(border);
        var space = Rectangle.FromLTRB(room.Left, room.Top + labelHeight, room.Right, room.Bottom - detailsHeight);
        var fit = Math.Min((space.Width - thickness * 2) / (float) Math.Max(1, image.Width), (space.Height - thickness * 2) / (float) Math.Max(1, image.Height));
        var scale = Math.Min(1f, fit);
        if (scale <= 0)
        {
            return;
        }

        var width = Math.Max(1, (int) (image.Width * scale));
        var height = Math.Max(1, (int) (image.Height * scale));
        var shown = new Rectangle(space.Left + (space.Width - width) / 2, space.Top, width, height);
        DrawChecks(graphics, shown);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (scale >= 1f)
        {
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        }

        graphics.DrawImage(image, shown);
        using (var pen = PaintWith.Pen(colour, thickness))
        {
            var frame = Rectangle.Inflate(shown, thickness, thickness);
            graphics.DrawRectangle(pen, frame.Left, frame.Top, frame.Width - 1, frame.Height - 1);
        }

        var details = $"{image.Width:N0} × {image.Height:N0} px · {Formatting.Size(length)}";
        TextRenderer.DrawText(graphics, details, Font, new Rectangle(room.Left, shown.Bottom + LogicalToDeviceUnits(6), room.Width, detailsHeight), DesktopStyle.SecondaryText, flags);
    }

    // The ground a see-through image is drawn on: light and lighter squares.
    void DrawChecks(Graphics graphics, Rectangle bounds)
    {
        var size = Math.Max(2, LogicalToDeviceUnits(check));
        var light = ExplorerStyle.Blend(DiffStyle.Background, DiffStyle.Border, 0.5f);
        using var brush = PaintWith.Brush(light);
        var state = graphics.Save();
        graphics.SetClip(bounds);
        for (var y = bounds.Top; y < bounds.Bottom; y += size)
        {
            for (var x = bounds.Left + (y - bounds.Top) / size % 2 * size; x < bounds.Right; x += size * 2)
            {
                graphics.FillRectangle(brush, x, y, size, size);
            }
        }

        graphics.Restore(state);
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (args.Button == MouseButtons.Right)
        {
            PaneMenu.Show(this, args.Location, MenuCommands(args.Location), _ =>
            {
            });
        }
    }

    /// <summary>
    /// The menu for a right-click at <paramref name="location"/>: Copy image, of the picture on
    /// that side of the middle, where there are two, or of the one alone, wherever it is clicked.
    /// Nothing while no picture shows.
    /// </summary>
    internal List<QuickMenu.Command?> MenuCommands(Point location)
    {
        if (before == null &&
            after == null)
        {
            return [];
        }

        var old = after == null ||
                  (before != null && location.X < ClientSize.Width / 2);
        return
        [
            new("Copy image", () => Copy(old))
            {
                Glyph = Icons.Copy
            }
        ];
    }

    // The picture on the side asked for as it is by the time the menu has closed, rather than
    // the one that was there as it opened: the diff read again meanwhile lets go of that one.
    void Copy(bool old)
    {
        var image = after;
        if (old)
        {
            image = before;
        }

        if (image == null)
        {
            return;
        }

        try
        {
            SetClipboard(ClipboardData(image));
        }
        catch (ExternalException)
        {
            // Another process is holding the clipboard open.
        }
    }

    /// <summary>
    /// A picture for the clipboard: as a PNG, first, which keeps what is see-through of it, for
    /// what pastes one, a browser or Office say, and as a bitmap, which doesn't, for the rest.
    /// </summary>
    internal static DataObject ClipboardData(Image image)
    {
        var png = new MemoryStream();
        image.Save(png, ImageFormat.Png);
        png.Position = 0;
        var data = new DataObject();
        data.SetData("PNG", false, png);
        data.SetImage(image);
        return data;
    }

    /// <summary>
    /// Puts a picture on the clipboard, to stay there once Lode has gone, and copied to it now,
    /// while the picture is still held. Tests swap it, leaving the clipboard alone.
    /// </summary>
    internal static Action<DataObject> SetClipboard = data => Clipboard.SetDataObject(data, true);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Clear();
            bold.Dispose();
        }

        base.Dispose(disposing);
    }
}
