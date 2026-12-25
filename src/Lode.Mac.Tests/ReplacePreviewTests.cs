/// <summary>
/// Preview Replace, from Find Results: a file found as it is against the file as Replace would
/// leave it, in the diff view, before anything is replaced.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ReplacePreviewTests
{
    static string One => Path.Combine("docs", "one.txt");

    // What a search for alpha found in two files, with omega to put in its place, and the
    // keyboard on the first file's row.
    static async Task<string> Found(TestWindow window)
    {
        var one = window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\ngamma\n");
        window.Write("docs/two.txt", "alpha three\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        await window.Searched();
        window.Click("What each match becomes");
        window.Type("omega");
        window.Click(One);
        return one;
    }

    [Test]
    public async Task SpaceOnAFileShowsItAsReplaceWouldLeaveIt()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = await Found(window);

        window.Key(KeyCodes.Space);

        await Assert.That(window.Diff()).IsEqualTo(
            """
                  M  one.txt · as Replace would leave it  +2  −2  [ellipsis.circle]  [xmark]
                  @@ -1,4 +1,4 @@
                  1  -  alpha one
                  1  +  omega one
                  2  2  beta
                  3  -  Alpha two
                  3  +  omega two
                  4  4  gamma
                """.Replace("\r\n", "\n"));

        // Nothing is replaced by looking.
        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("alpha one\nbeta\nAlpha two\ngamma\n");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task EscapeGoesBackToTheResults()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);
        await Assert.That(window.Browser.ShowingDiff).IsTrue();

        window.Key(KeyCodes.Escape);

        await Assert.That(window.Browser.ShowingDiff).IsFalse();
        await Assert.That(window.Results()).Contains("> docs/one.txt  2 matches");
    }

    [Test]
    public async Task TheCrossGoesBackToo()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);

        window.Click("xmark", last: true);

        await Assert.That(window.Browser.ShowingDiff).IsFalse();
    }

    [Test]
    public async Task TheRowsMenuPreviewsTheFileOfALineToo()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Head.MenuAnswers.Enqueue(8);

        window.RightClick("alpha three");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("menu: Open | Show in Folder | Reveal in Finder | - | Copy Path | Copy Line | Copy All Results | - | Preview Replace | Remove from Results");
        await Assert.That(window.Diff()).Contains("two.txt · as Replace would leave it");
        await Assert.That(window.Diff()).Contains("+  omega three");
    }

    // A line taken out of the results is left as it is, as Replace leaves it.
    [Test]
    public async Task ALineRemovedFromTheResultsIsLeftAsItIs()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Click("Alpha two");
        window.Key(KeyCodes.Delete);
        window.Click(One);

        window.Key(KeyCodes.Space);

        await Assert.That(window.Diff()).Contains("+  omega one");
        await Assert.That(window.Diff()).Contains("3  3  Alpha two");
    }

    [Test]
    public async Task WhatTheReplaceBoxSaysNowIsWhatIsShown()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);

        // Changed with the preview up, it is of what Replace would now write.
        window.ClickInto(Browser.Typing.Replace);
        window.Type("!");
        await Assert.That(window.Diff()).Contains("+  omega! one");

        window.Click("Preserve case");
        await Assert.That(window.Diff()).Contains("+  Omega! two");
        await Assert.That(window.Browser.ShowingDiff).IsTrue();
    }

    // Lines are picked of a change git has yet to commit: this is of no file yet.
    [Test]
    public async Task NoLineOfItIsPickedOrDiscarded()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);

        window.RightClick("omega one");

        await Assert.That(window.Head.Log[^1]).IsEqualTo("menu: Copy Line");
        await Assert.That(window.Svg()).DoesNotContain("checkmark.square");
    }

    [Test]
    public async Task ItsOptionsShowItSideBySideAndWholeButHideNoWhitespace()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);
        window.Head.MenuAnswers.Enqueue(3);

        window.Click("ellipsis.circle");

        await Assert.That(window.Head.Log[^1]).StartsWith("menu: Hide Whitespace Changes (greyed) | - | Unified (ticked) | Side by Side");
        await Assert.That(window.Settings.DiffSplit).IsTrue();
        await Assert.That(window.Diff()).Contains("1  -  alpha one  1  +  omega one");
    }

    [Test]
    public async Task OnceReplacedThereIsNothingToPreview()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);

        // Replaced with the preview up, the results that take its place are of what was written.
        window.Click("Replace All…");
        await window.ActionsDone();
        await Assert.That(window.Browser.ShowingDiff).IsFalse();

        window.Click(One);
        window.Key(KeyCodes.Space);
        await Assert.That(window.Browser.ShowingDiff).IsFalse();

        window.RightClick(One);
        await Assert.That(window.Head.Log[^1]).Contains("Preview Replace (greyed)");
    }

    [Test]
    public async Task AnotherSearchPutsThePreviewAway()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Space);

        window.ClickInto(Browser.Typing.Find);
        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(window.Browser.ShowingDiff).IsFalse();
        await Assert.That(window.Results()).Contains("docs/one.txt  2 matches");
    }

    // On no row that is a file's, or a line's, there is nothing to preview.
    [Test]
    public async Task WithNoRowPickedSpaceShowsNothing()
    {
        using var window = TestWindow.Open(name: "Home");
        await Found(window);
        window.Key(KeyCodes.Escape);

        window.Key(KeyCodes.Space);

        await Assert.That(window.Browser.ShowingDiff).IsFalse();
    }

    [Test]
    public async Task ThePreviewOverTheResults()
    {
        // The Where box says the folder's whole path, cut off at the box's edge before the test's
        // folder is taken out of it: in a folder with a short name, so that it fits whole under a
        // temp folder with as long a path as a Mac's.
        using var window = TestWindow.Open(name: "Home", member: "Preview");
        await Found(window);

        window.Key(KeyCodes.Space);

        await Verify(window.Svg(), "svg");
    }
}
