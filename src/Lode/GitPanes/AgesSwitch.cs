/// <summary>
/// The button that switches what History, Stashed changes and the status bar's branches say of
/// when each commit, stash and branch was made: how long ago, as GitHub Desktop says it, or the
/// date, as Date modified gives a file's. At the right of History's header, and of Stashed
/// changes' while the stashes show, as Changes often shows without History. One value for every
/// window, kept: see <see cref="Settings.ShowGitAges"/>.
/// </summary>
static class AgesSwitch
{
    /// <summary>
    /// The glyph says which shows, a stopwatch for how long ago and a calendar for the date, and
    /// the tooltip what a click shows instead.
    /// </summary>
    public static void Show(GlyphButton button, ToolTip tip, bool ages)
    {
        var glyph = Icons.Calendar;
        button.AccessibleName = "Show how long ago";
        button.AccessibleDescription = "Show how long ago each commit, stash and branch was made, rather than the date";
        if (ages)
        {
            glyph = Icons.Stopwatch;
            button.AccessibleName = "Show the date";
            button.AccessibleDescription = "Show the date each commit, stash and branch was made, rather than how long ago";
        }

        button.Text = glyph.ToString();
        tip.SetToolTip(button, button.AccessibleDescription);
        button.Invalidate();
    }
}
