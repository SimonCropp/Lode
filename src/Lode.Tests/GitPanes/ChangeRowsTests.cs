/// <summary>
/// A changed file's folder, cut short to fit its row.
/// </summary>
public class ChangeRowsTests
{
    const string folder = "src/Scry.Server.Disclosure.Explorer/";

    [Test]
    public async Task WholeWhereItFits() =>
        await Assert.That(Fit(folder, folder.Length)).IsEqualTo(folder);

    // As much of the end as fits, which tells it from the other folders of src/Scry.Server.
    [Test]
    public async Task CutAtItsStart()
    {
        await Assert.That(Fit(folder, folder.Length - 1)).IsEqualTo("…c/Scry.Server.Disclosure.Explorer/");
        await Assert.That(Fit(folder, 11)).IsEqualTo("….Explorer/");
        await Assert.That(Fit(folder, 2)).IsEqualTo("…/");
    }

    // No room for a folder, the name taking it all, or more than it all.
    [Test]
    public async Task NoneWhereThereIsNoRoom()
    {
        await Assert.That(Fit(folder, 1)).IsEqualTo("");
        await Assert.That(Fit(folder, 0)).IsEqualTo("");
        await Assert.That(Fit(folder, -5)).IsEqualTo("");
    }

    [Test]
    public async Task NoFolder()
    {
        await Assert.That(Fit("", 10)).IsEqualTo("");
        await Assert.That(Fit("", -5)).IsEqualTo("");
    }

    // A character written as two is never cut in half, nor an accent from its letter.
    [Test]
    public async Task CutBetweenCharacters()
    {
        await Assert.That(Fit("ab😀cd/", 5)).IsEqualTo("…cd/");
        await Assert.That(Fit("ab😀cd/", 6)).IsEqualTo("…😀cd/");
        await Assert.That(Fit("abe\u0301cd/", 5)).IsEqualTo("…cd/");
        await Assert.That(Fit("abe\u0301cd/", 6)).IsEqualTo("…e\u0301cd/");
    }

    // Every character as wide as every other.
    static string Fit(string folder, int width) =>
        ChangeRows.FitFolder(folder, width, _ => _.Length);
}
