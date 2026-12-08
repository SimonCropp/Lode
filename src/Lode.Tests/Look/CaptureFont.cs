/// <summary>
/// The family the tests draw code in: the Cascadia Mono in Windows' Fonts folder, under a name of
/// its own. Windows Terminal has another, of a later version, shared with every app under the same
/// name, and which of the two the name gives varies, on one machine, from a day to the next. They
/// draw a few letters differently, so captures approved with one failed with the other.
/// </summary>
static partial class CaptureFont
{
    // Each as long as the name it is put in place of, so the font is otherwise as it was.
    const string familyName = "Lode Captures";
    const string postScriptName = "LodeCaptures";

    // The family is drawn from these for as long as the tests run.
    static PrivateFontCollection fonts = new();

    /// <summary>
    /// Null where Windows has no Cascadia Mono. Renamed as it is read, in memory, rather than kept
    /// beside the tests, as Windows' fonts aren't to be passed on.
    /// </summary>
    public static FontFamily? Load()
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "CascadiaMono.ttf");
        if (!File.Exists(path))
        {
            return null;
        }

        var data = File.ReadAllBytes(path);
        Rename(data, "Cascadia Mono", familyName);
        Rename(data, "CascadiaMono", postScriptName);

        // For GDI+, which makes the Font, and reads it from this memory from then on, and for GDI,
        // which draws with it, by its name, and takes a copy.
        var memory = Marshal.AllocCoTaskMem(data.Length);
        Marshal.Copy(data, 0, memory, data.Length);
        fonts.AddMemoryFont(memory, data.Length);
        AddFontMemResourceEx(memory, data.Length, IntPtr.Zero, out _);
        return fonts.Families.FirstOrDefault(_ => _.Name == familyName);
    }

    // A font's names are big-endian UTF-16.
    static void Rename(Span<byte> data, string from, string to)
    {
        var old = Encoding.BigEndianUnicode.GetBytes(from);
        var name = Encoding.BigEndianUnicode.GetBytes(to);
        while (data.IndexOf(old) is var at and >= 0)
        {
            name.CopyTo(data[at..]);
            data = data[(at + name.Length)..];
        }
    }

    [LibraryImport("gdi32.dll")]
    private static partial IntPtr AddFontMemResourceEx(IntPtr data, int size, IntPtr reserved, out int count);
}
