/// <summary>
/// What is typed for a new branch or tag made a name git takes, as GitHub Desktop makes it: its
/// sanitize-ref-name tests, and what New branch says of it.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class RefNameTests
{
    [Test]
    [Arguments("this-is/fine", "this-is/fine")]
    [Arguments("branch--name", "branch--name")]
    [Arguments("SponsorCheck 0.28.0", "SponsorCheck-0.28.0")]
    [Arguments(".this..is\\not fine:yo?|is-it", "this-is-not-fine-yo-is-it")]
    [Arguments("hello/", "hello-")]
    [Arguments("++but-can-still-keep-the-rest", "but-can-still-keep-the-rest")]
    [Arguments("--but-can-still-keep-the-rest", "but-can-still-keep-the-rest")]
    [Arguments("foo.lock.lock", "foo.lock-")]
    [Arguments("hello\r\nworld", "hello-world")]
    [Arguments(".first.dot.is.not.ok", "first.dot.is.not.ok")]
    [Arguments("ends.", "ends-")]
    [Arguments("at@{1}", "at-1}")]
    [Arguments("<a|b>\"c\"", "a-b-c-")]
    [Arguments("...", "")]
    public async Task Sanitized(string typed, string name) =>
        await Assert.That(RefName.Sanitized(typed)).IsEqualTo(name);

    // Git refuses a dot first or last, and .lock last, in each part of a name between
    // slashes, not only in the whole, and a part with nothing in it, and HEAD: these were left
    // as typed, as names git takes, and git then refused the branch. Whatever is made of what
    // is typed, git takes.
    [Test]
    [Arguments("feature/.editorconfig", "feature/-editorconfig")]
    [Arguments("feature/ends./x", "feature/ends-/x")]
    [Arguments("foo.lock/bar", "foo-/bar")]
    [Arguments("a//b", "a-b")]
    [Arguments("/lead", "lead")]
    [Arguments("-.foo", "foo")]
    [Arguments("HEAD", "")]
    [Arguments("@", "")]
    [Arguments("-/.-", "")]
    public async Task EachPartOfANameIsOneGitTakes(string typed, string name)
    {
        var sanitized = RefName.Sanitized(typed);

        await Assert.That(sanitized).IsEqualTo(name);
        if (sanitized.Length > 0)
        {
            await Assert.That(CodeCommands.Git(Path.GetTempPath(), "check-ref-format", "--branch", sanitized).Succeeded).IsTrue();
        }
    }

    // The line under New branch's box: the name it will be, or that none can be made, and
    // nothing where what is typed will do as it is.
    [Test]
    public Task NameNote()
    {
        string[] typed = ["SponsorCheck 0.28.0", "...", "feature/fine", ""];

        return Verify(typed.ToDictionary(_ => $"[{_}]", _ => $"[{CodeMenu.GitTextForm.NameNote(_, "Will be created as")}]"))
            .Snapshot(
                """
                {
                  [...]: [... is not a valid name.],
                  [feature/fine]: [],
                  [SponsorCheck 0.28.0]: [Will be created as SponsorCheck-0.28.0.],
                  []: []
                }
                """);
    }

    // Typed with a space, New branch can still be accepted, for the name it says it will be
    // made; typed with nothing that would do, it can't.
    [Test]
    public async Task NewBranchTakesWhatGitWouldMakeOfIt()
    {
        using var form = new CodeMenu.GitTextForm("New branch", "Make a branch.", "Name:", "", "Create branch", [], namedAs: "Will be created as");
        var input = form.Controls.Find("value", true).Single();
        var accept = form.Controls.Find("accept", true).Single();
        var note = form.Controls.Find("note", true).Single();
        await Assert.That(accept.Enabled).IsFalse();

        input.Text = "SponsorCheck 0.28.0";
        await Assert.That(accept.Enabled).IsTrue();
        await Assert.That(form.Value).IsEqualTo("SponsorCheck-0.28.0");
        await Assert.That(note.Text).IsEqualTo("Will be created as SponsorCheck-0.28.0.");

        input.Text = "..";
        await Assert.That(accept.Enabled).IsFalse();
        await Assert.That(note.Text).IsEqualTo(".. is not a valid name.");

        input.Text = "fine";
        await Assert.That(accept.Enabled).IsTrue();
        await Assert.That(note.Text).IsEqualTo("");
    }
}
