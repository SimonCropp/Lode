/// <summary>
/// The window as it looks on a Mac, which is what the readme shows: laid out by the model with
/// text as wide as AppKit measures it, and drawn by the renderer into a bitmap, with no window
/// opened. The other tests' drawings say where each thing goes, and are the same on every system.
/// These are the system's own fonts, symbols and icons, so they are the same only from one run
/// to the next on one version of macOS, and are opted into: see <see cref="ScreenshotAttribute"/>.
/// </summary>
// One at a time. The renderer keeps the symbols it has drawn, for a window that draws on one
// thread, and two pictures drawn at once would both be writing to that.
[NotInParallel(nameof(ScreenshotTests))]
public class ScreenshotTests
{
    // Wide enough for what git says of a repository to be read whole, and no taller than the
    // rows need, so the picture is of the window rather than of the space under them.
    const int width = 1000;
    const int height = 520;

    [Test]
    [Screenshot]
    public async Task Folder()
    {
        using var window = Open();
        window.Click("notes.txt");

        await VerifyFile(Capture(window));
    }

    [Test]
    [Screenshot]
    public async Task RepositoryInDark()
    {
        using var window = Open();
        window.Settings.Theme = Theme.Dark;
        window.Click("repo", clicks: 2);
        window.Click("readme.md");

        await VerifyFile(Capture(window));
    }

    // The folder is named, where another test's is called after the test: its tab is in the
    // picture, reading what a home folder would.
    static TestWindow Open([CallerMemberName] string member = "")
    {
        LodeUi.Resolve();
        var window = TestWindow.Open(new NativeHead(), "alex", member: member);
        window.Browser.Size = new(width, height);
        return window;
    }

    // Written beside the folder shown rather than in it, and gone with it when the test is done.
    static string Capture(TestWindow window)
    {
        var payload = new ScreenPayload();
        payload.Build(window.Browser.Draw());
        var path = Path.Combine(Path.GetDirectoryName(window.Root)!, "window.png");
        if (payload.Capture(width, height, path) == 0)
        {
            throw new InvalidOperationException($"The renderer drew nothing to {path}.");
        }

        return path;
    }
}

/// <summary>
/// A test that draws with liblode_ui, which is there only on a Mac that has built it, and whose
/// picture is of the fonts and icons of the macOS it ran on. Skipped unless asked for, as the
/// mac job of the Build workflow does, on the runner image the verified pictures were made on:
/// anywhere else they would fail for a renderer that isn't there, or for an icon Apple has since
/// redrawn. Asked for where there is no renderer, they fail rather than being passed over.
/// </summary>
public sealed class ScreenshotAttribute() :
    SkipAttribute($"Set {Variable}=true, on a Mac with the renderer built, to draw the window.")
{
    public const string Variable = "LODE_SCREENSHOTS";

    public override Task<bool> ShouldSkip(TestRegisteredContext context) =>
        Task.FromResult(Environment.GetEnvironmentVariable(Variable) != "true");
}
