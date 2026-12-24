/// <summary>
/// The window's colours, as 0xAARRGGBB, for each appearance. Near what Finder's own window uses,
/// so Lode beside it reads as the same system's, with Lode's colours for what git says of a file.
/// </summary>
sealed record Palette(
    uint Background,
    uint Chrome,
    uint Edge,
    uint Text,
    uint Dim,
    uint Accent,
    uint Selection,
    uint SelectedText,
    uint Current,
    uint Hover,
    uint Added,
    uint Modified,
    uint Deleted,
    uint Conflicted)
{
    public static Palette Light { get; } = new(
        Background: 0xFFFFFFFF,
        Chrome: 0xFFF3F3F3,
        Edge: 0xFFDCDCDC,
        Text: 0xFF1D1D1F,
        Dim: 0xFF6E6E73,
        Accent: 0xFF0A64D8,
        Selection: 0xFF0A64D8,
        SelectedText: 0xFFFFFFFF,
        Current: 0x1F000000,
        Hover: 0x0F000000,
        Added: 0xFF1A7F37,
        Modified: 0xFF9A6700,
        Deleted: 0xFFCF222E,
        Conflicted: 0xFF8250DF);

    public static Palette Dark { get; } = new(
        Background: 0xFF1E1E1E,
        Chrome: 0xFF2A2A2C,
        Edge: 0xFF3A3A3C,
        Text: 0xFFE6E6E6,
        Dim: 0xFF98989D,
        Accent: 0xFF4C9AFF,
        Selection: 0xFF0B5CC4,
        SelectedText: 0xFFFFFFFF,
        Current: 0x29FFFFFF,
        Hover: 0x14FFFFFF,
        Added: 0xFF3FB950,
        Modified: 0xFFD29922,
        Deleted: 0xFFF85149,
        Conflicted: 0xFFA371F7);

    /// <summary>
    /// The colour of the name of a file git says has changed, which the Git column says in words.
    /// </summary>
    public uint Of(GitChange change) =>
        change switch
        {
            GitChange.Added or GitChange.Untracked => Added,
            GitChange.Deleted => Deleted,
            GitChange.Conflicted => Conflicted,
            _ => Modified
        };
}
