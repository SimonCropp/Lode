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
    FileIcon = 4,
    Image = 5,
    Thumbnail = 6
}

/// <summary>
/// What letting go of files dragged over the window does. Keep in step with LodeDrop in lode.h.
/// </summary>
enum DropKind
{
    None = 0,
    Copy = 1,
    Move = 2
}

enum FontRole
{
    Body = 0,
    Bold = 1,
    Small = 2,
    Mono = 3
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

/// <summary>
/// A box to type in, which in the window is the platform's own, over what the items draw: only
/// its text is the renderer's, and the box around it is drawn as items. Keep in step with
/// LodeField in lode.h.
/// </summary>
/// <param name="Id">Which box, from one canvas to the next. Positive.</param>
/// <param name="Revision">Raised when <paramref name="Text"/> is other than what the box last
/// reported: the renderer puts the text in the box only then, so what is typed while a canvas is
/// on its way is not put back to what it was.</param>
readonly record struct CanvasField(
    int Id,
    RectangleF Bounds,
    string Text,
    uint Color,
    FontRole Font = FontRole.Body,
    bool Multiline = false,
    bool Focused = false,
    int Revision = 0);
