/// <summary>
/// One of the actions a head's menus and bar offer, by an id, with its name, icon, and whether it
/// shows as a button and in the right-click menu unless Options says otherwise. Each head lists
/// its own, the Windows head in LodeActions, and <see cref="Settings"/>, which keeps only where
/// an action was moved to, asks the head for the rest through <see cref="Find"/>.
/// </summary>
/// <param name="Submenu">Opens a list of its own (New, Open with, Coding agent): a drop-down on the bar.</param>
/// <param name="Parent">What it can be nested under, in the right-click menus and on the bar.</param>
/// <param name="MenuNested">Whether it is nested under its parent in the right-click menus
/// unless Options says otherwise.</param>
/// <param name="ButtonNested">Whether it is in its parent's drop-down on the bar, rather than
/// a button of its own, unless Options says otherwise.</param>
/// <param name="NestedText">What it is called in its parent's submenu or drop-down, where the
/// parent's name says the rest: Pull, under Git. Null where it is called
/// <paramref name="Text"/> there too. Greyed out there, where it doesn't apply, it is still
/// called this.</param>
sealed record ActionDefinition(
    string Id,
    string Text,
    char Glyph,
    int Group,
    bool Button,
    bool Menu,
    string Shortcut = "",
    bool Submenu = false,
    ActionParent? Parent = null,
    bool MenuNested = false,
    bool ButtonNested = false,
    string? NestedText = null)
{
    /// <summary>
    /// The action of an id in the head's list, or null for one it hasn't got. Each head sets it
    /// as it loads; until then no action is known, and every placement in the settings is kept
    /// as it was read.
    /// </summary>
    internal static Func<string, ActionDefinition?> Find { get; set; } = static _ => null;
}
