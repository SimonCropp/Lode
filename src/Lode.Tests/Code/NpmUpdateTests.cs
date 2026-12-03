/// <summary>
/// Update npm packages, on package.json files in a folder of their own. The registry's answers
/// are given, and npm is never run for real: it is replaced with what it would say, and what it
/// was asked to do kept.
/// </summary>
[NotInParallel("npm")]
public class NpmUpdateTests
{
    // Each range raised to the newest version, keeping its ^ or ~, in dependencies,
    // devDependencies and optionalDependencies, and nothing else in the file changed, its layout
    // included. A range that isn't a version, or one newer already, is left, as are
    // peerDependencies. Then npm installs, so the lockfile follows.
    [Test]
    public async Task RaisesEachRangeKeepingItsPrefixThenInstalls()
    {
        using var folder = new Folder();
        folder.Repository();
        folder.Write(
            "package.json",
            """
            {
              "name": "site",
              "version": "1.0.0",
              "dependencies": {
                "react":   "^18.2.0",
                "lodash": "~4.17.20",
                "left-pad": "1.1.0",
                "@types/node": "^20.1.0",
                "anything": "*",
                "local": "file:../local"
              },
              "devDependencies": {"vite": "^5.0.0", "ahead": "^9.0.0"},
              "optionalDependencies": {
                "fsevents": "^2.3.2"
              },
              "peerDependencies": {
                "react": "^18.0.0"
              }
            }
            """);
        folder.Write("package-lock.json", "{}");
        var asked = new List<string>();

        var (changes, problems, started) = await Update(
            folder.Root,
            new()
            {
                ["react"] = "19.1.0",
                ["lodash"] = "4.17.21",
                ["left-pad"] = "1.3.0",
                ["@types/node"] = "24.0.3",
                ["vite"] = "7.0.0",
                ["ahead"] = "8.0.0",
                ["fsevents"] = "2.3.3"
            },
            asked);

        await Assert.That(folder.Read("package.json")).IsEqualTo(
            """
            {
              "name": "site",
              "version": "1.0.0",
              "dependencies": {
                "react":   "^19.1.0",
                "lodash": "~4.17.21",
                "left-pad": "1.3.0",
                "@types/node": "^24.0.3",
                "anything": "*",
                "local": "file:../local"
              },
              "devDependencies": {"vite": "^7.0.0", "ahead": "^9.0.0"},
              "optionalDependencies": {
                "fsevents": "^2.3.3"
              },
              "peerDependencies": {
                "react": "^18.0.0"
              }
            }
            """);
        await Assert.That(changes.Select(_ => $"{_.Package}: {_.From} -> {_.To}")).IsEquivalentTo(
        [
            "react: ^18.2.0 -> ^19.1.0",
            "lodash: ~4.17.20 -> ~4.17.21",
            "left-pad: 1.1.0 -> 1.3.0",
            "@types/node: ^20.1.0 -> ^24.0.3",
            "vite: ^5.0.0 -> ^7.0.0",
            "fsevents: ^2.3.2 -> ^2.3.3"
        ], CollectionOrdering.Matching);
        await Assert.That(problems).IsEmpty();
        await Assert.That(asked.Order(StringComparer.Ordinal)).IsEquivalentTo(["@types/node", "ahead", "fsevents", "left-pad", "lodash", "react", "vite"], CollectionOrdering.Matching);
        await Assert.That(started).IsEquivalentTo([$"{folder.Root}> npm.cmd install --no-audit --no-fund"]);
    }

    // A workspace's packages are each updated, and installed once, at the workspace, by the
    // package manager its lockfile is for. They depend on each other by name, which is never
    // asked of the registry.
    [Test]
    public async Task AWorkspaceInstallsOnceByItsLockfilesPackageManager()
    {
        using var folder = new Folder();
        folder.Repository();
        folder.Write("package.json", """{"name": "root", "private": true, "devDependencies": {"typescript": "^5.4.0"}}""");
        folder.Write("pnpm-lock.yaml", "");
        folder.Write("package-lock.json", "{}");
        folder.Write(@"packages\app\package.json", """{"name": "app", "dependencies": {"lib": "^1.0.0", "zod": "^3.22.0"}}""");
        folder.Write(@"packages\lib\package.json", """{"name": "lib", "version": "1.0.0"}""");
        folder.Write(@"packages\lib\node_modules\zod\package.json", """{"name": "zod", "dependencies": {"typescript": "^1.0.0"}}""");
        var asked = new List<string>();

        var (changes, problems, started) = await Update(
            folder.Root,
            new()
            {
                ["typescript"] = "5.8.3",
                ["zod"] = "4.0.5",
                ["lib"] = "9.9.9"
            },
            asked);

        await Assert.That(changes.Select(_ => $"{Path.GetRelativePath(folder.Root, _.File)} {_.Package}: {_.From} -> {_.To}")).IsEquivalentTo(
        [
            "package.json typescript: ^5.4.0 -> ^5.8.3",
            @"packages\app\package.json zod: ^3.22.0 -> ^4.0.5"
        ], CollectionOrdering.Matching);
        await Assert.That(problems).IsEmpty();
        await Assert.That(asked).DoesNotContain("lib");
        await Assert.That(started).IsEquivalentTo([$"{folder.Root}> pnpm.cmd install"]);
    }

    // A package.json with no lockfile, its own or above it in the repository, a test's fixture
    // say, is left as it is, and nothing is asked or installed.
    [Test]
    public async Task APackageWithNoLockfileIsLeft()
    {
        using var folder = new Folder();
        folder.Repository();
        const string fixture = """{"dependencies": {"react": "^16.0.0"}}""";
        folder.Write(@"test\fixtures\package.json", fixture);
        var asked = new List<string>();

        var (changes, problems, started) = await Update(folder.Root, new(), asked);

        await Assert.That(folder.Read(@"test\fixtures\package.json")).IsEqualTo(fixture);
        await Assert.That(changes).IsEmpty();
        await Assert.That(problems).IsEmpty();
        await Assert.That(asked).IsEmpty();
        await Assert.That(started).IsEmpty();
    }

    // With nothing changed, nothing is installed, unless building, which needs what it builds
    // with installed: then each package installs, and runs its build script where it has one.
    [Test]
    public async Task BuildingInstallsAndRunsTheBuildScript()
    {
        using var folder = new Folder();
        folder.Write(@"site\package.json", """{"scripts": {"build": "vite build"}, "dependencies": {"vite": "^7.0.0"}}""");
        folder.Write(@"site\yarn.lock", "");
        folder.Write(@"tool\package.json", """{"dependencies": {"vite": "^7.0.0"}}""");
        folder.Write(@"tool\package-lock.json", "{}");
        var latest = new Dictionary<string, string>
        {
            ["vite"] = "7.0.0"
        };

        var (_, _, notBuilding) = await Update(folder.Root, latest, []);
        var (changes, problems, building) = await Update(folder.Root, latest, [], build: true);

        await Assert.That(notBuilding).IsEmpty();
        await Assert.That(changes).IsEmpty();
        await Assert.That(problems).IsEmpty();
        await Assert.That(building).IsEquivalentTo(
        [
            $@"{folder.Root}\site> yarn.cmd install",
            $@"{folder.Root}\site> yarn.cmd run build",
            $@"{folder.Root}\tool> npm.cmd install --no-audit --no-fund"
        ], CollectionOrdering.Matching);
    }

    // A package the registry hasn't got, a company's own say, is left as it is, saying so,
    // which isn't a failure. An install that fails is, with the end of what it said, and so is
    // a package manager that isn't installed.
    [Test]
    public async Task Problems()
    {
        using var folder = new Folder();
        folder.Write(@"web\package.json", """{"dependencies": {"@contoso/ui": "^1.0.0", "react": "^18.0.0"}}""");
        folder.Write(@"web\package-lock.json", "{}");
        folder.Write(@"app\package.json", """{"dependencies": {"react": "^18.0.0"}}""");
        folder.Write(@"app\bun.lockb", "");

        var (changes, problems, started) = await Update(
            folder.Root,
            new()
            {
                ["react"] = "19.1.0"
            },
            [],
            run: startInfo =>
            {
                if (startInfo.WorkingDirectory.EndsWith("web"))
                {
                    return (1, "npm error code ERESOLVE\nnpm error ERESOLVE unable to resolve dependency tree");
                }

                return (0, "");
            },
            find: program =>
            {
                if (program == "bun")
                {
                    return null;
                }

                return $@"C:\Program Files\nodejs\{program}.cmd";
            });
        var outcome = NpmUpdate.Outcome(folder.Root, changes, problems);

        await Assert.That(started).IsEquivalentTo([$@"{folder.Root}\web> npm.cmd install --no-audit --no-fund"]);
        await Assert.That(outcome.Succeeded).IsFalse();
        await Assert.That(outcome.Summary).IsEqualTo("2 packages updated, 3 problems");
        await Assert.That(outcome.Details.ReplaceLineEndings("\n")).IsEqualTo(
            """
            app\package.json
              react: ^18.0.0 -> ^19.1.0
            web\package.json
              react: ^18.0.0 -> ^19.1.0

            web\package.json: @contoso/ui: not on registry.npmjs.org, so left as it is
            app\package.json: bun isn't installed.
            web\package.json: npm install failed:
            npm error code ERESOLVE
            npm error ERESOLVE unable to resolve dependency tree
            """);
    }

    // Only a package the registry hasn't got is no failure.
    [Test]
    public async Task OnlyANoteSucceeds()
    {
        var outcome = NpmUpdate.Outcome(
            @"C:\Code\Site",
            [],
            [new(@"C:\Code\Site\package.json", "@contoso/ui: not on registry.npmjs.org, so left as it is", false)]);

        await Assert.That(outcome).IsEqualTo(new(true, "Nothing to update, 1 problem", @"package.json: @contoso/ui: not on registry.npmjs.org, so left as it is"));
    }

    // A version, with ^ or ~ or neither, is raised, never lowered; any other range is left.
    [Test]
    [Arguments("^1.2.3", "1.3.0", "^1.3.0")]
    [Arguments("~1.2.3", "2.0.0", "~2.0.0")]
    [Arguments("1.2.3", "1.2.4", "1.2.4")]
    [Arguments("^1.0.0-beta.2", "1.0.0", "^1.0.0")]
    [Arguments("^2.0.0-beta.1", "1.9.0", null)]
    [Arguments("^1.2.3", "1.2.3", null)]
    [Arguments("^2.0.0", "1.9.0", null)]
    [Arguments(">=1.0.0", "2.0.0", null)]
    [Arguments("1.x", "2.0.0", null)]
    [Arguments("^1.2", "2.0.0", null)]
    [Arguments("latest", "2.0.0", null)]
    [Arguments("workspace:^1.0.0", "2.0.0", null)]
    [Arguments("npm:other@^1.0.0", "2.0.0", null)]
    [Arguments("github:owner/repo", "2.0.0", null)]
    public async Task Raised(string range, string latest, string? expected) =>
        await Assert.That(NpmUpdate.Raised(range, latest)).IsEqualTo(expected);

    // A byte order mark is read past, and the range's place is still where it is in the file.
    [Test]
    public async Task ParsedPastAByteOrderMark()
    {
        var json = "\uFEFF{\"name\": \"site\", \"dependencies\": {\"react\": \"^18.2.0\"}}"u8.ToArray();

        var package = NpmUpdate.Parse(json);

        await Assert.That(package.Name).IsEqualTo("site");
        var react = package.Dependencies.Single();
        await Assert.That(react.Name).IsEqualTo("react");
        await Assert.That(System.Text.Encoding.UTF8.GetString(json, react.Start, react.Length)).IsEqualTo("^18.2.0");
    }

    static async Task<(List<NpmUpdate.Change> Changes, List<NpmUpdate.Problem> Problems, List<string> Started)> Update(
        string folder,
        Dictionary<string, string> latest,
        List<string> asked,
        bool build = false,
        Func<ProcessStartInfo, (int, string)>? run = null,
        Func<string, string?>? find = null)
    {
        var previousRun = Npm.Run;
        var previousFind = Npm.Find;
        var started = new List<string>();
        Npm.Find = find ?? (_ => $@"C:\Program Files\nodejs\{_}.cmd");
        Npm.Run = startInfo =>
        {
            started.Add($"{startInfo.WorkingDirectory}> {Path.GetFileName(startInfo.FileName)} {string.Join(' ', startInfo.ArgumentList)}");
            return run?.Invoke(startInfo) ?? (0, "");
        };
        try
        {
            var (changes, problems) = await NpmUpdate.Update(
                folder,
                build,
                null,
                name =>
                {
                    lock (asked)
                    {
                        asked.Add(name);
                    }

                    return Task.FromResult(latest.GetValueOrDefault(name));
                });
            return (changes, problems, started);
        }
        finally
        {
            Npm.Run = previousRun;
            Npm.Find = previousFind;
        }
    }

    sealed class Folder : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("LodeTests.Npm.").FullName;

        // A repository, so a lockfile is looked for no higher than it.
        public void Repository() =>
            Directory.CreateDirectory(Path.Combine(Root, ".git"));

        public void Write(string file, string text)
        {
            var path = Path.Combine(Root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }

        public string Read(string file) =>
            File.ReadAllText(Path.Combine(Root, file));

        public void Dispose() =>
            Directory.Delete(Root, recursive: true);
    }
}
