/// <summary>
/// The shell's menus as Lode builds them for the places it shows them, a folder's empty area,
/// This PC and a Quick access entry, looked at as they would be shown rather than shown, by
/// standing in for showing them; and what is done for what the shell doesn't know. Nothing here
/// changes the machine's Quick access. The text checks assume English Windows; elsewhere they
/// pass without proving anything.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public partial class ShellContextMenuShowingTests
{
    // A folder's empty area has Lode's own entries first, then a separator, then the shell's.
    // Chosen, Lode's runs, once the menu is gone.
    [Test]
    public async Task AFoldersMenuHasLodesEntriesFirst()
    {
        using var fixture = Fixture.Create();
        var ran = new List<string>();
        IReadOnlyList<ShellContextMenu.CustomCommand> custom =
        [
            new("Open in Terminal", () => ran.Add("Open in Terminal")),
            new("Copy path", () => ran.Add("Copy path"))
        ];
        using var menu = new ShellContextMenu();
        List<string>? shown = null;
        menu.Track = (popup, _) =>
        {
            shown = Entries(popup);
            return 0;
        };

        var showed = menu.ShowForFolder(IntPtr.Zero, fixture.At("Docs"), Point.Empty, custom, _ => false);

        await Assert.That(showed).IsTrue();
        await Assert.That(shown!.Take(3)).IsEquivalentTo(["Open in Terminal", "Copy path", "----"], CollectionOrdering.Matching);
        await Assert.That(shown!.Count).IsGreaterThan(3);
        await Assert.That(ran).IsEmpty();

        menu.Track = (_, _) => 2;
        menu.ShowForFolder(IntPtr.Zero, fixture.At("Docs"), Point.Empty, custom, _ => false);

        await Assert.That(ran).IsEquivalentTo(["Copy path"]);
    }

    // The shell fills in New as it opens, on the message the window showing the menu is sent,
    // which Lode passes on to it.
    [Test]
    public async Task ASubmenuIsFilledInAsItOpens()
    {
        using var fixture = Fixture.Create();
        using var menu = new ShellContextMenu();
        var grew = false;
        menu.Track = (popup, _) =>
        {
            for (var position = 0; position < GetMenuItemCount(popup); position++)
            {
                var submenu = GetSubMenu(popup, position);
                if (submenu == IntPtr.Zero)
                {
                    continue;
                }

                var before = GetMenuItemCount(submenu);
                SendMessage(menu.Handle, initMenuPopup, submenu, position);
                if (GetMenuItemCount(submenu) > before)
                {
                    grew = true;
                }
            }

            return 0;
        };

        menu.ShowForFolder(IntPtr.Zero, fixture.At("Docs"), Point.Empty, [], _ => false);

        await Assert.That(grew).IsTrue();
    }

    // This PC's menu is the shell's own, with Lode's entries after the first, less Delete and
    // Rename, which Lode leaves off This PC.
    [Test]
    public async Task ThisPCsMenuLeavesOffDeleteAndRename()
    {
        using var menu = new ShellContextMenu();
        List<string>? shown = null;
        menu.Track = (popup, _) =>
        {
            shown = Entries(popup);
            return 0;
        };

        var showed = menu.ShowForThisPC(IntPtr.Zero, Point.Empty, [new("Lode's own", () => { })], _ => false);

        await Assert.That(showed).IsTrue();
        await Assert.That(shown!.IndexOf("Lode's own")).IsEqualTo(1);
        await Assert.That(shown!).DoesNotContain("Delete");
        await Assert.That(shown!).DoesNotContain("Rename");
    }

    // A folder Quick access has pinned gets its Quick access entry's menu, which offers Unpin,
    // as Explorer's Home does. One it doesn't list gets the folder's own menu. Nothing is chosen
    // from either, so nothing is pinned or unpinned. Where nothing is pinned, the pinned half
    // passes without proving anything.
    [Test]
    public async Task AQuickAccessEntryGetsItsQuickAccessMenu()
    {
        using var fixture = Fixture.Create();
        using var menu = new ShellContextMenu();
        List<string>? shown = null;
        menu.Track = (popup, _) =>
        {
            shown = Entries(popup);
            return 0;
        };

        var showedUnlisted = menu.ShowForQuickAccessItem(IntPtr.Zero, fixture.At("Docs"), Point.Empty, [], _ => false);
        await Assert.That(showedUnlisted).IsTrue();
        await Assert.That(shown!).DoesNotContain("Unpin from Quick access");

        if (Places.QuickAccessFolders().Pinned.FirstOrDefault(Directory.Exists) is not { } pinned)
        {
            return;
        }

        shown = null;
        var showedPinned = menu.ShowForQuickAccessItem(IntPtr.Zero, pinned, Point.Empty, [], _ => false);
        await Assert.That(showedPinned).IsTrue();
        await Assert.That(shown!).Contains("Unpin from Quick access");
    }

    // Moving folders to the end of Pinned leaves alone one Quick access hasn't pinned, and one
    // the shell can't name, and reads Quick access again once it is done.
    [Test]
    public async Task MovingLeavesAloneWhatItCantMove()
    {
        using var fixture = Fixture.Create();
        var before = Places.QuickAccessFolders().Pinned;
        var reread = 0;
        void Reread() => reread++;
        ShellContextMenu.QuickAccessChanged += Reread;
        try
        {
            var moved = ShellContextMenu.MoveToEnd(IntPtr.Zero, [fixture.At("Docs"), fixture.At("Missing")]);
            await Pump.Until(() => moved.IsCompleted);
        }
        finally
        {
            ShellContextMenu.QuickAccessChanged -= Reread;
        }

        await Assert.That(reread).IsEqualTo(1);
        await Assert.That(Places.QuickAccessFolders().Pinned).IsEquivalentTo(before, CollectionOrdering.Matching);
    }

    // A verb run to be waited on, as on a thread of Lode's own, starts in the item's folder too.
    [Test]
    public async Task AVerbWaitedOnStartsInTheItemsFolder()
    {
        using var fixture = Fixture.Create();
        var script = fixture.At("Docs", "where.cmd");
        var written = fixture.At("where.txt");
        await File.WriteAllTextAsync(script, $"@echo %CD%> \"{written}\"");

        ShellContextMenu.InvokeVerbAndWait(IntPtr.Zero, [script], "open");
        string? content = null;
        await Pump.Until(() => (content = TryRead(written)) is { Length: > 0 });

        await Assert.That(content!.Trim()).IsEqualTo(fixture.At("Docs"));
    }

    // What the shell doesn't know, gone since it was listed say, gets no menu, nor properties,
    // nor verbs, rather than failing.
    [Test]
    public async Task NothingIsAskedOfTheShellForWhatItDoesntKnow()
    {
        using var fixture = Fixture.Create();
        var missing = fixture.At("Missing");
        using var menu = new ShellContextMenu();
        var tracked = false;
        menu.Track = (_, _) =>
        {
            tracked = true;
            return 0;
        };

        var showed = menu.ShowForFolder(IntPtr.Zero, missing, Point.Empty, [], _ => false);
        ShellContextMenu.ShowProperties(IntPtr.Zero, [missing, fixture.At("Gone")]);
        ShellContextMenu.ShowProperties(IntPtr.Zero, [missing, fixture.At("Docs", "Gone")]);
        ShellContextMenu.InvokeFolderVerb(IntPtr.Zero, missing, "properties");
        ShellContextMenu.InvokeVerbAndWait(IntPtr.Zero, [missing], "open");

        await Assert.That(showed).IsFalse();
        await Assert.That(tracked).IsFalse();
        await Assert.That(Directory.Exists(missing)).IsFalse();
    }

    static string? TryRead(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    // Each entry's text, without its access key, a separator as ----.
    static List<string> Entries(IntPtr menu)
    {
        var entries = new List<string>();
        for (var position = 0; position < GetMenuItemCount(menu); position++)
        {
            var name = new char[256];
            var length = GetMenuString(menu, (uint) position, name, name.Length, byPosition);
            var text = new string(name, 0, length).Replace("&", "");
            if (text.Length == 0 &&
                GetSubMenu(menu, position) == IntPtr.Zero)
            {
                text = "----";
            }

            entries.Add(text);
        }

        return entries;
    }

    const uint byPosition = 0x400;
    const int initMenuPopup = 0x117;

    [LibraryImport("user32.dll")]
    private static partial int GetMenuItemCount(IntPtr menu);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetSubMenu(IntPtr menu, int position);

    [LibraryImport("user32.dll", EntryPoint = "GetMenuStringW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetMenuString(IntPtr menu, uint item, [Out] char[] text, int max, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
