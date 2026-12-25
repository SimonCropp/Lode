// The command palette: every command of the menu bar in one list, narrowed by what is typed,
// each with the menu it is in and its key.

sealed partial class Browser
{
    void CommandPalette()
    {
        var entries = MenuBar.Build();
        var rows = new List<PickRow>();
        foreach (var entry in entries)
        {
            // The commands that are the window's: a menu's title, a line, and those AppKit
            // answers itself, Hide and Quit say, are not.
            if (entry.Id <= 0 ||
                entry.Separator ||
                entry.Parent < 0 ||
                entry.Id == (int) Command.Palette)
            {
                continue;
            }

            rows.Add(
                new(entry.Title.TrimEnd('…'))
                {
                    Note = entries[entry.Parent].Title,
                    Detail = KeyText(entry),
                    Value = entry.Id
                });
        }

        Pick(
            new()
            {
                Title = "Commands",
                Placeholder = "Type a command",
                Accept = "Run",
                Rows = rows,
                Picked = row =>
                {
                    if (row.Value is int id)
                    {
                        Run(id);
                    }
                }
            });
    }

    /// <summary>
    /// A menu item's key as a Mac writes one: ⇧⌘P. Empty where it has none.
    /// </summary>
    internal static string KeyText(MenuEntry entry)
    {
        if (entry.Key.Length == 0)
        {
            return "";
        }

        var text = new StringBuilder();
        if (entry.KeyModifiers.HasFlag(InputModifiers.Control))
        {
            text.Append('⌃');
        }

        if (entry.KeyModifiers.HasFlag(InputModifiers.Option))
        {
            text.Append('⌥');
        }

        if (entry.KeyModifiers.HasFlag(InputModifiers.Shift))
        {
            text.Append('⇧');
        }

        text.Append('⌘');
        text.Append(
            entry.Key switch
            {
                "\uF700" => "↑",
                "\uF701" => "↓",
                "\uF702" => "←",
                "\uF703" => "→",
                "\u0008" => "⌫",
                "\r" => "↩",
                _ => entry.Key.ToUpperInvariant()
            });
        return text.ToString();
    }
}
