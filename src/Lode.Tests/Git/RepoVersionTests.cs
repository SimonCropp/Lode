/// <summary>
/// Which tags name a version, and the version each names: one starting with a digit, or with a
/// v then a digit, without its v.
/// </summary>
public class RepoVersionTests
{
    [Test]
    [Arguments("1.2.3", "1.2.3")]
    [Arguments("v1.2.3", "1.2.3")]
    [Arguments("V2.0", "2.0")]
    [Arguments("v1.0.0-beta.1", "1.0.0-beta.1")]
    [Arguments("10", "10")]
    [Arguments("release", null)]
    [Arguments("v", null)]
    [Arguments("version-1.0", null)]
    [Arguments("", null)]
    public async Task VersionOfATag(string tag, string? version) =>
        await Assert.That(RepoVersion.Of(tag)).IsEqualTo(version);
}
