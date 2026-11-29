/// <summary>
/// The family the tests draw code in is the one drawn with, rather than one put in its place.
/// </summary>
public class CaptureFontTests
{
    // GDI, which draws the text, takes the font by its name, and has another drawn where it has
    // none of that name.
    [Test]
    public async Task DrawnWith()
    {
        using var font = ExplorerStyle.CodeFont(Control.DefaultFont);
        if (ExplorerStyle.CodeFamily is not { } family)
        {
            // Windows has no Cascadia Mono, so nothing was pinned.
            await Assert.That(font.Name).IsNotEqualTo("Lode Captures");
            return;
        }

        await Assert.That(font.Name).IsEqualTo(family.Name);
        await Assert.That(Face(font)).IsEqualTo(family.Name);
    }

    // The name of the font GDI draws with, given the font.
    static string Face(Font font)
    {
        using var graphics = Graphics.FromHwnd(IntPtr.Zero);
        var context = graphics.GetHdc();
        var handle = font.ToHfont();
        var before = SelectObject(context, handle);
        try
        {
            var name = new char[64];
            var length = GetTextFace(context, name.Length, name);
            return new string(name, 0, Math.Max(0, length - 1));
        }
        finally
        {
            SelectObject(context, before);
            DeleteObject(handle);
            graphics.ReleaseHdc(context);
        }
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr SelectObject(IntPtr context, IntPtr item);

    [DllImport("gdi32.dll")]
    static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll", EntryPoint = "GetTextFaceW", CharSet = CharSet.Unicode)]
    static extern int GetTextFace(IntPtr context, int count, [Out] char[] name);
}
