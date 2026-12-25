/// <summary>
/// The search box's search of the folders beneath the one shown, by name.
/// </summary>
public class NameSearchTests
{
    [Test]
    public async Task FindsWhatMatchesBeneathAndNothingOfTheFolderItself()
    {
        using var scratch = Scratch();

        await Assert.That(Found(scratch, "notes")).IsEqualTo(@"Sub\Deep\More Notes.md, Sub\Notes, Sub\notes.txt");
    }

    [Test]
    public async Task AStarOrAQuestionMarkIsMatchedAgainstTheWholeName()
    {
        using var scratch = Scratch();

        await Assert.That(Found(scratch, "*.md")).IsEqualTo(@"Sub\Deep\More Notes.md");
        await Assert.That(Found(scratch, "note?")).IsEqualTo(@"Sub\Notes");
        await Assert.That(Found(scratch, "notes")).Contains(@"Sub\notes.txt");
    }

    [Test]
    public async Task WhatIsHiddenIsFoundOnlyWhenAskedFor()
    {
        using var scratch = Scratch();
        File.SetAttributes(scratch.At("Sub", "notes.txt"), FileAttributes.Hidden);

        await Assert.That(Found(scratch, "notes.txt")).IsEqualTo("");
        await Assert.That(Found(scratch, "notes.txt", hidden: true)).IsEqualTo(@"Sub\notes.txt");
    }

    [Test]
    public async Task AFolderThatIsHiddenIsNotGoneInto()
    {
        using var scratch = Scratch();
        File.SetAttributes(scratch.At("Sub", "Deep"), FileAttributes.Hidden | FileAttributes.Directory);

        await Assert.That(Found(scratch, "more")).IsEqualTo("");
    }

    [Test]
    public async Task GitsOwnFolderIsNeitherFoundNorGoneInto()
    {
        using var scratch = Scratch();
        Directory.CreateDirectory(scratch.At("Sub", ".git"));
        await File.WriteAllTextAsync(scratch.At("Sub", ".git", "notes"), "");

        await Assert.That(Found(scratch, "git")).IsEqualTo("");
        await Assert.That(Found(scratch, "notes")).DoesNotContain(".git");
    }

    [Test]
    public async Task StopsAtTheMostItIsToFindAndSaysSo()
    {
        using var scratch = Scratch();

        var found = NameSearch.Beneath(scratch.Root, "notes", false, true, static _ => null, Cancel.None, 2);

        await Assert.That(found.Entries.Count).IsEqualTo(2);
        await Assert.That(found.Stopped).IsTrue();
    }

    [Test]
    public async Task FindingEveryOneItDidNotStop()
    {
        using var scratch = Scratch();

        var found = NameSearch.Beneath(scratch.Root, "notes", false, true, static _ => null, Cancel.None, 3);

        await Assert.That(found.Entries.Count).IsEqualTo(3);
        await Assert.That(found.Stopped).IsFalse();
    }

    [Test]
    public async Task CancelledItThrows()
    {
        using var scratch = Scratch();
        using var source = new CancelSource();
        await source.CancelAsync();

        await Assert.That(() => NameSearch.Beneath(scratch.Root, "notes", false, true, static _ => null, source.Token)).Throws<OperationCanceledException>();
    }

    [Test]
    public async Task WhatWasFoundSaysWhereItIsAndWhatItIs()
    {
        using var scratch = Scratch();

        var found = NameSearch.Beneath(scratch.Root, "notes.txt", false, true, static _ => null, Cancel.None);

        var entry = found.Entries.Single();
        await Assert.That(entry.Name).IsEqualTo("notes.txt");
        await Assert.That(entry.FullPath).IsEqualTo(scratch.At("Sub", "notes.txt"));
        await Assert.That(entry.Folder).IsEqualTo(scratch.At("Sub"));
        await Assert.That(entry.IsDirectory).IsFalse();
        await Assert.That(entry.Size).IsEqualTo(5);
    }

    // What was found, as paths from the folder searched, in the order of their names.
    static string Found(CodeCommandsTests.Scratch scratch, string typed, bool hidden = false)
    {
        var found = NameSearch.Beneath(scratch.Root, typed, hidden, true, static _ => null, Cancel.None);
        return string.Join(", ", found.Entries.Select(_ => Path.GetRelativePath(scratch.Root, _.FullPath)).Order(StringComparer.Ordinal));
    }

    // notes.txt in the folder itself, which no search of what is beneath finds, and under Sub a
    // file and a folder of that name, and one deeper.
    static CodeCommandsTests.Scratch Scratch()
    {
        var scratch = new CodeCommandsTests.Scratch();
        File.WriteAllText(scratch.At("notes.txt"), "top");
        Directory.CreateDirectory(scratch.At("Sub", "Notes"));
        Directory.CreateDirectory(scratch.At("Sub", "Deep"));
        File.WriteAllText(scratch.At("Sub", "notes.txt"), "below");
        File.WriteAllText(scratch.At("Sub", "other.txt"), "other");
        File.WriteAllText(scratch.At("Sub", "Deep", "More Notes.md"), "deeper");
        return scratch;
    }
}
