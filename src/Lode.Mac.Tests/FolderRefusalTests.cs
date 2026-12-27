/// <summary>
/// A folder macOS keeps from Lode, the Desktop say once it has asked and been told Don't Allow:
/// told from one that can't be read for another reason, and the rows and the sidebar saying how
/// to have Lode let in.
/// </summary>
public class FolderRefusalTests
{
    [Test]
    public async Task TheRowsSayHowToAllowIt()
    {
        using var window = TestWindow.Open(name: "Home");
        window.AddApp(made: true, running: true);
        var desktop = window.Folder("Desktop");
        window.Refused.Add(desktop);

        window.Browser.Navigate(desktop);

        await Assert.That(window.Tab.Problem).IsEqualTo(
            """
                macOS isn’t letting Lode read this folder.
                To allow it, open System Settings and go to
                Privacy & Security > Files and Folders.
                Under Lode, turn on Desktop Folder.
                Then choose Refresh (Cmd+R). If that isn’t enough,
                quit Lode and start it again.
                """.Replace("\r\n", "\n"));

        // Each line drawn on a line of its own.
        var drawn = window.Browser.Draw().Items.Where(_ => _.Flags == ItemFlags.Center).Select(_ => _.Text);
        await Assert.That(string.Join('\n', drawn)).IsEqualTo(window.Tab.Problem);
    }

    [Test]
    public async Task WithoutTheAppItIsWhatLodeWasStartedFromThatIsAllowed()
    {
        var home = Home();

        await Assert.That(FolderRefusal.HowToAllow(Path.Combine(home, "Downloads", "photos"), home, false)).IsEqualTo(
            """
                macOS isn’t letting Lode read this folder.
                To allow it, open System Settings and go to
                Privacy & Security > Files and Folders.
                Under the app Lode was started from, such as
                Terminal, turn on Downloads Folder.
                Then choose Refresh (Cmd+R). If that isn’t enough,
                quit Lode and that app, and start them again.
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AFolderWithNoSwitchOfItsOwnTakesTheWholeDisk()
    {
        var home = Home();
        var trash = Path.Combine(home, ".Trash");

        await Assert.That(FolderRefusal.HowToAllow(trash, home, true)).IsEqualTo(
            """
                macOS isn’t letting Lode read this folder.
                To allow it, open System Settings and go to
                Privacy & Security > Full Disk Access.
                Turn on Lode, adding it with + if it isn’t there.
                Then choose Refresh (Cmd+R). If that isn’t enough,
                quit Lode and start it again.
                """.Replace("\r\n", "\n"));
        await Assert.That(FolderRefusal.HowToAllow(trash, home, false)).Contains("Turn on the app Lode was started from, such as\nTerminal, adding it with +");
    }

    [Test]
    [Arguments("/Volumes/Photos", "turn on Removable Volumes or Network Volumes.")]
    [Arguments("/Volumes/Photos/2025", "turn on Removable Volumes or Network Volumes.")]
    // Come to through the volume macOS started from, which /Volumes has as a link to /.
    [Arguments("/Volumes/Macintosh HD/Users/alex/Documents/work", "turn on Documents Folder.")]
    [Arguments("/Users/alex/Documents", "turn on Documents Folder.")]
    [Arguments("/Users/alex/Documents old", "Full Disk Access.")]
    [Arguments("/Users/sam/Documents", "Full Disk Access.")]
    public async Task TheSwitchIsTheFoldersOwn(string folder, string expected) =>
        await Assert.That(FolderRefusal.HowToAllow(folder, "/Users/alex", true)).Contains(expected);

    [Test]
    public async Task OnlyWhatMacOSRefusesIsTakenForIt()
    {
        await Assert.That(FolderRefusal.Is(new UnauthorizedAccessException("", new IOException("Operation not permitted", 1)))).IsTrue();
        await Assert.That(FolderRefusal.Is(new UnauthorizedAccessException("", new IOException("Permission denied", 13)))).IsFalse();
        await Assert.That(FolderRefusal.Is(new UnauthorizedAccessException())).IsFalse();
        await Assert.That(FolderRefusal.Is(new DirectoryNotFoundException())).IsFalse();
    }

    // Its own permissions, which nothing in System Settings changes: said as .NET says it.
    [Test]
    public async Task AFolderItsPermissionsKeepIsNotTakenForOne()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var window = TestWindow.Open(name: "Home");
        var kept = window.Folder("kept");
        File.SetUnixFileMode(kept, UnixFileMode.None);
        try
        {
            window.Browser.Navigate(kept);

            await Assert.That(window.Tab.Problem).IsEqualTo($"Access to the path '{kept}' is denied.");
        }
        finally
        {
            File.SetUnixFileMode(kept, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Test]
    public async Task TheSidebarSaysSoUnderTheFolderAndLeadsToIt()
    {
        using var window = TestWindow.Open(name: "Home");
        var docs = Path.Combine(window.Root, "docs");
        window.Refused.Add(docs);

        Toggle(window);

        await Assert.That(window.Tree()).IsEqualTo(
            """
                  Favourites
                > [chevron.forward]  [house]  Home
                  [chevron.down]  [doc]  docs
                    [lock]  How to allow access
                  Locations
                  [chevron.forward]  [externaldrive]  repo
                """.Replace("\r\n", "\n"));
        var tips = window.Browser.Draw().Tips.Select(_ => _.Text);
        await Assert.That(tips).Contains(FolderRefusal.HowToAllow(docs, window.Root, false));

        window.Click("How to allow access");

        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Tab.Problem).StartsWith("macOS isn’t letting Lode");
        await Assert.That(window.Tree()).Contains("> [chevron.down]  [doc]  docs\n    [lock]  How to allow access\n");
    }

    [Test]
    public async Task OpenedAgainInTheSidebarOnceAllowedItHasItsFolders()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Folder("docs/drafts");
        window.Refused.Add(Path.Combine(window.Root, "docs"));
        Toggle(window);
        Toggle(window);
        await Assert.That(window.Tree()).DoesNotContain("[lock]");

        window.Refused.Clear();
        Toggle(window);

        await Assert.That(window.Tree()).Contains("  [chevron.down]  [doc]  docs\n    [chevron.forward]  [folder]  drafts\n");
    }

    [Test]
    public async Task RefreshOnceAllowedShowsTheRowsAndTheSidebarsFolders()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Folder("docs/drafts");
        var docs = Path.Combine(window.Root, "docs");
        window.Refused.Add(docs);
        Toggle(window);
        window.Browser.Navigate(docs);
        await Assert.That(window.Names).IsEqualTo("");

        window.Refused.Clear();
        window.Run(Browser.Command.Refresh);

        await Assert.That(window.Tab.Problem).IsNull();
        await Assert.That(window.Names).IsEqualTo("drafts, guide.md");
        await Assert.That(window.Tree()).Contains("> [chevron.down]  [doc]  docs\n    [chevron.forward]  [folder]  drafts\n");
    }

    [Test]
    public async Task HowToAllowItOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home");
        window.AddApp(made: true, running: true);
        var desktop = window.Folder("Desktop");
        window.Refused.Add(desktop);
        window.Settings.PinnedFolders.Add(desktop);
        var pinned = window.Find("Desktop", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: 14, Y: pinned.Y));
        window.Browser.Navigate(desktop);

        await Verify(window.Svg(), "svg");
    }

    static string Home() =>
        Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "Users", "alex");

    // The arrow beside docs in the sidebar, whichever way it points.
    static void Toggle(TestWindow window)
    {
        var docs = window.Find("docs", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: 14, Y: docs.Y));
    }
}
