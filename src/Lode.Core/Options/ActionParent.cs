/// <summary>
/// A submenu in the right-click menus, and a drop-down on the bar, that actions can be nested
/// under, each as Options says.
/// </summary>
sealed record ActionParent(string Text, char Glyph);
