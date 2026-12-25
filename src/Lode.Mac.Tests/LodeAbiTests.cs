public class LodeAbiTests
{
    // The size of each struct as a 64 bit C compiler lays out its twin in native/include/lode.h.
    // One that moves here has changed on this side only: change the header with it, and raise
    // LODE_VERSION and LodeUi.ExpectedVersion together.
    [Test]
    public async Task TheStructsAreTheSizeTheHeaderMakesThem()
    {
        await Assert.That(Marshal.SizeOf<LodeString>()).IsEqualTo(8);
        await Assert.That(Marshal.SizeOf<LodeItem>()).IsEqualTo(44);
        await Assert.That(Marshal.SizeOf<LodeScroller>()).IsEqualTo(32);
        await Assert.That(Marshal.SizeOf<LodeTip>()).IsEqualTo(24);
        await Assert.That(Marshal.SizeOf<LodeField>()).IsEqualTo(44);
        await Assert.That(Marshal.SizeOf<LodeScreen>()).IsEqualTo(112);
        await Assert.That(Marshal.SizeOf<LodeEvent>()).IsEqualTo(48);
        await Assert.That(Marshal.SizeOf<LodePlacement>()).IsEqualTo(20);
        await Assert.That(Marshal.SizeOf<LodeInput>()).IsEqualTo(40);
        await Assert.That(Marshal.SizeOf<LodeWindowState>()).IsEqualTo(40);
        await Assert.That(Marshal.SizeOf<LodeSpot>()).IsEqualTo(20);
        await Assert.That(Marshal.SizeOf<LodeMenuItem>()).IsEqualTo(32);
    }

    // The header's enums, which this side has as its own and hands over as numbers.
    [Test]
    public async Task TheEnumsHaveTheHeadersValues()
    {
        int[] values =
        [
            (int) ItemKind.FileIcon,
            (int) ItemKind.Thumbnail,
            (int) FontRole.Small,
            (int) ItemFlags.Dimmed,
            (int) InputKind.Quit,
            (int) InputKind.DragOver,
            (int) InputKind.DragEnded,
            (int) InputKind.Open,
            (int) InputKind.WheelAcross,
            (int) InputModifiers.Command,
            (int) DropKind.Move,
            MenuEntry.Minimize,
            MenuEntry.Redo
        ];

        await Assert.That(values).IsEquivalentTo([4, 6, 2, 8, 10, 13, 16, 17, 18, 8, 2, -7, -9]);
    }

    [Test]
    public async Task AMenuIsHandedOverWithItsStringsInOneBlob()
    {
        var payload = new MenuPayload(
        [
            new(0, "File"),
            new(7, "Open", 0, Key: "o", KeyModifiers: InputModifiers.Shift),
            MenuEntry.Line(0),
            new(8, "Café", 0, Disabled: true, Checked: true),
            new(0, "Window", ListsWindows: true)
        ]);

        await Assert.That(payload.Items.Length).IsEqualTo(5);
        await Assert.That(Text(payload, payload.Items[1].Title)).IsEqualTo("Open");
        await Assert.That(Text(payload, payload.Items[1].Key)).IsEqualTo("o");
        await Assert.That(payload.Items[1].Parent).IsEqualTo(0);
        await Assert.That(payload.Items[1].KeyModifiers).IsEqualTo(1);
        await Assert.That(payload.Items[2].Flags).IsEqualTo(1);
        // Lengths are in bytes: the é is two.
        await Assert.That(payload.Items[3].Title.Length).IsEqualTo(5);
        await Assert.That(Text(payload, payload.Items[3].Title)).IsEqualTo("Café");
        await Assert.That(payload.Items[3].Flags).IsEqualTo(6);
        await Assert.That(payload.Items[4].Flags).IsEqualTo(8);
    }

    static string Text(MenuPayload payload, LodeString text) =>
        System.Text.Encoding.UTF8.GetString(payload.Strings, text.Offset, text.Length);

    [Test]
    public async Task TextIsCutShortAtItsEndOrItsMiddle()
    {
        var measure = new FakeHead();

        await Assert.That(SvgWriter.Fitted("short", 100, FontRole.Body, false, measure)).IsEqualTo("short");
        await Assert.That(SvgWriter.Fitted("a long file name.txt", 70, FontRole.Body, false, measure)).IsEqualTo("a long fi…");
        await Assert.That(SvgWriter.Fitted("a long file name.txt", 70, FontRole.Body, true, measure)).IsEqualTo("a lon….txt");
    }
}
