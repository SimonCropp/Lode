using Scratch = CodeCommandsTests.Scratch;

/// <summary>
/// The links on the way to a folder, and a path as git says it, with each followed, put back as
/// the path the folder was reached by: against junctions made for each test, which need no
/// privilege, as a symbolic link does.
/// </summary>
public class FolderLinksTests
{
    // What is in the folder a link leads to is reached through the link, the folder itself
    // too, and what is elsewhere is where git says.
    [Test]
    public async Task WhatIsInALinksFolderIsReachedThroughIt()
    {
        using var code = new Scratch();
        using var links = new Scratch();
        Directory.CreateDirectory(code.At("Repo"));
        var link = await Junction(links.At("Code"), code.Root);

        var found = FolderLinks.To(Path.Combine(link, "Repo"));

        await Assert.That(found.Reached(Full(code.At("Repo")))).IsEqualTo(Full(link, "Repo"));
        await Assert.That(found.Reached(Full(code.At("Repo-feature", "src")))).IsEqualTo(Full(link, "Repo-feature", "src"));
        await Assert.That(found.Reached(Full(code.Root))).IsEqualTo(Full(link));
        await Assert.That(found.Reached(Full(links.At("Other")))).IsEqualTo(Full(links.At("Other")));
    }

    // Most folders: none on the way, so each path is as git says it. One not there has none.
    [Test]
    public async Task WithNoLinkOnTheWayAPathIsAsGitSaysIt()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("Repo"));

        await Assert.That(FolderLinks.To(code.At("Repo")).Reached(Full(code.At("Repo-feature")))).IsEqualTo(Full(code.At("Repo-feature")));
        await Assert.That(FolderLinks.To(code.At("Gone", "Repo")).Reached(Full(code.At("Other")))).IsEqualTo(Full(code.At("Other")));
    }

    // Outer leads to Middle, and Inner, in Middle, to the code folder: what is in the code
    // folder is reached through both, and what is in Middle through Outer alone.
    [Test]
    public async Task ALinkBeyondALinkIsFollowedToo()
    {
        using var code = new Scratch();
        using var links = new Scratch();
        Directory.CreateDirectory(code.At("Repo"));
        Directory.CreateDirectory(links.At("Middle"));
        await Junction(links.At("Middle", "Inner"), code.Root);
        var outer = await Junction(links.At("Outer"), links.At("Middle"));

        var found = FolderLinks.To(Path.Combine(outer, "Inner", "Repo"));

        await Assert.That(found.Reached(Full(code.At("Repo-feature")))).IsEqualTo(Full(outer, "Inner", "Repo-feature"));
        await Assert.That(found.Reached(Full(links.At("Middle", "Beside")))).IsEqualTo(Full(outer, "Beside"));
    }

    // Second leads to a folder named through First, itself a link: git has what is in it by
    // the path with First followed too.
    [Test]
    public async Task ALinkToAFolderNamedThroughALinkIsFollowedToItsEnd()
    {
        using var code = new Scratch();
        using var links = new Scratch();
        Directory.CreateDirectory(code.At("Sub", "Repo"));
        var first = await Junction(links.At("First"), code.Root);
        var second = await Junction(links.At("Second"), Path.Combine(first, "Sub"));

        var found = FolderLinks.To(Path.Combine(second, "Repo"));

        await Assert.That(found.Reached(Full(code.At("Sub", "Repo-feature")))).IsEqualTo(Full(second, "Repo-feature"));
    }

    // As git and Lode both have a path: in full, an 8.3 name in it spelled out, as a build
    // machine's temp folder has one.
    static string Full(params string[] parts) =>
        Path.GetFullPath(Path.Combine(parts));

    /// <summary>
    /// Makes a junction at <paramref name="path"/> to <paramref name="target"/>, as mklink /J
    /// does, and gives its path.
    /// </summary>
    internal static async Task<string> Junction(string path, string target)
    {
        using var mklink = Process.Start(
            new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{path}\" \"{target}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true
            })!;
        await mklink.StandardOutput.ReadToEndAsync();
        await mklink.WaitForExitAsync();
        return path;
    }
}
