using static CodeCommandsTests;

/// <summary>
/// Repositories excluded from package updates: how the settings keep them, when the right-click
/// menu offers it, and that Update NuGets and its preview leave them, found in the folder updated,
/// as they are, against a local feed in the temp folder. What picking one itself asks is in
/// <see cref="CodeMenuActionsTests"/>, and npm's side of it in <see cref="NpmUpdateTests"/>.
/// </summary>
public class PackageUpdateExclusionTests
{
    // Kept by where each is in the code folder, so they are still excluded once it has moved, and
    // however typed: with either slash, one at the end, or in another case. Excluded twice, one is
    // kept once, and let back in, it is gone however it was typed.
    [Test]
    public async Task KeptByWhereTheyAreInTheCodeFolder()
    {
        var settings = new Settings
        {
            CodeDirectory = @"C:\Code",
            PackageUpdateExclusions = ["libraries/Verify/", " Lode "]
        };

        var typed = settings.ExcludedFromPackageUpdates();
        settings.ExcludeFromPackageUpdates(@"C:\Code\Libraries\Verify", true);
        settings.ExcludeFromPackageUpdates(@"C:\Code\PackageUpdate", true);
        settings.ExcludeFromPackageUpdates(@"C:\Code\lode", false);
        var kept = settings.PackageUpdateExclusions.ToList();
        settings.CodeDirectory = @"D:\Moved";
        var moved = settings.ExcludedFromPackageUpdates();
        settings.CodeDirectory = null;

        await Assert.That(typed).IsEquivalentTo([@"C:\Code\libraries\Verify", @"C:\Code\Lode"], CollectionOrdering.Matching);
        await Assert.That(kept).IsEquivalentTo([@"Libraries\Verify", "PackageUpdate"], CollectionOrdering.Matching);
        await Assert.That(moved).IsEquivalentTo([@"D:\Moved\Libraries\Verify", @"D:\Moved\PackageUpdate"], CollectionOrdering.Matching);
        await Assert.That(settings.ExcludedFromPackageUpdates()).IsEmpty();
    }

    // Offered for repositories themselves, not a folder in one, nor one only holding them. Ticked
    // once every one picked is excluded, and greyed out where a folder holding it is what is.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task OfferedForRepositoriesThemselves()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("One", "src"));
        Directory.CreateDirectory(code.At("Two", ".git"));
        Directory.CreateDirectory(code.At("Group", "Three", ".git"));
        var settings = new Settings
        {
            CodeDirectory = code.Root,
            PackageUpdateExclusions = ["One", "Group"]
        };
        using var owner = new Control();
        string Offered(params string[] folders)
        {
            var command = CodeMenu.Commands(owner, settings, folders).SingleOrDefault(_ => _?.Id == "excludeFromPackageUpdates");
            return command switch
            {
                null => "no",
                {Checked: true, Enabled: false} => "ticked, greyed out",
                {Checked: true} => "ticked",
                _ => "yes"
            };
        }

        await Verify(
                new Dictionary<string, string>
                {
                    ["an excluded repository"] = Offered(code.At("One")),
                    ["another"] = Offered(code.At("Two")),
                    ["both"] = Offered(code.At("One"), code.At("Two")),
                    ["one in an excluded folder"] = Offered(code.At("Group", "Three")),
                    ["a folder in a repository"] = Offered(code.At("One", "src")),
                    ["the code folder"] = Offered(code.Root)
                })
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  an excluded repository: ticked,
                  another: yes,
                  both: yes,
                  one in an excluded folder: ticked, greyed out,
                  a folder in a repository: no,
                  the code folder: no
                }
                """);
    }

    // Clicked, the repository is excluded, and clicked again, no longer. With one of two excluded
    // both are, then neither. Not offered with both package managers left out in Options.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task ClickingItExcludesThenLetsBackIn()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("Two", ".git"));
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        List<string> Click(params string[] folders)
        {
            CodeMenu.Commands(owner, settings, folders).Single(_ => _?.Id == "excludeFromPackageUpdates")!.Action();
            return [.. settings.PackageUpdateExclusions];
        }

        var one = Click(code.At("One"));
        var both = Click(code.At("One"), code.At("Two"));
        var neither = Click(code.At("One"), code.At("Two"));
        settings.NuGetIntegration = false;
        var withNpm = settings.Offers("excludeFromPackageUpdates");
        settings.NpmIntegration = false;

        await Assert.That(one).IsEquivalentTo(["One"]);
        await Assert.That(both).IsEquivalentTo(["One", "Two"]);
        await Assert.That(neither).IsEmpty();
        await Assert.That(withNpm).IsTrue();
        await Assert.That(settings.Offers("excludeFromPackageUpdates")).IsFalse();
    }

    // Run on a folder holding them, everything else is updated, however deep: the folder is gone
    // through around them, a fork found still skipped.
    [Test]
    public async Task FoundInTheFolderTheyAreLeft()
    {
        using var code = new Scratch();
        await Repository(code, "Lode");
        await Repository(code, @"Group\Verify");
        await Repository(code, "Excluded");
        await Repository(code, @"Group\Excluded");
        var fork = await Repository(code, "Fork");
        await File.WriteAllTextAsync(Path.Combine(fork, ".git", "config"), "[remote \"upstream\"]");
        IReadOnlyList<string> excluded = [code.At("Excluded"), code.At("Group", "Excluded")];

        var preview = await CodeCommands.PreviewNugets([code.Root], excluded: excluded);
        var outcome = await CodeCommands.UpdateNugets([code.Root], excluded: excluded);

        await Assert.That(preview.Folder).IsEqualTo(code.Root);
        await Assert.That(preview.Changes.Select(_ => code.Relative(_.File)).Distinct())
            .IsEquivalentTo(["Group/Verify/Directory.Packages.props", "Lode/Directory.Packages.props"]);
        await Assert.That(outcome.Summary).IsEqualTo("4 packages updated");
        await Assert.That(Updated(code)).IsEquivalentTo(["Group/Verify", "Lode"]);
    }

    // One in a repository that isn't excluded, a submodule say, can't be gone around, as the
    // repository's solutions are found from its root, nor can one beside a solution in no
    // repository: what is found in it is left out instead. As in any update, a version that hasn't
    // reached nuget.config's minimum publish age, Beta's 6 hours old, isn't moved to.
    [Test]
    public async Task InARepositoryTheyAreLeft()
    {
        using var code = new Scratch();
        await Repository(code, "Lode", minPublishAgeHours: 48);
        await Repository(code, @"Lode\src\Submodule", minPublishAgeHours: 48);
        IReadOnlyList<string> excluded = [code.At("Lode", "src", "Submodule")];

        var preview = await CodeCommands.PreviewNugets([code.At("Lode")], excluded: excluded);
        var outcome = await CodeCommands.UpdateNugets([code.At("Lode")], excluded: excluded);

        await Assert.That(preview.Changes.Select(_ => code.Relative(_.File)).Distinct()).IsEquivalentTo(["Lode/Directory.Packages.props"]);
        await Assert.That(outcome).IsEqualTo(new(true, "1 package updated", "Directory.Packages.props\n  Alpha: 1.0.0 -> 2.0.0".ReplaceLineEndings()));
        await Assert.That(Updated(code)).IsEquivalentTo(["Lode"]);
    }

    [Test]
    public async Task BesideASolutionInNoRepositoryTheyAreLeft()
    {
        using var code = new Scratch();
        await NugetPreviewTests.Solution(code, name: "Group");
        await Repository(code, @"Group\Lode");
        await Repository(code, @"Group\Excluded");

        var outcome = await CodeCommands.UpdateNugets([code.Root], excluded: [code.At("Group", "Excluded")]);

        await Assert.That(outcome.Summary).IsEqualTo("4 packages updated");
        await Assert.That(Updated(code)).IsEquivalentTo(["Group", "Group/Lode"]);
    }

    // Picked itself, alone or with others, it is updated, as what picked it asked first. So it is
    // picked with a folder holding it, which, run over, leaves it.
    [Test]
    public async Task PickedItIsUpdated()
    {
        using var code = new Scratch();
        await Repository(code, "Lode");
        await Repository(code, @"Group\Verify");
        await Repository(code, @"Group\Excluded");
        IReadOnlyList<string> excluded = [code.At("Group", "Excluded")];

        var alone = await CodeCommands.UpdateNugets([code.At("Group", "Excluded")], excluded: excluded);
        var updated = Updated(code);
        await Repository(code, @"Group\Excluded");
        var together = await CodeCommands.UpdateNugets([code.At("Group"), code.At("Group", "Excluded")], excluded: excluded);

        await Assert.That(alone.Summary).IsEqualTo("2 packages updated");
        await Assert.That(updated).IsEquivalentTo(["Group/Excluded"]);
        await Assert.That(together.Summary).IsEqualTo("4 packages updated");
        await Assert.That(Updated(code)).IsEquivalentTo(["Group/Excluded", "Group/Verify"]);
    }

    // A folder that isn't there fails as it does with nothing excluded.
    [Test]
    public async Task AFolderNotThereFails()
    {
        using var code = new Scratch();
        var missing = code.At("Missing");

        var outcome = await CodeCommands.UpdateNugets([missing], excluded: [code.At("Missing", "Excluded")]);

        await Assert.That(outcome).IsEqualTo(new(false, "Failed", $"Target directory does not exist: {missing}"));
    }

    // A repository, as far as finding one goes, with a solution two packages behind.
    static async Task<string> Repository(Scratch code, string name, int? minPublishAgeHours = null)
    {
        var repo = await NugetPreviewTests.Solution(code, minPublishAgeHours, name);
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        return repo;
    }

    // The solutions moved to Alpha's newest version, by folder.
    static List<string> Updated(Scratch code) =>
        Directory
            .EnumerateFiles(code.Root, "Directory.Packages.props", SearchOption.AllDirectories)
            .Where(_ => File.ReadAllText(_).Contains("Include=\"Alpha\" Version=\"2.0.0\""))
            .Select(_ => code.Relative(Path.GetDirectoryName(_)!))
            .ToList();
}
