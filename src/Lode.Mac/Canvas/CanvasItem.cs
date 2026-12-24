/// <summary>
/// One thing to draw. Keep the kinds, fonts and flags in step with LodeItemKind, LodeFont and
/// LodeItemFlags in lode.h, which they are handed over as.
/// </summary>
readonly record struct CanvasItem(
    ItemKind Kind,
    RectangleF Bounds,
    uint Color,
    string Text = "",
    FontRole Font = FontRole.Body,
    ItemFlags Flags = ItemFlags.None,
    float Radius = 0);

enum ItemKind
{
    Fill = 0,
    Stroke = 1,
    Text = 2,
    Symbol = 3,
    FileIcon = 4
}

enum FontRole
{
    Body = 0,
    Bold = 1,
    Small = 2
}

[Flags]
enum ItemFlags
{
    None = 0,
    Center = 1,
    Right = 2,
    TruncateMiddle = 4,
    Dimmed = 8
}

/// <summary>
/// A scrollbar: how far down what it scrolls starts, how much shows and how much there is, in
/// points.
/// </summary>
readonly record struct CanvasScroller(int Id, RectangleF Bounds, int Top, int Visible, int Total);

readonly record struct CanvasTip(RectangleF Bounds, string Text);
