/// <summary>
/// Lode's tray icon put on the taskbar rather than in the overflow, against a stand-in for the
/// entries Windows keeps for each tray icon, in a throwaway key, never the machine's.
/// </summary>
public class TrayPinningTests
{
    // Each entry of Lode's own is promoted, where it hasn't been yet: one the user has put back
    // in the overflow stays there. Another program's is left alone. Windows names some by a
    // known folder's id in place of the folder, which is the same program.
    [Test]
    public async Task PromotesOnlyLodesOwnEntries()
    {
        using var scratch = new RegistryScratch();
        var icons = $@"{scratch.Root}\NotifyIconSettings";
        var lode = @"C:\Tools\lode.exe";
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Entry(icons, "unset", lode);
        Entry(icons, "upperCase", lode.ToUpperInvariant());
        Entry(icons, "keptInOverflow", lode, promoted: 0);
        Entry(icons, "other", @"C:\Tools\other.exe");
        Entry(icons, "byKnownFolder", @"{F38BF404-1D43-42F2-9305-67DE0B28FC23}\explorer.exe");

        var foundLode = TrayPinning.TryPin(lode, icons);
        var foundExplorer = TrayPinning.TryPin(explorer, icons);

        await Assert.That(foundLode).IsTrue();
        await Assert.That(foundExplorer).IsTrue();
        await Assert.That(Promoted(icons)).IsEquivalentTo(
            new Dictionary<string, int?>
            {
                ["byKnownFolder"] = 1,
                ["keptInOverflow"] = 0,
                ["other"] = null,
                ["unset"] = 1,
                ["upperCase"] = 1
            });
    }

    // Not yet written by Windows, as just after the icon first shows, there is nothing to promote,
    // and it says so, to look again. Nor for an id that names no known folder, nor a path in a
    // known folder of another program.
    [Test]
    public async Task FindsNothingBeforeWindowsWritesTheEntry()
    {
        using var scratch = new RegistryScratch();
        var icons = $@"{scratch.Root}\NotifyIconSettings";
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        var noKey = TrayPinning.TryPin(@"C:\Tools\lode.exe", icons);
        Entry(icons, "unknownFolder", @"{00000000-0000-0000-0000-000000000000}\lode.exe");
        Entry(icons, "notAnId", @"{nonsense}\lode.exe");
        Entry(icons, "otherProgram", @"{F38BF404-1D43-42F2-9305-67DE0B28FC23}\notepad.exe");
        var unmatched = TrayPinning.TryPin(@"C:\Tools\lode.exe", icons);
        var elsewhere = TrayPinning.TryPin(Path.Combine(windows, "explorer.exe"), icons);

        await Assert.That(noKey).IsFalse();
        await Assert.That(unmatched).IsFalse();
        await Assert.That(elsewhere).IsFalse();
        await Assert.That(Promoted(icons).Values.All(_ => _ == null)).IsTrue();
    }

    static void Entry(string icons, string name, string executable, int? promoted = null)
    {
        using var key = Registry.CurrentUser.CreateSubKey($@"{icons}\{name}");
        key.SetValue("ExecutablePath", executable);
        if (promoted is { } value)
        {
            key.SetValue("IsPromoted", value, RegistryValueKind.DWord);
        }
    }

    static Dictionary<string, int?> Promoted(string icons)
    {
        using var key = Registry.CurrentUser.OpenSubKey(icons)!;
        return key.GetSubKeyNames()
            .ToDictionary(
                _ => _,
                _ =>
                {
                    using var icon = key.OpenSubKey(_)!;
                    return (int?) icon.GetValue("IsPromoted");
                });
    }
}
