/// <summary>
/// Everything the window shows, as a list of things to draw in the order listed, in points from
/// the content's top left. What the model makes and a renderer draws: liblode_ui in the window,
/// <see cref="SvgWriter"/> in a test, so what a window looks like is checked on any platform.
/// </summary>
sealed class Canvas
{
    public List<CanvasItem> Items { get; } = [];

    public List<CanvasScroller> Scrollers { get; } = [];

    public List<CanvasTip> Tips { get; } = [];

    public List<CanvasField> Fields { get; } = [];

    public string Title { get; set; } = "Lode";

    public SizeF Size { get; set; }

    public uint Background { get; set; }

    public bool Dark { get; set; }

    /// <summary>
    /// The files a drag begun now would carry: those picked, while the button is down on one of
    /// them, and otherwise none.
    /// </summary>
    public IReadOnlyList<string> Drag { get; set; } = [];

    /// <summary>
    /// What letting go of what is dragged over the window would do, where the pointer is.
    /// </summary>
    public DropKind Drop { get; set; }

    public void Fill(RectangleF bounds, uint color, float radius = 0) =>
        Items.Add(new(ItemKind.Fill, bounds, color, Radius: radius));

    public void Stroke(RectangleF bounds, uint color, float radius = 0) =>
        Items.Add(new(ItemKind.Stroke, bounds, color, Radius: radius));

    /// <summary>
    /// One line, centred down <paramref name="bounds"/>, cut short where it is wider.
    /// </summary>
    public void Text(RectangleF bounds, string text, uint color, FontRole font = FontRole.Body, ItemFlags flags = ItemFlags.None)
    {
        if (text.Length == 0 ||
            bounds.Width <= 0)
        {
            return;
        }

        Items.Add(new(ItemKind.Text, bounds, color, text, font, flags));
    }

    /// <summary>
    /// An SF Symbol, by its name, fitted in <paramref name="bounds"/>.
    /// </summary>
    public void Symbol(RectangleF bounds, string name, uint color) =>
        Items.Add(new(ItemKind.Symbol, bounds, color, name));

    /// <summary>
    /// The icon Finder shows for what is at <paramref name="path"/>.
    /// </summary>
    public void Icon(RectangleF bounds, string path, bool dimmed) =>
        Items.Add(new(ItemKind.FileIcon, bounds, 0xFFFFFFFF, path, Flags: dimmed ? ItemFlags.Dimmed : ItemFlags.None));

    /// <summary>
    /// The picture in the file at <paramref name="path"/>, as big as it is where
    /// <paramref name="bounds"/> has the room and otherwise made smaller to fit, its shape kept.
    /// </summary>
    public void Image(RectangleF bounds, string path) =>
        Items.Add(new(ItemKind.Image, bounds, 0xFFFFFFFF, path));

    /// <summary>
    /// What Quick Look shows of the file at <paramref name="path"/>, fitted in
    /// <paramref name="bounds"/>, and its icon until that is made, or where there is nothing to
    /// show of it. <paramref name="stamp"/> is a number that changes when the file does, so its
    /// thumbnail is made again.
    /// </summary>
    public void Thumbnail(RectangleF bounds, string path, uint stamp, bool dimmed) =>
        Items.Add(new(ItemKind.Thumbnail, bounds, stamp, path, Flags: dimmed ? ItemFlags.Dimmed : ItemFlags.None));

    public void Tip(RectangleF bounds, string text) =>
        Tips.Add(new(bounds, text));
}
