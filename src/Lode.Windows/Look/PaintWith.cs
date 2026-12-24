/// <summary>
/// The pens and brushes Lode paints with, made for a paint and disposed after it, of a colour as
/// it is then. Made from one of the system's colours, as a control's background is, and every
/// colour of ExplorerStyle's in high contrast, System.Drawing would keep track of each, to change
/// its colour as the system's changes, in a list it only lets go of those in once they have been
/// collected, and that grows to hold all made between collections, never to shrink: some 5,000
/// as an action's ring turned thirty times a second in a window otherwise still.
/// </summary>
static class PaintWith
{
    public static Pen Pen(Color colour, float width = 1) =>
        new(AsItIs(colour), width);

    public static SolidBrush Brush(Color colour) =>
        new(AsItIs(colour));

    static Color AsItIs(Color colour) =>
        Color.FromArgb(colour.ToArgb());
}
