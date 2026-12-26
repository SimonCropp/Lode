/// <summary>
/// The rows' columns: which show, which a header's menu shows and hides, and the sort each
/// folder keeps.
/// </summary>
public class ColumnTests
{
    [Test]
    public async Task AFolderShowsWhatGitSaysWhenItWasChangedItsKindAndItsSize()
    {
        using var window = TestWindow.Open();

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Kind | Size");
        await Assert.That(window.Cells("Kind")).IsEqualTo("Folder | Folder | Document | SH file | TXT file | PNG file | PNG file");
    }

    [Test]
    public async Task WhereGitHasNothingToSayThereIsNoGitColumn()
    {
        using var window = TestWindow.Open();

        window.Click("docs", clicks: 2);

        await Assert.That(window.Headers).IsEqualTo("Name | Date Modified | Kind | Size");
    }

    [Test]
    public async Task AHeadersMenuListsTheColumnsThereAreToShow()
    {
        using var window = TestWindow.Open();

        window.RightClick("Date Modified");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Git (ticked) | Date Modified (ticked) | Age | Kind (ticked) | Size (ticked)"]);
    }

    [Test]
    public async Task WithNothingFromGitTheMenuHasNoGit()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.RightClick("Kind");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Date Modified (ticked) | Age | Kind (ticked) | Size (ticked)"]);
    }

    [Test]
    public async Task AColumnUntickedIsHiddenInEveryTab()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.NewTab);
        window.Head.MenuAnswers.Enqueue(4);

        window.RightClick("Kind");

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Size");
        await Assert.That(window.Settings.HiddenColumns).IsEquivalentTo(["Type"]);
        window.Run(Browser.Command.PreviousTab);
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Size");
    }

    [Test]
    public async Task TickedAgainItIsBack()
    {
        using var window = TestWindow.Open();
        window.Settings.HiddenColumns.Add("Size");
        window.Head.MenuAnswers.Enqueue(5);

        window.RightClick("Kind");

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Kind | Size");
        await Assert.That(window.Settings.HiddenColumns).IsEmpty();
    }

    [Test]
    public async Task AgeIsHiddenUntilTickedAndSaysHowLongAgo()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClick("Kind");

        await Assert.That(window.Headers).IsEqualTo("Name | Date Modified | Age | Kind | Size");
        await Assert.That(window.Settings.AgeColumn).IsTrue();
        await Assert.That(window.Cells("Age")).IsEqualTo("9 months");
    }

    [Test]
    public async Task AHeaderClickedSortsTheFolderAndClickedAgainTurnsItRound()
    {
        using var window = TestWindow.Open();

        window.Click("Kind");
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, photo 2.png, photo 10.png, build.sh, notes.txt");

        window.Click("Kind");
        await Assert.That(window.Names).IsEqualTo("repo, docs, notes.txt, build.sh, photo 10.png, photo 2.png, .hidden");
    }

    [Test]
    public async Task EachFolderKeepsItsOwnSort()
    {
        using var window = TestWindow.Open();
        window.Click("Size");
        await Assert.That(window.Names).IsEqualTo("repo, docs, photo 10.png, photo 2.png, notes.txt, build.sh, .hidden");

        window.Click("repo", clicks: 2);
        await Assert.That(window.Names).IsEqualTo(".git, src, notes.txt, readme.md");
        await Assert.That(window.Browser.SortedBy).IsEqualTo(SortColumn.Name);

        window.Run(Browser.Command.Up);
        await Assert.That(window.Browser.SortedBy).IsEqualTo(SortColumn.Size);
        await Assert.That(window.Names).IsEqualTo("repo, docs, photo 10.png, photo 2.png, notes.txt, build.sh, .hidden");
        await Assert.That(window.Settings.FolderSorts.Select(_ => $"{Path.GetFileName(_.Folder)} {_.Column} {_.Ascending}")).IsEquivalentTo([$"{Path.GetFileName(window.Root)} Size False"]);
    }

    [Test]
    public async Task AnotherTabOnTheFolderIsSortedTheSame()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.NewTab);

        window.Click("Size");
        window.Run(Browser.Command.PreviousTab);

        await Assert.That(window.Names).IsEqualTo("repo, docs, photo 10.png, photo 2.png, notes.txt, build.sh, .hidden");
    }

    [Test]
    public async Task BackToNameFromTheTopTheFolderIsForgotten()
    {
        using var window = TestWindow.Open();
        window.Click("Size");

        window.Click("Name");

        await Assert.That(window.Settings.FolderSorts).IsEmpty();
        await Assert.That(window.Names).StartsWith("docs, repo, .hidden");
    }

    [Test]
    public async Task TheRowsMenuSortsByAnyColumnAHiddenOneToo()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue(5000 + (int) SortColumn.Age);
        window.Browser.Draw();

        window.Browser.Handle(new(InputKind.RightDown, X: 600, Y: 500));

        // Shown for as long as the folder is sorted by it.
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Age | Kind | Size");
        await Assert.That(window.Settings.AgeColumn).IsFalse();
        await Assert.That(window.Browser.SortedBy).IsEqualTo(SortColumn.Age);

        window.Click("Name");
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Kind | Size");
    }

    [Test]
    public async Task TheMenuTicksWhatTheFolderIsSortedBy()
    {
        using var window = TestWindow.Open();
        window.Click("Size");
        window.Browser.Draw();

        window.Browser.Handle(new(InputKind.RightDown, X: 600, Y: 500));

        await Assert.That(window.Head.Log[0]).EndsWith("Sort By | Name | Git | Date Modified | Age | Kind | Size (ticked) | - | Command Palette…");
    }

    [Test]
    public async Task InANarrowWindowTheKindGoesFirst()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.Browser.Size = new(720, 500);
        await Assert.That(window.Headers).IsEqualTo("Name | Date Modified | Kind | Size");

        window.Browser.Size = new(690, 500);
        await Assert.That(window.Headers).IsEqualTo("Name | Date Modified | Size");

        window.Browser.Size = new(560, 500);
        await Assert.That(window.Headers).IsEqualTo("Name | Date Modified");
    }
}
