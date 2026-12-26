/// <summary>
/// Open With, in a row's menu: the apps that can open the file, and any app at all.
/// </summary>
public class OpenWithTests
{
    [Test]
    public async Task AFilesMenuListsTheAppsThatOpenItWithTheDefaultFirst()
    {
        using var window = TestWindow.Open();
        window.Head.Apps = ["/Applications/TextEdit.app", "/Applications/Xcode.app", "/System/Applications/Preview.app"];
        window.Head.MenuAnswers.Enqueue(4101);

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open | Open With | TextEdit (default) | Xcode | Preview | - | Other… | - | Reveal in Finder | Open in Terminal | Copy Path | - | Compress “notes.txt” | - | Rename… | Move to Trash | - | Command Palette…",
            "open with Xcode.app: notes.txt"
        ]);
    }

    [Test]
    public async Task EveryFilePickedIsOpenedInTheAppChosen()
    {
        using var window = TestWindow.Open();
        window.Head.Apps = ["/Applications/TextEdit.app"];
        window.Head.MenuAnswers.Enqueue(4100);
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("open with TextEdit.app: build.sh, notes.txt");
    }

    [Test]
    public async Task OtherAsksForAnAppAndOpensTheFileInIt()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue(4099);
        window.Head.Chosen.Enqueue("/Applications/Hex Fiend.app");

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log.Skip(1)).IsEquivalentTo(
        [
            "choose app: Pick the app to open “notes.txt” with.",
            "open with Hex Fiend.app: notes.txt"
        ]);
    }

    [Test]
    public async Task OtherWithNoAppPickedOpensNothing()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue(4099);

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("choose app: Pick the app to open “notes.txt” with.");
    }

    // A folder is gone into, not opened with anything.
    [Test]
    public async Task AFoldersMenuHasNoOpenWith()
    {
        using var window = TestWindow.Open();
        window.Head.Apps = ["/Applications/TextEdit.app"];

        window.RightClick("docs");

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Open | Open in New Tab | - | Reveal in Finder");
    }

    // No more than a menu can show at a glance, of the dozens that can open an image.
    [Test]
    public async Task NoMoreThanTwelveAppsAreListed()
    {
        using var window = TestWindow.Open();
        window.Head.Apps = Enumerable.Range(1, 20)
            .Select(_ => $"/Applications/App {_}.app")
            .ToList();

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[0]).Contains("| App 12 | - | Other… |");
    }

    [Test]
    public async Task AnAppIsCalledWhatItsBundleIsWithoutTheExtension()
    {
        await Assert.That(Browser.AppName("/Applications/Visual Studio Code.app")).IsEqualTo("Visual Studio Code");
        await Assert.That(Browser.AppName("/Applications/Utilities/Terminal.app/")).IsEqualTo("Terminal");
        await Assert.That(Browser.AppName("/usr/local/bin/tool")).IsEqualTo("tool");
    }
}
