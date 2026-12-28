/// <summary>
/// The git commands, run for real against throwaway repositories in the temp folder. A bare
/// repository stands in for origin, so nothing leaves the machine.
/// </summary>
public class CodeCommandsTests
{
    [Test]
    public async Task FindsReposUpToTwoLevelsDown()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("Group", "Two", ".git"));
        Directory.CreateDirectory(code.At("Group", "Deeper", "Three", ".git"));
        Directory.CreateDirectory(code.At("NotARepo"));
        Directory.CreateDirectory(code.At("Worktree"));
        await File.WriteAllTextAsync(code.At("Worktree", ".git"), "gitdir: elsewhere");

        var repos = CodeCommands.FindRepos(code.Root);

        await Assert.That(repos.Select(code.Relative)).IsEquivalentTo(["Group/Two", "One", "Worktree"]);
    }

    [Test]
    public async Task ARepoIsJustItself()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("One", "Nested", ".git"));

        var repos = CodeCommands.FindRepos(code.At("One"));

        await Assert.That(repos.Select(code.Relative)).IsEquivalentTo(["One"]);
    }

    // A folder inside a repository, src say, is that repository, as far up as the code folder:
    // not one above it, such as a home folder kept in git.
    [Test]
    public async Task AFolderInARepoIsThatRepo()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("One", "src", "Inner", ".git"));
        Directory.CreateDirectory(code.At("Code", "Two", "src"));
        Directory.CreateDirectory(code.At(".git"));

        var inRepo = CodeCommands.FindRepos(code.At("One", "src"), code.Root);
        var deeper = CodeCommands.FindRepos(code.At("One", "src", "Inner", "lib"), code.Root);
        var aboveTheCodeFolder = CodeCommands.FindRepos(code.At("Code", "Two", "src"), code.At("Code"));

        await Verify(
                new
                {
                    inRepo = inRepo.Select(code.Relative),
                    deeper = deeper.Select(code.Relative),
                    aboveTheCodeFolder
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  inRepo: [
                    One
                  ],
                  deeper: [
                    One/src/Inner
                  ],
                  aboveTheCodeFolder: []
                }
                """);
    }

    // Several folders: the repositories of each, once each, in order.
    [Test]
    public async Task FindsReposAcrossFolders()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("Group", "Two", ".git"));
        Directory.CreateDirectory(code.At("Group", "Three", ".git"));

        var repos = CodeCommands.FindRepos([code.At("One"), code.At("Group"), code.At("Group", "Two")]);

        await Assert.That(repos.Select(code.Relative)).IsEquivalentTo(["Group/Three", "Group/Two", "One"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task OutermostLeavesOutFoldersInsideOthers()
    {
        var folders = CodeCommands.Outermost([@"C:\Code\Lode", @"C:\Code\Lode\src", @"C:\Code\Lodestar", @"C:\Code\lode"]);

        await Assert.That(folders).IsEquivalentTo([@"C:\Code\Lode", @"C:\Code\Lodestar"], CollectionOrdering.Matching);
    }

    [Test]
    public Task CommonFolderHoldsThemAll() =>
        Verify(
                new
                {
                    siblings = CodeCommands.CommonFolder([@"C:\Code\One", @"C:\Code\Two"]),
                    oneDeeper = CodeCommands.CommonFolder([@"C:\Code\One", @"C:\Code\Group\Two"]),
                    bothDeeper = CodeCommands.CommonFolder([@"C:\Code\Group\One", @"C:\Code\Group\Two"])
                })
            .Snapshot(
                """
                {
                  siblings: C:\Code,
                  oneDeeper: C:\Code,
                  bothDeeper: C:\Code\Group
                }
                """);

    // The files as they were go to the Recycle Bin first, here a stand-in, the changed one and
    // the new one, so either can be got back.
    [Test]
    public async Task DiscardRestoresAndCleans()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "new");
        var bin = new Bin(code);

        var results = await CodeCommands.Discard(CodeCommands.DiscardTargets([repo]), bin.Recycle);

        await Verify(
                new
                {
                    result = results.Single(),
                    files = Files(repo),
                    recycled = bin.Contents()
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Moved 2 files as they were to the Recycle Bin
                HEAD is now at {Sha} Initial
                  },
                  files: {
                    tracked.txt: original
                  },
                  recycled: {
                    Repo/tracked.txt: changed,
                    Repo/untracked.txt: new
                  }
                }
                """);
    }

    // Every uncommitted change, as its prompt says: staged ones too, which the next Push would
    // otherwise commit, and untracked folders as well as files, each file going to the Recycle
    // Bin. Not what git ignores.
    [Test]
    public async Task DiscardTakesStagedChangesAndUntrackedFolders()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "ignored.txt");
        Scratch.Git(repo, "add", ".gitignore");
        Scratch.Git(repo, "commit", "-m", "Ignore");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "staged");
        await File.WriteAllTextAsync(Path.Combine(repo, "added.txt"), "added");
        Scratch.Git(repo, "add", ".");
        Directory.CreateDirectory(Path.Combine(repo, "folder"));
        await File.WriteAllTextAsync(Path.Combine(repo, "folder", "untracked.txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(repo, "ignored.txt"), "kept");
        var bin = new Bin(code);

        var results = await CodeCommands.Discard(CodeCommands.DiscardTargets([repo]), bin.Recycle);

        await Verify(
                new
                {
                    result = results.Single(),
                    files = Files(repo),
                    folderKept = Directory.Exists(Path.Combine(repo, "folder")),
                    recycled = bin.Contents()
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Moved 3 files as they were to the Recycle Bin
                HEAD is now at {Sha} Ignore
                Removing folder/
                  },
                  files: {
                    .gitignore: ignored.txt,
                    ignored.txt: kept,
                    tracked.txt: original
                  },
                  folderKept: false,
                  recycled: {
                    Repo/added.txt: added,
                    Repo/folder/untracked.txt: new,
                    Repo/tracked.txt: staged
                  }
                }
                """);
    }

    // What git says it removed is named as it is, letters beyond ASCII too, which git otherwise
    // writes in quotes, each of their bytes in octal: here the folder left once its file has
    // gone to the Recycle Bin, in a repository discarded whole, and in a folder of one.
    [Test]
    public async Task DiscardNamesWhatItRemovesAsItIs()
    {
        using var code = new Scratch();
        var whole = code.CreateRepo("Whole");
        var part = code.CreateRepo("Part");
        Directory.CreateDirectory(Path.Combine(whole, "été"));
        await File.WriteAllTextAsync(Path.Combine(whole, "été", "untracked.txt"), "new");
        var inside = Path.Combine(part, "inside");
        Directory.CreateDirectory(Path.Combine(inside, "été"));
        await File.WriteAllTextAsync(Path.Combine(inside, "kept.txt"), "original");
        Scratch.Git(part, "add", ".");
        Scratch.Git(part, "commit", "-m", "Inside");
        await File.WriteAllTextAsync(Path.Combine(inside, "été", "untracked.txt"), "new");
        var bin = new Bin(code);

        var results = await CodeCommands.Discard(CodeCommands.DiscardTargets([whole, inside], code.Root), bin.Recycle);

        await Assert.That(results.Select(_ => _.Succeeded)).IsEquivalentTo([true, true]);
        await Assert.That(results.Single(_ => _.Repo == whole).Output).EndsWith("Removing été/");
        await Assert.That(results.Single(_ => _.Repo == part).Output).EndsWith("Removing été/");
    }

    // A folder whose every file is new, and staged, is gone once they are put back, as git
    // leaves no empty folder: there is nothing left in it to clean, and no folder to run git
    // in. Git was run there all the same, which can't start in a folder that isn't there, so
    // the discard was said to have failed, and the folder picked beside it was left uncleaned.
    [Test]
    public async Task DiscardingAFolderOfOnlyNewFiles()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var added = Path.Combine(repo, "src", "New");
        var beside = Path.Combine(repo, "docs");
        Directory.CreateDirectory(added);
        Directory.CreateDirectory(beside);
        await File.WriteAllTextAsync(Path.Combine(beside, "kept.txt"), "original");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "Docs");
        await File.WriteAllTextAsync(Path.Combine(added, "one.txt"), "one");
        await File.WriteAllTextAsync(Path.Combine(added, "two.txt"), "two");
        Scratch.Git(repo, "add", ".");
        await File.WriteAllTextAsync(Path.Combine(beside, "new.txt"), "new");
        var bin = new Bin(code);

        var targets = CodeCommands.DiscardTargets([added, beside], code.Root);
        var results = await CodeCommands.Discard(targets, bin.Recycle);

        await Verify(
                new
                {
                    result = results.Single(),
                    files = Files(repo),
                    addedKept = Directory.Exists(added),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output: Moved 3 files as they were to the Recycle Bin
                  },
                  files: {
                    docs/kept.txt: original,
                    tracked.txt: original
                  },
                  addedKept: false,
                  status:
                }
                """);
    }

    // A folder inside a repository is discarded alone, as Purge purges it alone: what is
    // changed, staged, or new in it, each file as it was going to the Recycle Bin first. The
    // changes in the folder beside it stay as they are, staged ones staged.
    [Test]
    public async Task DiscardingAFolderInARepo()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var one = Path.Combine(repo, "src", "One");
        var two = Path.Combine(repo, "src", "Two");
        Directory.CreateDirectory(one);
        Directory.CreateDirectory(two);
        await File.WriteAllTextAsync(Path.Combine(one, "one.txt"), "original");
        await File.WriteAllTextAsync(Path.Combine(two, "two.txt"), "original");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "Folders");
        await File.WriteAllTextAsync(Path.Combine(one, "one.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(one, "added.txt"), "added");
        await File.WriteAllTextAsync(Path.Combine(two, "two.txt"), "changed");
        Scratch.Git(repo, "add", ".");
        await File.WriteAllTextAsync(Path.Combine(one, "new.txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(two, "new.txt"), "new");
        var bin = new Bin(code);

        var targets = CodeCommands.DiscardTargets([one], code.Root);
        var results = await CodeCommands.Discard(targets, bin.Recycle);

        await Verify(
                new
                {
                    question = CodeMenu.DiscardQuestion(targets),
                    result = results.Single(),
                    files = Files(repo),
                    status = Scratch.Git(repo, "status", "--porcelain"),
                    recycled = bin.Contents()
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  question:
                Discard every uncommitted change, and delete untracked files, in src\One in Repo?

                The files as they are now go to the Recycle Bin.,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output: Moved 3 files as they were to the Recycle Bin
                  },
                  files: {
                    src/One/one.txt: original,
                    src/Two/new.txt: new,
                    src/Two/two.txt: changed,
                    tracked.txt: original
                  },
                  status:
                M  src/Two/two.txt
                ?? src/Two/new.txt,
                  recycled: {
                    Repo/src/One/added.txt: added,
                    Repo/src/One/new.txt: new,
                    Repo/src/One/one.txt: changed
                  }
                }
                """);
    }

    // Files that can't all go to the Recycle Bin, one in use say: nothing is discarded, so
    // nothing is lost.
    [Test]
    public async Task DiscardWithoutTheRecycleBinDiscardsNothing()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "new");

        var results = await CodeCommands.Discard(CodeCommands.DiscardTargets([repo]), _ => Task.FromResult(false));

        await Verify(
                new
                {
                    result = results.Single(),
                    files = Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Not all the files could go to the Recycle Bin, so nothing was discarded. Those that went are there, to restore.
                  },
                  files: {
                    tracked.txt: changed,
                    untracked.txt: new
                  }
                }
                """);
    }

    // A folder below the top of a repository is that folder alone, and two in one repository
    // are one discard there, of both; but a folder in a repository picked whole, or in another
    // folder picked, goes with that. A folder holding repositories, as the code folder does, is
    // every one of them, whole.
    [Test]
    public async Task WhatDiscardWorksOn()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One", ".git"));
        Directory.CreateDirectory(code.At("One", "src", "Deep"));
        Directory.CreateDirectory(code.At("One", "tests"));
        Directory.CreateDirectory(code.At("Group", "Two", ".git"));
        Directory.CreateDirectory(code.At("Group", "Two", "src"));
        Directory.CreateDirectory(code.At("Group", "Three", ".git"));

        // Each folder relative to the code folder, which is "".
        List<string> Targets(params string[] folders) =>
            CodeCommands.DiscardTargets([.. folders.Select(_ => code.At(_.Replace('/', '\\')))], code.Root)
                .Select(_ => $"{code.Relative(_.Repo)}: {string.Join(", ", _.Folders.Select(code.Relative))}")
                .ToList();

        await Verify(
                new
                {
                    folder = Targets("One/src"),
                    foldersInOneRepository = Targets("One/src", "One/tests", "One/src/Deep"),
                    inARepositoryPicked = Targets("One/src", "One"),
                    inAFolderPicked = Targets("Group", "Group/Two/src", "One/tests"),
                    codeFolder = Targets(""),
                    // Its question names each folder by where it is in its repository.
                    codeFolderQuestion = CodeMenu.DiscardQuestion(CodeCommands.DiscardTargets([code.Root], code.Root)),
                    foldersQuestion = CodeMenu.DiscardQuestion(CodeCommands.DiscardTargets([code.At("One", "src"), code.At("One", "tests"), code.At("Group", "Two")], code.Root))
                })
            .Snapshot(
                """
                {
                  folder: [
                    One: One/src
                  ],
                  foldersInOneRepository: [
                    One: One/src, One/tests
                  ],
                  inARepositoryPicked: [
                    One: 
                  ],
                  inAFolderPicked: [
                    Group/Three: ,
                    Group/Two: ,
                    One: One/tests
                  ],
                  codeFolder: [
                    Group/Three: ,
                    Group/Two: ,
                    One: 
                  ],
                  codeFolderQuestion:
                Discard every uncommitted change, and delete untracked files, in 3 repositories (Three, Two, One)?

                The files as they are now go to the Recycle Bin.,
                  foldersQuestion:
                Discard every uncommitted change, and delete untracked files, in Two, src in One, tests in One?

                The files as they are now go to the Recycle Bin.
                }
                """);
    }

    // Stands in for the Recycle Bin, so a test run leaves nothing there: each file is moved into
    // a folder of the scratch folder's, under where it was, as the Recycle Bin keeps where each
    // came from.
    internal sealed class Bin(Scratch code)
    {
        public List<string> Recycled { get; } = [];

        public Task<bool> Recycle(IReadOnlyList<string> paths)
        {
            foreach (var path in paths)
            {
                var relative = code.Relative(path);
                Recycled.Add(relative);
                var inBin = code.At("Bin", relative);
                Directory.CreateDirectory(Path.GetDirectoryName(inBin)!);
                File.Move(path, inBin);
            }

            Recycled.Sort(StringComparer.Ordinal);
            return Task.FromResult(true);
        }

        public string Read(string relative) =>
            File.ReadAllText(code.At("Bin", relative));

        // Each file recycled, by where it was, with what it held.
        public Dictionary<string, string> Contents() =>
            Recycled.ToDictionary(_ => _, Read);
    }

    // Each file in a repository but git's own, by where it is in it, with what it holds.
    internal static Dictionary<string, string> Files(string repo) =>
        Directory.EnumerateFiles(repo, "*", SearchOption.AllDirectories)
            .Select(_ => Path.GetRelativePath(repo, _).Replace('\\', '/'))
            .Where(_ => _ != ".git" && !_.StartsWith(".git/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToDictionary(_ => _, _ => File.ReadAllText(Path.Combine(repo, _)));

    // Git waiting on something that never comes, ssh on a passphrase say, is stopped where it
    // is when cancelled, with whatever it started.
    [Test]
    public async Task CancellingStopsGit()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var cancel = new CancelSource(TimeSpan.FromMilliseconds(500));
        var started = Stopwatch.StartNew();

        var result = await Task.Run(
            () => CodeCommands.Git(repo, cancel.Token, network: false, "-c", "alias.hang=!sleep 60", "hang"), cancel.Token);

        await Assert.That(started.Elapsed).IsLessThan(TimeSpan.FromSeconds(20));
        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).EndsWith("Cancelled");
    }

    // A git that changes the repository is not stopped part way, which would leave the index
    // locked: cancelled meanwhile, it finishes, and it is the next one that isn't started.
    [Test]
    public async Task AGitChangingTheRepositoryIsLeftToFinish()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var cancel = new CancelSource(TimeSpan.FromMilliseconds(500));

        var result = await Task.Run(() => CodeCommands.GitToItsEnd(repo, cancel.Token, "-c", "alias.slow=!sleep 2", "slow"), cancel.Token);
        var next = CodeCommands.GitToItsEnd(repo, cancel.Token, "status");

        await Verify(
                new
                {
                    result,
                    next
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                  },
                  next: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Cancelled
                  }
                }
                """);
    }

    // Cancelled, a command goes on to no more repositories.
    [Test]
    public async Task CancelledGoesToNoMoreRepos()
    {
        using var code = new Scratch();
        var one = code.CreateRepo("One");
        var two = code.CreateRepo("Two");
        using var cancel = new CancelSource();

        // Cancelled once the first is done: those running stop, and no more are started.
        string[] repos = [one, two, .. Enumerable.Range(3, CodeCommands.AtOnce).Select(_ => code.CreateRepo($"Repo{_}"))];
        var results = await CodeCommands.Pull(repos, new CancelOnReport(cancel), cancel.Token);

        await Assert.That(results.Count).IsLessThanOrEqualTo(CodeCommands.AtOnce);
        await Assert.That(results.Count).IsLessThan(repos.Length);
    }

    // Cancelled before it starts, it starts nothing, and ends as cancelled.
    [Test]
    public async Task CancelledBeforeStartingStartsNothing()
    {
        using var code = new Scratch();
        var one = code.CreateRepo("One");

        await Assert.ThrowsAsync<TaskCanceledException>(() => CodeCommands.Pull([one], cancel: new(canceled: true)));
    }

    // What git wrote, as a terminal shows it: a line written over is gone, and so is what clears
    // the rest of a terminal's line, as origin's lines end. Each line is reported as it comes,
    // those written over too.
    [Test]
    public async Task ReadReportingKeepsWhatATerminalShows()
    {
        var reported = new List<string>();

        var output = CodeCommands.ReadReporting(
            new StringReader(
                "Cloning into 'Lode'...\n" +
                "remote: Counting objects:  50% (1/2)\e[K\r" +
                "remote: Counting objects: 100% (2/2), done.\e[K\r\n" +
                "Receiving objects:  50% (1/2)\r" +
                "Receiving objects: 100% (2/2), done.\n" +
                "\n" +
                "fatal: the last line"),
            reported.Add);

        await Verify(
                new
                {
                    output,
                    reported
                })
            .Snapshot(
                """
                {
                  output:
                Cloning into 'Lode'...
                remote: Counting objects: 100% (2/2), done.
                Receiving objects: 100% (2/2), done.

                fatal: the last line,
                  reported: [
                    Cloning into 'Lode'...,
                    remote: Counting objects:  50% (1/2),
                    remote: Counting objects: 100% (2/2), done.,
                    Receiving objects:  50% (1/2),
                    Receiving objects: 100% (2/2), done.,
                    fatal: the last line
                  ]
                }
                """);
    }

    // Cancels as soon as progress is reported, on the thread reporting it.
    sealed class CancelOnReport(CancelSource cancel) : IProgress<string>
    {
        public void Report(string value) =>
            cancel.Cancel();
    }

    // Each way Lode runs git closes the pipes it read git from once it has. Its error stream,
    // read without waiting, was held by what read it, so never finalized, and every git left a
    // handle open for as long as Lode ran. The handles counted are the whole process's, so
    // nothing else runs meanwhile.
    [Test]
    [NotInParallel]
    public async Task RunningGitLeavesNoHandleOpen()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var file = code.At("file");
        string[] head = ["rev-parse", "HEAD"];
        var reported = new List<string>();

        var git = HandlesLeft(() => CodeCommands.Git(repo, Cancel.None, network: false, head));
        var reporting = HandlesLeft(() => CodeCommands.Git(repo, Cancel.None, network: false, reported.Add, head));
        var output = HandlesLeft(() => CodeCommands.GitOutput(repo, Cancel.None, head));
        var toFile = HandlesLeft(() => CodeCommands.GitToFile(repo, file, Cancel.None, "show", "HEAD:tracked.txt"));
        var scope = HandlesLeft(() => GitScope.List(repo, Cancel.None));

        await Assert.That(git).IsLessThan(leakingRuns / 2);
        await Assert.That(reporting).IsLessThan(leakingRuns / 2);
        await Assert.That(output).IsLessThan(leakingRuns / 2);
        await Assert.That(toFile).IsLessThan(leakingRuns / 2);
        await Assert.That(scope).IsLessThan(leakingRuns / 2);
    }

    // As many as would each leave a handle, were one leaked: few enough to be quick, enough to
    // stand out from what else opens or closes one meanwhile, a thread the thread pool adds say.
    const int leakingRuns = 30;

    // How many more handles the process has once run has run again and again than before.
    static int HandlesLeft(Action run)
    {
        // Once first, for what is only made the first time, a thread to read on say.
        run();
        var before = Handles();
        for (var i = 0; i < leakingRuns; i++)
        {
            run();
        }

        return Handles() - before;
    }

    // Once what is unreachable is finalized, closing the handles it held.
    static int Handles()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        using var process = Process.GetCurrentProcess();
        return process.HandleCount;
    }

    // Git given a long list to answer a line at a time, as cat-file is here, is read while it is
    // written to: written whole first, git stopped reading once what it had written filled its
    // pipe, with no one reading it, and the writing waited on it for good. Stopped after a
    // while, so that such a wait fails rather than never ends.
    [Test]
    public async Task AGitAnsweringALongListIsReadAsItIsWrittenTo()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var head = Scratch.Git(repo, "rev-parse", "HEAD");
        var input = string.Concat(Enumerable.Repeat($"{head}\n", 5000));
        using var cancel = new CancelSource(TimeSpan.FromSeconds(30));

        var read = await Task.Run(() => CodeCommands.GitOutput(repo, cancel.Token, ["cat-file", "--batch-check"], input), cancel.Token);

        await Assert.That(read.Succeeded).IsTrue();
        await Assert.That(read.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length).IsEqualTo(5000);
    }

    // A git that gives up before it has read all it is given, at a line it can't do here, is
    // read as any that failed: what it wrote until then, and why it ended. It was said to have
    // written nothing, with the pipe to it closing given as why.
    [Test]
    public async Task AGitThatGivesUpBeforeReadingItAllIsReadAsFarAsItWrote()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var input = $"HEAD HEAD\nHEAD missing\n{string.Concat(Enumerable.Repeat("HEAD HEAD\n", 20_000))}";

        var read = await Task.Run(() => CodeCommands.GitOutput(repo, Cancel.None, ["merge-tree", "--write-tree", "--no-messages", "--name-only", "--stdin"], input));

        await Assert.That(read.Succeeded).IsFalse();
        await Assert.That(read.ExitCode).IsNotEqualTo(0);
        await Assert.That(read.Error).Contains("missing");
        await Assert.That(BranchCleanup.ParseMerged(read.Output).Count).IsEqualTo(1);
    }

    // Git writing more than is to be read of it, as git show of a file of 200 KB with room for
    // 100 KB, is stopped, nothing it wrote kept, read as UTF-8 or as bytes; what fits is read
    // whole.
    [Test]
    public async Task ReadsNoMoreOfGitThanAsked()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "big.txt"), new string('x', 200_000));
        Scratch.Git(repo, "add", "big.txt");
        Scratch.Git(repo, "commit", "-q", "-m", "Big");
        string[] show = ["show", "HEAD:big.txt"];

        var text = CodeCommands.GitOutput(repo, Cancel.None, show, most: 100_000);
        var bytes = CodeCommands.GitOutput(repo, Cancel.None, show, encoding: Encoding.Latin1, most: 100_000);
        var wholeText = CodeCommands.GitOutput(repo, Cancel.None, show, most: 200_000);
        var wholeBytes = CodeCommands.GitOutput(repo, Cancel.None, show, encoding: Encoding.Latin1, most: 200_000);

        await Verify(
                new
                {
                    text = Read(text),
                    bytes = Read(bytes),
                    wholeText = Read(wholeText),
                    wholeBytes = Read(wholeBytes)
                })
            .Snapshot(
                """
                {
                  text: {
                    TooLong: true,
                    Succeeded: false
                  },
                  bytes: {
                    TooLong: true,
                    Succeeded: false
                  },
                  wholeText: {
                    TooLong: false,
                    Succeeded: true,
                    Length: 200000
                  },
                  wholeBytes: {
                    TooLong: false,
                    Succeeded: true,
                    Length: 200000
                  }
                }
                """);

        // How much was read, rather than all of it.
        static object Read(CodeCommands.GitRead read) =>
            new
            {
                read.TooLong,
                read.Succeeded,
                read.Output.Length
            };
    }

    // Run on a thread whose synchronization context posts back to it, as the UI thread's does,
    // the read of git's error stream ends without being taken back there: the thread waits on
    // what it read meanwhile, so would never take it.
    [Test]
    public async Task RunningGitOnTheUIThreadEnds()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        CodeCommands.GitRead? read = null;
        var thread = new Thread(() =>
        {
            using var context = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(context);
            read = CodeCommands.GitOutput(repo, Cancel.None, ["rev-parse", "HEAD"]);
        })
        {
            // Should it never end, it doesn't keep the run from ending.
            IsBackground = true
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        var ended = thread.Join(TimeSpan.FromSeconds(30));

        await Assert.That(ended).IsTrue();
        await Assert.That(read!.Succeeded).IsTrue();
    }

    // Every git is told ssh is not to ask, going to a remote or not, as nobody can answer in a
    // hidden window: it fails rather than waits. Unless the user has an ssh command of their
    // own, which may ask some other way, and is kept for every git.
    [Test]
    public async Task SshIsToldNotToAskUnlessTheUserHasTheirOwn()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        string[] showSsh = ["-c", "alias.ssh=!echo \"[$GIT_SSH_COMMAND]\"", "ssh"];

        var network = CodeCommands.Git(repo, Cancel.None, network: true, showSsh).Output;
        var local = CodeCommands.Git(repo, Cancel.None, network: false, showSsh).Output;
        var toItsEnd = CodeCommands.GitToItsEnd(repo, Cancel.None, showSsh).Output;
        var read = CodeCommands.GitOutput(repo, Cancel.None, showSsh).Output.Trim();
        Scratch.Git(repo, "config", "core.sshCommand", "ssh -i elsewhere");
        var theirOwn = CodeCommands.Git(repo, Cancel.None, network: true, showSsh).Output;
        var theirOwnLocal = CodeCommands.Git(repo, Cancel.None, network: false, showSsh).Output;

        await Verify(
                new
                {
                    network,
                    local,
                    toItsEnd,
                    read,
                    theirOwn,
                    theirOwnLocal
                })
            .Snapshot(
                """
                {
                  network: [ssh -o BatchMode=yes],
                  local: [ssh -o BatchMode=yes],
                  toItsEnd: [ssh -o BatchMode=yes],
                  read: [ssh -o BatchMode=yes],
                  theirOwn: [],
                  theirOwnLocal: []
                }
                """);
    }

    // An LFS repository cloned over ssh runs ssh from its smudge filter, for the files a switch,
    // a reset, a merge or a rebase checks out, none of which goes to a remote itself: with no
    // agent holding the key, ssh waited on its passphrase for ever, unseen and uncancellable. A
    // filter of git's here says what ssh it would be given, as a switch checks out its file.
    [Test]
    public async Task AFilterGitRunsIsToldSshIsNotToAsk()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var seen = code.At("seen");
        Scratch.Git(repo, "config", "filter.show.smudge", $"echo \"[$GIT_SSH_COMMAND]\" > '{ForShell(seen)}'; cat");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitattributes"), "*.lfs filter=show\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "file.lfs"), "content");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "Filtered");
        Scratch.Git(repo, "switch", "-c", "before", "HEAD~1");

        var switched = CodeCommands.GitToItsEnd(repo, Cancel.None, "switch", "main");

        await Verify(
                new
                {
                    switched,
                    seen = (await File.ReadAllTextAsync(seen)).Trim(),
                    checkedOut = await File.ReadAllTextAsync(Path.Combine(repo, "file.lfs"))
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  switched: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Your branch is ahead of 'origin/main' by 1 commit.
                  (use "git push" to publish your local commits)

                Switched to branch 'main'
                  },
                  seen: [ssh -o BatchMode=yes],
                  checkedOut: content
                }
                """);
    }

    // Whether the user has an ssh command of their own is read from the config once, not by a
    // git of its own before every git, as it was before each going to a remote: again only once
    // the config has changed, an include of it among it, or the branch has, which an include
    // can be on the condition of.
    [Test]
    public async Task TheSshCommandIsReadOnceTillTheConfigChanges()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        string[] showSsh = ["-c", "alias.ssh=!echo \"[$GIT_SSH_COMMAND]\"", "ssh"];
        var included = code.At("included.gitconfig");
        await File.WriteAllTextAsync(included, "[core]\n");
        Scratch.Git(repo, "config", "include.path", ForShell(included));

        CodeCommands.Git(repo, Cancel.None, network: true, showSsh);
        CodeCommands.Git(repo, Cancel.None, network: false, "status");
        CodeCommands.GitOutput(repo, Cancel.None, ["log", "-1"]);
        var once = CodeCommands.SshCommandReads(repo);
        await File.WriteAllTextAsync(included, "[core]\n\tsshCommand = ssh -i included\n");
        var fromInclude = CodeCommands.Git(repo, Cancel.None, network: false, showSsh).Output;
        CodeCommands.Git(repo, Cancel.None, network: false, "status");
        var onceChanged = CodeCommands.SshCommandReads(repo);
        Scratch.Git(repo, "switch", "-c", "other");
        CodeCommands.Git(repo, Cancel.None, network: false, "status");
        var onceSwitched = CodeCommands.SshCommandReads(repo);

        await Verify(
                new
                {
                    once,
                    fromInclude,
                    onceChanged,
                    onceSwitched
                })
            .Snapshot(
                """
                {
                  once: 1,
                  fromInclude: [],
                  onceChanged: 2,
                  onceSwitched: 3
                }
                """);
    }

    // Git words what it prints in English, whatever the user's language, since Purge reads its
    // "Would remove" lines. File names still come through as UTF-8.
    [Test]
    public async Task GitSpeaksEnglish()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "St Mary’s ä.txt"), "");

        var locale = CodeCommands.Git(repo, "-c", "alias.locale=!echo \"[$LC_ALL]\"", "locale").Output;
        var clean = CodeCommands.Git(repo, "-c", "core.quotepath=off", "clean", "-n").Output;

        await Assert.That(locale).IsEqualTo("[C]");
        await Assert.That(clean).IsEqualTo("Would remove St Mary’s ä.txt");
    }

    // Nobody can answer an editor in a hidden window, any more than a prompt: git wanting one,
    // for a commit with no message say, fails at once, rather than waiting on one nobody sees,
    // here one that would take a minute, as vim would wait for ever. A caller's own editor, given
    // in the environment, is left as it is.
    [Test]
    public async Task GitWantingAnEditorFailsAtOnce()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        string[] showEditors = ["-c", "alias.editors=!echo \"[$GIT_EDITOR] [$GIT_SEQUENCE_EDITOR]\"", "editors"];
        var started = Stopwatch.StartNew();

        var commit = await Task.Run(() => CodeCommands.GitToItsEnd(repo, Cancel.None, "-c", "core.editor=sleep 60;:", "commit", "--allow-empty"))
            .WaitAsync(TimeSpan.FromSeconds(30));
        var took = started.Elapsed;
        var editors = CodeCommands.Git(repo, showEditors).Output;
        var theirOwn = CodeCommands.GitToItsEnd(repo, Cancel.None, new Dictionary<string, string>
        {
            ["GIT_EDITOR"] = "mine"
        }, showEditors).Output;

        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(20));
        await Verify(
                new
                {
                    commit,
                    lastCommit = Scratch.Git(repo, "log", "-1", "--format=%s"),
                    editors,
                    theirOwn
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  commit: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                error: there was a problem with the editor 'false'
                Please supply the message using either -m or -F option.
                  },
                  lastCommit: Initial,
                  editors: [false] [false],
                  theirOwn: [mine] [false]
                }
                """);
    }

    // Pull rebasing interactively, as pull.rebase=interactive has it, would wait on an editor
    // for the list of commits to rebase: it fails at once instead, leaving no rebase part way,
    // and the branch as it was.
    [Test]
    public async Task PullRebasingInteractivelyFailsAtOnce()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "theirs.txt"), "theirs");
        Scratch.Git(other, "add", "theirs.txt");
        Scratch.Git(other, "commit", "-m", "Theirs");
        Scratch.Git(other, "push");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "ours");
        Scratch.Git(repo, "commit", "-am", "Ours");
        Scratch.Git(repo, "config", "pull.rebase", "interactive");
        Scratch.Git(repo, "config", "sequence.editor", "sleep 60;:");
        var ours = Scratch.Git(repo, "rev-parse", "HEAD");
        var started = Stopwatch.StartNew();

        var result = (await CodeCommands.Pull([repo]).WaitAsync(TimeSpan.FromSeconds(30))).Single();

        await Assert.That(started.Elapsed).IsLessThan(TimeSpan.FromSeconds(20));
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(ours);
        await Verify(
                new
                {
                    result,
                    unfinished = CodeCommands.Unfinished(repo),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                From {Code}\origins\Repo
                   {Sha}..{Sha}  main       -> origin/main
                error: there was a problem with the editor 'false'
                  },
                  status:
                }
                """);
    }

    [Test]
    public async Task PushCommitsWithTheMessageAndPushes()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");

        var results = await CodeCommands.Push([repo], "Tidy up");

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s")).IsEqualTo("Tidy up");
    }

    // Nothing to commit still pushes what was committed before.
    [Test]
    public async Task PushWithNothingToCommitStillPushes()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Scratch.Git(repo, "commit", "-am", "Earlier");

        var results = await CodeCommands.Push([repo], "Unused");

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s")).IsEqualTo("Earlier");
    }

    // Push asks for a message only where there is something to commit, a new file included;
    // with none, it only pushes.
    [Test]
    public async Task PushWithoutAMessageOnlyPushes()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Scratch.Git(repo, "commit", "-am", "Earlier");

        var changed = CodeCommands.FindToCommit([repo]).Changed;
        var results = await CodeCommands.Push([repo], null);
        var pushed = Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s");
        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");

        await Verify(
                new
                {
                    changed,
                    result = results.Single(),
                    pushed,
                    changedWithANewFile = CodeCommands.FindToCommit([repo]).Changed,
                    question = CodeMenu.PushOnlyQuestion([repo])
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  changed: false,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                To {Code}\origins\Repo.git
                   {Sha}..{Sha}  main -> main
                  },
                  pushed: Earlier,
                  changedWithANewFile: true,
                  question:
                Push Repo to origin?

                Nothing is uncommitted, so only what is committed goes.
                }
                """);
    }

    // Push neither looks in nor pushes a repository GitCache knows, fresh, to have nothing to
    // push, as it knows every repository once the code folder has been shown. Known is known as
    // clean and up to date with origin, though it has a commit origin hasn't got and a new file,
    // to show it is left as it is, and Synced, read as it is, is left too. Ahead, read with a
    // commit not pushed, and Changed, never read, are looked in and pushed as before, the new
    // file in Changed counted for the question. Each is in what Push did, in order.
    [Test]
    // The window tests of the git panes forget all GitCache knows when done.
    [NotInParallel("windows")]
    public async Task PushLeavesWhatGitCacheKnowsHasNothingToPush()
    {
        using var code = new Scratch();
        var ahead = code.CreateRepo("Ahead");
        var changed = code.CreateRepo("Changed");
        var known = code.CreateRepo("Known");
        var synced = code.CreateRepo("Synced");
        var knownOrigin = Scratch.Git(code.Origin("Known"), "rev-parse", "main");
        var knownPushed = Scratch.Git(known, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(known, "tracked.txt"), "not pushed");
        Scratch.Git(known, "commit", "-am", "Not pushed");
        await File.WriteAllTextAsync(Path.Combine(known, "new.txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(ahead, "tracked.txt"), "ahead");
        Scratch.Git(ahead, "commit", "-am", "Ahead");
        await File.WriteAllTextAsync(Path.Combine(changed, "new.txt"), "new");
        List<string> repos = [ahead, changed, known, synced];
        GitCache.Watch(code.Root);
        try
        {
            await KnownAs(known, () => new("main", knownPushed, 0, 0, [])
            {
                UpstreamName = "origin/main"
            });
            await KnownAs(synced, () => GitState.FromGit(synced, Cancel.None)!);
            await KnownAs(ahead, () => GitState.FromGit(ahead, Cancel.None)!);

            var found = CodeCommands.FindToCommit(repos);
            var results = await CodeCommands.Push(repos, "Tidy up");

            await Assert.That(Scratch.Git(code.Origin("Known"), "rev-parse", "main")).IsEqualTo(knownOrigin);
            await Verify(
                    new
                    {
                        found.Changed,
                        found.Untracked.NewFiles,
                        results,
                        knownStatus = Scratch.Git(known, "status", "--porcelain"),
                        aheadPushed = Scratch.Git(code.Origin("Ahead"), "log", "-1", "--format=%s"),
                        changedPushed = Scratch.Git(code.Origin("Changed"), "log", "-1", "--format=%s")
                    })
                .ScrubLinesWithReplace(code.Scrub)
                .Snapshot(
                    """
                    {
                      Changed: true,
                      NewFiles: 1,
                      results: [
                        {
                          Repo: {Code}\Ahead,
                          Succeeded: true,
                          Output:
                    On branch main
                    Your branch is ahead of 'origin/main' by 1 commit.
                      (use "git push" to publish your local commits)

                    nothing to commit, working tree clean
                    To {Code}\origins\Ahead.git
                       {Sha}..{Sha}  main -> main
                        },
                        {
                          Repo: {Code}\Changed,
                          Succeeded: true,
                          Output:
                    [main {Sha}] Tidy up
                     1 file changed, 1 insertion(+)
                     create mode 100644 new.txt
                    To {Code}\origins\Changed.git
                       {Sha}..{Sha}  main -> main
                        },
                        {
                          Repo: {Code}\Known,
                          Succeeded: true,
                          Output: Nothing to push: everything up-to-date
                        },
                        {
                          Repo: {Code}\Synced,
                          Succeeded: true,
                          Output: Nothing to push: everything up-to-date
                        }
                      ],
                      knownStatus: ?? new.txt,
                      aheadPushed: Ahead,
                      changedPushed: Tidy up
                    }
                    """);
        }
        finally
        {
            GitCache.LetGo(code.Root);
        }
    }

    // Stores what read gives as GitCache's, as a view reading the repository does, till it is
    // fresh: just made, Windows brings a folder's entry up to date once the folder is next
    // opened, which the watch can hear as a change.
    internal static async Task KnownAs(string repo, Func<GitState> read)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var before = GitCache.Changes(repo);
            GitCache.Store(repo, read(), null, before);
            if (GitCache.TryGet(repo, out _, out _, out var fresh) &&
                fresh)
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new($"{repo} isn't known fresh");
    }

    // New files go in too, as the Changes pane commits them, though not what git ignores, even
    // with nothing else changed.
    [Test]
    public async Task PushCommitsNewFiles()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "*.log\n");
        Scratch.Git(repo, "add", ".gitignore");
        Scratch.Git(repo, "commit", "-m", "Ignore logs");
        Directory.CreateDirectory(Path.Combine(repo, "Source"));
        await File.WriteAllTextAsync(Path.Combine(repo, "Source", "new.txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(repo, "build.log"), "ignored");

        var newFiles = CodeCommands.FindToCommit([repo]).Untracked.NewFiles;
        var results = await CodeCommands.Push([repo], "Add new");

        var origin = code.Origin("Repo");
        await Verify(
                new
                {
                    newFiles,
                    result = results.Single(),
                    pushed = Scratch.Git(origin, "log", "-1", "--format=%s"),
                    pushedFiles = Scratch.Git(origin, "ls-tree", "-r", "--name-only", "HEAD").Split('\n'),
                    newFilesAfter = CodeCommands.FindToCommit([repo]).Untracked.NewFiles
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  newFiles: 1,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                [main {Sha}] Add new
                 1 file changed, 1 insertion(+)
                 create mode 100644 Source/new.txt
                To {Code}\origins\Repo.git
                   {Sha}..{Sha}  main -> main
                  },
                  pushed: Add new,
                  pushedFiles: [
                    .gitignore,
                    Source/new.txt,
                    tracked.txt
                  ]
                }
                """);
    }

    // A repository of its own inside, git doesn't track, a clone or a worktree say: added, it
    // would go in as a link to its commit, which origin hasn't got, and Push send that. It is
    // left out, and said to be, its name taken as it is, not as a pattern, whose brackets would
    // leave out the file beside it too. New files go in as any others, and only they count.
    [Test]
    public async Task PushLeavesOutARepositoryInside()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var inner = Path.Combine(repo, "tools", "Inner [v1]");
        Directory.CreateDirectory(inner);
        Scratch.Git(inner, "init", "--initial-branch=main");
        Scratch.Identify(inner);
        await File.WriteAllTextAsync(Path.Combine(inner, "inner.txt"), "inner");
        Scratch.Git(inner, "add", ".");
        Scratch.Git(inner, "commit", "-m", "Inner");
        await File.WriteAllTextAsync(Path.Combine(repo, "tools", "new.txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(repo, "tools", "Inner v"), "new");

        var untracked = CodeCommands.FindToCommit([repo]).Untracked;
        var results = await CodeCommands.Push([repo], "Add new");

        var origin = code.Origin("Repo");
        await Assert.That(Scratch.Git(repo, "ls-tree", "-r", "HEAD")).DoesNotContain("160000");
        await Verify(
                new
                {
                    untracked,
                    result = results.Single(),
                    pushed = Scratch.Git(origin, "log", "-1", "--format=%s"),
                    pushedFiles = Scratch.Git(origin, "ls-tree", "-r", "--name-only", "HEAD").Split('\n'),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  untracked: {
                    NewFiles: 2,
                    Repos: [
                      {Code}\Repo\tools\Inner [v1]
                    ]
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Left out tools/Inner [v1]/, a repository of its own
                [main {Sha}] Add new
                 2 files changed, 2 insertions(+)
                 create mode 100644 tools/Inner v
                 create mode 100644 tools/new.txt
                To {Code}\origins\Repo.git
                   {Sha}..{Sha}  main -> main
                  },
                  pushed: Add new,
                  pushedFiles: [
                    tools/Inner v,
                    tools/new.txt,
                    tracked.txt
                  ],
                  status: ?? "tools/Inner [v1]/"
                }
                """);
    }

    // What Push asks says how many new files go in, there being any, and which repositories of
    // their own inside it leaves out, each where it is in its repository, or, of several, from
    // the folder holding them.
    [Test]
    public Task PushQuestionSaysHowManyNewFiles() =>
        Verify(
                new
                {
                    noNewFiles = CodeMenu.PushQuestion([@"C:\Code\Lode"], 0),
                    oneNewFile = CodeMenu.PushQuestion([@"C:\Code\Lode"], 1),
                    threeNewFiles = CodeMenu.PushQuestion([@"C:\Code\Lode"], 3),
                    oneInside = CodeMenu.PushQuestion([@"C:\Code\Lode"], 1, [@"C:\Code\Lode\.claude\worktrees\fix"]),
                    severalInside = CodeMenu.PushQuestion([@"C:\Code\Lode", @"C:\Code\Group\Two"], 0, [@"C:\Code\Lode\tools\Clone", @"C:\Code\Group\Two\.claude\worktrees\fix"])
                })
            .Snapshot(
                """
                {
                  noNewFiles: Commit all changes in Lode and push to origin.,
                  oneNewFile: Commit all changes in Lode, including 1 new file, and push to origin.,
                  threeNewFiles: Commit all changes in Lode, including 3 new files, and push to origin.,
                  oneInside:
                Commit all changes in Lode, including 1 new file, and push to origin.

                Leaves out .claude\worktrees\fix, a repository of its own inside, which git would commit only as a link to its commit.,
                  severalInside:
                Commit all changes in 2 repositories (Lode, Two) and push to origin.

                Leaves out 2 repositories of their own inside, which git would commit only as links to their commits: Lode\tools\Clone, Group\Two\.claude\worktrees\fix.
                }
                """);

    // A merge that left a file in conflict: the commit would take it as it is, the markers in
    // it, and Push send that. Nothing is committed.
    [Test]
    public async Task PushLeavesARepositoryWithFilesInConflict()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "theirs");
        Scratch.Git(other, "commit", "-am", "Theirs");
        Scratch.Git(other, "push");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "ours");
        Scratch.Git(repo, "commit", "-am", "Ours");
        Scratch.Git(repo, "fetch");
        var merge = CodeCommands.Git(repo, "merge", "origin/main");

        var results = await CodeCommands.Push([repo], "Tidy up");

        await Verify(
                new
                {
                    mergeSucceeded = merge.Succeeded,
                    result = results.Single(),
                    lastCommit = Scratch.Git(repo, "log", "-1", "--format=%s"),
                    originLastCommit = Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  mergeSucceeded: false,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Files in it are still in conflict, from a merge not finished, so nothing was committed or pushed. Settle its conflicts in Changes and commit it, or abort it there.
                  },
                  lastCommit: Ours,
                  originLastCommit: Theirs
                }
                """);
    }

    // On a commit, not a branch, as part way through a rebase: the commit would be one no
    // branch has, and there is nowhere to push it.
    [Test]
    public async Task PushLeavesARepositoryWithNoBranchCheckedOut()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "--detach");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");

        var results = await CodeCommands.Push([repo], "Tidy up");

        await Verify(
                new
                {
                    result = results.Single(),
                    lastCommit = Scratch.Git(repo, "log", "-1", "--format=%s")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: No branch is checked out in it, so nothing was committed or pushed.
                  },
                  lastCommit: Initial
                }
                """);
    }

    // A branch made here, as Lode makes one, tracks none: git's push, as push.default=simple
    // has it, would refuse it, having nowhere set to push to, once the commit was made. It goes
    // to a branch of its own name on origin, which it tracks from then on, and Push says so,
    // whether it commits first or only pushes.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task PushPublishesABranchTrackingNone(bool committing)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "config", "push.autoSetupRemote", "false");
        Scratch.Git(repo, "switch", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        if (!committing)
        {
            Scratch.Git(repo, "commit", "-am", "Feature");
        }

        var result = (await CodeCommands.Push([repo], committing ? "Feature" : null)).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).EndsWith("Published feature to origin, as origin/feature, which it tracks from now on.");
        await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s", "feature")).IsEqualTo("Feature");
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(Scratch.Git(repo, "rev-parse", "HEAD"));
        await Assert.That(Scratch.Git(repo, "rev-parse", "--abbrev-ref", "feature@{upstream}")).IsEqualTo("origin/feature");
    }

    [Test]
    public async Task PullBringsInWhatOriginHas()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "from elsewhere");
        Scratch.Git(other, "commit", "-am", "Elsewhere");
        Scratch.Git(other, "push", "origin");

        var results = await CodeCommands.Pull([repo]);

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("from elsewhere");
    }

    // The other branches only behind what they track are fast-forwarded too. One with a commit
    // of its own, ahead or diverged, isn't, nor is one checked out in another worktree, whose
    // files would be left behind.
    [Test]
    public async Task PullFastForwardsTheOtherBranchesOnlyBehind()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        string[] branches = ["behind", "ahead", "diverged", "elsewhere"];
        foreach (var branch in branches)
        {
            Scratch.Git(repo, "branch", branch);
            Scratch.Git(repo, "push", "-u", "origin", branch);
        }

        var other = code.Clone("Repo", "Other");
        foreach (var branch in (string[]) ["main", "behind", "diverged", "elsewhere"])
        {
            Scratch.Git(other, "switch", branch);
            await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), $"{branch} from elsewhere");
            Scratch.Git(other, "commit", "-am", $"Theirs on {branch}");
            Scratch.Git(other, "push", "origin", branch);
        }

        foreach (var branch in (string[]) ["ahead", "diverged"])
        {
            Scratch.Git(repo, "switch", branch);
            await File.WriteAllTextAsync(Path.Combine(repo, "ours.txt"), branch);
            Scratch.Git(repo, "add", "ours.txt");
            Scratch.Git(repo, "commit", "-m", $"Ours on {branch}");
        }

        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "worktree", "add", code.At("Worktree"), "elsewhere");
        var before = branches.ToDictionary(_ => _, _ => Scratch.Git(repo, "rev-parse", _));

        var result = (await CodeCommands.Pull([repo])).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "main")).IsEqualTo(Scratch.Git(repo, "rev-parse", "origin/main"));
        await Assert.That(Scratch.Git(repo, "rev-parse", "behind")).IsEqualTo(Scratch.Git(repo, "rev-parse", "origin/behind"));
        await Assert.That(Scratch.Git(repo, "rev-parse", "behind")).IsNotEqualTo(before["behind"]);
        foreach (var branch in (string[]) ["ahead", "diverged", "elsewhere"])
        {
            await Assert.That(Scratch.Git(repo, "rev-parse", branch)).IsEqualTo(before[branch]);
        }

        await Verify(
                new
                {
                    result,
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                From {Code}\origins\Repo
                   {Sha}..{Sha}  main       -> origin/main
                   {Sha}..{Sha}  behind     -> origin/behind
                   {Sha}..{Sha}  diverged   -> origin/diverged
                   {Sha}..{Sha}  elsewhere  -> origin/elsewhere
                Updating {Sha}..{Sha}
                Fast-forward
                 tracked.txt | 2 +-
                 1 file changed, 1 insertion(+), 1 deletion(-)
                Fast-forwarded too, being only behind what they track: behind.
                  },
                  status:
                }
                """);
    }

    // A branch another worktree is part way through rebasing is left where it is, though only
    // behind what it tracks. The worktree is on no branch meanwhile, so git names none as having
    // it checked out, and it was fast-forwarded: but the rebase, done, puts the branch at what
    // it made of where it began, and what the branch was moved to meanwhile was lost with it.
    [Test]
    public async Task PullLeavesABranchAnotherWorktreeIsRebasing()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "second");
        Scratch.Git(repo, "commit", "-am", "Second");
        Scratch.Git(repo, "push", "origin", "main");
        Scratch.Git(repo, "branch", "feature");
        Scratch.Git(repo, "push", "-u", "origin", "feature");
        var other = code.Clone("Repo", "Other");
        Scratch.Git(other, "switch", "feature");
        await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "from elsewhere");
        Scratch.Git(other, "commit", "-am", "Theirs");
        Scratch.Git(other, "push", "origin", "feature");
        var worktree = code.At("Worktree");
        Scratch.Git(repo, "worktree", "add", worktree, "feature");

        // Stopped after its one commit, by a command that fails, as a conflict would stop it
        var rebase = CodeCommands.Git(worktree, "rebase", "--force-rebase", "--exec", "exit 1", "HEAD~1");
        var before = Scratch.Git(repo, "rev-parse", "feature");

        var result = (await CodeCommands.Pull([repo])).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "feature")).IsEqualTo(before);
        await Assert.That(Scratch.Git(repo, "rev-parse", "origin/feature")).IsNotEqualTo(before);
        await Verify(
                new
                {
                    rebaseSucceeded = rebase.Succeeded,
                    worktreeBranch = Scratch.Git(worktree, "branch", "--show-current"),
                    result
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  rebaseSucceeded: false,
                  worktreeBranch: ,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                From {Code}\origins\Repo
                   {Sha}..{Sha}  feature    -> origin/feature
                Already up to date.
                  }
                }
                """);
    }

    // The repository and origin each changed the same line since they last agreed, as a
    // package bumped both here and on origin is: a pull would conflict, merging or rebasing as
    // pull.rebase says.
    internal static string Conflicting(Scratch code, string pullRebase)
    {
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        File.WriteAllText(Path.Combine(other, "tracked.txt"), "theirs");
        Scratch.Git(other, "commit", "-am", "Theirs");
        Scratch.Git(other, "push");
        File.WriteAllText(Path.Combine(repo, "tracked.txt"), "ours");
        Scratch.Git(repo, "commit", "-am", "Ours");
        Scratch.Git(repo, "config", "pull.rebase", pullRebase);
        return repo;
    }

    // The merge or rebase the pull began is undone, so the repository isn't left part way
    // through one, its Push refused till it is settled.
    [Test]
    [Arguments("false", "merge")]
    [Arguments("true", "rebase")]
    public async Task PullUndoesAPullThatWouldConflict(string pullRebase, string unfinished)
    {
        using var code = new Scratch();
        var repo = Conflicting(code, pullRebase);
        var ours = Scratch.Git(repo, "rev-parse", "HEAD");

        var result = (await CodeCommands.Pull([repo])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains($"Pulling origin/main would conflict, so nothing was pulled. The {unfinished} was undone: pull it yourself, settling the conflicts.");
        await Assert.That(result.Output).EndsWith("In conflict:\ntracked.txt");
        await Assert.That(CodeCommands.Unfinished(repo)).IsNull();
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("main");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(ours);
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo("");
        var conflict = result.Conflict!;
        await Assert.That(conflict.Redo).IsEqualTo("git pull");
        await Assert.That(conflict.Unfinished).IsEqualTo(unfinished);
        await Assert.That(conflict.Files).IsEquivalentTo(["tracked.txt"]);
        // Where it was put back, for Changes to say it would conflict till that moves on.
        await Assert.That((conflict.Part, conflict.Branch, conflict.Commit)).IsEqualTo((GitState.PartKind.Behind, "main", ours));
    }

    // Pulled again with nothing here changed, it is the same conflict, though origin has more
    // since; with a commit made since, it may not be.
    [Test]
    public async Task APullThatWouldConflictAgainIsTheSameConflict()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "false");
        var first = (await CodeCommands.Pull([repo])).Single().Conflict!;

        var again = (await CodeCommands.Pull([repo])).Single().Conflict!;
        await Assert.That(again.Again(first)).IsTrue();

        Scratch.Git(repo, "commit", "--allow-empty", "-m", "More");
        var moved = (await CodeCommands.Pull([repo])).Single().Conflict!;
        await Assert.That(moved.Again(first)).IsFalse();
    }

    // Asked for in Changes, a pull that conflicts is left at its conflicts, merging or rebasing
    // as the config says, for Changes to settle: there, it is committed, or gone on with, and has
    // origin's commit too. That is what was asked for, so it isn't said to have failed.
    [Test]
    [Arguments("false", "merge", "commit the merge")]
    [Arguments("true", "rebase", "continue the rebase")]
    public async Task PullToSettleLeavesTheConflictsForChanges(string pullRebase, string unfinished, string then)
    {
        using var code = new Scratch();
        var repo = Conflicting(code, pullRebase);

        var results = await CodeCommands.PullToSettle([repo]);

        var result = results.Single();
        await Assert.That(result.Output).EndsWith($"Pulling origin/main left 1 conflicted file, to settle in Changes: pick a side for each, or settle its markers in the editor, then {then}. Abort {unfinished} there puts the branch back.\nIn conflict:\ntracked.txt");
        await Assert.That((result.Succeeded, result.Left, result.Conflict)).IsEqualTo((false, unfinished, null));
        await Assert.That(CodeCommands.Unfinished(repo)).IsEqualTo(unfinished);
        var outcome = CodeCommands.GitOutcome(results);
        await Assert.That((outcome.Succeeded, outcome.Summary, outcome.Nexts.Count)).IsEqualTo((true, "To settle in Changes", 0));
        await Assert.That(outcome.Details).StartsWith("Repo: to settle");

        // Settled as Changes does.
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "both");
        Scratch.Git(repo, "add", "tracked.txt");
        if (unfinished == "rebase")
        {
            await Assert.That(GitChanges.ContinueRebase(repo, Cancel.None).Succeeded).IsTrue();
        }
        else
        {
            Scratch.Git(repo, "commit", "--no-edit");
        }

        await Assert.That(CodeCommands.Unfinished(repo)).IsNull();
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("main");
        await Assert.That(Scratch.Git(repo, "rev-list", "--count", "HEAD..origin/main")).IsEqualTo("0");
    }

    // With nothing in conflict, a pull to settle is a pull.
    [Test]
    public async Task PullToSettleWithNoConflictPulls()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "theirs");
        Scratch.Git(other, "commit", "-am", "Theirs");
        Scratch.Git(other, "push");

        var results = await CodeCommands.PullToSettle([repo]);

        await Assert.That((results.Single().Succeeded, results.Single().Left)).IsEqualTo((true, null));
        await Assert.That(CodeCommands.GitOutcome(results).Summary).IsEqualTo("Done");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("theirs");
    }

    // A file in conflict whose name has letters beyond ASCII is named as it is, in what is said
    // and in what an AI app is asked to settle: git, left to itself, writes such a name in
    // quotes, each of its bytes in octal, "\303\251t\303\251.txt" for été.txt.
    [Test]
    public async Task AFileInConflictIsNamedAsItIsWhateverItsLetters()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "été.txt"), "theirs");
        Scratch.Git(other, "add", ".");
        Scratch.Git(other, "commit", "-m", "Theirs");
        Scratch.Git(other, "push");
        await File.WriteAllTextAsync(Path.Combine(repo, "été.txt"), "ours");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "Ours");
        Scratch.Git(repo, "config", "pull.rebase", "false");

        var result = (await CodeCommands.Pull([repo])).Single();

        await Assert.That(result.Output).EndsWith("In conflict:\nété.txt");
        await Assert.That(result.Conflict!.Files).IsEquivalentTo(["été.txt"]);
        await Assert.That(CodeCommands.ResolvePrompt(repo, result.Conflict)).Contains("resolve the conflicts in été.txt,");
    }

    // A pull that would conflict offers to open the AI app Options picks, the first found by
    // default, in the repository, with a prompt to do it again and settle the conflicts, pushing
    // nothing, typed for the user to send.
    [Test]
    [NotInParallel(nameof(Assistants))]
    public async Task PullThatWouldConflictOffersAnAiAppToResolveIt()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "true");
        var results = await CodeCommands.Pull([repo]);

        var outcome = CodeCommands.GitOutcome(results);

        await Assert.That(outcome.Nexts.SingleOrDefault()?.Text).IsEqualTo("Resolve with Claude");
        var startLink = Assistants.StartLink;
        var opened = new List<string>();
        Assistants.StartLink = opened.Add;
        try
        {
            outcome.Nexts.Single().Start();
        }
        finally
        {
            Assistants.StartLink = startLink;
        }

        var prompt = CodeCommands.ResolvePrompt(repo, results[0].Conflict!);
        await Assert.That(prompt).IsEqualTo($"In the git repository {repo}, running `git pull` conflicts, so it was undone. Run `git pull` again, then resolve the conflicts in tracked.txt, keeping the intent of both sides, and continue the rebase till it is done. Where a resolution is not clear, ask me rather than guessing. Do not push.");
        await Assert.That(opened).IsEquivalentTo([$"claude://code/new?folder={Uri.EscapeDataString(repo)}&q={Uri.EscapeDataString(prompt)}"]);
    }

    // Clipboard only, in Options, copies the prompt rather than opening any app.
    [Test]
    [NotInParallel(nameof(Assistants))]
    public async Task PullThatWouldConflictCopiesThePromptWithClipboardOnly()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "false");
        var results = await CodeCommands.Pull([repo]);
        var setting = Assistants.Setting;
        var startLink = Assistants.StartLink;
        var setClipboard = Assistants.SetClipboardText;
        var opened = new List<string>();
        var copied = new List<string>();
        Assistants.Setting = () => Assistants.Clipboard;
        Assistants.StartLink = opened.Add;
        Assistants.SetClipboardText = copied.Add;
        try
        {
            var outcome = CodeCommands.GitOutcome(results);
            await Assert.That(outcome.Nexts.SingleOrDefault()?.Text).IsEqualTo("Copy prompt to resolve with AI");
            outcome.Nexts.Single().Start();
        }
        finally
        {
            Assistants.Setting = setting;
            Assistants.StartLink = startLink;
            Assistants.SetClipboardText = setClipboard;
        }

        await Assert.That(opened).IsEmpty();
        await Assert.That(copied).IsEquivalentTo([CodeCommands.ResolvePrompt(repo, results[0].Conflict!)]);
        await Assert.That(copied[0]).Contains("and commit the merge.");
    }

    static CodeCommands.RepoResult WouldConflict(string name) =>
        new($@"C:\Code\{name}", false, "Would conflict")
        {
            Conflict = new("git pull", "merge", ["tracked.txt"])
        };

    // Why, rather than only that it failed: how many of several would conflict, beside those that
    // failed otherwise.
    [Test]
    public Task OutcomeSaysWhichWouldConflict()
    {
        var conflicted = WouldConflict("One");
        var failed = new CodeCommands.RepoResult(@"C:\Code\Bad", false, "Failed");
        var done = new CodeCommands.RepoResult(@"C:\Code\Good", true, "Done");
        (string Results, CodeCommands.RepoResult[] Of)[] outcomes =
        [
            ("one would conflict", [conflicted]),
            ("two would conflict, one done", [conflicted, WouldConflict("Two"), done]),
            ("one would conflict, one failed, one done", [conflicted, failed, done]),
            ("one failed, one done", [failed, done])
        ];

        return Verify(outcomes.ToDictionary(_ => _.Results, _ => CodeCommands.GitOutcome(_.Of).Summary))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  one would conflict: Would conflict,
                  two would conflict, one done: 2 of 3 would conflict,
                  one would conflict, one failed, one done: 2 of 3 failed, 1 would conflict,
                  one failed, one done: 1 of 2 failed
                }
                """);
    }

    // A push refused in one repository doesn't hide resolving those that would conflict in
    // others: both are offered, pulling first the more pressing.
    [Test]
    [NotInParallel(nameof(Assistants))]
    public async Task OutcomeOffersBothPullFirstAndResolve()
    {
        var refused = new CodeCommands.RepoResult(@"C:\Code\Refused", false, "Refused")
        {
            Refused = "main"
        };

        var outcome = CodeCommands.GitOutcome([refused, WouldConflict("One")]);

        await Assert.That(outcome.Nexts.Select(_ => _.Text)).IsEquivalentTo(["Pull, then push", "Resolve with Claude"]);
        await Assert.That(outcome.Nexts[0].Text).IsEqualTo("Pull, then push");
    }

    // Of several, the button says how many, and one session opens, in the folder holding them
    // all, with one prompt naming each: an app handed a link for each fills its one prompt box
    // with each in turn, leaving only the last.
    [Test]
    [NotInParallel(nameof(Assistants))]
    public async Task SeveralThatWouldConflictOpenOneSession()
    {
        var conflicts = new[]
        {
            WouldConflict("One"),
            WouldConflict("Two") with
            {
                Conflict = new("git merge upstream/main", "rebase", ["a.cs", "b.cs"])
            }
        };
        var startLink = Assistants.StartLink;
        var opened = new List<string>();
        Assistants.StartLink = opened.Add;
        try
        {
            var outcome = CodeCommands.GitOutcome(conflicts);
            await Assert.That(outcome.Nexts.Single().Text).IsEqualTo("Resolve 2 with Claude");
            outcome.Nexts.Single().Start();
        }
        finally
        {
            Assistants.StartLink = startLink;
        }

        var prompt = CodeCommands.ResolvePrompt(conflicts.Select(_ => (_.Repo, _.Conflict!)).ToList());
        await Assert.That(prompt).IsEqualTo(
            """
            In each of these git repositories, a pull or merge conflicts, so it was undone:
            - C:\Code\One: run `git pull` again, then resolve the conflicts in tracked.txt, and commit the merge.
            - C:\Code\Two: run `git merge upstream/main` again, then resolve the conflicts in a.cs, b.cs, and continue the rebase till it is done.
            Work through them one repository at a time, keeping the intent of both sides. Where a resolution is not clear, ask me rather than guessing. Do not push.
            """.ReplaceLineEndings("\n"));
        await Assert.That(opened).IsEquivalentTo([$"claude://code/new?folder={Uri.EscapeDataString(@"C:\Code")}&q={Uri.EscapeDataString(prompt)}"]);
    }

    // The deepest folder holding them all, the one alone, or, with none in common, the first.
    [Test]
    [Arguments(new[] { @"C:\Code\One" }, @"C:\Code\One")]
    [Arguments(new[] { @"C:\Code\Fody\One", @"C:\Code\Fody\Two" }, @"C:\Code\Fody")]
    [Arguments(new[] { @"C:\Code\Fody\One", @"C:\Code\Other\Two" }, @"C:\Code")]
    [Arguments(new[] { @"C:\Code\One", @"C:\Codex\Two" }, @"C:\")]
    [Arguments(new[] { @"C:\Code\One", @"D:\Code\Two" }, @"C:\Code\One")]
    public async Task ResolveFolder(string[] repos, string expected) =>
        await Assert.That(CodeCommands.ResolveFolder(repos)).IsEqualTo(expected);

    [Test]
    public Task ButtonTextSaysHowMany()
    {
        var claude = Assistants.ById("claude")!;
        (string For, Assistant? Assistant, int Count)[] buttons =
        [
            ("no app, 1", null, 1),
            ("no app, 5", null, 5),
            ("Claude, 1", claude, 1),
            ("Claude, 5", claude, 5)
        ];

        return Verify(buttons.ToDictionary(_ => _.For, _ => Assistants.ButtonText(_.Assistant, _.Count, "resolve")))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  no app, 1: Copy prompt to resolve with AI,
                  no app, 5: Copy prompt to resolve 5 with AI,
                  Claude, 1: Resolve with Claude,
                  Claude, 5: Resolve 5 with Claude
                }
                """);
    }

    // As BuildMonitor picks one: the first found by default, one named while it is found, and
    // the clipboard where the one named is gone rather than another nobody chose.
    [Test]
    public Task AssistantsResolveAsBuildMonitorDoes()
    {
        var claude = Assistants.ById("claude")!;
        (string Named, string Setting, IReadOnlyList<Assistant> Installed)[] settings =
        [
            ("none, all installed", "", Assistants.Known),
            ("cursor, all installed", "cursor", Assistants.Known),
            ("cursor, only Claude installed", "cursor", [claude]),
            ("the clipboard, all installed", Assistants.Clipboard, Assistants.Known),
            ("none, none installed", "", [])
        ];

        return Verify(
                new
                {
                    resolved = settings.ToDictionary(_ => _.Named, _ => Assistants.Resolve(_.Setting, _.Installed)?.Id ?? "(none)"),
                    labels = Assistants.Labels([claude], "Cursor"),
                    settingOfItsLabel = Assistants.SettingOf(Assistants.Label("claude-code")),
                    linkTooLong = claude.Link(new('x', 14_337), @"D:\Code") ?? "(none)"
                })
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  resolved: {
                    none, all installed: claude,
                    cursor, all installed: cursor,
                    cursor, only Claude installed: (none),
                    the clipboard, all installed: (none),
                    none, none installed: (none)
                  },
                  labels: [
                    First AI app found,
                    Clipboard only,
                    Claude,
                    Cursor
                  ],
                  settingOfItsLabel: claude-code,
                  linkTooLong: (none)
                }
                """);
    }

    // Nothing goes to origin once the pull is undone.
    [Test]
    public async Task PullThenPushPushesNothingWhenThePullWouldConflict()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "false");
        var origin = Scratch.Git(code.Origin("Repo"), "rev-parse", "main");

        var result = (await CodeCommands.PullThenPush([repo])).Single();

        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(origin);
        await Verify(
                new
                {
                    result,
                    unfinished = CodeCommands.Unfinished(repo)
                })
            .ScrubMember<CodeCommands.Conflict>(_ => _.Commit)
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                From {Code}\origins\Repo
                   {Sha}..{Sha}  main       -> origin/main
                Auto-merging tracked.txt
                CONFLICT (content): Merge conflict in tracked.txt
                Automatic merge failed; fix conflicts and then commit the result.
                Pulling origin/main would conflict, so nothing was pulled or pushed. The merge was undone: pull it yourself, settling the conflicts.
                In conflict:
                tracked.txt,
                    Conflict: {
                      Redo: git pull,
                      Unfinished: merge,
                      Files: [
                        tracked.txt
                      ],
                      Part: Behind,
                      Branch: main,
                      Commit: {Scrubbed}
                    }
                  }
                }
                """);
    }

    // Part way through a merge of the user's own, its conflicts settled, waiting to be
    // committed: undoing the pull would undo that too, so there is no pull, and the merge stays
    // as it was.
    [Test]
    public async Task PullLeavesAMergeNotFinished()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "false");
        Scratch.Git(repo, "fetch");
        var merge = CodeCommands.Git(repo, "merge", "origin/main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled");
        Scratch.Git(repo, "add", "tracked.txt");

        var result = (await CodeCommands.Pull([repo])).Single();

        await Verify(
                new
                {
                    mergeSucceeded = merge.Succeeded,
                    result,
                    unfinished = CodeCommands.Unfinished(repo),
                    files = Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  mergeSucceeded: false,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: It is part way through a merge, so nothing was pulled. Settle its conflicts in Changes and commit it, or abort it there.
                  },
                  unfinished: merge,
                  files: {
                    tracked.txt: settled
                  }
                }
                """);
    }

    // Cancelled while it fetches, a pull stops where it is, having changed nothing: not the
    // branch, nor its files, nor where origin's is known to be. Origin here is slow to answer,
    // as one over the network can be, saying when it has been asked.
    [Test]
    public async Task CancellingAPullWhileItFetchesChangesNothing()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        PushTheirs(code, "theirs.txt");
        var asked = code.At("asked");
        // Git runs it in sh, the repository's path after it, which the # leaves out. The shell
        // is the sleep, rather than its parent, so stopping git stops it too.
        Scratch.Git(repo, "config", "remote.origin.uploadpack", $"touch '{ForShell(asked)}'; exec sleep 60 #");
        var ours = Scratch.Git(repo, "rev-parse", "HEAD");
        var tracked = Scratch.Git(repo, "rev-parse", "origin/main");
        using var cancel = new CancelSource();

        var pulling = CodeCommands.Pull([repo], cancel: cancel.Token);
        await Until(() => File.Exists(asked));
        await cancel.CancelAsync();
        var result = (await pulling.WaitAsync(TimeSpan.FromSeconds(30), Cancel.None)).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).EndsWith("Cancelled");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(ours);
        await Assert.That(Scratch.Git(repo, "rev-parse", "origin/main")).IsEqualTo(tracked);
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo("");
        await Assert.That(CodeCommands.Unfinished(repo)).IsNull();
        await Assert.That(File.Exists(Path.Combine(repo, ".git", "index.lock"))).IsFalse();
    }

    // Once fetched, the merge or rebase is left to its end, cancelled or not: stopped part way,
    // it left the index locked, or a rebase part way, and the undo's abort could then fail. A hook
    // git runs part way through each, once the merge is made and before it is committed, and
    // once the rebase has checked out what it goes onto, says it is there, and is slow to end.
    [Test]
    [Arguments("false", "pre-merge-commit")]
    [Arguments("true", "post-checkout")]
    public async Task CancellingAPullOnceFetchedLeavesItsMergeOrRebaseToItsEnd(string pullRebase, string hook)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        PushTheirs(code, "theirs.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "ours.txt"), "ours");
        Scratch.Git(repo, "add", "ours.txt");
        Scratch.Git(repo, "commit", "-m", "Ours");
        Scratch.Git(repo, "config", "pull.rebase", pullRebase);
        var reached = code.At("reached");
        var hooks = Directory.CreateDirectory(Path.Combine(repo, ".git", "hooks")).FullName;
        await File.WriteAllTextAsync(Path.Combine(hooks, hook), $"#!/bin/sh\ntouch '{ForShell(reached)}'\nsleep 3\n");
        using var cancel = new CancelSource();

        var pulling = CodeCommands.Pull([repo], cancel: cancel.Token);
        await Until(() => File.Exists(reached));
        await cancel.CancelAsync();
        var result = (await pulling.WaitAsync(TimeSpan.FromSeconds(30), Cancel.None)).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(CodeCommands.Unfinished(repo)).IsNull();
        await Assert.That(File.Exists(Path.Combine(repo, ".git", "index.lock"))).IsFalse();
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("main");
        await Assert.That(Scratch.Git(repo, "merge-base", "--is-ancestor", "origin/main", "HEAD")).IsEqualTo("");
        await Assert.That(Scratch.Git(repo, "log", "-1", "--format=%s", "--", "ours.txt")).IsEqualTo("Ours");
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // Each of the settings git pull reads, alone and together, gives what git pull itself
    // gives, from the same start, in a clone of the same origin: merging, rebasing, keeping the
    // branch's merges or not, fast-forwarding only or never, the branch's own setting winning
    // over pull's, setting aside what is uncommitted or refusing it, refusing a value git
    // doesn't know, and saying why where there is nothing to pull. The same commits, by their
    // subjects, in the same shape, the same files, and git's own refusal, where it refuses. Both
    // are without the system's config, where Git for Windows sets pull.rebase, so that with
    // nothing set, a branch that has diverged is refused, as git refuses it.
    [Test]
    [Arguments("diverged", "")]
    [Arguments("behind", "")]
    [Arguments("ahead", "")]
    [Arguments("diverged", "pull.rebase=false")]
    [Arguments("diverged", "pull.rebase=true")]
    [Arguments("diverged", "pull.rebase=interactive")]
    [Arguments("diverged", "pull.rebase=preserve")]
    [Arguments("diverged", "pull.ff=only")]
    [Arguments("diverged", "pull.ff=bogus")]
    [Arguments("diverged", "pull.rebase=true pull.ff=only")]
    [Arguments("diverged", "pull.rebase=false branch.main.rebase=true")]
    [Arguments("diverged", "pull.rebase=true branch.main.rebase=false")]
    [Arguments("merged", "pull.rebase=true")]
    [Arguments("merged", "pull.rebase=merges")]
    [Arguments("behind", "pull.rebase=false")]
    [Arguments("behind", "pull.rebase=true")]
    [Arguments("behind", "pull.ff=only")]
    [Arguments("behind", "pull.ff=false")]
    [Arguments("ahead", "pull.rebase=false")]
    [Arguments("ahead", "pull.rebase=true")]
    [Arguments("dirty", "pull.rebase=false")]
    [Arguments("dirty", "pull.rebase=true")]
    [Arguments("dirty", "pull.rebase=true rebase.autoStash=true")]
    [Arguments("staged", "pull.rebase=true")]
    [Arguments("detached", "pull.rebase=false")]
    [Arguments("tracking none", "pull.rebase=true")]
    [Arguments("gone", "pull.rebase=false")]
    [Arguments("gone", "pull.rebase=true")]
    public async Task PullDoesWhatGitPullDoes(string start, string settings)
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var byGit = code.Clone("Repo", "ByGit");
        var byLode = code.Clone("Repo", "ByLode");
        if (start != "ahead")
        {
            PushTheirs(code, "theirs.txt");
        }

        foreach (var clone in (string[]) [byGit, byLode])
        {
            await Start(clone, start);
            foreach (var setting in settings.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = setting.IndexOf('=');
                Scratch.Git(clone, "config", setting[..equals], setting[(equals + 1)..]);
            }
        }

        var noSystem = new Dictionary<string, string>
        {
            ["GIT_CONFIG_NOSYSTEM"] = "1"
        };
        var git = await Task.Run(() => CodeCommands.GitToItsEnd(byGit, Cancel.None, noSystem, "pull"));
        var lode = await Task.Run(() => GitPull.Run(byLode, Cancel.None, noSystem));

        await Assert.That(lode.Succeeded).IsEqualTo(git.Succeeded);
        await Assert.That(Shape(byLode)).IsEqualTo(Shape(byGit));
        await Assert.That(Scratch.Git(byLode, "rev-parse", "HEAD^{tree}")).IsEqualTo(Scratch.Git(byGit, "rev-parse", "HEAD^{tree}"));
        await Assert.That(Scratch.Git(byLode, "status", "--porcelain")).IsEqualTo(Scratch.Git(byGit, "status", "--porcelain"));
        await Assert.That(CodeCommands.Unfinished(byLode)).IsEqualTo(CodeCommands.Unfinished(byGit));
        foreach (var refusal in git.Output.Split('\n').Where(_ => _.StartsWith("fatal:", StringComparison.Ordinal) || _.StartsWith("error:", StringComparison.Ordinal)))
        {
            await Assert.That(lode.Output).Contains(refusal.Trim());
        }

        // The branch's commits, by subject, as a graph, so a merge kept shows as one, and the
        // branch checked out.
        static string Shape(string repo) =>
            $"{Scratch.Git(repo, "branch", "--show-current")}\n{Scratch.Git(repo, "log", "--graph", "--format=%s")}";
    }

    // Where the branch is as a pull begins: with a commit of its own, as origin has one, or one
    // of its own merged in from a branch of its own, or none, behind; or ahead, origin having
    // nothing new; or with a change not staged, or one staged, and a commit of its own; or on no
    // branch; or on one tracking none; or on one tracking one origin has deleted since.
    static async Task Start(string clone, string start)
    {
        if (start != "behind")
        {
            await File.WriteAllTextAsync(Path.Combine(clone, "ours.txt"), "ours");
            Scratch.Git(clone, "add", "ours.txt");
            Scratch.Git(clone, "commit", "-m", "Ours");
        }

        switch (start)
        {
            case "merged":
                Scratch.Git(clone, "switch", "-c", "side", "HEAD~1");
                await File.WriteAllTextAsync(Path.Combine(clone, "side.txt"), "side");
                Scratch.Git(clone, "add", "side.txt");
                Scratch.Git(clone, "commit", "-m", "Side");
                Scratch.Git(clone, "switch", "main");
                Scratch.Git(clone, "merge", "--no-ff", "-m", "Merge side", "side");
                break;
            case "dirty":
                await File.WriteAllTextAsync(Path.Combine(clone, "tracked.txt"), "uncommitted");
                break;
            case "staged":
                await File.WriteAllTextAsync(Path.Combine(clone, "tracked.txt"), "staged");
                Scratch.Git(clone, "add", "tracked.txt");
                break;
            case "detached":
                Scratch.Git(clone, "switch", "--detach");
                break;
            case "tracking none":
                Scratch.Git(clone, "switch", "-c", "local");
                break;
            case "gone":
                Scratch.Git(clone, "switch", "-c", "feature");
                Scratch.Git(clone, "push", "-u", "origin", "feature");
                Scratch.Git(clone, "push", "origin", ":feature");
                break;
        }
    }

    // A commit origin's branch had when the branch last took from it, and has had taken off it
    // since, a force push say, is left out by a pull that rebases, as git pull leaves it out. The
    // branch's own commits are those since where origin's was, not those since where the two
    // last met, which kept the commit, for the next push to put back.
    [Test]
    public async Task PullRebasingLeavesOutWhatOriginTookOff()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "dropped.txt"), "dropped");
        Scratch.Git(repo, "add", "dropped.txt");
        Scratch.Git(repo, "commit", "-m", "Dropped");
        Scratch.Git(repo, "push");
        var byGit = code.Clone("Repo", "ByGit");
        var byLode = code.Clone("Repo", "ByLode");
        Scratch.Git(repo, "reset", "--hard", "HEAD~1");
        await File.WriteAllTextAsync(Path.Combine(repo, "theirs.txt"), "theirs");
        Scratch.Git(repo, "add", "theirs.txt");
        Scratch.Git(repo, "commit", "-m", "Theirs");
        Scratch.Git(repo, "push", "--force");
        foreach (var clone in (string[]) [byGit, byLode])
        {
            await File.WriteAllTextAsync(Path.Combine(clone, "ours.txt"), "ours");
            Scratch.Git(clone, "add", "ours.txt");
            Scratch.Git(clone, "commit", "-m", "Ours");
            Scratch.Git(clone, "config", "pull.rebase", "true");
        }

        var git = await Task.Run(() => CodeCommands.GitToItsEnd(byGit, Cancel.None, "pull"));
        var lode = await Task.Run(() => GitPull.Run(byLode, Cancel.None));

        await Verify(
                new
                {
                    gitSucceeded = git.Succeeded,
                    lodeSucceeded = lode.Succeeded,
                    byGit = Scratch.Git(byGit, "log", "--format=%s"),
                    byLode = Scratch.Git(byLode, "log", "--format=%s"),
                    byLodeFiles = Files(byLode)
                })
            .Snapshot(
                """
                {
                  gitSucceeded: true,
                  lodeSucceeded: true,
                  byGit:
                Ours
                Theirs
                Initial,
                  byLode:
                Ours
                Theirs
                Initial,
                  byLodeFiles: {
                    ours.txt: ours,
                    theirs.txt: theirs,
                    tracked.txt: original
                  }
                }
                """);
    }

    // A branch with nothing in common with origin's, made here rather than cloned say, is
    // rebased onto it whole by a pull that rebases, as git pull rebases it.
    [Test]
    public async Task PullRebasingTakesABranchWithNothingInCommon()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var apart = new List<string>();
        foreach (var name in (string[]) ["ByGit", "ByLode"])
        {
            var made = Directory.CreateDirectory(code.At(name)).FullName;
            Scratch.Git(made, "init", "--initial-branch=main");
            Scratch.Identify(made);
            await File.WriteAllTextAsync(Path.Combine(made, "ours.txt"), "ours");
            Scratch.Git(made, "add", "ours.txt");
            Scratch.Git(made, "commit", "-m", "Ours");
            Scratch.Git(made, "remote", "add", "origin", code.Origin("Repo"));
            Scratch.Git(made, "config", "branch.main.remote", "origin");
            Scratch.Git(made, "config", "branch.main.merge", "refs/heads/main");
            Scratch.Git(made, "config", "pull.rebase", "true");
            apart.Add(made);
        }

        var git = await Task.Run(() => CodeCommands.GitToItsEnd(apart[0], Cancel.None, "pull"));
        var lode = await Task.Run(() => GitPull.Run(apart[1], Cancel.None));

        await Verify(
                new
                {
                    gitSucceeded = git.Succeeded,
                    lodeSucceeded = lode.Succeeded,
                    byGit = Scratch.Git(apart[0], "log", "--format=%s"),
                    byLode = Scratch.Git(apart[1], "log", "--format=%s")
                })
            .Snapshot(
                """
                {
                  gitSucceeded: true,
                  lodeSucceeded: true,
                  byGit:
                Ours
                Initial,
                  byLode:
                Ours
                Initial
                }
                """);
    }

    // Origin given a commit the repository hasn't got, from another clone, adding a file.
    static void PushTheirs(Scratch code, string file)
    {
        var other = code.Clone("Repo", $"Other{Guid.NewGuid():N}");
        File.WriteAllText(Path.Combine(other, file), "theirs");
        Scratch.Git(other, "add", file);
        Scratch.Git(other, "commit", "-m", "Theirs");
        Scratch.Git(other, "push");
    }

    // A path as sh takes it, its slashes forward.
    static string ForShell(string path) =>
        path.Replace('\\', '/');

    static async Task Until(Func<bool> condition)
    {
        var started = Stopwatch.StartNew();
        while (!condition())
        {
            if (started.Elapsed > TimeSpan.FromSeconds(30))
            {
                throw new("Never came");
            }

            await Task.Delay(20);
        }
    }

    // Push refusing files in conflict says what to do about the merge they are from.
    [Test]
    public async Task PushSaysHowToSettleAMerge()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "false");
        Scratch.Git(repo, "fetch");
        CodeCommands.Git(repo, "merge", "origin/main");

        var result = (await CodeCommands.Push([repo], "Tidy up")).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("Files in it are still in conflict, from a merge not finished, so nothing was committed or pushed. Settle its conflicts in Changes and commit it, or abort it there.");
    }

    // Changes has no rebase to go on with, so a rebase is left to git.
    [Test]
    public async Task PushSaysHowToSettleARebase()
    {
        using var code = new Scratch();
        var repo = Conflicting(code, "true");
        Scratch.Git(repo, "fetch");
        CodeCommands.Git(repo, "rebase", "origin/main");

        var result = (await CodeCommands.Push([repo], "Tidy up")).Single();

        await Verify(
                new
                {
                    unfinished = CodeCommands.Unfinished(repo),
                    result
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  unfinished: rebase,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Files in it are still in conflict, from a rebase not finished, so nothing was committed or pushed. Go on with it once its conflicts are settled, git rebase --continue, or give it up, git rebase --abort.
                  }
                }
                """);
    }

    // A fork's Fetch learns what upstream has too, as GitHub Desktop's does.
    [Test]
    public async Task FetchInAForkFetchesUpstreamToo()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var results = await CodeCommands.Fetch([fork]);

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Scratch.Git(fork, "rev-parse", "upstream/main")).IsEqualTo(upstream);
    }

    // A branch deleted on origin, merged and deleted on its site say, goes from the branches
    // here as Fetch learns it has gone, as git fetch --prune takes it away, rather than piling
    // up as origin/x. In a fork, upstream's too.
    [Test]
    public async Task FetchPrunesWhatOriginDeleted()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var fork = code.CreateFork("Fork");
        Scratch.Git(repo, "push", "origin", "HEAD:refs/heads/merged");
        Scratch.Git(fork, "push", "origin", "HEAD:refs/heads/merged");
        Scratch.Git(code.At("ForkUpstream"), "push", "origin", "HEAD:refs/heads/released");
        Scratch.Git(fork, "fetch", "upstream");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        var forkElsewhere = code.Clone("Fork", "ForkElsewhere");
        Scratch.Git(elsewhere, "push", "origin", "--delete", "merged");
        Scratch.Git(forkElsewhere, "push", "origin", "--delete", "merged");
        Scratch.Git(code.At("ForkUpstream"), "push", "origin", "--delete", "released");
        var before = new
        {
            repo = RemoteBranches(repo),
            fork = RemoteBranches(fork)
        };

        var results = await CodeCommands.Fetch([repo, fork]);

        await Verify(
                new
                {
                    before,
                    results,
                    after = new
                    {
                        repo = RemoteBranches(repo),
                        fork = RemoteBranches(fork)
                    }
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  before: {
                    repo: [
                      origin/main,
                      origin/merged
                    ],
                    fork: [
                      origin/main,
                      origin/merged,
                      upstream/main,
                      upstream/released
                    ]
                  },
                  results: [
                    {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                From {Code}\origins\Repo
                 - [deleted]         (none)     -> origin/merged
                    },
                    {
                      Repo: {Code}\Fork,
                      Succeeded: true,
                      Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\Fork
                 - [deleted]         (none)     -> origin/merged
                From {Code}\origins\ForkUpstream
                 - [deleted]         (none)     -> upstream/released
                    }
                  ],
                  after: {
                    repo: [
                      origin/main
                    ],
                    fork: [
                      origin/main,
                      upstream/main
                    ]
                  }
                }
                """);

        // Not where each remote's HEAD points, which later versions of git fetch.
        static IEnumerable<string> RemoteBranches(string repo) =>
            Scratch.Git(repo, "branch", "--remotes", "--format=%(refname:lstrip=2)")
                .Split('\n')
                .Where(_ => !_.EndsWith("/HEAD", StringComparison.Ordinal));
    }

    [Test]
    public async Task AForkIsARepositoryWithAnUpstream()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Fork");
        var repo = code.CreateRepo("Repo");

        await Assert.That(CodeCommands.IsFork(fork)).IsTrue();
        await Assert.That(CodeCommands.IsFork(repo)).IsFalse();
    }

    // Upstream's commits come in, and go to origin: the fork's main is upstream's.
    [Test]
    public async Task SyncForkBringsInUpstreamAndPushesToOrigin()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(upstream);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(upstream);
    }

    // A tag named upstream/main, as an old one fetched from upstream can be, is what git takes
    // the short name for: upstream's branch comes in all the same, not the tag's old commit,
    // which would leave the fork as far behind as it was.
    [Test]
    public async Task SyncForkBringsInUpstreamPastATagOfTheSameName()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        Scratch.Git(fork, "tag", "upstream/main");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(upstream);
    }

    // A branch with commits of its own gets a merge, as GitHub Desktop's Update from upstream
    // makes, and that goes to origin.
    [Test]
    public async Task SyncForkMergesIntoABranchWithCommitsOfItsOwn()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        await File.WriteAllTextAsync(Path.Combine(fork, "mine.txt"), "mine");
        Scratch.Git(fork, "add", "mine.txt");
        Scratch.Git(fork, "commit", "-m", "Mine");
        code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(Scratch.Git(fork, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    result,
                    files = Files(fork),
                    // The commit, then its two parents.
                    commitAndParents = Scratch.Git(fork, "rev-list", "--parents", "-1", "HEAD").Split(' ').Length
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\RepoUpstream
                   {Sha}..{Sha}  main       -> upstream/main
                Merge made by the 'ort' strategy.
                 upstream.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 upstream.txt
                To {Code}\origins\Repo.git
                   {Sha}..{Sha}  main -> main
                  },
                  files: {
                    mine.txt: mine,
                    tracked.txt: original,
                    upstream.txt: upstream
                  },
                  commitAndParents: 3
                }
                """);
    }

    // Both changed the same line: the merge is undone, so the fork isn't left part way through
    // one, and nothing goes to origin.
    [Test]
    public async Task SyncForkUndoesAMergeThatWouldConflict()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        await File.WriteAllTextAsync(Path.Combine(fork, "tracked.txt"), "mine");
        Scratch.Git(fork, "commit", "-am", "Mine");
        var mine = Scratch.Git(fork, "rev-parse", "HEAD");
        var origin = Scratch.Git(code.Origin("Repo"), "rev-parse", "main");
        code.CommitUpstream("Repo", "tracked.txt", "theirs");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(mine);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(origin);
        await Verify(
                new
                {
                    result,
                    merging = File.Exists(Path.Combine(fork, ".git", "MERGE_HEAD")),
                    status = Scratch.Git(fork, "status", "--porcelain")
                })
            .ScrubMember<CodeCommands.Conflict>(_ => _.Commit)
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\RepoUpstream
                   {Sha}..{Sha}  main       -> upstream/main
                Auto-merging tracked.txt
                CONFLICT (content): Merge conflict in tracked.txt
                Automatic merge failed; fix conflicts and then commit the result.
                Merging upstream/main would conflict, so nothing was pushed. The merge was undone: merge it yourself, settling the conflicts.
                In conflict:
                tracked.txt,
                    Conflict: {
                      Redo: git merge upstream/main,
                      Unfinished: merge,
                      Files: [
                        tracked.txt
                      ],
                      Part: ForkBehind,
                      Branch: main,
                      Commit: {Scrubbed}
                    }
                  },
                  merging: false,
                  status:
                }
                """);
    }

    // As Pull: part way through a merge of the user's own, its conflicts settled, the merge git
    // then refuses to begin would be undone, taking that one with it.
    [Test]
    public async Task SyncForkLeavesAMergeNotFinished()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        await File.WriteAllTextAsync(Path.Combine(fork, "tracked.txt"), "mine");
        Scratch.Git(fork, "commit", "-am", "Mine");
        code.CommitUpstream("Repo", "tracked.txt", "theirs");
        Scratch.Git(fork, "fetch", "upstream");
        var merge = CodeCommands.Git(fork, "merge", "upstream/main");
        await File.WriteAllTextAsync(Path.Combine(fork, "tracked.txt"), "settled");
        Scratch.Git(fork, "add", "tracked.txt");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Verify(
                new
                {
                    mergeSucceeded = merge.Succeeded,
                    result,
                    unfinished = CodeCommands.Unfinished(fork),
                    files = Files(fork)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  mergeSucceeded: false,
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: It is part way through a merge, so nothing was merged or pushed. Settle its conflicts in Changes and commit it, or abort it there.
                  },
                  unfinished: merge,
                  files: {
                    tracked.txt: settled
                  }
                }
                """);
    }

    // Git won't merge over an uncommitted change to a file the merge changes: nothing is
    // merged, and the change stays.
    [Test]
    public async Task SyncForkKeepsUncommittedChangesInTheWay()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        await File.WriteAllTextAsync(Path.Combine(fork, "tracked.txt"), "uncommitted");
        var before = Scratch.Git(fork, "rev-parse", "HEAD");
        code.CommitUpstream("Repo", "tracked.txt", "theirs");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(before);
        await Verify(
                new
                {
                    result,
                    files = Files(fork)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\RepoUpstream
                   {Sha}..{Sha}  main       -> upstream/main
                Updating {Sha}..{Sha}

                error: Your local changes to the following files would be overwritten by merge:
                	tracked.txt
                Please commit your changes or stash them before you merge.
                Aborting
                Couldn't merge upstream/main, so nothing was merged or pushed.
                  },
                  files: {
                    tracked.txt: uncommitted
                  }
                }
                """);
    }

    // Origin has a commit the fork hasn't, from syncing on GitHub say: it comes in first, so the
    // push isn't refused.
    [Test]
    public async Task SyncForkCatchesUpWithOriginFirst()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "other.txt"), "other");
        Scratch.Git(other, "add", "other.txt");
        Scratch.Git(other, "commit", "-m", "Other");
        Scratch.Git(other, "push", "origin");
        code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(Scratch.Git(fork, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    result,
                    files = Files(fork)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\Repo
                   {Sha}..{Sha}  main       -> origin/main
                From {Code}\origins\RepoUpstream
                   {Sha}..{Sha}  main       -> upstream/main
                Updating {Sha}..{Sha}
                Fast-forward
                 other.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 other.txt
                Merge made by the 'ort' strategy.
                 upstream.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 upstream.txt
                To {Code}\origins\Repo.git
                   {Sha}..{Sha}  main -> main
                  },
                  files: {
                    other.txt: other,
                    tracked.txt: original,
                    upstream.txt: upstream
                  }
                }
                """);
    }

    // Commits both here and on origin, that the other hasn't: there is no telling how that is to
    // be settled, so nothing is done.
    [Test]
    public async Task SyncForkLeavesABranchThatHasDivergedFromOrigin()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        var other = code.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "other.txt"), "other");
        Scratch.Git(other, "add", "other.txt");
        Scratch.Git(other, "commit", "-m", "Other");
        Scratch.Git(other, "push", "origin");
        await File.WriteAllTextAsync(Path.Combine(fork, "mine.txt"), "mine");
        Scratch.Git(fork, "add", "mine.txt");
        Scratch.Git(fork, "commit", "-m", "Mine");
        var mine = Scratch.Git(fork, "rev-parse", "HEAD");
        code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("diverged from origin/main: 1 commit here aren't there");
        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(mine);
    }

    // An upstream added by hand has no HEAD recorded: upstream is asked, and its answer
    // recorded, for the state to count against from then on.
    [Test]
    public async Task SyncForkRecordsUpstreamsDefaultBranch()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        Scratch.Git(fork, "remote", "set-head", "upstream", "--delete");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(fork, "symbolic-ref", "refs/remotes/upstream/HEAD")).IsEqualTo("refs/remotes/upstream/main");
        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(upstream);
    }

    // As Push, nothing to merge into with no branch checked out.
    [Test]
    public async Task SyncForkLeavesAForkWithNoBranchCheckedOut()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        Scratch.Git(fork, "switch", "--detach");
        code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("No branch is checked out in it, so nothing was merged or pushed.");
    }

    // A branch of the fork's own, made here, tracks none: upstream is merged into it, then it
    // goes to origin, under its own name, which it tracks from then on, rather than the push
    // being refused once the merge is made.
    [Test]
    public async Task SyncForkPublishesABranchTrackingNone()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        Scratch.Git(fork, "config", "push.autoSetupRemote", "false");
        Scratch.Git(fork, "switch", "-c", "feature");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(Scratch.Git(fork, "rev-parse", "HEAD")).IsEqualTo(upstream);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(upstream);
        await Verify(
                new
                {
                    result,
                    tracks = Scratch.Git(fork, "rev-parse", "--abbrev-ref", "feature@{upstream}")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Fetching origin
                Fetching upstream

                From {Code}\origins\RepoUpstream
                   {Sha}..{Sha}  main       -> upstream/main
                Updating {Sha}..{Sha}
                Fast-forward
                 upstream.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 upstream.txt
                branch 'feature' set up to track 'origin/feature'.

                To {Code}\origins\Repo.git
                 * [new branch]      HEAD -> feature
                Published feature to origin, as origin/feature, which it tracks from now on.
                  },
                  tracks: origin/feature
                }
                """);
    }

    // A tag goes on the commit each repository is at, and to origin. A second of the same name
    // fails, leaving the first.
    [Test]
    public async Task TagTagsAndPushes()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");

        var tagged = (await CodeCommands.Tag([repo], "v1.0")).Single();
        var again = (await CodeCommands.Tag([repo], "v1.0")).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "v1.0^{commit}")).IsEqualTo(Scratch.Git(repo, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    tagged,
                    again,
                    originTags = Scratch.Git(code.Origin("Repo"), "tag")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  tagged: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Tagged v1.0
                To {Code}\origins\Repo.git
                 * [new tag]         v1.0 -> v1.0
                  },
                  again: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: fatal: tag 'v1.0' already exists
                  },
                  originTags: v1.0
                }
                """);
    }

    // With tag.gpgSign set, a tag is signed, which takes a message, and git would wait on an
    // editor nobody sees for it: the tag's name is its message, so it needs none. A stand-in
    // signs, as gpg would, here a script saying it has, as git asks gpg to.
    [Test]
    public async Task TagSignedAsGitConfigSaysNeedsNoEditor()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var gpg = code.At("gpg.sh");
        await File.WriteAllTextAsync(
            gpg,
            """
                #!/bin/sh
                cat > /dev/null
                printf -- '-----BEGIN PGP SIGNATURE-----\nstand-in\n-----END PGP SIGNATURE-----\n'
                printf '\n[GNUPG:] SIG_CREATED D 1 8 00 0 STAND-IN\n' >&2
                """.ReplaceLineEndings("\n"));
        Scratch.Git(repo, "config", "tag.gpgSign", "true");
        Scratch.Git(repo, "config", "gpg.program", gpg.Replace('\\', '/'));
        Scratch.Git(repo, "config", "core.editor", "sleep 60;:");
        var started = Stopwatch.StartNew();

        var result = (await CodeCommands.Tag([repo], "v1.0").WaitAsync(TimeSpan.FromSeconds(30))).Single();

        await Assert.That(started.Elapsed).IsLessThan(TimeSpan.FromSeconds(20));
        await Assert.That(result.Succeeded).IsTrue();
        var tag = Scratch.Git(repo, "cat-file", "tag", "v1.0");
        await Assert.That(tag).Contains("\n\nv1.0\n-----BEGIN PGP SIGNATURE-----\nstand-in\n");
        await Assert.That(Scratch.Git(code.Origin("Repo"), "cat-file", "tag", "v1.0")).IsEqualTo(tag);
    }

    // A git that had ended, having done what it was asked, is not failed by a cancel that came
    // after: a push that had reached origin was said to have failed, and the tag it pushed was
    // then taken off here, though origin had it. Git here ends at once, saying it is done, while
    // what it started holds its output open a while longer, so the cancel comes after it has
    // ended and before that is seen.
    [Test]
    public async Task AGitThatHadEndedIsNotFailedByACancelAfter()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var cancel = new CancelSource();

        var result = CodeCommands.Git(
            repo,
            cancel.Token,
            network: false,
            _ =>
            {
                if (_ == "done")
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                    cancel.Cancel();
                }
            },
            ["-c", "alias.ends=!sleep 5 & echo done >&2", "ends"]);

        await Assert.That(cancel.IsCancellationRequested).IsTrue();
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).IsEqualTo("done");
    }

    // A push stopped part way, cancelled, may have reached origin all the same. Here it has:
    // origin has the tag, and is slow to say so, a hook of its saying when it is there. The tag
    // is kept, and said to be, rather than taken off as one that didn't reach origin is, which
    // left a release tagged on origin and nothing here to show for it.
    [Test]
    public async Task ATagWhosePushIsStoppedPartWayIsKept()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var reached = code.At("reached");
        var hooks = Directory.CreateDirectory(Path.Combine(code.Origin("Repo"), "hooks")).FullName;

        // The shell is the sleep, rather than its parent, so stopping git stops it too.
        await File.WriteAllTextAsync(Path.Combine(hooks, "post-receive"), $"#!/bin/sh\ntouch '{ForShell(reached)}'\nexec sleep 60\n");
        using var cancel = new CancelSource();

        var tagging = CodeCommands.Tag([repo], "v1.0", cancel: cancel.Token);
        await Until(() => File.Exists(reached));
        await cancel.CancelAsync();
        var result = (await tagging.WaitAsync(TimeSpan.FromSeconds(30), Cancel.None)).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("Cancelled");
        await Assert.That(result.Output).EndsWith("The tag was kept, as its push was stopped part way, so it may have reached origin. To tag again, delete it in History first, which deletes it from origin too.");
        await Assert.That(Scratch.Git(code.Origin("Repo"), "tag")).IsEqualTo("v1.0");
        await Assert.That(Scratch.Git(repo, "tag")).IsEqualTo("v1.0");
    }

    static GitCommit Commit(string repo, string sha)
    {
        var parents = Scratch.Git(repo, "rev-list", "--parents", "-n", "1", sha)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Skip(1)
            .ToList();
        return new(sha, parents, "", DateTimeOffset.Now, [], "");
    }

    // History's Revert commit: a new commit undoing the one picked, on the branch, not pushed.
    [Test]
    public async Task RevertCommitsWhatUndoesTheCommit()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Scratch.Git(repo, "commit", "-am", "Second");
        var second = Scratch.Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "other.txt"), "other");
        Scratch.Git(repo, "add", "other.txt");
        Scratch.Git(repo, "commit", "-m", "Third");
        var third = Scratch.Git(repo, "rev-parse", "HEAD");

        var reverted = (await CodeCommands.Revert(repo, Commit(repo, second))).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD^")).IsEqualTo(third);
        await Verify(
                new
                {
                    reverted,
                    lastCommit = Scratch.Git(repo, "log", "-1", "--format=%s"),
                    files = Files(repo),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  reverted: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                [main {Sha}] Revert "Second"
                 Date: {Date}
                 1 file changed, 1 insertion(+), 1 deletion(-)
                  },
                  lastCommit: Revert "Second",
                  files: {
                    other.txt: other,
                    tracked.txt: original
                  },
                  status:
                }
                """);
    }

    // A merge is undone against its first parent, the branch it was merged into.
    [Test]
    public async Task RevertUndoesAMergeAgainstItsFirstParent()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var main = Scratch.Git(repo, "symbolic-ref", "--short", "HEAD");
        Scratch.Git(repo, "checkout", "-b", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "feature.txt"), "feature");
        Scratch.Git(repo, "add", "feature.txt");
        Scratch.Git(repo, "commit", "-m", "Feature");
        Scratch.Git(repo, "checkout", main);
        await File.WriteAllTextAsync(Path.Combine(repo, "main.txt"), "main");
        Scratch.Git(repo, "add", "main.txt");
        Scratch.Git(repo, "commit", "-m", "Main");
        Scratch.Git(repo, "merge", "--no-ff", "--no-edit", "feature");
        var merge = Scratch.Git(repo, "rev-parse", "HEAD");

        var reverted = (await CodeCommands.Revert(repo, Commit(repo, merge))).Single();

        await Verify(
                new
                {
                    reverted,
                    files = Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  reverted: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                [main {Sha}] Revert "Merge branch 'feature'"
                 Date: {Date}
                 1 file changed, 1 deletion(-)
                 delete mode 100644 feature.txt
                  },
                  files: {
                    main.txt: main,
                    tracked.txt: original
                  }
                }
                """);
    }

    // One that conflicts with what has changed since is given up: nothing committed, and the
    // repository not left part way through a revert.
    [Test]
    public async Task RevertThatConflictsIsGivenUp()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "second");
        Scratch.Git(repo, "commit", "-am", "Second");
        var second = Scratch.Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "third");
        Scratch.Git(repo, "commit", "-am", "Third");
        var third = Scratch.Git(repo, "rev-parse", "HEAD");

        var reverted = (await CodeCommands.Revert(repo, Commit(repo, second))).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(third);
        await Verify(
                new
                {
                    reverted,
                    status = Scratch.Git(repo, "status", "--porcelain"),
                    reverting = File.Exists(Path.Combine(repo, ".git", "REVERT_HEAD"))
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(second[..7], "{second}"))
            .Snapshot(
                """
                {
                  reverted: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                Auto-merging tracked.txt
                CONFLICT (content): Merge conflict in tracked.txt

                error: could not revert {second}... Second
                The revert conflicts with what has changed since, so it was given up, and nothing was committed.
                  },
                  status: ,
                  reverting: false
                }
                """);
    }

    // History's Undo commit: the last commit off the branch, its changes left uncommitted and
    // unstaged, a file it added untracked again, and what was uncommitted already as it was.
    [Test]
    public async Task UndoCommitLeavesItsChangesUncommitted()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var initial = Scratch.Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "added.txt"), "added");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "Second");
        var second = Scratch.Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "other.txt"), "other");

        var undone = (await CodeCommands.UndoCommit(repo, Commit(repo, second))).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial);
        await Verify(
                new
                {
                    undone,
                    unstaged = Scratch.Git(repo, "diff", "--name-only"),
                    staged = Scratch.Git(repo, "diff", "--cached", "--name-only"),
                    untracked = Scratch.Git(repo, "ls-files", "--others", "--exclude-standard").Split('\n'),
                    files = Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  undone: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                  },
                  unstaged: tracked.txt,
                  staged: ,
                  untracked: [
                    added.txt,
                    other.txt
                  ],
                  files: {
                    added.txt: added,
                    other.txt: other,
                    tracked.txt: changed
                  }
                }
                """);
    }

    // The first commit undone leaves the branch with none, still checked out, its files staged.
    [Test]
    public async Task UndoCommitOfTheFirstCommit()
    {
        using var code = new Scratch();
        var repo = code.At("Fresh");
        Directory.CreateDirectory(repo);
        Scratch.Git(repo, "init", "--initial-branch=main");
        Scratch.Identify(repo);
        await File.WriteAllTextAsync(Path.Combine(repo, "first.txt"), "first");
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", "First");
        var first = Scratch.Git(repo, "rev-parse", "HEAD");

        var undone = (await CodeCommands.UndoCommit(repo, Commit(repo, first))).Single();

        await Verify(
                new
                {
                    undone,
                    hasACommit = CodeCommands.Git(repo, "rev-parse", "--verify", "--quiet", "HEAD").Succeeded,
                    branch = Scratch.Git(repo, "symbolic-ref", "--short", "HEAD"),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  undone: {
                    Repo: {Code}\Fresh,
                    Succeeded: true,
                    Output:
                  },
                  hasACommit: false,
                  branch: main,
                  status: A  first.txt
                }
                """);
    }

    // Nothing is undone where the commit has been pushed, or isn't the last any more, as
    // History's arrows may be older than the branch.
    [Test]
    public async Task UndoCommitLeavesAPushedOrOlderCommit()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var pushed = Scratch.Git(repo, "rev-parse", "HEAD");
        var pushedUndone = (await CodeCommands.UndoCommit(repo, Commit(repo, pushed))).Single();
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "second");
        Scratch.Git(repo, "commit", "-am", "Second");
        var second = Scratch.Git(repo, "rev-parse", "HEAD");
        Scratch.Git(repo, "commit", "--allow-empty", "-m", "Third");
        var third = Scratch.Git(repo, "rev-parse", "HEAD");

        var olderUndone = (await CodeCommands.UndoCommit(repo, Commit(repo, second))).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(third);
        await Verify(
                new
                {
                    pushedUndone,
                    olderUndone,
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _
                .Replace(pushed[..7], "{pushed}")
                .Replace(second[..7], "{second}"))
            .Snapshot(
                """
                {
                  pushedUndone: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Nothing was undone: {pushed} has been pushed, and changing it would mean pushing with force.
                  },
                  olderUndone: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Nothing was undone: {second} isn't the last commit on the branch any more.
                  },
                  status:
                }
                """);
    }

    // On a branch tracking none, as GitHub Desktop has it: a commit no remote's branch has is
    // undone, and one a remote's branch has isn't.
    [Test]
    public async Task UndoCommitOnABranchTrackingNone()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var initial = Scratch.Git(repo, "rev-parse", "HEAD");
        Scratch.Git(repo, "switch", "-q", "--no-track", "-c", "feature", "origin/main");
        var atOrigin = (await CodeCommands.UndoCommit(repo, Commit(repo, initial))).Single();
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "feature");
        Scratch.Git(repo, "commit", "-am", "Feature");
        var feature = Scratch.Git(repo, "rev-parse", "HEAD");

        var undone = (await CodeCommands.UndoCommit(repo, Commit(repo, feature))).Single();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial);
        await Verify(
                new
                {
                    atOrigin,
                    undone,
                    unstaged = Scratch.Git(repo, "diff", "--name-only")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(initial[..7], "{initial}"))
            .Snapshot(
                """
                {
                  atOrigin: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Nothing was undone: {initial} is on a remote's branch already.
                  },
                  undone: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                  },
                  unstaged: tracked.txt
                }
                """);
    }

    // What Undo commit asks: what becomes of the commit, of what is typed and uncommitted
    // already, and of a merge's commits or the branch of a first commit.
    [Test]
    public async Task UndoCommitQuestion()
    {
        var commit = new GitCommit("e5f1a2b3c4d5e6f7a8b9c0d1e2f3a4b5c6d7e8f9", ["a1b2c3d4"], "Ada", DateTimeOffset.Now, [], "Rename several items");
        var merge = commit with
        {
            Parents = ["a1b2c3d4", "b2c3d4e5"]
        };
        var first = commit with
        {
            Parents = []
        };

        await Verify(
                new
                {
                    commit = CodeMenu.UndoCommitQuestion(@"C:\Code\Lode", commit, false, false),
                    typedAndUncommitted = CodeMenu.UndoCommitQuestion(@"C:\Code\Lode", commit, true, true),
                    merge = CodeMenu.UndoCommitQuestion(@"C:\Code\Lode", merge, false, false),
                    first = CodeMenu.UndoCommitQuestion(@"C:\Code\Lode", first, false, false)
                })
            .Snapshot(
                """
                {
                  commit:
                Undo e5f1a2b "Rename several items" in Lode?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.,
                  typedAndUncommitted:
                Undo e5f1a2b "Rename several items" in Lode?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again. They replace what is typed there.

                What is uncommitted already stays as it is, among its changes.,
                  merge:
                Undo e5f1a2b "Rename several items" in Lode?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.

                It is a merge: what it brought in is left uncommitted, and the commits it merged are no longer on the branch.,
                  first:
                Undo e5f1a2b "Rename several items" in Lode?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.

                It is the first commit: the branch is left with none, its files staged.
                }
                """);
    }

    // Given a commit, as History tags the one picked, the tag goes on that, not the one checked
    // out, and to origin.
    [Test]
    public async Task TagTagsTheCommitGiven()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var first = Scratch.Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Scratch.Git(repo, "commit", "-am", "Second");

        var tagged = (await CodeCommands.Tag([repo], "v0.9", commit: first)).Single();

        await Assert.That(tagged.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(repo, "rev-parse", "v0.9^{commit}")).IsEqualTo(first);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "v0.9^{commit}")).IsEqualTo(first);
        // On origin's branch already, the tag goes alone: the commit after it stays unpushed.
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(first);
    }

    // Given a commit not yet pushed, as History tags one, it goes with the tag, with those
    // before it, but not those after it, so origin's branch has the commit tagged, not only the
    // tag, and the branch is no longer ahead by it.
    [Test]
    public async Task TagPushesTheCommitGivenWhereNotYetPushed()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        foreach (var name in new[]
                 {
                     "Second",
                     "Third",
                     "Fourth"
                 })
        {
            await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), name);
            Scratch.Git(repo, "commit", "-am", name);
        }

        var third = Scratch.Git(repo, "rev-parse", "HEAD~1");
        var head = Scratch.Git(repo, "rev-parse", "HEAD");

        var older = (await CodeCommands.Tag([repo], "v0.9", commit: third)).Single();

        await Assert.That(older.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(third);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "v0.9^{commit}")).IsEqualTo(third);
        await Assert.That(Scratch.Git(repo, "rev-list", "--count", "@{upstream}..HEAD")).IsEqualTo("1");

        var checkedOut = (await CodeCommands.Tag([repo], "v1.0", commit: head)).Single();

        await Assert.That(checkedOut.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(head);
        await Assert.That(Scratch.Git(repo, "rev-list", "--count", "@{upstream}..HEAD")).IsEqualTo("0");
    }

    // Given a commit on a branch origin hasn't got, the branch goes up to it with the tag, and
    // tracks origin's from then on, though git tracks only a branch pushed by name. Given another
    // branch's, as History shows while comparing, the tag goes alone.
    [Test]
    public async Task TagOfACommitGivenPushesANewBranchUpToIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "other");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "other");
        Scratch.Git(repo, "commit", "-am", "Other");
        var other = Scratch.Git(repo, "rev-parse", "HEAD");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "switch", "-c", "feature");
        foreach (var name in new[]
                 {
                     "First",
                     "Second"
                 })
        {
            await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), name);
            Scratch.Git(repo, "commit", "-am", name);
        }

        var first = Scratch.Git(repo, "rev-parse", "HEAD~1");

        var branch = (await CodeCommands.Tag([repo], "v1.0", commit: first)).Single();
        var otherBranch = (await CodeCommands.Tag([repo], "v0.1", commit: other)).Single();

        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(first);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "v0.1^{commit}")).IsEqualTo(other);
        await Verify(
                new
                {
                    branch,
                    otherBranch,
                    tracks = Scratch.Git(repo, "rev-parse", "--abbrev-ref", "@{upstream}"),
                    originBranches = Scratch.Git(code.Origin("Repo"), "branch", "--format=%(refname:short)").Split('\n')
                })
            .ScrubLinesWithReplace(code.Scrub)
            // The branch goes up to the commit given, which push names by its SHA.
            .ScrubLinesWithReplace(_ => _.Replace(first, "{first}"))
            .Snapshot(
                """
                {
                  branch: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Tagged v1.0
                To {Code}\origins\Repo.git
                 * [new branch]      {first} -> feature
                 * [new tag]         v1.0 -> v1.0
                  },
                  otherBranch: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Tagged v0.1
                To {Code}\origins\Repo.git
                 * [new tag]         v0.1 -> v0.1
                  },
                  tracks: origin/feature,
                  originBranches: [
                    feature,
                    main
                  ]
                }
                """);
    }

    // Commits not yet pushed go with the tag, so origin's branch has the commit tagged, not only
    // the tag.
    [Test]
    public async Task TagPushesCommitsNotYetPushedWithIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Scratch.Git(repo, "commit", "-am", "Second");

        var tagged = (await CodeCommands.Tag([repo], "v1.0")).Single();

        var head = Scratch.Git(repo, "rev-parse", "HEAD");
        await Assert.That(tagged.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "main")).IsEqualTo(head);
        await Assert.That(Scratch.Git(code.Origin("Repo"), "rev-parse", "v1.0^{commit}")).IsEqualTo(head);
    }

    // Given a commit message, the changes are committed first, new files too, and are in the
    // tag. Without one, the tag is of what is committed, and the changes stay as they are.
    [Test]
    public async Task TagCommitsTheChangesOnlyWhenAsked()
    {
        using var code = new Scratch();
        var asked = code.CreateRepo("Asked");
        var notAsked = code.CreateRepo("NotAsked");
        foreach (var repo in new[]
                 {
                     asked,
                     notAsked
                 })
        {
            await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
            await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");
        }

        var before = Scratch.Git(notAsked, "rev-parse", "HEAD");

        var committed = (await CodeCommands.Tag([asked], "v1.0", commitMessage: "Release")).Single();
        var left = (await CodeCommands.Tag([notAsked], "v1.0")).Single();

        await Assert.That(Scratch.Git(code.Origin("Asked"), "rev-parse", "main")).IsEqualTo(Scratch.Git(asked, "rev-parse", "HEAD"));
        await Assert.That(Scratch.Git(notAsked, "rev-parse", "v1.0^{commit}")).IsEqualTo(before);
        await Verify(
                new
                {
                    committed,
                    left,
                    tagged = Scratch.Git(asked, "log", "-1", "--format=%s", "v1.0"),
                    askedStatus = Scratch.Git(asked, "status", "--porcelain"),
                    notAskedStatus = Scratch.Git(notAsked, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  committed: {
                    Repo: {Code}\Asked,
                    Succeeded: true,
                    Output:
                [main {Sha}] Release
                 2 files changed, 2 insertions(+), 1 deletion(-)
                 create mode 100644 new.txt
                Tagged v1.0
                To {Code}\origins\Asked.git
                   {Sha}..{Sha}  HEAD -> main
                 * [new tag]         v1.0 -> v1.0
                  },
                  left: {
                    Repo: {Code}\NotAsked,
                    Succeeded: true,
                    Output:
                Tagged v1.0
                To {Code}\origins\NotAsked.git
                 * [new tag]         v1.0 -> v1.0
                  },
                  tagged: Release,
                  askedStatus: ,
                  notAskedStatus:
                M tracked.txt
                ?? new.txt
                }
                """);
    }

    static readonly Regex remoteHungUp = new(@"\s*fatal: the remote end hung up unexpectedly");

    // A branch diverged from origin's, as last fetched, is left untagged, to be pulled first.
    // One not known to have diverged, origin's not fetched since, has its push refused, and the
    // tag is taken off again, so it can be tagged once pulled.
    [Test]
    public async Task TagLeavesABranchThatHasDiverged()
    {
        using var code = new Scratch();
        var fetched = code.CreateRepo("Fetched");
        var unfetched = code.CreateRepo("Unfetched");
        foreach (var name in new[]
                 {
                     "Fetched",
                     "Unfetched"
                 })
        {
            var other = code.Clone(name, $"{name}Other");
            await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "from elsewhere");
            Scratch.Git(other, "commit", "-am", "Elsewhere");
            Scratch.Git(other, "push", "origin");
            var repo = code.At(name);
            await File.WriteAllTextAsync(Path.Combine(repo, "local.txt"), "local");
            Scratch.Git(repo, "add", ".");
            Scratch.Git(repo, "commit", "-m", "Local");
        }

        Scratch.Git(fetched, "fetch");

        var known = (await CodeCommands.Tag([fetched], "v1.0")).Single();
        var refused = (await CodeCommands.Tag([unfetched], "v1.0")).Single();

        // Whether git says the remote hung up, after the atomic push is refused, is down to
        // whether origin's end closed before git had done: some runs it does, some it doesn't.
        refused = refused with
        {
            Output = remoteHungUp.Replace(refused.Output, "")
        };

        await Verify(
                new
                {
                    known,
                    refused,
                    tags = new
                    {
                        fetched = Scratch.Git(fetched, "tag"),
                        unfetched = Scratch.Git(unfetched, "tag"),
                        fetchedOrigin = Scratch.Git(code.Origin("Fetched"), "tag"),
                        unfetchedOrigin = Scratch.Git(code.Origin("Unfetched"), "tag")
                    }
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  known: {
                    Repo: {Code}\Fetched,
                    Succeeded: false,
                    Output: main and origin's have each got commits the other hasn't, so nothing was tagged or pushed. Pull first.
                  },
                  refused: {
                    Repo: {Code}\Unfetched,
                    Succeeded: false,
                    Output:
                error: atomic push failed for ref refs/heads/main. status: 5
                To {Code}\origins\Unfetched.git
                 ! [rejected]        HEAD -> main (fetch first)
                 ! [rejected]        v1.0 -> v1.0 (atomic push failed)
                error: failed to push some refs to '{Code}\origins\Unfetched.git'
                The tag was taken off again, as it didn't reach origin.
                  },
                  tags: {
                    fetched: ,
                    unfetched: ,
                    fetchedOrigin: ,
                    unfetchedOrigin:
                  }
                }
                """);
    }

    // What is uncommitted isn't committed first where the tag would then be refused, the branch
    // behind origin's, or diverged from it, as last fetched: committed in all the same, it kept
    // a commit pushed nowhere, and no tag.
    [Test]
    public async Task TagCommitsNothingWhereItWouldThenBeRefused()
    {
        using var code = new Scratch();
        var behind = code.CreateRepo("Behind");
        var diverged = code.CreateRepo("Diverged");
        await File.WriteAllTextAsync(Path.Combine(diverged, "local.txt"), "local");
        Scratch.Git(diverged, "add", ".");
        Scratch.Git(diverged, "commit", "-m", "Local");
        foreach (var name in new[]
                 {
                     "Behind",
                     "Diverged"
                 })
        {
            var other = code.Clone(name, $"{name}Other");
            await File.WriteAllTextAsync(Path.Combine(other, "elsewhere.txt"), "from elsewhere");
            Scratch.Git(other, "add", ".");
            Scratch.Git(other, "commit", "-m", "Elsewhere");
            Scratch.Git(other, "push", "origin");
            var repo = code.At(name);
            Scratch.Git(repo, "fetch");
            await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        }

        var behindBefore = Scratch.Git(behind, "rev-parse", "HEAD");
        var divergedBefore = Scratch.Git(diverged, "rev-parse", "HEAD");

        var results = await CodeCommands.Tag([behind, diverged], "v1.0", commitMessage: "Release");

        await Assert.That(Scratch.Git(behind, "rev-parse", "HEAD")).IsEqualTo(behindBefore);
        await Assert.That(Scratch.Git(diverged, "rev-parse", "HEAD")).IsEqualTo(divergedBefore);
        await Verify(
                new
                {
                    results,
                    status = new
                    {
                        behind = Scratch.Git(behind, "status", "--porcelain"),
                        diverged = Scratch.Git(diverged, "status", "--porcelain")
                    },
                    tags = new
                    {
                        behind = Scratch.Git(behind, "tag"),
                        diverged = Scratch.Git(diverged, "tag")
                    }
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  results: [
                    {
                      Repo: {Code}\Behind,
                      Succeeded: false,
                      Output: main is behind origin's, so a commit made first couldn't be pushed with the tag: nothing was committed, tagged or pushed. Pull first.
                    },
                    {
                      Repo: {Code}\Diverged,
                      Succeeded: false,
                      Output: main and origin's have each got commits the other hasn't, so nothing was tagged or pushed. Pull first.
                    }
                  ],
                  status: {
                    behind: M tracked.txt,
                    diverged: M tracked.txt
                  },
                  tags: {
                    behind: ,
                    diverged:
                  }
                }
                """);
    }

    // A branch origin hasn't got goes with the tag, and tracks origin's from then on. Detached,
    // the tag goes alone.
    [Test]
    public async Task TagPushesANewBranchButNotADetachedHead()
    {
        using var code = new Scratch();
        var branched = code.CreateRepo("Branched");
        var detached = code.CreateRepo("Detached");
        Scratch.Git(branched, "switch", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(branched, "tracked.txt"), "feature");
        Scratch.Git(branched, "commit", "-am", "Feature");
        Scratch.Git(detached, "switch", "--detach");
        await File.WriteAllTextAsync(Path.Combine(detached, "tracked.txt"), "detached");
        Scratch.Git(detached, "commit", "-am", "Detached");

        var results = await CodeCommands.Tag([branched, detached], "v1.0");

        await Assert.That(Scratch.Git(code.Origin("Branched"), "rev-parse", "feature")).IsEqualTo(Scratch.Git(branched, "rev-parse", "HEAD"));
        await Assert.That(Scratch.Git(code.Origin("Detached"), "rev-parse", "v1.0^{commit}")).IsEqualTo(Scratch.Git(detached, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    results,
                    branchedTracks = Scratch.Git(branched, "rev-parse", "--abbrev-ref", "@{upstream}"),
                    detachedOriginBranches = Scratch.Git(code.Origin("Detached"), "branch", "--format=%(refname:short)")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  results: [
                    {
                      Repo: {Code}\Branched,
                      Succeeded: true,
                      Output:
                Tagged v1.0
                branch 'feature' set up to track 'origin/feature'.

                To {Code}\origins\Branched.git
                 * [new branch]      HEAD -> feature
                 * [new tag]         v1.0 -> v1.0
                    },
                    {
                      Repo: {Code}\Detached,
                      Succeeded: true,
                      Output:
                Tagged v1.0
                To {Code}\origins\Detached.git
                 * [new tag]         v1.0 -> v1.0
                    }
                  ],
                  branchedTracks: origin/feature,
                  detachedOriginBranches: main
                }
                """);
    }

    // The tag offered is the one after the latest, where that is numbers and dots, and the same
    // for every repository. Its last part stays as wide as it was, where zeros made it so: a
    // date's 05 is followed by 06, not 6.
    [Test]
    public async Task TheTagOffered()
    {
        static CodeMenu.TagRead Read(string? tag) =>
            new("Repo", new("main", "abc1234", 0, 0, [])
            {
                Tag = tag
            }, []);

        await Verify(
                new
                {
                    after = new[]
                    {
                        "2.0.0",
                        "v1.9",
                        "7",
                        "133.0.88364-dev",
                        "release",
                        "2024.01.05",
                        "2024.01.09",
                        "1.007",
                        "0.099",
                        "v1.2.3",
                        "1.2.3-beta.01"
                    }.ToDictionary(_ => _, RepoVersion.NextTag),
                    afterNone = RepoVersion.NextTag(null),
                    same = CodeMenu.SuggestTag([Read("2.0.0"), Read("2.0.0")]),
                    differing = CodeMenu.SuggestTag([Read("2.0.0"), Read("1.0.0")]),
                    none = CodeMenu.SuggestTag([Read(null)])
                })
            .Snapshot(
                """
                {
                  after: {
                    0.099: 0.100,
                    1.007: 1.008,
                    1.2.3-beta.01: null,
                    133.0.88364-dev: null,
                    2.0.0: 2.0.1,
                    2024.01.05: 2024.01.06,
                    2024.01.09: 2024.01.10,
                    7: 8,
                    release: null,
                    v1.2.3: v1.2.4,
                    v1.9: v1.10
                  },
                  same: 2.0.1,
                  differing: ,
                  none:
                }
                """);
    }

    // Tag reads the commit checked out, to say it by its short SHA and subject, and its tags.
    [Test]
    public async Task TagReadsTheCommitCheckedOut()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "tag", "1.0");

        var read = CodeMenu.ReadForTag(repo);

        await Assert.That(read.Commit).IsEqualTo($"{Scratch.Git(repo, "rev-parse", "--short=7", "HEAD")} Initial");
        await Assert.That(read.AtHead).IsEquivalentTo(["1.0"]);
    }

    // What Tag asks says what it tags, by short SHA and subject, what goes with the tag, and what
    // doesn't, each as what tags says it goes: alone, with the branch's commits, with a branch
    // origin hasn't got, or not at all, the branch diverged from origin's.
    [Test]
    public async Task WhatTagAsks()
    {
        var clean = new GitState("main", "abc1234", 0, 0, [])
        {
            UpstreamName = "origin/main"
        };
        var changed = clean with
        {
            Files = [new("tracked.txt", GitChange.Modified), new("new.txt", GitChange.Untracked)]
        };
        var alone = new CodeCommands.WithTag(null, false, null, "main");
        var refused = new CodeCommands.WithTag(null, false, new(@"C:\Code\Lode", false, "Pull first."), "main", 1);

        await Verify(
                new
                {
                    clean = CodeMenu.TagQuestion([new(@"C:\Code\Lode", clean, [], "Release 2.0.1", alone)]),
                    ahead = CodeMenu.TagQuestion([
                        new(@"C:\Code\Lode", clean with
                        {
                            Ahead = 1
                        }, ["2.0.0"], Goes: new("HEAD:refs/heads/main", false, null, "main", 1))
                    ]),
                    diverged = CodeMenu.TagQuestion([
                        new(@"C:\Code\Lode", clean with
                        {
                            Ahead = 2,
                            Behind = 1
                        }, [], Goes: refused)
                    ]),
                    newBranch = CodeMenu.TagQuestion([
                        new(@"C:\Code\Lode", clean with
                        {
                            Branch = "feature",
                            UpstreamName = null
                        }, [], Goes: new("HEAD:refs/heads/feature", true, null, "feature"))
                    ]),
                    detached = CodeMenu.TagQuestion([
                        new(@"C:\Code\Lode", clean with
                        {
                            Branch = null,
                            UpstreamName = null
                        }, [])
                    ]),
                    changed = CodeMenu.TagQuestion([new(@"C:\Code\Lode", changed, [], "Fix the build", alone)]),
                    several = CodeMenu.TagQuestion(
                    [
                        new(@"C:\Code\Argon", changed with
                        {
                            Ahead = 3
                        }, [], Goes: new("HEAD:refs/heads/main", false, null, "main", 3)),
                        new(@"C:\Code\Lode", clean with
                        {
                            Ahead = 1,
                            Behind = 1
                        }, [], Goes: refused),
                        new(@"C:\Code\Morph", changed, ["1.0"], Goes: alone),
                        new(@"C:\Code\Unread", null, [])
                    ])
                })
            .Snapshot(
                """
                {
                  clean:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234 Release 2.0.1,
                  ahead:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234

                Its 1 commit not yet pushed goes with the tag, so origin's main has the commit tagged.

                The commit is tagged 2.0.0 already.,
                  diverged:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234

                main and origin's have each got commits the other hasn't, so it can't be tagged till pulled.,
                  newBranch:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234

                feature goes to origin with the tag, as origin hasn't got it yet.,
                  detached:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234

                No branch is checked out, so the tag goes alone.,
                  changed:
                Tag the commit Lode has checked out, and push the tag to origin:

                abc1234 Fix the build

                Its 2 uncommitted changes won't be in the tag unless committed first, when the tag goes on the new commit instead.,
                  several:
                Tag the commit each of 4 repositories has checked out, and push the tag to origin:

                Argon: abc1234
                Lode: abc1234
                Morph: abc1234
                Unread

                Lode has diverged from origin, so won't be tagged till pulled.

                Argon has commits not yet pushed, which go with the tag.

                Morph is tagged already.

                Argon and Morph have uncommitted changes, which won't be in the tag unless committed first.
                }
                """);
    }

    // Deleting a tag takes it from the repository and from origin. One never pushed goes from
    // the repository alone; one in neither fails.
    [Test]
    public async Task DeleteTagDeletesItEverywhere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CodeCommands.Tag([repo], "v1.0");
        Scratch.Git(repo, "tag", "local-only");

        var pushed = (await CodeCommands.DeleteTag([repo], "v1.0")).Single();
        var localOnly = (await CodeCommands.DeleteTag([repo], "local-only")).Single();
        var missing = (await CodeCommands.DeleteTag([repo], "missing")).Single();

        await Verify(
                new
                {
                    pushed,
                    localOnly,
                    missing,
                    tags = Scratch.Git(repo, "tag"),
                    originTags = Scratch.Git(code.Origin("Repo"), "tag")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  pushed: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Deleted tag 'v1.0' (was {Sha})
                To {Code}\origins\Repo.git
                 - [deleted]         v1.0
                  },
                  localOnly: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Deleted tag 'local-only' (was {Sha})
                remote: warning: deleting a non-existent ref
                To {Code}\origins\Repo.git
                 - [deleted]         local-only
                  },
                  missing: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                error: tag 'missing' not found.
                remote: warning: deleting a non-existent ref
                To {Code}\origins\Repo.git
                 - [deleted]         missing
                  },
                  tags: ,
                  originTags:
                }
                """);
    }

    // Git refuses an empty commit message, and a tag with a space in it.
    [Test]
    public Task WhatTheGitDialogTakes() =>
        Verify(
                new
                {
                    message = CodeMenu.GitTextForm.IsValid("refs or cleanup", isTagName: false),
                    emptyMessage = CodeMenu.GitTextForm.IsValid("", isTagName: false),
                    tag = CodeMenu.GitTextForm.IsValid("v1.0", isTagName: true),
                    tagWithASpace = CodeMenu.GitTextForm.IsValid("v 1", isTagName: true)
                })
            .Snapshot(
                """
                {
                  message: true,
                  emptyMessage: false,
                  tag: true,
                  tagWithASpace: false
                }
                """);

    // A clone records origin's default branch, which need not be called main, and switching
    // makes a local branch of it where there is none yet.
    [Test]
    public async Task SwitchGoesToTheDefaultBranchACloneRecorded()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "trunk");
        Scratch.Git(repo, "push", "origin", "trunk");
        Scratch.Git(code.Origin("Repo"), "symbolic-ref", "HEAD", "refs/heads/trunk");
        var clone = code.Clone("Repo", "Clone");
        Scratch.Git(clone, "switch", "-c", "feature");
        Scratch.Git(clone, "branch", "-D", "trunk");

        var results = await CodeCommands.SwitchToDefaultBranch([clone]);

        await Verify(
                new
                {
                    result = results.Single(),
                    branch = Scratch.Git(clone, "branch", "--show-current"),
                    tracks = Scratch.Git(clone, "rev-parse", "--abbrev-ref", "trunk@{upstream}")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Clone,
                    Succeeded: true,
                    Output:
                branch 'trunk' set up to track 'origin/trunk'.

                Switched to a new branch 'trunk'
                  },
                  branch: trunk,
                  tracks: origin/trunk
                }
                """);
    }

    // What git warns of, on its error stream, is no change and no file in conflict: a setting
    // it no longer likes, core.useBuiltinFSMonitor here, a folder it can't open. It was read
    // with what git lists, so a clean repository was never switched, for its uncommitted
    // changes, the warning, and never committed to, pushed or merged into, for its conflicts.
    [Test]
    public async Task WhatGitWarnsOfIsNoChange()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Scratch.Git(repo, "config", "core.useBuiltinFSMonitor", "true");
        var warned = CodeCommands.Git(repo, "status", "--porcelain");

        var conflicts = CodeCommands.WhyNotChange(repo, "it wasn't committed to");
        var results = await CodeCommands.SwitchToDefaultBranch([repo]);

        // Each version of git words the warning its own way.
        await Assert.That(warned.Output).Contains("core.useBuiltinFSMonitor");
        await Verify(
                new
                {
                    conflicts,
                    result = results.Single(),
                    branch = Scratch.Git(repo, "branch", "--show-current")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Your branch is up to date with 'origin/main'.

                Switched to branch 'main'
                  },
                  branch: main
                }
                """);
    }

    // In a fork, with origin and upstream both fetched, and no branch here of the default
    // branch's name, the one made tracks origin's. Git, asked to switch to main, found it on
    // two remotes and stopped, so the repository stayed on the branch it was on.
    [Test]
    public async Task SwitchMakesTheDefaultBranchFromOriginsInAFork()
    {
        using var code = new Scratch();
        var source = code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        Scratch.Git(clone, "remote", "add", "upstream", source);
        Scratch.Git(clone, "fetch", "-q", "upstream");
        Scratch.Git(clone, "switch", "-c", "feature");
        Scratch.Git(clone, "branch", "-D", "main");

        var results = await CodeCommands.SwitchToDefaultBranch([clone]);

        await Verify(
                new
                {
                    result = results.Single(),
                    branch = Scratch.Git(clone, "branch", "--show-current"),
                    tracks = Scratch.Git(clone, "rev-parse", "--abbrev-ref", "main@{upstream}")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Clone,
                    Succeeded: true,
                    Output:
                branch 'main' set up to track 'origin/main'.

                Switched to a new branch 'main'
                  },
                  branch: main,
                  tracks: origin/main
                }
                """);
    }

    // Where origin has renamed its default branch main, and the branch here is master still,
    // tracking it, master is the default branch, as the branches list has it: on it, the
    // repository is on the default branch, and from another, master is what is switched to.
    // Gone by the name alone, it was said not to be on it, and a main was made beside master.
    [Test]
    public async Task ABranchStillTrackingOriginsDefaultStandsForIt()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        Scratch.Git(clone, "branch", "-m", "main", "master");
        var onMaster = CodeCommands.OnDefaultBranch(clone);
        Scratch.Git(clone, "switch", "-c", "feature");
        var onFeature = CodeCommands.OnDefaultBranch(clone);

        var result = (await CodeCommands.SwitchToDefaultBranch([clone])).Single();

        await Assert.That((onMaster, onFeature)).IsEqualTo((true, false));
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(clone, "branch", "--show-current")).IsEqualTo("master");
        await Assert.That(Scratch.Git(clone, "branch", "--format=%(refname:short)")).IsEqualTo("feature\nmaster");

        // A branch made from origin's default tracks it too, and is no default branch.
        Scratch.Git(clone, "branch", "-D", "feature");
        Scratch.Git(clone, "switch", "-c", "fix", "--track", "origin/main");
        Scratch.Git(clone, "branch", "-D", "master");
        await Assert.That(CodeCommands.OnDefaultBranch(clone)).IsFalse();
    }

    // A repository made by init, then given an origin, has no default branch recorded, so
    // origin is asked.
    [Test]
    public async Task SwitchAsksOriginWhenNoDefaultBranchIsRecorded()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");

        var results = await CodeCommands.SwitchToDefaultBranch([repo]);

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("main");
    }

    // Anything uncommitted, staged or not, or a file git doesn't track, fails the repository,
    // which stays on its branch with its changes, while the others are still switched.
    [Test]
    public async Task SwitchFailsForARepoWithUncommittedChanges()
    {
        using var code = new Scratch();
        var clean = code.CreateRepo("Clean");
        var changed = code.CreateRepo("Changed");
        var staged = code.CreateRepo("Staged");
        var untracked = code.CreateRepo("Untracked");
        foreach (var repo in new[]
                 {
                     clean,
                     changed,
                     staged,
                     untracked
                 })
        {
            Scratch.Git(repo, "switch", "-c", "feature");
        }

        await File.WriteAllTextAsync(Path.Combine(changed, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(staged, "added.txt"), "added");
        Scratch.Git(staged, "add", "added.txt");
        await File.WriteAllTextAsync(Path.Combine(untracked, "new.txt"), "new");

        var results = await CodeCommands.SwitchToDefaultBranch([changed, clean, staged, untracked]);

        await Verify(
                new
                {
                    results = results.Select(_ => new
                    {
                        Repo = code.Relative(_.Repo),
                        _.Succeeded,
                        _.Output,
                        Branch = Scratch.Git(_.Repo, "branch", "--show-current")
                    }),
                    changedFiles = Files(changed)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  results: [
                    {
                      Repo: Changed,
                      Succeeded: false,
                      Output:
                Uncommitted changes, so not switched:
                M tracked.txt,
                      Branch: feature
                    },
                    {
                      Repo: Clean,
                      Succeeded: true,
                      Output:
                Your branch is up to date with 'origin/main'.

                Switched to branch 'main',
                      Branch: main
                    },
                    {
                      Repo: Staged,
                      Succeeded: false,
                      Output:
                Uncommitted changes, so not switched:
                A  added.txt,
                      Branch: feature
                    },
                    {
                      Repo: Untracked,
                      Succeeded: false,
                      Output:
                Uncommitted changes, so not switched:
                ?? new.txt,
                      Branch: feature
                    }
                  ],
                  changedFiles: {
                    tracked.txt: changed
                  }
                }
                """);
    }

    // The files in the way are named as they are, letters beyond ASCII too, which git otherwise
    // writes in quotes, each of their bytes in octal.
    [Test]
    public async Task SwitchNamesWhatIsUncommittedAsItIs()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "été.txt"), "new");

        var result = (await CodeCommands.SwitchToDefaultBranch([repo])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("Uncommitted changes, so not switched:\n?? été.txt");
    }

    // A repository with no origin has no default branch to go to.
    [Test]
    public async Task SwitchFailsWithoutAnOrigin()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "remote", "remove", "origin");

        var result = (await CodeCommands.SwitchToDefaultBranch([repo])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).StartsWith("Couldn't ask origin for its default branch:\n");
    }

    [Test]
    public async Task ReportsEachRepoWhenThereAreSeveral()
    {
        using var code = new Scratch();
        var one = code.CreateRepo("One");
        var two = code.CreateRepo("Two");
        var several = new Recorder();
        var single = new Recorder();

        await CodeCommands.Pull([one, two], several);
        await CodeCommands.Pull([one], single);

        await Assert.That(several.Reports).IsEquivalentTo(["1 of 2 done", "2 of 2 done"]);
        await Assert.That(single.Reports).IsEmpty();
    }

    // Each repository is its own working tree, so git runs in several at once: a code folder's
    // pulls are not one wait on the network after another. What each gave is in the order the
    // repositories were given, whichever finished first.
    [Test]
    public async Task RunsInSeveralAtOnceKeepingTheirOrder()
    {
        var items = Enumerable.Range(0, 12).Select(_ => $"Repo{_}").ToList();
        var running = 0;
        var most = 0;

        var results = CodeCommands.InParallel(
            items,
            item =>
            {
                var now = Interlocked.Increment(ref running);
                InterlockedMax(ref most, now);
                // The later ones quicker, so they finish first.
                Thread.Sleep(400 - items.IndexOf(item) * 20);
                Interlocked.Decrement(ref running);
                return item;
            });

        await Assert.That(results).IsEquivalentTo(items, CollectionOrdering.Matching);
        await Assert.That(most).IsGreaterThan(1);
        await Assert.That(most).IsLessThanOrEqualTo(CodeCommands.AtOnce);
    }

    static void InterlockedMax(ref int target, int value)
    {
        var current = Volatile.Read(ref target);
        while (value > current)
        {
            var seen = Interlocked.CompareExchange(ref target, value, current);
            if (seen == current)
            {
                return;
            }

            current = seen;
        }
    }

    // A repository and its worktree share one repository on disk, its refs among them: git run
    // in both at once would race to write the same ref, origin/main for a fetch say, one failing
    // to lock it. They take turns, while a repository of its own still runs beside them, and
    // what each gave is in the order they were given.
    [Test]
    public async Task ARepositoryAndItsWorktreeTakeTurns()
    {
        using var code = new Scratch();
        var other = code.CreateRepo("Other");
        var repo = code.CreateRepo("Repo");
        var worktree = code.At("Repo-feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", worktree);
        string[] repos = [other, repo, worktree];
        var running = 0;
        var most = 0;
        var sharing = 0;
        var mostSharing = 0;

        var results = await CodeCommands.ForEach(
            repos,
            null,
            Cancel.None,
            _ =>
            {
                InterlockedMax(ref most, Interlocked.Increment(ref running));
                if (_ == other)
                {
                    SpinWait.SpinUntil(() => Volatile.Read(ref running) > 1, TimeSpan.FromSeconds(10));
                }
                else
                {
                    InterlockedMax(ref mostSharing, Interlocked.Increment(ref sharing));
                    // Long enough for the other of the two to start, were it to run alongside.
                    SpinWait.SpinUntil(() => Volatile.Read(ref sharing) > 1, TimeSpan.FromMilliseconds(500));
                    Interlocked.Decrement(ref sharing);
                }

                Interlocked.Decrement(ref running);
                return new(_, true, "");
            });

        // Other alone, then Repo and its worktree, by where each is in those given. Git writes
        // the worktree's way to its repository with any 8.3 name spelled out, as a build
        // machine's temp folder has one, and a full path spells them out too.
        await Assert.That(CodeCommands.SharingRepository(repos).Select(_ => string.Join(',', _))).IsEquivalentTo(["0", "1,2"], CollectionOrdering.Matching);
        await Assert.That(CodeCommands.SharedDirectory(worktree)).IsEqualTo(CodeCommands.SharedDirectory(repo));
        await Assert.That(mostSharing).IsEqualTo(1);
        await Assert.That(most).IsEqualTo(2);
        await Assert.That(results.Select(_ => _.Repo)).IsEquivalentTo(repos, CollectionOrdering.Matching);
    }

    // The code folder's Fetch and Pull, a worktree beside its repository, as Checkout in new
    // worktree puts Repo-feature beside Repo: each succeeds, none failing to lock a ref the other
    // was writing, and each brings in its own branch's commit.
    [Test]
    public async Task FetchAndPullARepositoryWithItsWorktree()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var worktree = code.At("Repo-feature");
        Scratch.Git(repo, "branch", "feature");
        Scratch.Git(repo, "push", "-u", "origin", "feature");
        Scratch.Git(repo, "worktree", "add", worktree, "feature");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        await File.WriteAllTextAsync(Path.Combine(elsewhere, "main.txt"), "main");
        Scratch.Git(elsewhere, "add", "main.txt");
        Scratch.Git(elsewhere, "commit", "-m", "Main");
        Scratch.Git(elsewhere, "switch", "feature");
        await File.WriteAllTextAsync(Path.Combine(elsewhere, "feature.txt"), "feature");
        Scratch.Git(elsewhere, "add", "feature.txt");
        Scratch.Git(elsewhere, "commit", "-m", "Feature");
        Scratch.Git(elsewhere, "push", "origin", "main", "feature");

        var repos = CodeCommands.FindRepos(code.Root);
        var fetched = await CodeCommands.Fetch(repos);
        var pulled = await CodeCommands.Pull(repos);

        await Verify(
                new
                {
                    fetched,
                    pulled,
                    repoFiles = Files(repo),
                    worktreeFiles = Files(worktree)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  fetched: [
                    {
                      Repo: {Code}\Elsewhere,
                      Succeeded: true,
                      Output:
                    },
                    {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                From {Code}\origins\Repo
                   {Sha}..{Sha}  main       -> origin/main
                   {Sha}..{Sha}  feature    -> origin/feature
                    },
                    {
                      Repo: {Code}\Repo-feature,
                      Succeeded: true,
                      Output:
                    }
                  ],
                  pulled: [
                    {
                      Repo: {Code}\Elsewhere,
                      Succeeded: true,
                      Output: Already up to date.
                    },
                    {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                Updating {Sha}..{Sha}
                Fast-forward
                 main.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 main.txt
                    },
                    {
                      Repo: {Code}\Repo-feature,
                      Succeeded: true,
                      Output:
                Updating {Sha}..{Sha}
                Fast-forward
                 feature.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 feature.txt
                    }
                  ],
                  repoFiles: {
                    main.txt: main,
                    tracked.txt: original
                  },
                  worktreeFiles: {
                    feature.txt: feature,
                    tracked.txt: original
                  }
                }
                """);
    }

    // Worktrees beside their repository, each on a branch since deleted from origin, as a pull
    // request's is once merged: Repo-merged's squashed into main there first, Repo-unmerged's
    // with a commit main never got.
    static async Task<(string Merged, string Unmerged)> WorktreesOnGoneBranches(Scratch code)
    {
        var repo = code.CreateRepo("Repo");
        var merged = code.At("Repo-merged");
        var unmerged = code.At("Repo-unmerged");
        foreach (var (branch, worktree) in ((string, string)[]) [("merged", merged), ("unmerged", unmerged)])
        {
            Scratch.Git(repo, "worktree", "add", "-b", branch, worktree);
            await File.WriteAllTextAsync(Path.Combine(worktree, $"{branch}.txt"), branch);
            Scratch.Git(worktree, "add", $"{branch}.txt");
            Scratch.Git(worktree, "commit", "-m", branch);
            Scratch.Git(worktree, "push", "-u", "origin", branch);
        }

        var elsewhere = code.Clone("Repo", "Elsewhere");
        Scratch.Git(elsewhere, "merge", "--squash", "origin/merged");
        Scratch.Git(elsewhere, "commit", "-m", "Merged (#1)");
        Scratch.Git(elsewhere, "push", "origin", "main", ":merged", ":unmerged");
        return (merged, unmerged);
    }

    // Nothing to pull where the branch tracked has gone from origin, which trying again won't
    // change, so not counted as failed, but said, the entry staying, with whether what the
    // branch has is in main, and an offer to delete the worktree of one that is.
    [Test]
    public async Task PullSaysThereIsNothingToPullWhereTheBranchHasGone()
    {
        using var code = new Scratch();
        var (merged, unmerged) = await WorktreesOnGoneBranches(code);

        var results = await CodeCommands.Pull(CodeCommands.FindRepos(code.Root));
        var outcome = CodeCommands.GitOutcome(results);

        await Verify(
                new
                {
                    // What each said is in the outcome's details.
                    results = results.Select(_ => new
                    {
                        Repo = code.Relative(_.Repo),
                        _.Succeeded,
                        _.Gone
                    }),
                    outcome,
                    outcome.Stays,
                    Next = outcome.Nexts.SingleOrDefault()?.Text,
                    mergedKept = Directory.Exists(merged),
                    unmergedKept = Directory.Exists(unmerged)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  results: [
                    {
                      Repo: Elsewhere,
                      Succeeded: true
                    },
                    {
                      Repo: Repo,
                      Succeeded: true
                    },
                    {
                      Repo: Repo-merged,
                      Succeeded: false,
                      Gone: {
                        Branch: merged,
                        Remote: origin,
                        Merged: true,
                        Worktree: true
                      }
                    },
                    {
                      Repo: Repo-unmerged,
                      Succeeded: false,
                      Gone: {
                        Branch: unmerged,
                        Remote: origin,
                        Merged: false,
                        Worktree: true
                      }
                    }
                  ],
                  outcome: {
                    Succeeded: true,
                    Summary: 2 of 4 with nothing to pull: branch gone,
                    Details:
                Repo-merged: nothing to pull
                  origin/merged, the branch merged tracks, has gone from origin, deleted there once merged say, so there is nothing to pull.
                  Its changes are already in main, likely squash-merged.

                Repo-unmerged: nothing to pull
                  origin/unmerged, the branch unmerged tracks, has gone from origin, deleted there once merged say, so there is nothing to pull.
                  It has 1 commit main hasn't got.

                Elsewhere: done
                  Already up to date.

                Repo: done
                  From {Code}\origins\Repo
                  {Sha}..{Sha}  main       -> origin/main
                  Updating {Sha}..{Sha}
                  Fast-forward
                  merged.txt | 1 +
                  1 file changed, 1 insertion(+)
                  create mode 100644 merged.txt
                  },
                  Stays: true,
                  Next: Delete merged worktree,
                  mergedKept: true,
                  unmergedKept: true
                }
                """);
    }

    // Each worktree is deleted as Delete worktree deletes it, its branch kept, but one with a
    // file git doesn't track is left, as git refuses it, as is one on another branch since.
    [Test]
    public async Task DeletingMergedWorktreesKeepsTheirBranches()
    {
        using var code = new Scratch();
        var (merged, _) = await WorktreesOnGoneBranches(code);
        var gone = await CodeCommands.Pull([merged]);
        var untracked = Path.Combine(merged, "untracked.txt");
        await File.WriteAllTextAsync(untracked, "untracked");

        var refused = (await CodeCommands.DeleteMergedWorktrees(gone)).Single();
        File.Delete(untracked);
        Scratch.Git(merged, "switch", "--detach");
        var switched = (await CodeCommands.DeleteMergedWorktrees(gone)).Single();
        Scratch.Git(merged, "switch", "merged");
        var deleted = (await CodeCommands.DeleteMergedWorktrees(gone)).Single();

        await Verify(
                new
                {
                    gone = gone.Single().Gone,
                    refused,
                    switched,
                    deleted,
                    worktreeKept = Directory.Exists(merged),
                    branch = Scratch.Git(code.At("Repo"), "branch", "--list", "merged", "--format=%(refname:short)")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  gone: {
                    Branch: merged,
                    Remote: origin,
                    Merged: true,
                    Worktree: true
                  },
                  refused: {
                    Repo: {Code}\Repo-merged,
                    Succeeded: false,
                    Output: fatal: '{Code}\Repo-merged' contains modified or untracked files, use --force to delete it
                  },
                  switched: {
                    Repo: {Code}\Repo-merged,
                    Succeeded: false,
                    Output: merged isn't checked out in it any more, so it wasn't deleted.
                  },
                  deleted: {
                    Repo: {Code}\Repo-merged,
                    Succeeded: true,
                    Output: Deleted, its branch, merged, kept, for Clean up branches.
                  },
                  worktreeKept: false,
                  branch: merged
                }
                """);
    }

    [Test]
    public Task NugetProgress() =>
        Verify(
                new
                {
                    startingTheOnlySolution = CodeCommands.NugetProgress(new(@"C:\Code\Lode\src\Lode.slnx", 1, 1, null, 0, 0)),
                    checkingAPackage = CodeCommands.NugetProgress(new(@"C:\Code\Lode\src\Lode.slnx", 1, 1, "Serilog", 4, 21)),
                    oneOfSeveral = CodeCommands.NugetProgress(new(@"C:\Code\Lode\.config\dotnet-tools.json", 2, 3, "dotnet-ef", 1, 1))
                })
            .Snapshot(
                """
                {
                  startingTheOnlySolution: Lode.slnx,
                  checkingAPackage: Lode.slnx: Serilog, 4 of 21,
                  oneOfSeveral: dotnet-tools.json (2 of 3): dotnet-ef, 1 of 1
                }
                """);

    // Git reports from a worker thread.
    sealed class Recorder : IProgress<string>
    {
        List<string> reports = [];

        public List<string> Reports
        {
            get
            {
                lock (reports)
                {
                    return [.. reports];
                }
            }
        }

        public void Report(string value)
        {
            lock (reports)
            {
                reports.Add(value);
            }
        }
    }

    [Test]
    public Task OutcomePutsFailuresFirst() =>
        Verify(
                CodeCommands.GitOutcome(
                [
                    new(@"C:\Code\Good", true, "Already up to date."),
                    new(@"C:\Code\Bad", false, "\nfatal: unable to access 'https://example.com/': Could not resolve host\nmore")
                ]))
            .Snapshot(
                """
                {
                  Succeeded: false,
                  Summary: 1 of 2 failed,
                  Details:
                Bad: FAILED
                  fatal: unable to access 'https://example.com/': Could not resolve host
                  more

                Good: done
                  Already up to date.
                }
                """);

    [Test]
    public Task OutcomeWhenAllSucceed() =>
        Verify(
                CodeCommands.GitOutcome(
                [
                    new(@"C:\Code\One", true, "Already up to date."),
                    new(@"C:\Code\Two", true, "Fast-forward")
                ]))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: 2 repositories done,
                  Details:
                One: done
                  Already up to date.

                Two: done
                  Fast-forward
                }
                """);

    // One with nothing to pull, its branch gone, after the failures, not counted as one of them.
    [Test]
    public async Task OutcomeSaysWhereThereWasNothingToPull()
    {
        var gone = new CodeCommands.RepoResult(@"C:\Code\Repo-feature", false, "Gone")
        {
            Gone = new("feature", "origin", Merged: false, Worktree: true)
        };
        var failed = new CodeCommands.RepoResult(@"C:\Code\Bad", false, "Failed");
        var done = new CodeCommands.RepoResult(@"C:\Code\Good", true, "Done");

        var several = CodeCommands.GitOutcome([done, gone, failed]);

        await Verify(
                new
                {
                    several,
                    severalNext = several.Nexts.SingleOrDefault()?.Text,
                    goneAndDone = CodeCommands.GitOutcome([gone, done]).Summary,
                    goneAlone = CodeCommands.GitOutcome([gone]),
                    doneStays = CodeCommands.GitOutcome([done]).Stays
                })
            .Snapshot(
                """
                {
                  several: {
                    Succeeded: false,
                    Summary: 1 of 3 failed, 1 with nothing to pull: branch gone,
                    Details:
                Bad: FAILED
                  Failed

                Repo-feature: nothing to pull
                  Gone

                Good: done
                  Done
                  },
                  goneAndDone: 1 of 2 with nothing to pull: branch gone,
                  goneAlone: {
                    Succeeded: true,
                    Summary: Nothing to pull: branch gone,
                    Details:
                Repo-feature: nothing to pull
                  Gone
                  },
                  doneStays: false
                }
                """);
    }

    [Test]
    public Task OutcomeWithNoRepos() =>
        Verify(CodeCommands.GitOutcome([]))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: No git repositories,
                  Details:
                }
                """);

    // Each package changed is listed under its file, then the problems. A solution that could
    // not be updated makes it a failure.
    [Test]
    public Task NugetOutcomeListsEachPackageByFile() =>
        Verify(
                CodeCommands.NugetOutcome(
                    @"C:\Code\CountryData",
                    [
                        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "MarkdownSnippets.MsBuild", "28.5.1", "29.0.0"),
                        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "xunit.v3", "4.0.2", "4.0.3"),
                        Change(PackageChangeKind.Migration, @"src\Directory.Packages.props", "Microsoft.Azure.Storage.Blob", "11.2.3", "12.24.0") with
                        {
                            Alternative = "Azure.Storage.Blobs",
                            Projects = [@"C:\Code\CountryData\src\CountryData\CountryData.csproj"]
                        },
                        Change(PackageChangeKind.VersionOverride, @"src\Tests\Tests.csproj", "NUnit", "3.13.0", "4.3.2"),
                        Change(PackageChangeKind.Tool, @".config\dotnet-tools.json", "dotnet-ef", "9.0.0", "10.0.0")
                    ],
                    [
                        new(UpdateProblemKind.AlternativeNotFound, @"C:\Code\CountryData\src\Directory.Packages.props", "Package Old.Thing is deprecated with alternative New.Thing, but alternative not found in sources"),
                        new(UpdateProblemKind.NotCentralPackages, @"C:\Code\CountryData\Old\Old.sln", "Only central packages supported. Skipped")
                    ]))
            .Snapshot(
                """
                {
                  Succeeded: false,
                  Summary: 5 packages updated, 2 problems,
                  Details:
                src\Directory.Packages.props
                  MarkdownSnippets.MsBuild: 28.5.1 -> 29.0.0
                  xunit.v3: 4.0.2 -> 4.0.3
                  Microsoft.Azure.Storage.Blob 11.2.3 -> Azure.Storage.Blobs 12.24.0
                src\Tests\Tests.csproj
                  NUnit VersionOverride: 3.13.0 -> 4.3.2
                .config\dotnet-tools.json
                  dotnet-ef: 9.0.0 -> 10.0.0

                src\Directory.Packages.props: Package Old.Thing is deprecated with alternative New.Thing, but alternative not found in sources
                Old\Old.sln: Only central packages supported. Skipped
                }
                """);

    // A warning is listed, but everything that could be updated was.
    [Test]
    public Task NugetOutcomeWithOnlyAWarningSucceeds() =>
        Verify(
                CodeCommands.NugetOutcome(
                    @"C:\Code\CountryData",
                    [],
                    [new(UpdateProblemKind.ManifestUnreadable, @"C:\Code\CountryData\.config\dotnet-tools.json", "Failed to parse tool manifest. Error: bad json")]))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: Nothing to update, 1 problem,
                  Details: .config\dotnet-tools.json: Failed to parse tool manifest. Error: bad json
                }
                """);

    // Vulnerabilities are counted apart from problems, and listed after them. They are only
    // warnings, so the update still succeeded.
    [Test]
    public Task NugetOutcomeCountsVulnerabilitiesApart() =>
        Verify(
                CodeCommands.NugetOutcome(
                    @"C:\Code\CountryData",
                    [Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "xunit.v3", "4.0.2", "4.0.3")],
                    [
                        new(UpdateProblemKind.Vulnerable, @"C:\Code\CountryData\src\Directory.Packages.props", "Package Newtonsoft.Json 12.0.3 has a known high severity vulnerability, https://github.com/advisories/GHSA-5crp-9r3c-p9vr")
                        {
                            Package = "Newtonsoft.Json",
                            AdvisoryUrl = new("https://github.com/advisories/GHSA-5crp-9r3c-p9vr")
                        },
                        new(UpdateProblemKind.ManifestUnreadable, @"C:\Code\CountryData\.config\dotnet-tools.json", "Failed to parse tool manifest. Error: bad json"),
                        new(UpdateProblemKind.Vulnerable, @"C:\Code\CountryData\src\Tests\Tests.csproj", "Package System.Text.Json 8.0.4 has a known high severity vulnerability, https://github.com/advisories/GHSA-8g4q-xg66-9fp4")
                    ]))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: 1 package updated, 1 problem, 2 vulnerabilities,
                  Details:
                src\Directory.Packages.props
                  xunit.v3: 4.0.2 -> 4.0.3

                .config\dotnet-tools.json: Failed to parse tool manifest. Error: bad json

                src\Directory.Packages.props: Package Newtonsoft.Json 12.0.3 has a known high severity vulnerability, https://github.com/advisories/GHSA-5crp-9r3c-p9vr
                src\Tests\Tests.csproj: Package System.Text.Json 8.0.4 has a known high severity vulnerability, https://github.com/advisories/GHSA-8g4q-xg66-9fp4
                }
                """);

    [Test]
    public Task NugetOutcomeWithOnlyAVulnerability() =>
        Verify(
                CodeCommands.NugetOutcome(
                    @"C:\Code\CountryData",
                    [],
                    [new(UpdateProblemKind.Vulnerable, @"C:\Code\CountryData\src\Directory.Packages.props", "Package Newtonsoft.Json 12.0.3 has a known high severity vulnerability, https://github.com/advisories/GHSA-5crp-9r3c-p9vr")]))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: Nothing to update, 1 vulnerability,
                  Details: src\Directory.Packages.props: Package Newtonsoft.Json 12.0.3 has a known high severity vulnerability, https://github.com/advisories/GHSA-5crp-9r3c-p9vr
                }
                """);

    [Test]
    public Task NugetOutcomeWithNothingToDo() =>
        Verify(CodeCommands.NugetOutcome(@"C:\Code\CountryData", [], []))
            .Snapshot(
                """
                {
                  Succeeded: true,
                  Summary: Nothing to update,
                  Details:
                }
                """);

    static PackageChange Change(PackageChangeKind kind, string file, string package, string from, string to) =>
        new(kind, Path.Combine(@"C:\Code\CountryData", file), package, NuGetVersion.Parse(from), NuGetVersion.Parse(to));

    [Test]
    public Task DescribeNamesTheRepos() =>
        Verify(
                new
                {
                    one = CodeMenu.Describe([@"C:\Code\Lode"]),
                    few = CodeMenu.Describe([@"C:\Code\A", @"C:\Code\B"]),
                    many = CodeMenu.Describe(Enumerable.Range(1, 10).Select(_ => $@"C:\Code\R{_}").ToList())
                })
            .Snapshot(
                """
                {
                  one: Lode,
                  few: 2 repositories (A, B),
                  many: 10 repositories (R1, R2, R3, R4, R5, R6, R7, R8, and 2 more)
                }
                """);

    // No solutions, so nothing to fetch: only checks the plumbing around PackageUpdateLib.
    [Test]
    public async Task UpdateNugetsInAnEmptyFolder()
    {
        using var code = new Scratch();

        var outcome = await CodeCommands.UpdateNugets(code.Root);

        await Assert.That(outcome).IsEqualTo(new(true, "Nothing to update", ""));
    }

    // One folder that can't be updated is a failure, but the others are still updated, and
    // each is reported as it is reached.
    [Test]
    public async Task UpdateNugetsInSeveralFolders()
    {
        using var code = new Scratch();
        Directory.CreateDirectory(code.At("One"));
        Directory.CreateDirectory(code.At("Two"));

        var fine = await CodeCommands.UpdateNugets([code.At("One"), code.At("Two")]);
        var oneMissing = await CodeCommands.UpdateNugets([code.At("Missing"), code.At("One")]);

        await Verify(
                new
                {
                    fine,
                    oneMissing
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  fine: {
                    Succeeded: true,
                    Summary: Nothing to update,
                    Details:
                  },
                  oneMissing: {
                    Succeeded: false,
                    Summary: Nothing to update, 1 problem,
                    Details: Missing: Target directory does not exist: {Code}\Missing
                  }
                }
                """);
    }

    public sealed class Scratch : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "LodeTests", $"Code.{Guid.NewGuid():N}");

        public Scratch() =>
            Directory.CreateDirectory(Root);

        public string At(params string[] parts) =>
            Path.Combine([Root, .. parts]);

        public string Relative(string path) =>
            Path.GetRelativePath(Root, path).Replace('\\', '/');

        public string Origin(string name) =>
            At("origins", $"{name}.git");

        /// <summary>
        /// A line of a snapshot of what git did, less what is new each run: the scratch folder,
        /// as Lode and git each write it, the commits git names by SHA, a range of them, as
        /// fetch, pull and push say where they moved a branch from and to, the one it made, as
        /// commit and revert say it, the one reset left it at, and a tag's, deleted, and the date
        /// of a commit made. Git's hints go, which each version words its own way, and so do the
        /// spaces a remote pads its lines with, which an editor tidying the test would take off
        /// the snapshot.
        /// </summary>
        public string? Scrub(string line)
        {
            if (line.StartsWith("hint:", StringComparison.Ordinal))
            {
                return null;
            }

            line = line
                .Replace(Root, "{Code}")
                .Replace(Root.Replace('\\', '/'), "{Code}");
            line = shaRange.Replace(line, "{Sha}$1{Sha}");
            line = commitMade.Replace(line, "[$1 {Sha}]");
            line = resetTo.Replace(line, "$1{Sha}");
            line = tagWas.Replace(line, "$1{Sha})");
            line = commitDate.Replace(line, "$1{Date}");
            return line.TrimEnd();
        }

        static readonly Regex shaRange = new(@"\b[0-9a-f]{7,40}(\.{2,3})[0-9a-f]{7,40}\b");

        static readonly Regex commitMade = new(@"^\[(.+) [0-9a-f]{7,40}\]");

        static readonly Regex resetTo = new(@"(HEAD is now at )[0-9a-f]{7,40}\b");

        static readonly Regex tagWas = new(@"(\(was )[0-9a-f]{7,40}\)");

        static readonly Regex commitDate = new("^( Date: ).+");

        // A repository and a fork, as CreateRepo and CreateFork make them, made with git once a
        // run and copied from then on. A copy is the same, without the processes, nine for a
        // repository and seventeen for a fork, each taking a second or more while every test
        // around is running git too.
        static readonly Lazy<Scratch> repoTemplate = new(() =>
        {
            var template = new Scratch();
            template.MakeRepo("Repo");
            return template;
        });

        static readonly Lazy<Scratch> forkTemplate = new(() =>
        {
            var template = new Scratch();
            template.MakeFork("Repo");
            return template;
        });

        [After(TestSession)]
        public static void DeleteTemplates()
        {
            if (repoTemplate.IsValueCreated)
            {
                repoTemplate.Value.Dispose();
            }

            if (forkTemplate.IsValueCreated)
            {
                forkTemplate.Value.Dispose();
            }
        }

        // A repository with one committed file, tracking a bare origin it has pushed to.
        public string CreateRepo(string name) =>
            CopyRepo(repoTemplate.Value, name);

        /// <summary>
        /// A copy of the repository Repo of <paramref name="template"/>, a scratch made once a
        /// run to be copied, and of its origin, each under <paramref name="name"/>.
        /// </summary>
        public string CopyRepo(Scratch template, string name)
        {
            CopyFrom(
                (template.At("Repo"), At(name)),
                (template.Origin("Repo"), Origin(name)));
            return At(name);
        }

        // A fork, as GitHub Desktop clones one: the repository it was made from, NameUpstream,
        // its bare one standing in for GitHub's, a bare origin cloned from that, the fork on
        // GitHub, and a clone of origin, with upstream as a remote and its HEAD recorded.
        // NameUpstream is a repository too, to commit to upstream from.
        public string CreateFork(string name)
        {
            var template = forkTemplate.Value;
            CopyFrom(
                (template.At("RepoUpstream"), At($"{name}Upstream")),
                (template.Origin("RepoUpstream"), Origin($"{name}Upstream")),
                (template.Origin("Repo"), Origin(name)),
                (template.At("Repo"), At(name)));
            return At(name);
        }

        // Copies each folder, and points the remotes in the copies' configs at the copies.
        static void CopyFrom(params (string From, string To)[] folders)
        {
            foreach (var (from, to) in folders)
            {
                Copy(from, to);
            }

            // Longest first, so a folder named for another, RepoUpstream for Repo, isn't taken
            // for it.
            var paths = folders
                .OrderByDescending(_ => _.From.Length)
                .ToList();
            foreach (var (_, to) in folders)
            {
                var config = Path.Combine(to, ".git", "config");
                if (!File.Exists(config))
                {
                    config = Path.Combine(to, "config");
                }

                var text = File.ReadAllText(config);
                foreach (var (from, copy) in paths)
                {
                    // As git writes a path in its config, each backslash doubled.
                    text = text.Replace(from.Replace(@"\", @"\\"), copy.Replace(@"\", @"\\"));
                }

                File.WriteAllText(config, text);
            }
        }

        // Attributes and all: git marks .git hidden, and its object files read-only. All but
        // git's sample hooks, which do nothing until renamed, and were half of the files copied.
        static void Copy(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.EnumerateFiles(from).Where(_ => !IsSampleHook(_)))
            {
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            }

            foreach (var directory in Directory.EnumerateDirectories(from))
            {
                Copy(directory, Path.Combine(to, Path.GetFileName(directory)));
            }

            // Last, once what is in it is: Windows updates the entry of a folder written to in
            // the folder above only when the folder is next opened, as this does, and otherwise
            // when the test looks in it, which a watch on the code folder hears as a change. Git
            // making a repository opens its folders as it goes.
            File.SetAttributes(to, File.GetAttributes(from));
        }

        // One of those git init puts in the hooks folder, a repository's or a bare one's.
        static bool IsSampleHook(string file) =>
            file.EndsWith(".sample", StringComparison.Ordinal) &&
            Path.GetFileName(Path.GetDirectoryName(file)) == "hooks";

        void MakeRepo(string name)
        {
            var origin = Origin(name);
            Directory.CreateDirectory(origin);
            Git(origin, "init", "--bare", "--initial-branch=main");

            var repo = At(name);
            Directory.CreateDirectory(repo);
            Git(repo, "init", "--initial-branch=main");
            Identify(repo);
            File.WriteAllText(Path.Combine(repo, "tracked.txt"), "original");
            Git(repo, "add", ".");
            Git(repo, "commit", "-m", "Initial");
            Git(repo, "remote", "add", "origin", origin);
            Git(repo, "push", "-u", "origin", "main");
        }

        void MakeFork(string name)
        {
            CreateRepo($"{name}Upstream");
            Directory.CreateDirectory(At("origins"));
            Git(Root, "clone", "--bare", Origin($"{name}Upstream"), Origin(name));
            var fork = Clone(name, name);
            Git(fork, "remote", "add", "upstream", Origin($"{name}Upstream"));
            Git(fork, "fetch", "upstream");
            Git(fork, "remote", "set-head", "upstream", "main");
        }

        // Commits a file to the repository a fork was made from, as its owner would.
        public string CommitUpstream(string name, string file, string text)
        {
            var upstream = At($"{name}Upstream");
            File.WriteAllText(Path.Combine(upstream, file), text);
            Git(upstream, "add", file);
            Git(upstream, "commit", "-m", $"Upstream {file}");
            Git(upstream, "push", "origin", "main");
            return Git(upstream, "rev-parse", "HEAD");
        }

        public string Clone(string name, string cloneName)
        {
            var clone = At(cloneName);
            Git(Root, "clone", Origin(name), clone);
            Identify(clone);
            return clone;
        }

        // Who commits, in the repository itself, as CI's git has nobody set, and can't make
        // anybody up from a machine with no domain.
        public static void Identify(string repo)
        {
            Git(repo, "config", "user.name", "Test");
            Git(repo, "config", "user.email", "test@example.com");
            Git(repo, "config", "commit.gpgsign", "false");
        }

        // On a Windows runner a virus scanner or indexer can hold a file git has just written for a
        // moment, and git then fails to write its next object with "Permission denied", having
        // written nothing it needs. Such a failure is run again, a few times, after a short wait.
        public static string Git(string directory, params string[] arguments)
        {
            for (var attempt = 1; ; attempt++)
            {
                var (exitCode, output, error) = RunGit(directory, arguments);
                if (exitCode == 0)
                {
                    return output.Trim();
                }

                if (attempt < 4 && error.Contains("Permission denied", StringComparison.Ordinal))
                {
                    Thread.Sleep(200 * attempt);
                    continue;
                }

                throw new($"git {string.Join(' ', arguments)} failed: {error}");
            }
        }

        static (int ExitCode, string Output, string Error) RunGit(string directory, string[] arguments)
        {
            var startInfo = new ProcessStartInfo("git")
            {
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            foreach (var argument in arguments)
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)!;
            var error = RedirectedOutput.ReadToEndAndClose(process.StandardError);
            using var outputReader = process.StandardOutput;
            var output = outputReader.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, output, error.Result);
        }

        public void Dispose()
        {
            try
            {
                // git marks its object files read-only.
                foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                {
                    File.SetAttributes(file, FileAttributes.Normal);
                }

                Directory.Delete(Root, true);
            }
            catch (IOException)
            {
                // Something still has a handle open; the temp folder is cleared eventually.
            }
        }
    }
}
