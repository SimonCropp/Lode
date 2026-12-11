/// <summary>
/// The file Copy image writes for a picture in a diff, and when it is taken away. One at a time,
/// and not beside the diff's own tests of copying: each points ImageCopy.TempRoot, which is
/// shared, at a scratch folder of its own.
/// </summary>
[NotInParallel("windows")]
public class ImageCopyTests
{
    // The file a picture is, written under its own name, in a folder for what it holds: the same
    // picture copied again is written once, and another of the same name goes beside it, in a
    // folder of its own.
    [Test]
    public async Task TheFileIsWrittenOnceForWhatItHolds()
    {
        using var temp = new Temp();
        byte[] logo = [1, 2, 3];
        byte[] other = [4, 5, 6, 7];

        var first = ImageCopy.WriteTemp(logo, "logo.png")!;
        var written = File.GetLastWriteTimeUtc(first);
        var again = ImageCopy.WriteTemp(logo, "logo.png");
        var another = ImageCopy.WriteTemp(other, "logo.png")!;

        await Assert.That(first.StartsWith(ImageCopy.TempRoot, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(Path.GetFileName(first)).IsEqualTo("logo.png");
        await Assert.That((await File.ReadAllBytesAsync(first)).SequenceEqual(logo)).IsTrue();
        await Assert.That(again).IsEqualTo(first);
        await Assert.That(File.GetLastWriteTimeUtc(first)).IsEqualTo(written);
        await Assert.That(another).IsNotEqualTo(first);
        await Assert.That((await File.ReadAllBytesAsync(another)).SequenceEqual(other)).IsTrue();
    }

    // What was copied more than a day ago is taken away, as the next is copied: not what was
    // copied since, nor what was copied again since, however long ago it first was.
    [Test]
    public async Task WhatWasCopiedMoreThanADayAgoIsTakenAway()
    {
        using var temp = new Temp();
        var old = ImageCopy.WriteTemp([1], "old.png")!;
        var copiedAgain = ImageCopy.WriteTemp([2], "again.png")!;
        var recent = ImageCopy.WriteTemp([3], "recent.png")!;
        var longAgo = DateTime.UtcNow.AddDays(-2);
        Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(old)!, longAgo);
        Directory.SetLastWriteTimeUtc(Path.GetDirectoryName(copiedAgain)!, longAgo);
        ImageCopy.WriteTemp([2], "again.png");

        using var bitmap = new Bitmap(4, 4);
        ImageCopy.Copy(bitmap, [4], "next.png");

        await Assert.That(Directory.Exists(Path.GetDirectoryName(old))).IsFalse();
        await Assert.That(File.Exists(copiedAgain)).IsTrue();
        await Assert.That(File.Exists(recent)).IsTrue();
        await Assert.That(temp.Files.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["next.png"]);
        await Assert.That(File.Exists(temp.Files[0])).IsTrue();
    }

    // A name Windows takes is left as it is, one only like a device's too. What it doesn't take
    // of one git does is an underscore, the dots and spaces at its end are dropped, a device's
    // name has an underscore before it, and one with nothing left is image.
    [Test]
    [Arguments("logo.png", "logo.png")]
    [Arguments("My logo (2).final.png", "My logo (2).final.png")]
    [Arguments("console.png", "console.png")]
    [Arguments("logo:large.png", "logo_large.png")]
    [Arguments("what?*<is>|\"this\".png", "what___is___this_.png")]
    [Arguments("logo.png. .", "logo.png")]
    [Arguments("con.png", "_con.png")]
    [Arguments("COM1", "_COM1")]
    [Arguments("nul .txt", "_nul .txt")]
    [Arguments(". .", "image")]
    public async Task ANameMadeOneWindowsTakes(string name, string expected) =>
        await Assert.That(ImageCopy.FileName(name)).IsEqualTo(expected);

    // A name git takes and Windows doesn't: the file is written under the name made of it, not
    // as a stream of another file, as one with a colon would be.
    [Test]
    public async Task ANameWindowsDoesNotTake()
    {
        using var temp = new Temp();
        using var bitmap = new Bitmap(4, 4);
        byte[] bytes = [1, 2, 3];

        ImageCopy.Copy(bitmap, bytes, "logo:large.png");

        await Assert.That(temp.Files.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["logo_large.png"]);
        await Assert.That((await File.ReadAllBytesAsync(temp.Files[0])).SequenceEqual(bytes)).IsTrue();
        await Assert.That(Directory.EnumerateFiles(ImageCopy.TempRoot, "*", SearchOption.AllDirectories).Count()).IsEqualTo(1);
    }

    // Where the file can't be written, a file being where its folder would go here, the picture
    // is copied without it.
    [Test]
    public async Task APictureWhoseFileCannotBeWritten()
    {
        using var temp = new Temp();
        using var bitmap = new Bitmap(4, 4);
        await File.WriteAllBytesAsync(ImageCopy.TempRoot, []);

        ImageCopy.Copy(bitmap, [1, 2, 3], "logo.png");

        await Assert.That(temp.Files).IsEmpty();
        await Assert.That(temp.Pictures).IsEquivalentTo([new Size(4, 4)]);
    }

    // Stands in for the clipboard, and has the files written to a folder of its own, till
    // disposed. What each copy put on the clipboard: the bitmap's size, and where the file is.
    sealed class Temp : IDisposable
    {
        Action<DataObject> setClipboard = ImageCopy.SetClipboard;
        string tempRoot = ImageCopy.TempRoot;
        CodeCommandsTests.Scratch scratch = new();

        public List<Size> Pictures { get; } = [];

        public List<string> Files { get; } = [];

        public Temp()
        {
            ImageCopy.TempRoot = scratch.At("Images");
            ImageCopy.SetClipboard = data =>
            {
                Pictures.Add(data.GetImage()!.Size);
                Files.AddRange(data.GetFileDropList().Cast<string>());
            };
        }

        public void Dispose()
        {
            ImageCopy.SetClipboard = setClipboard;
            ImageCopy.TempRoot = tempRoot;
            scratch.Dispose();
        }
    }
}
