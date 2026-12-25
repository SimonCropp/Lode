/// <summary>
/// Find in Files: the strip along the bottom, the tab its results show in, and Replace.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class FindInFilesTests
{
    [Test]
    public async Task TheStripOpensWithTheKeyboardInFindAndTheFolderInWhere()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.FindInFiles);

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Find);
        await Assert.That(window.Browser.FindBoxes.Where.Trim('"')).IsEqualTo(window.Root);
        var lines = window.Strip().Split('\n');
        await Assert.That(lines[0]).IsEqualTo("Find  Text to look for  .*  Aa  ab  Git-ignored  Find");
        await Assert.That(lines[1]).StartsWith("Where  ");
        await Assert.That(lines[2]).IsEqualTo("Replace  What each match becomes  Preserve case  Replace All…");
    }

    [Test]
    public async Task EscapeClosesItAndSoDoesItsCross()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.FindInFiles);

        window.Key(KeyCodes.Escape);
        await Assert.That(window.Strip()).IsEqualTo("");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);

        window.Run(Browser.Command.FindInFiles);
        window.Click("xmark");
        await Assert.That(window.Strip()).IsEqualTo("");
    }

    [Test]
    public async Task TheRowsEndAboveTheStrip()
    {
        using var window = TestWindow.Open();
        for (var index = 0; index < 40; index++)
        {
            window.File($"file {index:00}.txt", 10);
        }

        window.Run(Browser.Command.Refresh);
        var before = window.Browser.Draw().Scrollers.Single(_ => _.Id == 1).Visible;

        window.Run(Browser.Command.FindInFiles);

        var after = window.Browser.Draw().Scrollers.Single(_ => _.Id == 1).Visible;
        await Assert.That(before - after).IsEqualTo(110);
    }

    [Test]
    public async Task TabGoesFromBoxToBoxAndShiftTabBack()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.FindInFiles);

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Where);

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Replace);

        window.Key(KeyCodes.Tab);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Find);

        window.Key(KeyCodes.Tab, InputModifiers.Shift);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Replace);
    }

    [Test]
    public async Task EachBoxTakesWhatIsTypedInIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.FindInFiles);

        window.Type("alpha");
        window.Click("What each match becomes");
        window.Type("omega");

        await Assert.That(window.Browser.FindBoxes.Find).IsEqualTo("alpha");
        await Assert.That(window.Browser.FindBoxes.Replace).IsEqualTo("omega");
        await Assert.That(window.Strip()).Contains("Find  alpha  .*").And.Contains("Replace  omega  Preserve case");
    }

    [Test]
    public async Task AToggleClickedIsOnAndKept()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.FindInFiles);

        window.Click("Aa");
        window.Click("Git-ignored");

        await Assert.That(window.Settings.FindCaseSensitive).IsTrue();
        await Assert.That(window.Settings.FindIgnored).IsTrue();
        await Assert.That(window.Strip()).Contains(".*  [Aa]  ab  [Git-ignored]  Find");

        // The keyboard stays in the box it was in.
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Find);

        window.Click("Aa");
        await Assert.That(window.Settings.FindCaseSensitive).IsFalse();
    }

    [Test]
    public async Task ReturnSearchesAndWhatIsFoundShowsInATabOfItsOwn()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");

        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(window.Titles).IsEqualTo("Home, Find Results");
        await Assert.That(window.Browser.Active).IsEqualTo(1);
        await Assert.That(Lines(window)).IsEqualTo(
            """
                  docs/one.txt  2 matches
                  1  alpha one
                  2  beta
                  3  Alpha two
                  2 matches across 1 file
                """.Replace("\r\n", "\n"));
        await Assert.That(window.Counted).IsEqualTo("2 matches across 1 file");
        await Assert.That(window.Settings.FindHistory).IsEquivalentTo(["alpha"]);
    }

    [Test]
    public async Task TheFindButtonSearchesToo()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");

        window.Click("Find");
        await window.Searched();

        await Assert.That(Lines(window)).Contains("docs/one.txt  1 match");
    }

    [Test]
    public async Task TheTogglesSayHowItIsLookedFor()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\nalphabet\n");
        window.Run(Browser.Command.FindInFiles);
        window.Click("Aa");
        window.Click("ab");
        window.Type("alpha");

        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(Lines(window)).IsEqualTo(
            """
                  docs/one.txt  1 match
                  1  alpha one
                  2  beta
                  3  Alpha two
                  1 match across 1 file
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task WhereNarrowsTheFilesSearched()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha\n");
        window.Write("docs/one.md", "alpha\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Tab);
        window.Type(", *.md");

        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(Lines(window)).IsEqualTo(
            """
                  docs/one.md  1 match
                  1  alpha
                  1 match across 1 file
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ARegexThatIsNoneSaysSoInTheResults()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Run(Browser.Command.FindInFiles);
        window.Click(".*");
        window.Type("(");

        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(window.Titles).IsEqualTo("Home, Find Results");
        await Assert.That(window.Counted).Contains("(");
    }

    [Test]
    public async Task NothingFoundSaysSo()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Run(Browser.Command.FindInFiles);
        window.Type("not in any file");

        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(Lines(window)).IsEqualTo("  0 matches across 0 files");
    }

    [Test]
    public async Task ASecondSearchUsesTheSameTab()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha\nbeta\n");
        await Find(window, "alpha");

        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("beta");
        window.Key(KeyCodes.Return);
        await window.Searched();

        await Assert.That(window.Titles).IsEqualTo("Home, Find Results");
        await Assert.That(Lines(window)).Contains("  2  beta");
    }

    [Test]
    public async Task UpInABoxBringsBackWhatItSaidBefore()
    {
        using var window = TestWindow.Open(name: "Home");
        await Find(window, "alpha");
        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("beta");
        window.Key(KeyCodes.Return);
        await window.Searched();
        window.Key(KeyCodes.Delete, InputModifiers.Command);

        window.Key(KeyCodes.Up);
        await Assert.That(window.Browser.FindBoxes.Find).IsEqualTo("beta");

        window.Key(KeyCodes.Up);
        await Assert.That(window.Browser.FindBoxes.Find).IsEqualTo("alpha");

        window.Key(KeyCodes.Down);
        window.Key(KeyCodes.Down);
        await Assert.That(window.Browser.FindBoxes.Find).IsEqualTo("");
    }

    [Test]
    public async Task TheKeyboardGoesOverTheFilesAndLinesFound()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        await Find(window, "alpha");

        // A row clicked takes the keyboard from the strip's box.
        window.Click(Path.Combine("docs", "one.txt"));
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(Lines(window)).StartsWith("> docs/one.txt  2 matches");

        window.Key(KeyCodes.Down);
        await Assert.That(Lines(window)).Contains("> 1  alpha one");

        window.Key(KeyCodes.End);
        await Assert.That(Lines(window)).Contains("> 3  Alpha two");

        // No further than the last line: the summary is no row to be on.
        window.Key(KeyCodes.Down);
        await Assert.That(Lines(window)).Contains("> 3  Alpha two");

        window.Key(KeyCodes.Home);
        await Assert.That(Lines(window)).StartsWith("> docs/one.txt  2 matches");
    }

    [Test]
    public async Task NextMatchAndPreviousMatchGoFromLineToLine()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        await Find(window, "alpha");

        window.Run(Browser.Command.FindNext);
        await Assert.That(Lines(window)).Contains("> 1  alpha one");

        window.Run(Browser.Command.FindNext);
        await Assert.That(Lines(window)).Contains("> 3  Alpha two");

        // No further than the last, nor back past the first.
        window.Run(Browser.Command.FindNext);
        await Assert.That(Lines(window)).Contains("> 3  Alpha two");

        window.Run(Browser.Command.FindPrevious);
        await Assert.That(Lines(window)).Contains("> 1  alpha one");

        window.Run(Browser.Command.FindPrevious);
        await Assert.That(Lines(window)).Contains("> 1  alpha one");
    }

    [Test]
    public async Task PreviousMatchWithTheKeyboardOnNoRowStartsFromTheBottom()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        await Find(window, "alpha");

        window.Run(Browser.Command.FindPrevious);

        await Assert.That(Lines(window)).Contains("> 3  Alpha two");
    }

    [Test]
    public async Task ReturnOrADoubleClickOpensTheFile()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");

        window.Click("alpha one", clicks: 2);
        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: one.txt", "open: one.txt"]);
    }

    [Test]
    public async Task DeleteTakesALineOrAFileOutOfTheResults()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        window.Write("docs/two.txt", "alpha three\n");
        await Find(window, "alpha");

        window.Click("alpha one");
        window.Key(KeyCodes.Delete);
        await Assert.That(Lines(window)).DoesNotContain("alpha one");
        await Assert.That(Lines(window)).Contains("docs/one.txt  1 match");
        await Assert.That(Lines(window)).Contains("2 matches across 2 files");

        window.Click(Path.Combine("docs", "two.txt"));
        window.Key(KeyCodes.Delete);
        await Assert.That(Lines(window)).DoesNotContain("two.txt");
        await Assert.That(Lines(window)).Contains("1 match across 1 file");
    }

    [Test]
    public async Task ARowsMenu()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");
        window.Head.MenuAnswers.Enqueue(5);

        window.RightClick("alpha one");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Open | Show in Folder | Reveal in Finder | - | Copy Path | Copy Line | Copy All Results | - | Preview Replace | Remove from Results"]);
        await Assert.That(window.Head.Copied).IsEqualTo("alpha one");
    }

    [Test]
    public async Task ShowInFolderOpensTheFilesFolderInATabWithItPicked()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClick(Path.Combine("docs", "one.txt"));

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Open | Show in Folder | Reveal in Finder | - | Copy Path | Copy All Results | - | Preview Replace | Remove from Results");
        await Assert.That(window.Titles).IsEqualTo("Home, Find Results, docs");
        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Selected).IsEqualTo("one.txt");
    }

    [Test]
    public async Task EditsCopyOverTheResultsCopiesThemAll()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");
        window.Click(Path.Combine("docs", "one.txt"));

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        await Assert.That(window.Head.Copied!).Contains("alpha one").And.Contains("one.txt");
    }

    [Test]
    public async Task AFoldersCommandsDoNothingOverTheResults()
    {
        using var window = TestWindow.Open(name: "Home");
        await Find(window, "alpha");
        window.Click("0 matches across 0 files");

        window.Run(Browser.Command.NewFolder);
        window.Run(Browser.Command.Up);
        window.Run(Browser.Command.Pull);

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Titles).IsEqualTo("Home, Find Results");
    }

    [Test]
    public async Task APlaceClickedFromTheResultsOpensInATabOfItsOwn()
    {
        using var window = TestWindow.Open(name: "Home");
        await Find(window, "alpha");

        window.Click("docs");

        await Assert.That(window.Titles).IsEqualTo("Home, Find Results, docs");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task TheResultsAreNoTabToOpenOnNextTimeNorToBringBack()
    {
        using var window = TestWindow.Open(name: "Home");
        await Find(window, "alpha");

        window.Browser.Remember(new(0, 0, 1100, 700));
        await Assert.That(string.Join(", ", window.Settings.Tabs.Select(Path.GetFileName))).IsEqualTo(Path.GetFileName(window.Root));
        await Assert.That(window.Settings.ActiveTab).IsEqualTo(0);

        window.Run(Browser.Command.CloseTab);
        await Assert.That(window.Titles).IsEqualTo("Home");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("Home");
    }

    [Test]
    public async Task SearchAgainSearchesTheFilesAsTheyNowAre()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");
        window.Write("docs/one.txt", "alpha one\nalpha two\n");

        window.Click("Search Again");
        await window.Searched();

        await Assert.That(Lines(window)).Contains("docs/one.txt  2 matches");
    }

    [Test]
    public async Task OptionReturnInTheSearchBoxLooksInsideTheFiles()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        window.Run(Browser.Command.Search);
        window.Type("alpha");

        window.Key(KeyCodes.Return, InputModifiers.Option);
        await window.Searched();

        await Assert.That(window.Titles).IsEqualTo("Home, Find Results");
        await Assert.That(window.Browser.FindBoxes.Find).IsEqualTo("alpha");
        await Assert.That(Lines(window)).Contains("docs/one.txt  1 match");
    }

    [Test]
    public async Task TheWheelScrollsTheResults()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", string.Join('\n', Enumerable.Range(1, 80).Select(_ => $"alpha {_}")));
        await Find(window, "alpha");
        await Assert.That(Lines(window)).Contains("  1  alpha 1\n");

        window.Browser.Handle(new(InputKind.Wheel, X: 600, Y: 300, Amount: 400));

        await Assert.That(Lines(window)).DoesNotContain("  1  alpha 1\n");
        await Assert.That(window.Browser.Draw().Scrollers.Select(_ => _.Id)).Contains(8);
    }

    [Test]
    public async Task ReplaceAllAsksThenWritesTheFilesAndUndoReplacePutsThemBack()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        var two = window.Write("docs/two.txt", "alpha three\n");
        await Find(window, "alpha");
        window.Click("What each match becomes");
        window.Type("omega");

        window.Click("Replace All…");
        await window.ActionsDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Replace 3 occurrences in 2 files?"]);
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Replace | Cancel"]);
        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("omega one\nbeta\nomega two\n");
        await Assert.That(await File.ReadAllTextAsync(two)).IsEqualTo("omega three\n");
        await Assert.That(Lines(window)).Contains("3 occurrences replaced across 2 files");
        await Assert.That(window.Svg()).Contains("Undo Replace");
        await Assert.That(window.Settings.ReplaceHistory).IsEquivalentTo(["omega"]);

        window.Click("Undo Replace");
        await window.Searched();

        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("alpha one\nbeta\nAlpha two\n");
        await Assert.That(await File.ReadAllTextAsync(two)).IsEqualTo("alpha three\n");
        await Assert.That(Lines(window)).Contains("3 matches across 2 files");
    }

    [Test]
    public async Task PreserveCaseGivesEachReplacementItsMatchsCase()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = window.Write("docs/one.txt", "alpha one\nAlpha two\n");
        await Find(window, "alpha");
        window.Click("Preserve case");
        window.Click("What each match becomes");
        window.Type("omega");

        window.Click("Replace All…");
        await window.ActionsDone();

        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("omega one\nOmega two\n");
    }

    [Test]
    public async Task ALineTakenOutOfTheResultsIsNotReplacedIn()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = window.Write("docs/one.txt", "alpha one\nalpha two\n");
        await Find(window, "alpha");
        window.Click("alpha two");
        window.Key(KeyCodes.Delete);
        window.Click("What each match becomes");
        window.Type("omega");

        window.Click("Replace All…");
        await window.ActionsDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Replace 1 occurrence in 1 file?"]);
        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("omega one\nalpha two\n");
    }

    [Test]
    public async Task CancelledNothingIsWritten()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = window.Write("docs/one.txt", "alpha one\n");
        await Find(window, "alpha");
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Replace All…");
        await window.ActionsDone();

        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("alpha one\n");
        await Assert.That(window.Actions).IsEmpty();
    }

    [Test]
    public async Task ReplaceBeforeASearchSaysToFindFirst()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");

        window.Click("Replace All…");

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Find first"]);
    }

    [Test]
    public async Task ReplaceOfResultsThatAreOfSomethingElseSaysToFindFirst()
    {
        using var window = TestWindow.Open(name: "Home");
        var one = window.Write("docs/one.txt", "alpha one\nbeta\n");
        await Find(window, "alpha");
        window.Click("alpha", last: false);
        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("beta");

        window.Click("Replace All…");

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Find first"]);
        await Assert.That(await File.ReadAllTextAsync(one)).IsEqualTo("alpha one\nbeta\n");
    }

    [Test]
    public async Task TheStripAndTheResultsOverTheWindow()
    {
        // The Where box says the folder's whole path, cut off at the box's edge before the test's
        // folder is taken out of it: in a folder with a short name, so that it fits whole under a
        // temp folder with as long a path as a Mac's.
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath(), member: "Strip");
        window.Write("docs/one.txt", "alpha one\nbeta\nAlpha two\n");
        window.Write("docs/guide.md", "The alpha of the guide\n");

        // From docs, where every file is text and no folder is taken for a repository: what
        // the summary says of those is as long as the path of the test's folder.
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.FindInFiles);
        window.Click("Aa");
        window.Click("Aa");
        window.Click("ab");
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        await window.Searched();
        window.Run(Browser.Command.FindNext);

        await Verify(window.Svg(), "svg");
    }

    // The strip opened, what to look for typed into it, and the search run to its end.
    static async Task Find(TestWindow window, string text)
    {
        window.Run(Browser.Command.FindInFiles);
        window.Type(text);
        window.Key(KeyCodes.Return);
        await window.Searched();
    }

    // The results' rows without their heading, which says how many files were searched, and
    // without what the summary says was left out: the folder every test has holds files that
    // are no text, and a repository that is none.
    static string Lines(TestWindow window) =>
        string.Join('\n', window.Results().Split('\n').Skip(1).Where(_ => !_.StartsWith("  Left out:") && !_.StartsWith("  Git couldn")));
}
