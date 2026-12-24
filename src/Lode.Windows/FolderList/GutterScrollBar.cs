/// <summary>
/// The folder list's horizontal scrollbar, run from the left edge of the view as Explorer's is.
/// The list's own starts where the list does, past the margin left of it, which left a gap
/// beside it. So this is as wide again as the margin.
/// </summary>
sealed class GutterScrollBar(ShellListView list) :
    ListScrollBar(list, Orientation.Horizontal)
{
    protected override Rectangle Area
    {
        get
        {
            var area = base.Area;
            return Rectangle.FromLTRB(0, area.Top, area.Right, area.Bottom);
        }
    }
}
