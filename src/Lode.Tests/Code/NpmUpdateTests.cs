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

    // A package.json saved with a byte order mark still has its build script found, and run.
    [Test]
    public async Task BuildingPastAByteOrderMark()
    {
        using var folder = new Folder();
        folder.Write("package.json", "﻿{\"scripts\": {\"build\": \"vite build\"}}");
        folder.Write("package-lock.json", "{}");

        var (_, problems, started) = await Update(folder.Root, [], [], build: true);

        await Assert.That(problems).IsEmpty();
        await Assert.That(started).IsEquivalentTo(
        [
            $"{folder.Root}> npm.cmd install --no-audit --no-fund",
            $"{folder.Root}> npm.cmd run build"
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
        await Verify(outcome)
            .Snapshot(
                """
                {
                  Succeeded: false,
                  Summary: 2 packages updated, 3 problems,
                  Details:
                app\package.json
                  react: ^18.0.0 -> ^19.1.0
                web\package.json
                  react: ^18.0.0 -> ^19.1.0

                web\package.json: @contoso/ui: not on registry.npmjs.org, so left as it is
                app\package.json: bun isn't installed.
                web\package.json: npm install failed:
                npm error code ERESOLVE
                npm error ERESOLVE unable to resolve dependency tree
                }
                """);
    }

    // An install that fails says the end of what it wrote, where the error is, rather than all
    // of it.
    [Test]
    public async Task AFailedInstallSaysTheEndOfWhatItWrote()
    {
        using var folder = new Folder();
        folder.Write("package.json", """{"scripts": {"build": "vite build"}}""");
        folder.Write("package-lock.json", "{}");
        var output = string.Join('\n', Enumerable.Range(1, 30).Select(_ => $"line {_}"));

        var (_, problems, _) = await Update(folder.Root, [], [], build: true, run: _ => (1, output));

        var expected = string.Join('\n', Enumerable.Range(11, 20).Select(_ => $"line {_}"));
        await Assert.That(problems.Single().Message).IsEqualTo($"npm install failed:\n{expected}");
    }

    // A package.json that isn't JSON is a failure, saying why, and the others are still updated.
    [Test]
    public async Task APackageJsonThatIsNotJsonIsAProblem()
    {
        using var folder = new Folder();
        folder.Repository();
        folder.Write("package-lock.json", "{}");
        folder.Write("package.json", """{"dependencies": {"react": "^18.2.0"}}""");
        folder.Write(@"broken\package.json", """{"dependencies": {"react": """);

        var (changes, problems, _) = await Update(
            folder.Root,
            new()
            {
                ["react"] = "19.1.0"
            },
            []);
        var outcome = NpmUpdate.Outcome(folder.Root, changes, problems);

        await Assert.That(folder.Read("package.json")).IsEqualTo("""{"dependencies": {"react": "^19.1.0"}}""");
        var problem = problems.Single();
        await Assert.That(problem.File).IsEqualTo(folder.At(@"broken\package.json"));
        await Assert.That(problem.IsFailure).IsTrue();
        await Assert.That(outcome.Summary).IsEqualTo("1 package updated, 1 problem");
    }

    // A package the registry couldn't be asked about, the network down say, is a failure, and
    // left as it is, while the others are still raised.
    [Test]
    public async Task ARegistryThatCanNotBeAskedIsAProblem()
    {
        using var folder = new Folder();
        folder.Write("package.json", """{"dependencies": {"react": "^18.2.0", "vite": "^5.0.0"}}""");
        folder.Write("package-lock.json", "{}");
        using var npm = new FakeNpm();

        var (changes, problems) = await NpmUpdate.Update(
            folder.Root,
            false,
            null,
            name =>
            {
                if (name == "react")
                {
                    throw new HttpRequestException("No such host is known.");
                }

                return Task.FromResult<string?>("7.0.0");
            });

        await Assert.That(changes.Select(_ => $"{_.Package}: {_.From} -> {_.To}")).IsEquivalentTo(["vite: ^5.0.0 -> ^7.0.0"]);
        await Assert.That(problems).IsEquivalentTo([new NpmUpdate.Problem(folder.At("package.json"), "react: couldn't ask registry.npmjs.org: No such host is known.", true)]);
    }

    // Several folders are updated in turn, each step reported with which folder of how many it
    // is in, and where in that folder the package is. A fork or a worktree added to a repository
    // among them is skipped.
    [Test]
    public async Task SeveralFoldersAreUpdatedInTurnButAForkOrAWorktree()
    {
        using var folder = new Folder();
        folder.Repository("site");
        folder.Write(@"site\web\package.json", """{"scripts": {"build": "vite build"}}""");
        folder.Write(@"site\web\package-lock.json", "{}");
        folder.Repository("tool");
        folder.Write(@"tool\package.json", "{}");
        folder.Write(@"tool\yarn.lock", "");
        folder.Fork("fork");
        folder.Write(@"fork\package.json", "{}");
        folder.Write(@"fork\package-lock.json", "{}");
        folder.Worktree("tool", "tool-feature");
        folder.Write(@"tool-feature\package.json", "{}");
        folder.Write(@"tool-feature\yarn.lock", "");
        using var npm = new FakeNpm();
        var reports = new Reports();

        var outcome = await NpmUpdate.Update([folder.At("site"), folder.At("tool"), folder.At("fork"), folder.At("tool-feature")], reports, build: true);

        await Assert.That(outcome).IsEqualTo(new(true, "Nothing to update", ""));
        await Assert.That(reports.Items).IsEquivalentTo(
        [
            "1 of 4: web: npm install",
            "1 of 4: web: npm run build",
            "2 of 4: tool: yarn install"
        ], CollectionOrdering.Matching);
        await Assert.That(npm.Started).IsEquivalentTo(
        [
            $@"{folder.Root}\site\web> npm.cmd install --no-audit --no-fund",
            $@"{folder.Root}\site\web> npm.cmd run build",
            $@"{folder.Root}\tool> yarn.cmd install"
        ], CollectionOrdering.Matching);
    }

    // A fork or a worktree added to a repository, found in the folder, is skipped, as Update
    // NuGets skips them. A submodule is no worktree, so is updated.
    [Test]
    public async Task AForkOrAWorktreeFoundInTheFolderIsSkipped()
    {
        using var folder = new Folder();
        folder.Repository("site");
        folder.Write(@"site\package.json", "{}");
        folder.Write(@"site\package-lock.json", "{}");
        folder.Submodule("site", "lib");
        folder.Write(@"site\lib\package.json", "{}");
        folder.Write(@"site\lib\pnpm-lock.yaml", "");
        folder.Fork("fork");
        folder.Write(@"fork\package.json", "{}");
        folder.Write(@"fork\package-lock.json", "{}");
        folder.Repository("tool");
        folder.Write(@"tool\package.json", "{}");
        folder.Write(@"tool\yarn.lock", "");
        folder.Worktree("tool", "tool-feature");
        folder.Write(@"tool-feature\package.json", "{}");
        folder.Write(@"tool-feature\yarn.lock", "");

        var (_, problems, started) = await Update(folder.Root, [], [], build: true);

        await Assert.That(problems).IsEmpty();
        await Assert.That(started).IsEquivalentTo(
        [
            $@"{folder.Root}\site> npm.cmd install --no-audit --no-fund",
            $@"{folder.Root}\site\lib> pnpm.cmd install",
            $@"{folder.Root}\tool> yarn.cmd install"
        ]);
    }

    // A fork or a worktree picked alone is updated, as it was picked.
    [Test]
    public async Task AForkOrAWorktreePickedAloneIsUpdated()
    {
        using var folder = new Folder();
        folder.Fork("fork");
        folder.Write(@"fork\package.json", "{}");
        folder.Write(@"fork\package-lock.json", "{}");
        folder.Repository("tool");
        folder.Worktree("tool", "tool-feature");
        folder.Write(@"tool-feature\package.json", "{}");
        folder.Write(@"tool-feature\yarn.lock", "");

        var (_, _, fork) = await Update(folder.At("fork"), [], [], build: true);
        var (_, _, worktree) = await Update(folder.At("tool-feature"), [], [], build: true);

        await Assert.That(fork).IsEquivalentTo([$@"{folder.Root}\fork> npm.cmd install --no-audit --no-fund"]);
        await Assert.That(worktree).IsEquivalentTo([$@"{folder.Root}\tool-feature> yarn.cmd install"]);
    }

    // A repository excluded from package updates, found in the folder, is left as it is, but one
    // picked, alone or with others, is updated, as what picked it asked first.
    [Test]
    public async Task AnExcludedRepositoryIsLeftUnlessPicked()
    {
        using var folder = new Folder();
        foreach (var name in new[]
                 {
                     "site",
                     @"group\excluded",
                     @"group\tool"
                 })
        {
            folder.Repository(name);
            folder.Write($@"{name}\package.json", "{}");
            folder.Write($@"{name}\package-lock.json", "{}");
        }

        IReadOnlyList<string> excluded = [folder.At(@"group\excluded")];
        using var npm = new FakeNpm();
        async Task<List<string>> Updated(params string[] picked)
        {
            npm.Started.Clear();
            await NpmUpdate.Update([.. picked.Select(folder.At)], build: true, excluded: excluded);
            return [.. npm.Started.Select(_ => Path.GetRelativePath(folder.Root, _[.._.IndexOf('>')]))];
        }

        await Assert.That(await Updated("")).IsEquivalentTo(["site", @"group\tool"]);
        await Assert.That(await Updated("site", "group")).IsEquivalentTo(["site", @"group\tool"]);
        await Assert.That(await Updated(@"group\excluded")).IsEquivalentTo([@"group\excluded"]);
        await Assert.That(await Updated("site", @"group\excluded")).IsEquivalentTo(["site", @"group\excluded"]);
    }

    // A folder whose update fails outright is a problem in that folder, and the others are still
    // updated.
    [Test]
    public async Task AFolderThatFailsLeavesTheOthers()
    {
        using var folder = new Folder();
        foreach (var name in new[]
                 {
                     "broken",
                     "tool"
                 })
        {
            folder.Repository(name);
            folder.Write($@"{name}\package.json", "{}");
            folder.Write($@"{name}\package-lock.json", "{}");
        }

        using var npm = new FakeNpm(startInfo =>
        {
            if (startInfo.WorkingDirectory.EndsWith("broken"))
            {
                throw new InvalidOperationException("Something broke.");
            }

            return (0, "");
        });

        var outcome = await NpmUpdate.Update([folder.At("broken"), folder.At("tool")], build: true);

        await Assert.That(outcome).IsEqualTo(new(false, "Nothing to update, 1 problem", "broken: Something broke."));
        await Assert.That(npm.Started).Contains($@"{folder.Root}\tool> npm.cmd install --no-audit --no-fund");
    }

    // One folder whose update fails outright says why.
    [Test]
    public async Task AFolderThatFailsAloneSaysWhy()
    {
        using var folder = new Folder();
        folder.Write("package.json", "{}");
        folder.Write("package-lock.json", "{}");
        using var npm = new FakeNpm(_ => throw new InvalidOperationException("Something broke."));

        var outcome = await NpmUpdate.Update([folder.Root], build: true);

        await Assert.That(outcome).IsEqualTo(new(false, "Failed", "Something broke."));
    }

    // Only a package the registry hasn't got is no failure.
    [Test]
    public async Task OnlyANoteSucceeds()
    {
        var outcome = NpmUpdate.Outcome(
            @"C:\Code\Site",
            [],
            [new(@"C:\Code\Site\package.json", "@contoso/ui: not on registry.npmjs.org, so left as it is", false)]);

        await Assert.That(outcome).IsEqualTo(new(true, "Nothing to update, 1 problem", "package.json: @contoso/ui: not on registry.npmjs.org, so left as it is"));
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
        await Assert.That(Encoding.UTF8.GetString(json, react.Start, react.Length)).IsEqualTo("^18.2.0");
    }

    static async Task<(List<NpmUpdate.Change> Changes, List<NpmUpdate.Problem> Problems, List<string> Started)> Update(
        string folder,
        Dictionary<string, string> latest,
        List<string> asked,
        bool build = false,
        Func<ProcessStartInfo, (int, string)>? run = null,
        Func<string, string?>? find = null,
        IProgress<string>? progress = null)
    {
        using var npm = new FakeNpm(run, find);
        var (changes, problems) = await NpmUpdate.Update(
            folder,
            build,
            progress,
            name =>
            {
                lock (asked)
                {
                    asked.Add(name);
                }

                return Task.FromResult(latest.GetValueOrDefault(name));
            });
        return (changes, problems, npm.Started);
    }

    /// <summary>
    /// npm replaced, while it is in use, with what it would say, keeping what it was asked to do.
    /// </summary>
    sealed class FakeNpm : IDisposable
    {
        Func<ProcessStartInfo, (int, string)> previousRun = Npm.Run;
        Func<string, string?> previousFind = Npm.Find;

        public List<string> Started { get; } = [];

        public FakeNpm(Func<ProcessStartInfo, (int, string)>? run = null, Func<string, string?>? find = null)
        {
            Npm.Find = find ?? (_ => $@"C:\Program Files\nodejs\{_}.cmd");
            Npm.Run = startInfo =>
            {
                lock (Started)
                {
                    Started.Add($"{startInfo.WorkingDirectory}> {Path.GetFileName(startInfo.FileName)} {string.Join(' ', startInfo.ArgumentList)}");
                }

                return run?.Invoke(startInfo) ?? (0, "");
            };
        }

        public void Dispose()
        {
            Npm.Run = previousRun;
            Npm.Find = previousFind;
        }
    }

    // Kept as they are reported, on the thread that reports them, rather than posted elsewhere
    // as Progress does.
    sealed class Reports : IProgress<string>
    {
        public List<string> Items { get; } = [];

        public void Report(string value)
        {
            lock (Items)
            {
                Items.Add(value);
            }
        }
    }

    sealed class Folder : IDisposable
    {
        public string Root { get; } = Directory.CreateTempSubdirectory("LodeTests.Npm.").FullName;

        // A repository, so a lockfile is looked for no higher than it.
        public void Repository(string folder = "") =>
            Directory.CreateDirectory(Path.Combine(Root, folder, ".git"));

        // A repository with an upstream, as a fork has.
        public void Fork(string folder) =>
            Write(
                Path.Combine(folder, @".git\config"),
                """
                [remote "upstream"]
                	url = https://example.com/upstream.git
                """);

        // A worktree added to the repository in main, laid out as git worktree add lays one out.
        public void Worktree(string main, string folder)
        {
            var git = Path.Combine(Root, main, ".git", "worktrees", folder);
            Write(Path.Combine(git, "commondir"), @"..\..");
            Write(Path.Combine(folder, ".git"), $"gitdir: {git}");
        }

        // A submodule of the repository in main, laid out as git submodule update lays one out.
        public void Submodule(string main, string folder)
        {
            Write(Path.Combine(main, ".git", "modules", folder, "config"), "");
            Write(Path.Combine(main, folder, ".git"), $"gitdir: ../.git/modules/{folder}");
        }

        public string At(string folder) =>
            Path.Combine(Root, folder);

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
