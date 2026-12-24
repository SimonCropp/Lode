/// <summary>
/// Switch branch across several repositories, and the default branch named in the menu, against
/// throwaway repositories in the temp folder.
/// </summary>
public class SwitchBranchesTests
{
    // Only the branches every repository has, by the name each is checked out as, newest commit
    // first, less one every repository is on already. Feature is local in one and only on origin
    // in the other; spike is in one only; main is checked out in both.
    [Test]
    public async Task ChoicesAreCommonAndNewestFirst()
    {
        static GitBranches.Branch Branch(string name, int day, bool remote = false) =>
            new(name, remote, new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero), false);

        var first = new CodeMenu.SwitchRead(
            "First",
            new("main", Branch("main", 1), [], [], [Branch("feature", 20), Branch("older", 2), Branch("spike", 25), Branch("origin/feature", 20, remote: true)]),
            null);
        var second = new CodeMenu.SwitchRead(
            "Second",
            new("main", Branch("main", 1), [], [], [Branch("older", 3), Branch("origin/feature", 22, remote: true)]),
            null);

        var names = CodeMenu.SwitchChoices([first, second])
            .Select(_ => _.Name)
            .ToList();

        await Assert.That(names).IsEquivalentTo(["feature", "older"], CollectionOrdering.Matching);
    }

    // As the status bar's list starts: develop, the default of both, first, though its last
    // commit is the oldest; then those long-lived by name, master before trunk; then the rest,
    // newest commit first. Both are on feature, so it isn't offered.
    [Test]
    public async Task ChoicesStartWithTheDefaultThenTheLongLived()
    {
        static GitBranches.Branch Branch(string name, int day) =>
            new(name, false, new DateTimeOffset(2026, 11, day, 0, 0, 0, TimeSpan.Zero), false);

        static CodeMenu.SwitchRead Read(string repo, int newest) =>
            new(
                repo,
                new("feature", Branch("develop", 1), [Branch("master", 2), Branch("trunk", 3)], [Branch("feature", 27)], [Branch("newest", newest), Branch("older", 4)]),
                null);

        var names = CodeMenu.SwitchChoices([Read("First", 25), Read("Second", 26)])
            .Select(_ => _.Name)
            .ToList();

        await Assert.That(names).IsEquivalentTo(["develop", "master", "trunk", "newest", "older"], CollectionOrdering.Matching);
    }

    // Two clones of one origin: Has with feature of its own, Fetched with only origin's. Has
    // switches to its own, Fetched to a new one tracking origin's. A clone without it, cloned
    // before it was pushed, leaves it off the choices.
    [Test]
    public async Task SwitchesEachToTheBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var has = code.Clone("Repo", "Has");
        var fetched = code.Clone("Repo", "Fetched");
        var without = code.Clone("Repo", "Without");
        CodeCommandsTests.Scratch.Git(has, "switch", "-c", "feature");
        CodeCommandsTests.Scratch.Git(has, "push", "-u", "origin", "feature");
        CodeCommandsTests.Scratch.Git(has, "switch", "main");
        CodeCommandsTests.Scratch.Git(fetched, "fetch");

        var withWithout = new[] { has, fetched, without }
            .Select(CodeMenu.ReadForSwitch)
            .ToList();
        await Assert.That(CodeMenu.SwitchChoices(withWithout)).IsEmpty();

        var reads = new[] { has, fetched }
            .Select(CodeMenu.ReadForSwitch)
            .ToList();
        var listed = CodeMenu.SwitchChoices(reads)
            .Select(_ => _.Name)
            .ToList();
        // Main is left off, as both have it checked out.
        await Assert.That(listed).IsEquivalentTo(["feature"], CollectionOrdering.Matching);
        await Assert.That(CodeMenu.SwitchHeading(reads)).IsEqualTo("Switch 2 repositories to:");

        var preview = CodeMenu.SwitchPreview(reads, "feature");
        await Assert.That(preview.CanGo).IsTrue();
        await Assert.That(preview.Text).IsEqualTo("Switch 2 of 2 repositories to feature: Has and Fetched.");

        var targets = CodeMenu.SwitchTargets(reads, "feature");
        foreach (var ((repo, _, gitState), branch) in targets)
        {
            var result = GitBranches.Switch(repo, gitState?.Branch, branch, false, Cancel.None);
            await Assert.That(result.Succeeded).IsTrue();
        }

        await Assert.That(Branch(has)).IsEqualTo("feature");
        await Assert.That(Branch(fetched)).IsEqualTo("feature");
        await Assert.That(Branch(without)).IsEqualTo("main");

        // Now both are on it already, so it isn't offered.
        var after = new[] { has, fetched }
            .Select(CodeMenu.ReadForSwitch)
            .ToList();
        var again = CodeMenu.SwitchPreview(after, "feature");
        await Assert.That(again.CanGo).IsFalse();
        await Assert.That(CodeMenu.SwitchTargets(after, "feature")).IsEmpty();
        await Assert.That(CodeMenu.SwitchChoices(after).Select(_ => _.Name)).DoesNotContain("feature");
    }

    // For one repository, its own branches, and what switching to one would do.
    [Test]
    public async Task OneRepository()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        CodeCommandsTests.Scratch.Git(clone, "branch", "feature");
        await File.WriteAllTextAsync(Path.Combine(clone, "new.txt"), "new");

        var reads = new[] { CodeMenu.ReadForSwitch(clone) };
        await Assert.That(CodeMenu.SwitchChoices(reads).Select(_ => _.Name)).IsEquivalentTo(["feature"]);
        await Assert.That(CodeMenu.SwitchHeading(reads)).IsEqualTo("Switch Clone from main to:");
        var preview = CodeMenu.SwitchPreview(reads, "feature");

        await Assert.That(preview.CanGo).IsTrue();
        await Verify(preview.Text)
            .Snapshot(
                """
                Switch Clone from main to feature.

                Its 1 uncommitted change: you'll be asked whether to leave them or bring them.
                """);
    }

    // A branch another worktree of the repository has checked out, which git won't check out
    // twice, isn't one to switch to: not offered where nothing else would switch to it, from the
    // repository or from the worktree, whose main is the repository's. Among several, that
    // repository is left, and said to be, while the rest switch. Merge current branch into, which
    // checks nothing out, has that repository and the branch all the same, to say why it is left.
    [Test]
    public async Task ABranchAnotherWorktreeHasIsLeft()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        CodeCommandsTests.Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        CodeCommandsTests.Scratch.Git(repo, "branch", "free");
        var clone = code.Clone("Repo", "Clone");
        CodeCommandsTests.Scratch.Git(clone, "branch", "feature");

        var alone = new[] { CodeMenu.ReadForSwitch(repo) };
        var feature = alone[0].Listing.All.Single(_ => _.Name == "feature");
        // Git itself refuses it, which is why it isn't asked to.
        await Assert.That(GitBranches.Switch(repo, "main", feature, false, Cancel.None).Succeeded).IsFalse();
        await Assert.That(CodeMenu.SwitchChoices(alone).Select(_ => _.Name)).IsEquivalentTo(["free"]);
        await Assert.That(CodeMenu.SwitchTargets(alone, "feature")).IsEmpty();

        var fromTree = new[] { CodeMenu.ReadForSwitch(tree) };
        await Assert.That(CodeMenu.SwitchChoices(fromTree).Select(_ => _.Name)).IsEquivalentTo(["free"]);

        var both = new[] { alone[0], CodeMenu.ReadForSwitch(clone) };
        await Assert.That(CodeMenu.SwitchChoices(both).Select(_ => _.Name)).IsEquivalentTo(["feature"]);
        await Assert.That(CodeMenu.SwitchTargets(both, "feature").Select(_ => _.Read.Repo)).IsEquivalentTo([clone]);
        var aloneSays = CodeMenu.SwitchPreview(alone, "feature");
        var bothSay = CodeMenu.SwitchPreview(both, "feature");
        await Assert.That((aloneSays.CanGo, bothSay.CanGo)).IsEqualTo((false, true));

        await Assert.That(CodeMenu.SwitchChoices(alone, checkedOutElsewhere: true).Select(_ => _.Name)).IsEquivalentTo(["feature", "free"]);
        await Assert.That(CodeMenu.MergeIntoTargets(both, "feature").Select(_ => _.Read.Repo)).IsEquivalentTo([repo, clone]);
        await Assert.That(CodeMenu.MergeIntoPreview(both, "feature", Cancel.None).Text)
            .Contains($"Repo: feature is checked out in {tree}, so it can't be changed from here: merge main into it there.");

        await Verify(
                new
                {
                    alone = aloneSays.Text,
                    both = bothSay.Text
                })
            .Snapshot(
                """
                {
                  alone: Another worktree of Repo, Tree, has feature checked out, which git won't check out twice.,
                  both:
                Switch 1 of 2 repositories to feature: Clone.

                Left, as another worktree has it checked out: Repo.
                }
                """);
    }

    // Switch to and Update from default branch name it, where every repository's is the same.
    [Test]
    public async Task DefaultBranchNamed()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        CodeCommandsTests.Scratch.Git(clone, "switch", "-c", "feature");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();

        var texts = CodeMenu.Commands(owner, settings, [clone])
            .Where(_ => _?.Id is "gitSwitchToDefault" or "gitUpdateFromDefault")
            .Select(_ => $"{_!.Text} | {_.NestedText}")
            .ToList();

        await Assert.That(CodeCommands.RecordedDefaultName(clone)).IsEqualTo("main");
        await Assert.That(texts).IsEquivalentTo(
            [
                "Git switch to default branch (main) | Switch to default branch (main)",
                "Git update from default branch (main) | Update from default branch (main)"
            ],
            CollectionOrdering.Matching);
    }

    // A button for each branch, newest first, under what is switched.
    [Test]
    [WindowThread]
    public async Task Dialog()
    {
        GitBranches.Branch[] branches =
        [
            new("codex/mutation-error-handling", false, null, false),
            new("master", false, null, false),
            new("saga-owned-brief-documents", false, null, false)
        ];
        using var form = new SwitchBranchForm("Switch branch", "Switch 2 repositories to:", branches, _ => "");
        form.Show();
        Application.DoEvents();
        form.Refresh();
        await Verify(form);
    }

    // Repositories with different default branches name each, the most of them first.
    [Test]
    public Task DefaultBranchesNamedWhereTheyDiffer()
    {
        string?[][] defaults =
        [
            ["main"],
            ["master", "develop", "develop", null],
            ["a", "b", "c", "d", "d"],
            [null]
        ];

        return Verify(defaults.ToDictionary(_ => string.Join(", ", _.Select(name => name ?? "(none)")), _ => $"[{CodeMenu.DefaultNames(_)}]"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  main: [ (main)],
                  master, develop, develop, (none): [ (develop, master)],
                  a, b, c, d, d: [ (d, a, b, …)],
                  (none): []
                }
                """);
    }

    static string Branch(string repo) =>
        CodeCommands.Git(repo, "branch", "--show-current").Output.Trim();
}
