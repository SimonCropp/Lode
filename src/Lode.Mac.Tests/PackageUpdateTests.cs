/// <summary>
/// The Code menu's package updates: what each asks the core to do, on which folders, and what
/// Preview NuGet Updates lists and makes of what is ticked. NuGet and npm's registry are a
/// test's own here, as neither is to be asked by a test.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class PackageUpdateTests
{
    static DateTimeOffset now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task UpdateNugetsUpdatesTheFolderShown()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);

        window.Run(Browser.Command.UpdateNugets);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"nuget: {window.Root}"]);
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Update NuGets");
        await Assert.That(window.Status).IsEqualTo("Update NuGets done");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task AndBuildBuildsOnceTheyAreUpdated()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);

        window.Run(Browser.Command.UpdateNugetsAndBuild);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"nuget and build: {window.Root}"]);
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Update NuGets and build");
    }

    [Test]
    public async Task TheFoldersPickedAreWhatIsUpdated()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);
        window.Click("docs");
        window.Click("repo", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.UpdateNpm);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"npm: {Path.Combine(window.Root, "docs")}, {Path.Combine(window.Root, "repo")}"]);
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Update npm packages");
    }

    [Test]
    public async Task UpdateNpmAndBuildSaysSo()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);

        window.Run(Browser.Command.UpdateNpmAndBuild);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"npm and build: {window.Root}"]);
        await Assert.That(window.Status).IsEqualTo("Update npm packages and build done");
    }

    [Test]
    public async Task ARepositoryExcludedFromPackageUpdatesIsAskedAboutFirst()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);
        Exclude(window, "repo");
        window.Click("repo", clicks: 2);

        window.Run(Browser.Command.UpdateNugets);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “repo” is excluded from package updates"]);
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Cancel | Preview… | Update Anyway"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("Update NuGets would update it this once. It stays excluded.");
        await Assert.That(ran).IsEmpty();
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task UpdateAnywayUpdatesItThisOnce()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);
        Exclude(window, "repo");
        window.Click("repo", clicks: 2);
        window.Head.AskAnswers.Enqueue(2);

        window.Run(Browser.Command.UpdateNugets);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"nuget: {Path.Combine(window.Root, "repo")}"]);
        await Assert.That(window.Settings.PackageUpdateExclusions).IsEquivalentTo(["repo"]);
    }

    [Test]
    public async Task WithOthersPickedTheExcludedCanBeLeftOut()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);
        Exclude(window, "repo");
        window.Click("docs");
        window.Click("repo", modifiers: InputModifiers.Command);
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.UpdateNpm);
        await window.GitDone();

        // npm has no preview to offer.
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Cancel | Leave It Out | Update Anyway"]);
        await Assert.That(ran).IsEquivalentTo([$"npm: {Path.Combine(window.Root, "docs")}"]);
    }

    [Test]
    public async Task PreviewListsTheUpdatesFoundUnderTheirFiles()
    {
        using var window = TestWindow.Open();
        Fake(window, Found(window));

        window.Run(Browser.Command.PreviewNugets);

        await Assert.That(window.Picker()).IsEqualTo(
            $"""
                   Update NuGet Packages in “{Path.GetFileName(window.Root)}”
                   [magnifyingglass]  Filter updates
                   src/Directory.Packages.props
                 > [checkmark]  Polyfill  9.0.0 → 9.1.0  12 days ago
                   Verify  33.8.0 → 33.9.0  2 hours ago
                   .config/dotnet-tools.json
                   dotnet-ef  9.0.0 → 10.0.0  Unknown
                   Tick All  Minimum Age: 1 day  Build Afterwards: Off  Cancel  Update 1
                 """.Replace("\r\n", "\n"));
        await Assert.That(ActionLog.Entries[0].State).IsEqualTo(ActionLog.State.Running);
    }

    [Test]
    public async Task ThoseTickedAreMadeAtTheVersionsFound()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);

        window.Click("Update 1");
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"preview: {window.Root}", $"apply: Polyfill 9.1.0 in {window.Root}"]);
        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(window.Status).IsEqualTo("Update NuGets done");
    }

    [Test]
    public async Task OneTickedThoughTooNewIsWarnedOfAndStillMade()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);

        window.Click("Verify");

        await Assert.That(window.Picker()).Contains("Verify is ticked though its version hasn’t reached its minimum publish age.");

        window.Click("Update 2");
        await window.GitDone();

        await Assert.That(ran[^1]).IsEqualTo($"apply: Polyfill 9.1.0, Verify 33.9.0 in {window.Root}");
    }

    [Test]
    public async Task TickAllTicksEveryOneThenNone()
    {
        using var window = TestWindow.Open();
        Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);

        window.Click("Tick All");

        await Assert.That(window.Picker()).Contains("Untick All  Minimum Age: 1 day  Build Afterwards: Off  Cancel  Update 3");
        await Assert.That(window.Picker()).Contains("Ticked though their versions haven’t reached their minimum publish age: Verify, dotnet-ef.");

        window.Click("Untick All");

        await Assert.That(window.Picker()).EndsWith("  Tick All  Minimum Age: 1 day  Build Afterwards: Off  Cancel  Update");
    }

    [Test]
    public async Task TheMinimumAgePickedTicksThemAgainAndIsKept()
    {
        using var window = TestWindow.Open();
        Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);
        window.Head.MenuAnswers.Enqueue(1);

        window.Click("Minimum Age: 1 day");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: None | 1 day (ticked) | 2 days | 3 days | 7 days | 14 days | 30 days"]);
        await Assert.That(window.Settings.NuGetMinPublishAgeHours).IsEqualTo(0);
        await Assert.That(window.Picker()).Contains("[checkmark]  Verify");
        await Assert.That(window.Picker()).Contains("[checkmark]  dotnet-ef");
        await Assert.That(window.Picker()).Contains("Minimum Age: None  Build Afterwards: Off  Cancel  Update 3");
    }

    [Test]
    public async Task BuildAfterwardsIsPassedOnWithWhatIsTicked()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);

        window.Click("Build Afterwards: Off");
        await Assert.That(window.Picker()).Contains("Build Afterwards: On");
        window.Click("Update 1");
        await window.GitDone();

        await Assert.That(ran[^1]).IsEqualTo($"apply and build: Polyfill 9.1.0 in {window.Root}");
    }

    [Test]
    public async Task ThePreviewClosedMakesNoUpdate()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);

        window.Key(KeyCodes.Escape);
        await window.GitDone();

        await Assert.That(ran).IsEquivalentTo([$"preview: {window.Root}"]);
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("Cancelled");
    }

    [Test]
    public async Task WithNoUpdatesFoundNothingIsAsked()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window);

        window.Run(Browser.Command.PreviewNugets);
        await window.GitDone();

        await Assert.That(window.Browser.Picking).IsFalse();
        await Assert.That(ran).IsEquivalentTo([$"preview: {window.Root}"]);
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("Nothing to update");
    }

    [Test]
    public async Task PreviewFromTheExcludedQuestionListsThatRepositorys()
    {
        using var window = TestWindow.Open();
        var ran = Fake(window, Found(window));
        Exclude(window, "repo");
        window.Click("repo", clicks: 2);
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.UpdateNugetsAndBuild);

        await Assert.That(ran).IsEquivalentTo([$"preview: {Path.Combine(window.Root, "repo")}"]);

        // Asked for with a build, building afterwards starts on.
        await Assert.That(window.Picker()).Contains("Build Afterwards: On");
    }

    [Test]
    public async Task TheUpdatesOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        Fake(window, Found(window));
        window.Run(Browser.Command.PreviewNugets);
        window.Click("Verify");

        await Verify(window.Svg(), "svg");
    }

    // Three updates in two files: one long published, one two hours ago, and a tool whose
    // source doesn't say when.
    internal static List<PackageChange> Found(TestWindow window) =>
    [
        Change(window, PackageChangeKind.Version, "src/Directory.Packages.props", "Polyfill", "9.0.0", "9.1.0", now.AddDays(-12)),
        Change(window, PackageChangeKind.Version, "src/Directory.Packages.props", "Verify", "33.8.0", "33.9.0", now.AddHours(-2)),
        Change(window, PackageChangeKind.Tool, ".config/dotnet-tools.json", "dotnet-ef", "9.0.0", "10.0.0", null)
    ];

    static PackageChange Change(TestWindow window, PackageChangeKind kind, string file, string package, string from, string to, DateTimeOffset? published) =>
        new(kind, Path.Combine(window.Root, file), package, NuGetVersion.Parse(from), NuGetVersion.Parse(to))
        {
            Published = published
        };

    static void Exclude(TestWindow window, string name)
    {
        window.Settings.CodeDirectory = window.Root;
        window.Settings.PackageUpdateExclusions = [name];
    }

    // The window's package commands answered here, each call written down as it is made.
    internal static List<string> Fake(TestWindow window, List<PackageChange>? found = null)
    {
        window.ReadTheLog();
        var ran = new List<string>();
        window.Browser.Packages = new(
            (folders, _, _) =>
            {
                ran.Add($"preview: {string.Join(", ", folders)}");
                return Task.FromResult(new CodeCommands.NugetRun(folders[0], found ?? [], []));
            },
            (folders, picked, _, build, _) =>
            {
                ran.Add($"{Named("apply", build)}: {string.Join(", ", picked.Select(_ => $"{_.Package} {_.To}"))} in {string.Join(", ", folders)}");
                return Task.FromResult(CodeCommands.NugetOutcome(folders[0], picked, []));
            },
            (folders, _, build, _) =>
            {
                ran.Add($"{Named("nuget", build)}: {string.Join(", ", folders)}");
                return Task.FromResult(new ActionLog.Outcome(true, "Nothing to update", ""));
            },
            (folders, _, build, _) =>
            {
                ran.Add($"{Named("npm", build)}: {string.Join(", ", folders)}");
                return Task.FromResult(new ActionLog.Outcome(true, "Nothing to update", ""));
            });
        return ran;

        static string Named(string name, bool build)
        {
            if (build)
            {
                return $"{name} and build";
            }

            return name;
        }
    }
}
