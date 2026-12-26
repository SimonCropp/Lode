/// <summary>
/// The text editor: found among the apps installed, chosen in Settings, and what Open in Editor
/// and Find Results open a file in, at a line where the editor can be told one.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class EditorTests
{
    const string code = "/Applications/Visual Studio Code.app";
    const string zed = "/Applications/Zed.app";
    const string codeTool = $"{code}/Contents/Resources/app/bin/code";
    const string zedTool = $"{zed}/Contents/MacOS/cli";

    // A Mac with the apps, and the tools of them, at these paths.
    static MacEditors Installed(params string[] paths) =>
        new(["/Applications", "/Users/me/Applications"], paths.Contains);

    static string Names(MacEditors editors) =>
        string.Join(", ", editors.Find().Select(_ => $"{_.Name} at {_.Path}"));

    [Test]
    public async Task EditorsAreFoundByTheirBundlesInTheOrderLodeListsThem()
    {
        var editors = Installed(zed, "/Users/me/Applications/Visual Studio Code.app", "/Applications/Pages.app");

        await Assert.That(Names(editors)).IsEqualTo("Visual Studio Code at /Users/me/Applications/Visual Studio Code.app, Zed at /Applications/Zed.app");
    }

    [Test]
    public async Task WithNoneInstalledNoneIsFound()
    {
        var editors = Installed();

        await Assert.That(editors.Find()).IsEmpty();
        await Assert.That(editors.Chosen(new())).IsNull();
    }

    [Test]
    public async Task TheOneChosenIsUsedWhileItIsThereAndTheFirstFoundOtherwise()
    {
        var editors = Installed(code, zed, "/Applications/Nova.app");

        await Assert.That(editors.Chosen(new())!.Name).IsEqualTo("Visual Studio Code");
        await Assert.That(editors.Chosen(new()
        {
            TextEditor = zed
        })!.Name).IsEqualTo("Zed");

        // Any app at all, by its bundle's name.
        await Assert.That(editors.Chosen(new()
        {
            TextEditor = "/Applications/Nova.app"
        })!.Name).IsEqualTo("Nova");

        // One since removed.
        await Assert.That(editors.Chosen(new()
        {
            TextEditor = "/Applications/Gone.app"
        })!.Name).IsEqualTo("Visual Studio Code");
    }

    [Test]
    [Arguments("/Applications/Visual Studio Code.app", "Contents/Resources/app/bin/code", "-g /src/app.cs:3:7")]
    [Arguments("/Applications/Visual Studio Code - Insiders.app", "Contents/Resources/app/bin/code", "-g /src/app.cs:3:7")]
    [Arguments("/Applications/VSCodium.app", "Contents/Resources/app/bin/codium", "-g /src/app.cs:3:7")]
    [Arguments("/Applications/Cursor.app", "Contents/Resources/app/bin/cursor", "-g /src/app.cs:3:7")]
    [Arguments("/Applications/Windsurf.app", "Contents/Resources/app/bin/windsurf", "-g /src/app.cs:3:7")]
    [Arguments("/Applications/Zed.app", "Contents/MacOS/cli", "/src/app.cs:3:7")]
    [Arguments("/Applications/Sublime Text.app", "Contents/SharedSupport/bin/subl", "/src/app.cs:3:7")]
    [Arguments("/Applications/BBEdit.app", "Contents/Helpers/bbedit_tool", "+3 /src/app.cs")]
    [Arguments("/Applications/TextMate.app", "Contents/MacOS/mate", "-l 3 /src/app.cs")]
    public async Task AnEditorIsToldTheLineThroughTheToolInItsBundle(string app, string tool, string arguments)
    {
        var editors = Installed(app, $"{app}/{tool}");

        var (program, told) = editors.AtLine(app, "/src/app.cs", 3, 7)!.Value;

        await Assert.That(program).IsEqualTo($"{app}/{tool}");
        await Assert.That(string.Join(' ', told)).IsEqualTo(arguments);
    }

    [Test]
    public async Task AToolIsLookedForWhereverABundleMayHaveIt()
    {
        const string mate = "/Applications/TextMate.app";
        var editors = Installed(mate, $"{mate}/Contents/Resources/mate");

        var (program, _) = editors.AtLine(mate, "/src/app.cs", 3, 7)!.Value;

        await Assert.That(program).IsEqualTo($"{mate}/Contents/Resources/mate");
    }

    [Test]
    public async Task XcodeIsToldThroughTheToolMacOSHasForIt()
    {
        const string xcode = "/Applications/Xcode.app";
        var editors = Installed(xcode, "/usr/bin/xed");

        var (program, told) = editors.AtLine(xcode, "/src/app.cs", 3, 7)!.Value;

        await Assert.That(program).IsEqualTo("/usr/bin/xed");
        await Assert.That(string.Join(' ', told)).IsEqualTo("-l 3 /src/app.cs");
    }

    [Test]
    public async Task AnEditorLodeDoesntKnowOrOneWithoutItsToolIsToldNoLine()
    {
        var editors = Installed(zed, "/Applications/Nova.app");

        await Assert.That(editors.AtLine("/Applications/Nova.app", "/src/app.cs", 3, 7)).IsNull();
        await Assert.That(editors.AtLine(zed, "/src/app.cs", 3, 7)).IsNull();
    }

    [Test]
    public async Task ATextFilesMenuOffersTheEditorAndOpensItThere()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = Installed(zed);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.OpenInEditor);

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open | Open With | Other… | Open in Zed | - | Reveal in Finder | Open in Terminal | Copy Path | - | Compress “notes.txt” | - | Rename… | Move to Trash | - | Command Palette…",
            "open with Zed.app: notes.txt"
        ]);
    }

    [Test]
    public async Task EveryTextFilePickedIsOpenedInIt()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = Installed(zed);
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.OpenInEditor);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open with Zed.app: build.sh, notes.txt"]);
    }

    // A picture is no text, nor is a folder: the editor is offered for neither, nor for either
    // picked with a text file.
    [Test]
    public async Task WhatIsNoTextIsNotOfferedTheEditor()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = Installed(zed);

        window.RightClick("photo 2.png");
        window.RightClick("docs");
        window.Click("notes.txt");
        window.Click("photo 2.png", modifiers: InputModifiers.Command);
        window.RightClick("notes.txt");
        window.Run(Browser.Command.OpenInEditor);

        await Assert.That(window.Head.Log.Count).IsEqualTo(3);
        await Assert.That(window.Head.Log).DoesNotContain(static _ => _.Contains("Open in Zed") || _.StartsWith("open"));
    }

    // With no editor the menu has nothing more than Open, which is what it would do.
    [Test]
    public async Task WithNoEditorTheMenuOffersNoneAndTheCommandOpensAsMacOSDoes()
    {
        using var window = TestWindow.Open();

        window.RightClick("notes.txt");
        window.Run(Browser.Command.OpenInEditor);

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open | Open With | Other… | - | Reveal in Finder | Open in Terminal | Copy Path | - | Compress “notes.txt” | - | Rename… | Move to Trash | - | Command Palette…",
            "open: notes.txt"
        ]);
    }

    [Test]
    public async Task TheEditorIsChosenInSettingsFromThoseInstalled()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = Installed(code, zed);
        window.Run(Browser.Command.Options);
        await Assert.That(window.Svg()).Contains("Visual Studio Code");
        window.Head.MenuAnswers.Enqueue(4301);

        window.Click("Text editor");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Visual Studio Code (ticked) | Zed | - | Other…"]);
        await Assert.That(window.Settings.TextEditor).IsEqualTo(zed);
        await Assert.That(window.Svg()).Contains(">Zed<");
    }

    [Test]
    public async Task OtherPicksAnyAppAtAllWhichIsThenListedWithTheRest()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = Installed(zed, "/Applications/Nova.app");
        window.Run(Browser.Command.Options);
        window.Head.MenuAnswers.Enqueue(4299);
        window.Head.Chosen.Enqueue("/Applications/Nova.app");

        window.Click("Text editor");
        window.Click("Text editor");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Zed (ticked) | - | Other…",
            "choose app: Pick the app to edit text files in.",
            "menu: Zed | Nova (ticked) | - | Other…"
        ]);
        await Assert.That(window.Settings.TextEditor).IsEqualTo("/Applications/Nova.app");
    }

    [Test]
    public async Task WithNoEditorSettingsSaysFilesOpenAsMacOSOpensThem()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Options);
        window.Head.MenuAnswers.Enqueue(0);

        window.Click("Text editor");

        await Assert.That(window.Svg()).Contains("As macOS opens each");
        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Other…"]);
        await Assert.That(window.Settings.TextEditor).IsNull();
    }

    static Task Found(TestWindow window)
    {
        window.Write("docs/one.txt", "first\nbeta alpha one\nAlpha two\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        return window.Searched();
    }

    [Test]
    public async Task AResultsLineOpensInTheEditorAtTheLineAndTheMatch()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Editors = Installed(code, codeTool);
        await Found(window);

        window.Click("Alpha two", clicks: 2);
        window.Click("beta alpha one");
        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "run code: -g one.txt:3:1",
            "run code: -g one.txt:2:6"
        ]);
    }

    [Test]
    public async Task AFilesOwnRowOpensItAtTheFirstLineThatMatched()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Editors = Installed(zed, zedTool);
        await Found(window);
        window.Head.MenuAnswers.Enqueue(1);

        window.Click(Path.Combine("docs", "one.txt"), clicks: 2);
        window.RightClick(Path.Combine("docs", "one.txt"));

        await Assert.That(window.Head.Log.Where(static _ => !_.StartsWith("menu:"))).IsEquivalentTo(
        [
            "run cli: one.txt:2:6",
            "run cli: one.txt:2:6"
        ]);
    }

    [Test]
    public async Task AnEditorThatCantBeToldALineIsHandedTheFile()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Editors = Installed("/Applications/Nova.app");
        window.Settings.TextEditor = "/Applications/Nova.app";
        await Found(window);

        window.Click("Alpha two", clicks: 2);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open with Nova.app: one.txt"]);
    }
}
