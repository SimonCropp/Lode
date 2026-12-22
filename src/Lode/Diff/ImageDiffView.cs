/// <summary>
/// An image as it was beside the image as it is, as GitHub Desktop's two-up image diff shows
/// them: each under its label, red for the one deleted, green for the one added, on a checked
/// ground where it is see-through, no bigger than it is, and smaller to fit, with its size in
/// pixels and bytes beneath. One added or deleted shows alone. A right-click has Copy image, of
/// the one on the side clicked: the picture, and the file it is. See <see cref="ImageCopy"/>.
/// </summary>
sealed class ImageDiffView : Control
{
    // Pixels at 100% scale.
    const int margin = 16;
    const int gap = 24;
    const int border = 1;
    const int check = 8;

    /// <summary>
    /// A picture shown: the image, the file it is, and what the file is called.
    /// </summary>
    internal sealed record Picture(Bitmap Image, byte[] Bytes, string Name);

    /// <summary>
    /// A side of an image diff as read off the UI thread: its picture, or, where its file is the
    /// one shown there as it was read, that one, to be kept rather than read again.
    /// </summary>
    internal readonly record struct Side(Picture? Picture, bool AsShown);

    /// <summary>
    /// The sides of an image diff as read off the UI thread, for <see cref="Show(Pictures)"/>.
    /// </summary>
    internal sealed record Pictures(Side Before, Side After)
    {
        /// <summary>
        /// Lets go of what was read, where it isn't to be shown after all, another diff asked for
        /// meanwhile: not the pictures kept as shown, which are still.
        /// </summary>
        public void LetGo()
        {
            if (!Before.AsShown)
            {
                Before.Picture?.Image.Dispose();
            }

            if (!After.AsShown)
            {
                After.Picture?.Image.Dispose();
            }
        }
    }

    Picture? before;
    Picture? after;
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
    /// Shows <paramref name="diff"/>, of <paramref name="file"/>. False when neither image could
    /// be read as one, which is then said to be binary.
    /// </summary>
    public bool Show(ImageDiff diff, Change file) =>
        Show(Read(diff, file, Shown));

    /// <summary>
    /// What is shown, each side's picture, to be passed to <see cref="Read"/> as a diff is read.
    /// </summary>
    internal (Picture? Before, Picture? After) Shown => (before, after);

    /// <summary>
    /// The pictures of <paramref name="diff"/>, of <paramref name="file"/>, read off the UI
    /// thread, as reading a large image takes a while. A side whose file, and its name, are as
    /// <paramref name="shown"/> there, as when the diff is read again for a change elsewhere in
    /// the repository, isn't read again: each read again took as long as the first.
    /// </summary>
    internal static Pictures Read(ImageDiff diff, Change file, (Picture? Before, Picture? After) shown) =>
        new(
            SideOf(diff.Old, Path.GetFileName(file.OldPath ?? file.Path), shown.Before),
            SideOf(diff.New, Path.GetFileName(file.Path), shown.After));

    static Side SideOf(byte[]? bytes, string name, Picture? shown)
    {
        if (bytes != null &&
            shown != null &&
            shown.Name == name &&
            bytes.AsSpan().SequenceEqual(shown.Bytes))
        {
            return new(shown, AsShown: true);
        }

        return new(Load(bytes, name), AsShown: false);
    }

    /// <summary>
    /// Shows the pictures read of a diff. False when neither image could be read as one, which
    /// is then said to be binary.
    /// </summary>
    internal bool Show(Pictures pictures)
    {
        var keptBefore = Kept(pictures.Before, before);
        var keptAfter = Kept(pictures.After, after);
        if (before != null &&
            before != keptBefore)
        {
            before.Image.Dispose();
        }

        if (after != null &&
            after != keptAfter)
        {
            after.Image.Dispose();
        }

        before = keptBefore;
        after = keptAfter;
        Invalidate();
        return before != null || after != null;
    }

    // The side's picture: as read, or, where its file was the one shown, that one, still held.
    // Let go of since, something else shown meanwhile, it is read again.
    static Picture? Kept(Side side, Picture? held)
    {
        if (!side.AsShown)
        {
            return side.Picture;
        }

        if (ReferenceEquals(side.Picture, held))
        {
            return held;
        }

        return Load(side.Picture!.Bytes, side.Picture.Name);
    }

    // A copy of the image, as GDI+ needs the stream an image is read from kept open for as long
    // as the image is. With the file it was read from, and its name, a renamed one's as it was
    // called then, to copy.
    static Picture? Load(byte[]? bytes, string name)
    {
        if (bytes == null)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes);
            using var image = Image.FromStream(stream);
            return new(new(image), bytes, name);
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
        before?.Image.Dispose();
        after?.Image.Dispose();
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
            DrawImage(graphics, new(room.Left, room.Top, half, room.Height), before, "Deleted", DiffStyle.DeletedCount);
            DrawImage(graphics, new(room.Left + half + between, room.Top, half, room.Height), after, "Added", DiffStyle.AddedCount);
            return;
        }

        if (before != null)
        {
            DrawImage(graphics, room, before, "Deleted", DiffStyle.DeletedCount);
            return;
        }

        if (after != null)
        {
            DrawImage(graphics, room, after, "Added", DiffStyle.AddedCount);
        }
    }

    void DrawImage(Graphics graphics, Rectangle room, Picture picture, string label, Color colour)
    {
        var image = picture.Image;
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

        var details = $"{image.Width:N0} × {image.Height:N0} px · {Formatting.Size(picture.Bytes.LongLength)}";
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
    /// that side of the middle, where there are two, or of the one alone, wherever it is clicked,
    /// and of the file it is. Nothing while no picture shows.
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
        var picture = after;
        if (old)
        {
            picture = before;
        }

        if (picture != null)
        {
            ImageCopy.Copy(picture.Image, picture.Bytes, picture.Name);
        }
    }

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
