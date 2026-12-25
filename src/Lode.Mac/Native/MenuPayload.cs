/// <summary>
/// A menu as lode.h's structs: its items, and the UTF-8 blob their titles and keys are in.
/// </summary>
sealed class MenuPayload
{
    public LodeMenuItem[] Items { get; }

    public byte[] Strings { get; }

    public MenuPayload(IReadOnlyList<MenuEntry> entries)
    {
        var strings = new List<byte>();
        Items = new LodeMenuItem[entries.Count];
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            Items[index] = new()
            {
                Id = entry.Id,
                Parent = entry.Parent,
                Flags = (entry.Separator ? 1 : 0) | (entry.Disabled ? 2 : 0) | (entry.Checked ? 4 : 0) | (entry.ListsWindows ? 8 : 0),
                Title = Add(strings, entry.Title),
                Key = Add(strings, entry.Key),
                KeyModifiers = (int) entry.KeyModifiers
            };
        }

        // Never empty, so there is always something to pin.
        Strings = strings.Count == 0 ? [0] : strings.ToArray();
    }

    static LodeString Add(List<byte> strings, string text)
    {
        if (text.Length == 0)
        {
            return default;
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        var added = new LodeString
        {
            Offset = strings.Count,
            Length = bytes.Length
        };
        strings.AddRange(bytes);
        return added;
    }
}
