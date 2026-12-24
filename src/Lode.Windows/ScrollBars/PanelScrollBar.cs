/// <summary>
/// One of the scrollbars of a panel that scrolls what is in it, by pixels.
/// </summary>
sealed class PanelScrollBar(ScrollableControl panel, Orientation orientation) :
    ScrollCover(panel, orientation)
{
    protected override int Line
    {
        get
        {
            if (Direction == Orientation.Horizontal)
            {
                return panel.HorizontalScroll.SmallChange;
            }

            return panel.VerticalScroll.SmallChange;
        }
    }

    // Which it gives as negative, and is set as positive.
    protected override void ScrollTo(int position, int distance)
    {
        var at = panel.AutoScrollPosition;
        if (Direction == Orientation.Horizontal)
        {
            panel.AutoScrollPosition = new(position, -at.Y);
            return;
        }

        panel.AutoScrollPosition = new(-at.X, position);
    }
}
