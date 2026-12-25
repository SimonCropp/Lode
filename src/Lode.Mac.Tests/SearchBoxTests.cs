/// <summary>
/// The toolbar's search box: the rows become those whose names match, in the folder and in
/// every folder beneath it.
/// </summary>
public class SearchBoxTests
{
    [Test]
    public async Task SearchThisFolderPutsTheKeyboardInTheBox()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.Search);

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Search);
        await Assert.That(window.Names).StartsWith("docs, repo");
    }

    [Test]
    public async Task WhatIsTypedNarrowsTheRowsToTheNamesWithItInAndFindsThoseBeneath()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);

        window.Type("NOTES");

        await Assert.That(window.Tab.Filter).IsEqualTo("NOTES");
        await Assert.That(window.Names).IsEqualTo("notes.txt, notes.txt");
        // The folder's own columns, with the folder each thing found is in; Kind has given way.
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Folder | Date Modified | Size");
        await Assert.That(window.Cells("Folder")).IsEqualTo(" | repo");
        await Assert.That(window.Counted).IsEqualTo("2 found");
    }

    [Test]
    public async Task AFolderBeneathThatMatchesIsFoundAndWhatIsInItIsNot()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);

        window.Type("src");

        await Assert.That(window.Names).IsEqualTo("src");
        await Assert.That(window.Cells("Folder")).IsEqualTo("repo");
    }

    [Test]
    public async Task AStarOrAQuestionMarkMatchesTheWholeName()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);

        window.Type("*.md");
        await Assert.That(window.Names).IsEqualTo("guide.md, readme.md");

        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("photo ?.png");
        await Assert.That(window.Names).IsEqualTo("photo 2.png");
    }

    [Test]
    public async Task HiddenThingsAreFoundOnlyWhileTheyAreShown()
    {
        using var window = TestWindow.Open();
        window.Folder("repo/.secret");
        window.File("repo/.secret/hidden notes.txt", 10);
        window.Run(Browser.Command.Search);
        window.Type("hidden");
        await Assert.That(window.Names).IsEqualTo(".hidden, hidden notes.txt");

        window.Run(Browser.Command.ToggleHidden);

        await Assert.That(window.Names).IsEqualTo("");
        await Assert.That(window.Svg()).Contains("Nothing here matches “hidden”");
    }

    [Test]
    public async Task DeleteTakesTheLastCharacterAndTheRowsWidenAgain()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("guide");
        await Assert.That(window.Names).IsEqualTo("guide.md");

        for (var index = 0; index < 5; index++)
        {
            window.Key(KeyCodes.Delete);
        }

        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Names).StartsWith("docs, repo, .hidden");
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Kind | Size");
    }

    [Test]
    public async Task EscapeEmptiesTheBoxAndGivesTheKeyboardBack()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("guide");

        window.Key(KeyCodes.Escape);

        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Names).StartsWith("docs, repo, .hidden");
    }

    [Test]
    public async Task TheCrossEmptiesItToo()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("guide");

        window.Click("xmark");

        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Names).StartsWith("docs, repo, .hidden");
    }

    [Test]
    public async Task TheBoxClickedTakesTheKeyboardAndARowClickedTakesItBack()
    {
        using var window = TestWindow.Open();

        window.Click("Search");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Search);

        window.Type("notes");
        window.Click("notes.txt");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);

        // What was found stays, for the keyboard to go over.
        await Assert.That(window.Names).IsEqualTo("notes.txt, notes.txt");
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
    }

    [Test]
    public async Task DownGoesFromTheBoxToTheRowsFound()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("md");

        window.Key(KeyCodes.Down);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Selected).IsEqualTo("guide.md");

        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("readme.md");
    }

    [Test]
    public async Task ReturnOnSomethingFoundBeneathOpensIt()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("src");
        window.Key(KeyCodes.Down);

        window.Key(KeyCodes.Return);

        await Assert.That(window.Where).IsEqualTo("repo/src");
        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Names).IsEqualTo("app.cs");
    }

    [Test]
    public async Task ShowInEnclosingFolderGoesToWhereItIsWithItPicked()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("app");
        window.Head.MenuAnswers.Enqueue(4000);

        window.RightClick("app.cs");

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Open | Open With | Other… | Show in Enclosing Folder | - | Reveal in Finder");
        await Assert.That(window.Where).IsEqualTo("repo/src");
        await Assert.That(window.Selected).IsEqualTo("app.cs");
        await Assert.That(window.Tab.Filter).IsEqualTo("");
    }

    [Test]
    public async Task WithoutASearchTheMenuHasNoSuchLine()
    {
        using var window = TestWindow.Open();

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[0]).DoesNotContain("Show in Enclosing Folder");
    }

    [Test]
    public async Task SomethingFoundBeneathIsRenamedWhereItIs()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("app");
        window.Key(KeyCodes.Down);
        window.Head.PromptAnswers.Enqueue("application.cs");

        window.Run(Browser.Command.Rename);

        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "src", "application.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(window.Root, "application.cs"))).IsFalse();
        await Assert.That(window.Names).IsEqualTo("application.cs");
    }

    [Test]
    public async Task SomethingFoundBeneathPutInTheTrashIsFoundNoMore()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("readme");
        window.Key(KeyCodes.Down);

        window.Run(Browser.Command.Trash);

        await Assert.That(window.Head.Log).IsEquivalentTo(["trash: readme.md"]);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "readme.md"))).IsFalse();
        await Assert.That(window.Tab.Filter).IsEqualTo("readme");
        await Assert.That(window.Names).IsEqualTo("");
    }

    [Test]
    public async Task TheSearchIsOfTheTabAndAnotherTabHasItsOwn()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("guide");

        window.Run(Browser.Command.NewTab);
        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Names).StartsWith("docs, repo");

        window.Run(Browser.Command.PreviousTab);
        await Assert.That(window.Tab.Filter).IsEqualTo("guide");
        await Assert.That(window.Names).IsEqualTo("guide.md");
    }

    [Test]
    public async Task GoingSomewhereEmptiesTheBox()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("repo");
        window.Key(KeyCodes.Return);

        window.Click("repo", clicks: 2);

        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Names).IsEqualTo(".git, src, notes.txt, readme.md");
    }

    [Test]
    public async Task ANewFolderEmptiesTheBoxSoItIsSeen()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        window.Type("guide");
        window.Key(KeyCodes.Return);
        window.Head.PromptAnswers.Enqueue("archive");

        window.Run(Browser.Command.NewFolder);

        await Assert.That(window.Tab.Filter).IsEqualTo("");
        await Assert.That(window.Selected).IsEqualTo("archive");
    }

    [Test]
    public async Task WhatIsPastedOverSeveralLinesIsOneLineInTheBox()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);

        window.Browser.Handle(new(InputKind.FieldChanged, (int) Browser.Typing.Search, Text: "gui\nde"));

        await Assert.That(window.Tab.Filter).IsEqualTo("gui de");
        await Assert.That(window.Said(Browser.Typing.Search)).IsEqualTo("gui de");
    }

    // The box is the platform's own, and what is typed is its own until it reports it: the
    // window says what goes in it only when that is other than what the box last said.
    [Test]
    public async Task TheBoxIsHandedItsTextOnlyWhenThatIsNotWhatItLastSaid()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.Search);
        var before = Revision(window);

        window.Type("gui");
        await Assert.That(Revision(window)).IsEqualTo(before);

        // Emptied by its cross, which the box was not told of by a key.
        window.Click("xmark", last: true);
        await Assert.That(window.Said(Browser.Typing.Search)).IsEqualTo("");
        await Assert.That(Revision(window)).IsEqualTo(before + 1);

        static int Revision(TestWindow window) =>
            window.Browser.Draw().Fields.Single(_ => _.Id == (int) Browser.Typing.Search).Revision;
    }

    [Test]
    public async Task AClickIntoTheBoxPutsTheKeyboardThereAndOneOnTheRowsTakesItBack()
    {
        using var window = TestWindow.Open();

        window.ClickInto(Browser.Typing.Search);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Search);
        await Assert.That(window.Browser.Draw().Fields.Single(_ => _.Id == (int) Browser.Typing.Search).Focused).IsTrue();

        window.Click("notes.txt");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Browser.Draw().Fields.Any(_ => _.Focused)).IsFalse();
    }

    [Test]
    [NotInParallel(nameof(ActionLog))]
    public async Task WhatGitIgnoresIsLeftOutUnlessTheSettingSaysOtherwise()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write(".gitignore", "bin/\n");
        await repo.Write("bin/keepme built.txt", "built");
        await repo.Write("src/keepme kept.txt", "kept");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.Search);

        window.Type("keepme");
        await Assert.That(window.Names).IsEqualTo("keepme kept.txt");

        window.Key(KeyCodes.Escape);
        window.Settings.SearchIgnored = true;
        window.Run(Browser.Command.Search);
        window.Type("keepme");
        await Assert.That(window.Names).IsEqualTo("keepme built.txt, keepme kept.txt");
    }

    [Test]
    public async Task TheBoxIsLeftOutWhereTheToolbarHasNoRoom()
    {
        using var window = TestWindow.Open();

        window.Browser.Size = new(420, 400);

        await Assert.That(window.Svg()).DoesNotContain(">Search<");
    }

    [Test]
    public async Task TheSearchOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        window.Run(Browser.Command.Search);
        window.Type("notes");

        await Verify(window.Svg(), "svg");
    }
}
