using static CodeCommandsTests;
using static CodeCommandsTests.Scratch;

/// <summary>
/// The Git submenu of files: what it offers, and what each of it does to a repository.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class FileGitMenuTests
{
    [Test]
    public async Task OffersWhatThereIsToDo()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        using var owner = new Control();
        var state = new GitState(
            "main",
            null,
            0,
            0,
            [
                new("tracked.txt", GitChange.Modified),
                new("new.txt", GitChange.Untracked),
                new("folder/", GitChange.Untracked)
            ]);

        string Offered(GitState? known, params string[] names) =>
            Text(Menu(scratch, owner, names.Select(_ => Path.Combine(repo, _)).ToList(), known));

        await Assert.That(Offered(state, "tracked.txt")).IsEqualTo("Stage, Unstage, Commit…, ----, Discard changes…, Ignore (disabled)");
        await Assert.That(Offered(state, "new.txt")).IsEqualTo("Stage, Unstage (disabled), Commit…, ----, Discard changes…, Ignore");
        await Assert.That(Offered(state, @"folder\in it.txt")).IsEqualTo("Stage, Unstage (disabled), Commit…, ----, Discard changes…, Ignore");
        await Assert.That(Offered(state, "tracked.txt", "new.txt")).IsEqualTo("Stage, Unstage, Commit…, ----, Discard changes…, Ignore (disabled)");
        await Assert.That(Offered(state, "same.txt"))
            .IsEqualTo("Stage (disabled), Unstage (disabled), Commit… (disabled), ----, Discard changes… (disabled), Ignore (disabled)");

        // The repository not read yet, any of it may have changed.
        await Assert.That(Offered(null, "tracked.txt")).IsEqualTo("Stage, Unstage, Commit…, ----, Discard changes…, Ignore (disabled)");
    }

    [Test]
    public async Task NoneOutsideOneRepositoryInTheCodeFolder()
    {
        using var scratch = new Scratch();
        var one = scratch.CreateRepo("One");
        var two = scratch.CreateRepo("Two");
        using var owner = new Control();

        FileGitMenuOffer[] offers =
        [
            new([Path.Combine(one, "tracked.txt")], scratch.Root, true),
            new([Path.Combine(one, "tracked.txt"), Path.Combine(two, "tracked.txt")], scratch.Root, false),
            new([scratch.At("loose.txt")], scratch.Root, false),
            new([Path.Combine(one, "tracked.txt")], two, false),
            new([Path.Combine(one, "tracked.txt")], null, false)
        ];
        foreach (var offer in offers)
        {
            var settings = new Settings
            {
                CodeDirectory = offer.CodeFolder
            };
            var menu = FileGitMenu.For(owner, settings, offer.Paths, _ => null, null);
            await Assert.That(menu != null).IsEqualTo(offer.Offered);
        }
    }

    record FileGitMenuOffer(IReadOnlyList<string> Paths, string? CodeFolder, bool Offered);

    // Only the file asked for, its tick following, though it had been unticked by hand.
    [Test]
    public async Task StagesAndUnstages()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var path = Path.Combine(repo, "new.txt");
        await File.WriteAllTextAsync(path, "new");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        CommitDrafts.SetTicks(repo, ["new.txt"], false);
        try
        {
            await FileGitMenu.Stage(repo, [path], true);
            await Assert.That(Git(repo, "diff", "--cached", "--name-only")).IsEqualTo("new.txt");

            CommitDrafts.Keep(repo, GitChanges.Read(repo, Cancel.None)!.Files, startUnticked: false);
            await Assert.That(CommitDrafts.Of(repo).Unticked).IsEquivalentTo(["tracked.txt"]);

            await FileGitMenu.Stage(repo, [path], false);
            await Assert.That(Git(repo, "diff", "--cached", "--name-only")).IsEqualTo("");
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("new");
        }
        finally
        {
            ActionLog.Reset();
        }
    }

    // Commit… ticks what was picked, alone, and shows Changes: nothing is committed by it.
    [Test]
    public async Task CommitTicksOnlyThoseAndShowsChanges()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var head = Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "one.txt"), "one");
        await File.WriteAllTextAsync(Path.Combine(repo, "two.txt"), "two");
        CommitDrafts.SetTicks(repo, ["one.txt"], false);
        using var owner = new Control();
        var shown = 0;

        await FileGitMenu.TickToCommit(owner, repo, [Path.Combine(repo, "one.txt")], () => shown++);

        await Assert.That(shown).IsEqualTo(1);
        await Assert.That(CommitDrafts.Of(repo).Unticked).IsEquivalentTo(["two.txt"]);
        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);
    }

    // Asked first, and refused, nothing goes; answered, the file goes to the Recycle Bin as it is
    // and comes back as committed, the other changed left alone.
    [Test]
    public async Task DiscardsOnlyThoseHavingAsked()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var path = Path.Combine(repo, "tracked.txt");
        var committed = await File.ReadAllTextAsync(path);
        var other = Path.Combine(repo, "other.txt");
        await File.WriteAllTextAsync(path, "changed");
        await File.WriteAllTextAsync(other, "other");
        using var owner = new Control();
        var bin = new Bin(scratch);
        var asked = new List<string>();
        var answer = DialogResult.Cancel;
        var recycler = DiffView.Recycler;
        var ask = ChangesPane.AskDiscard;
        DiffView.Recycler = _ => bin.Recycle;
        ChangesPane.AskDiscard = (_, question) =>
        {
            asked.Add(question);
            return answer;
        };
        try
        {
            await FileGitMenu.DiscardChanges(owner, repo, [path]);
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("changed");

            answer = DialogResult.OK;
            await FileGitMenu.DiscardChanges(owner, repo, [path]);
        }
        finally
        {
            DiffView.Recycler = recycler;
            ChangesPane.AskDiscard = ask;
            ActionLog.Reset();
        }

        await Assert.That(asked.Count).IsEqualTo(2);
        await Assert.That(asked[0]).StartsWith("Discard the changes to tracked.txt?");
        await Assert.That((await File.ReadAllTextAsync(path)).ReplaceLineEndings()).IsEqualTo(committed.ReplaceLineEndings());
        await Assert.That(await File.ReadAllTextAsync(other)).IsEqualTo("other");
        await Assert.That(bin.Contents()).IsEquivalentTo(
            new Dictionary<string, string>
            {
                ["Repo/tracked.txt"] = "changed"
            });
    }

    [Test]
    public async Task Ignores()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var path = Path.Combine(repo, "out.log");
        await File.WriteAllTextAsync(path, "out");
        using var owner = new Control();
        var state = new GitState("main", null, 0, 0, [new("out.log", GitChange.Untracked)]);

        Menu(scratch, owner, [path], state).Single(_ => _?.Text == "Ignore")!.Action();

        await Assert.That(await File.ReadAllLinesAsync(Path.Combine(repo, ".gitignore"))).Contains("/out.log");
        await Assert.That(Git(repo, "status", "--porcelain")).DoesNotContain("out.log");
    }

    static IReadOnlyList<QuickMenu.Command?> Menu(Scratch scratch, Control owner, IReadOnlyList<string> paths, GitState? known)
    {
        var settings = new Settings
        {
            CodeDirectory = scratch.Root
        };
        return FileGitMenu.For(owner, settings, paths, _ => known, () =>
        {
        })!.Children!;
    }

    static string Text(IEnumerable<QuickMenu.Command?> commands) =>
        string.Join(
            ", ",
            commands.Select(_ => _ switch
            {
                null => "----",
                {Enabled: true} => _.Text,
                _ => $"{_.Text} (disabled)"
            }));
}
