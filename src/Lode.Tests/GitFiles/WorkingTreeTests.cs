/// <summary>
/// A working tree's state read in process as git status reads it, git the oracle, for what the
/// Git tests' common cases don't reach: many folders, conflicts and staging of odd kinds, files
/// git is told not to look at, links, and the index itself in every form git writes it.
/// </summary>
public class WorkingTreeTests
{
    static void Git(string repo, params string[] arguments) =>
        CodeCommandsTests.Scratch.Git(repo, arguments);

    // A repository of over 500 folders, each with a file, all committed: enough for them to be
    // listed on threads ahead.
    static async Task<string> ManyFolders(CodeCommandsTests.Scratch scratch)
    {
        var repo = scratch.CreateRepo("Repo");
        for (var index = 0; index < 520; index++)
        {
            var folder = Path.Combine(repo, $"f{index / 26}", $"g{index}");
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "file.txt"), $"{index}");
        }

        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Folders");
        return repo;
    }

    // Over 500 folders, listed on threads ahead: some files changed, some new, one folder gone.
    [Test]
    public async Task ReadsManyFoldersAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = await ManyFolders(scratch);
        await File.WriteAllTextAsync(Path.Combine(repo, "f3", "g80", "file.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "f7", "g190", "new.txt"), "new");
        Directory.Delete(Path.Combine(repo, "f12", "g315"), true);
        Directory.Delete(Path.Combine(repo, "f19"), true);

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files.Count).IsGreaterThan(20);
    }

    // Over 500 folders, one of them now a file, the folder deleted and a file made in its place:
    // what was in it is gone, and the file is new, as where there are fewer folders, and it is
    // never listed. Listed ahead, it couldn't be, which stopped the read.
    [Test]
    public async Task ReadsManyFoldersWithOneNowAFileAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = await ManyFolders(scratch);
        var folder = Path.Combine(repo, "f3", "g80");
        Directory.Delete(folder, true);
        await File.WriteAllTextAsync(folder, "a file where a folder was");

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files.Count).IsEqualTo(2);
    }

    // Over 500 folders, one of them that can't be listed, as it is in use, or is a cloud
    // provider's that isn't running: left to git, rather than the read failing.
    [Test]
    public async Task LeavesManyFoldersWithOneThatCantBeListedToGit()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = await ManyFolders(scratch);
        await File.WriteAllTextAsync(Path.Combine(repo, "f3", "g80", "file.txt"), "changed");
        using var held = HeldAlone(Path.Combine(repo, "f7", "g190"));

        await GitRun.LeftToGit(repo);
    }

    // An index with one folder under two names that differ only in case, Src/a.txt and
    // src/b.txt, as commits made where names keep their case leave it, or one file so: here
    // they are the one folder, and file. Left to git, rather than read a name at a time, each
    // finding the other's files not its own: tracked files were shown as untracked, and those
    // that are were listed twice.
    [Test]
    [Arguments("Src/a.txt", "src/b.txt")]
    [Arguments("Read.txt", "read.txt")]
    public async Task LeavesAnIndexWithOneNameInTwoCasesToGit(string first, string second)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var blob = CodeCommandsTests.Scratch.Git(repo, "rev-parse", "HEAD:tracked.txt");
        Git(repo, "update-index", "--add", "--cacheinfo", $"100644,{blob},{first}");
        Git(repo, "update-index", "--add", "--cacheinfo", $"100644,{blob},{second}");
        Git(repo, "commit", "-q", "-m", "Two cases");
        Git(repo, "checkout", "-q", "--", ".");
        Directory.CreateDirectory(Path.Combine(repo, "src"));
        await File.WriteAllTextAsync(Path.Combine(repo, "src", "new.txt"), "new");

        await GitRun.LeftToGit(repo);
    }

    // A file or folder renamed to its name in another case, with core.ignoreCase off, as it
    // is set to have git see such a rename: git then tells the names apart, a file gone and
    // one untracked, a folder untracked whole. Read here the names were one, nothing changed.
    // Left to git, which has ways of its own with it. With core.ignoreCase on, the names are
    // one to git too, and it is read here.
    [Test]
    [Arguments("tracked.txt", "Tracked.txt", "false", true)]
    [Arguments("Folder", "folder", "false", true)]
    [Arguments("tracked.txt", "Tracked.txt", "true", false)]
    [Arguments("Folder", "folder", "true", false)]
    public async Task LeavesANameInAnotherCaseToGitWhereCaseCounts(string from, string to, string ignoreCase, bool leftToGit)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Directory.CreateDirectory(Path.Combine(repo, "Folder"));
        await File.WriteAllTextAsync(Path.Combine(repo, "Folder", "inner.txt"), "inner");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Folder");
        Directory.Move(Path.Combine(repo, from), Path.Combine(repo, "between"));
        Directory.Move(Path.Combine(repo, "between"), Path.Combine(repo, to));
        Git(repo, "config", "core.ignorecase", ignoreCase);

        if (leftToGit)
        {
            await GitRun.LeftToGit(repo);
            return;
        }

        await GitRun.Agree(repo);
    }

    // In a sparse checkout, a file outside what is checked out that is there all the same, made
    // again say, is looked at, as git looks at it: it takes the file's being there to mean it
    // is wanted, unless sparse.expectFilesOutsideOfPatterns says otherwise. It was never
    // looked at, so what was changed in it didn't show. One not there is still left alone.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task LooksAtAFileASparseCheckoutLeftOutThatIsThere(bool expected)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        foreach (var file in new[] {"in/kept.txt", "out/changed.txt", "out/same.txt", "out/gone.txt"})
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(repo, file))!);
            await File.WriteAllTextAsync(Path.Combine(repo, file), file);
        }

        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Files");
        Git(repo, "sparse-checkout", "set", "--no-sparse-index", "in");
        if (expected)
        {
            Git(repo, "config", "sparse.expectFilesOutsideOfPatterns", "true");
        }

        Directory.CreateDirectory(Path.Combine(repo, "out"));
        await File.WriteAllTextAsync(Path.Combine(repo, "out", "changed.txt"), "changed since");
        await File.WriteAllTextAsync(Path.Combine(repo, "out", "same.txt"), "out/same.txt");

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files.Select(_ => _.Path)).IsEquivalentTo(expected ? [] : new[] {"out/changed.txt"});
    }

    // A submodule that keeps its refs in a reftable, as git init --ref-format=reftable makes
    // one, has no ref files to read its commit from: left to git, rather than read as having
    // no commit, which showed one moved on from what is staged as unchanged.
    [Test]
    public async Task LeavesASubmoduleWithAReftableToGit()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var sub = Path.Combine(repo, "sub");
        Git(repo, "init", "-q", "--ref-format=reftable", "sub");
        CodeCommandsTests.Scratch.Identify(sub);
        await File.WriteAllTextAsync(Path.Combine(sub, "file.txt"), "one");
        Git(sub, "add", ".");
        Git(sub, "commit", "-q", "-m", "One");
        Git(repo, "add", "sub");
        Git(repo, "commit", "-q", "-m", "Sub");
        await File.WriteAllTextAsync(Path.Combine(sub, "file.txt"), "two");
        Git(sub, "commit", "-q", "-am", "Two");

        await GitRun.LeftToGit(repo);
    }

    // A tracked folder Lode isn't allowed to list, as an ACL denies it: left to git, rather than
    // read as empty, which had every file in it deleted. Without git for Windows' fscache, git
    // opens each file by its path, and finds nothing changed; with it, it lists the folder as
    // Lode does, and finds the files gone. Over 500 folders it is listed ahead, on threads, and
    // then again when it is reached, as one that couldn't be listed ahead is.
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task LeavesAFolderItIsDeniedToGit(bool manyFolders, bool fscache)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        string repo;
        string folder;
        if (manyFolders)
        {
            repo = await ManyFolders(scratch);
            folder = Path.Combine(repo, "f7", "g190");
        }
        else
        {
            repo = scratch.CreateRepo("Repo");
            folder = Path.Combine(repo, "kept");
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "file.txt"), "kept");
            Git(repo, "add", ".");
            Git(repo, "commit", "-q", "-m", "Kept");
        }

        Git(repo, "config", "core.fscache", fscache ? "true" : "false");
        using var denied = new DeniedListing(folder);
        await Assert.That(() => Directory.EnumerateFileSystemEntries(folder).Any()).Throws<UnauthorizedAccessException>();

        await GitRun.LeftToGit(repo);
        if (!fscache)
        {
            await Assert.That(GitState.FromGit(repo, Cancel.None)!.Files).IsEmpty();
        }
    }

    // A folder the user running the tests is denied listing, by an ACL of its own on it alone,
    // taken off again once disposed, so the folder can be deleted.
    sealed class DeniedListing : IDisposable
    {
        readonly DirectoryInfo folder;
        readonly System.Security.AccessControl.FileSystemAccessRule rule;

        public DeniedListing(string path)
        {
            folder = new(path);
            rule = new(
                System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                System.Security.AccessControl.FileSystemRights.ListDirectory,
                System.Security.AccessControl.AccessControlType.Deny);
            var security = folder.GetAccessControl();
            security.AddAccessRule(rule);
            folder.SetAccessControl(security);
        }

        public void Dispose()
        {
            var security = folder.GetAccessControl();
            security.RemoveAccessRule(rule);
            folder.SetAccessControl(security);
        }
    }

    // A folder opened to list, as nobody else may open it while it is: listing it fails, as in
    // use. Opened only for its attributes, it would let anyone.
    static Microsoft.Win32.SafeHandles.SafeFileHandle HeldAlone(string folder)
    {
        const uint listDirectory = 0x0001;
        var handle = CoreNativeMethods.CreateFile(folder, listDirectory, 0, IntPtr.Zero, CoreNativeMethods.OpenExisting, CoreNativeMethods.FlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            throw new System.ComponentModel.Win32Exception();
        }

        return handle;
    }

    // Conflicts of every kind a merge leaves: both added in a folder new to both, one side
    // deleting what the other changed, its file deleted since, and in a folder deleted since.
    [Test]
    public async Task ReadsConflictsOfEveryKind()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Directory.CreateDirectory(Path.Combine(repo, "kept"));
        await File.WriteAllTextAsync(Path.Combine(repo, "kept", "changed.txt"), "base");
        await File.WriteAllTextAsync(Path.Combine(repo, "deleted.txt"), "base");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Base");
        Git(repo, "switch", "-q", "-c", "side");
        Directory.CreateDirectory(Path.Combine(repo, "new"));
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "both.txt"), "side");
        await File.WriteAllTextAsync(Path.Combine(repo, "kept", "changed.txt"), "side");
        Git(repo, "rm", "-q", "deleted.txt");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Side");
        Git(repo, "switch", "-q", "main");
        Directory.CreateDirectory(Path.Combine(repo, "new"));
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "both.txt"), "main");
        Git(repo, "rm", "-q", "kept/changed.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "deleted.txt"), "main");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Main");
        await Assert.That(GitRun.Run(repo, "merge", "side").Succeeded).IsFalse();
        var merged = await GitRun.Agree(repo);

        File.Delete(Path.Combine(repo, "deleted.txt"));
        Directory.Delete(Path.Combine(repo, "kept"), true);
        Directory.Delete(Path.Combine(repo, "new"), true);
        var gone = await GitRun.Agree(repo);

        await Assert.That(merged.Files.Count(_ => _.Change == GitChange.Conflicted)).IsEqualTo(3);
        await Assert.That(gone.Files.Count(_ => _.Change == GitChange.Conflicted)).IsEqualTo(3);
    }

    // Staged otherwise than by add: a file HEAD has, taken out and only meant to be added back;
    // one staged as a link; a submodule staged where a file is, and a file where a submodule is;
    // a repository where a file is staged; a file git is told is unchanged, or not to look at.
    // The link, checked out as a file, is a change of type only where git makes links, which
    // git init turns off where Windows makes none, and leaves on for an administrator, as CI's.
    [Test]
    [Arguments("false")]
    [Arguments("true")]
    public async Task ReadsWhatIsStagedOddlyAsGitDoes(string symlinks)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "core.symlinks", symlinks);
        foreach (var file in new[] { "intended.txt", "link.txt", "sub.txt", "nested.txt", "committed.txt", "assumed.txt", "skipped.txt", "assumedgone.txt", "skippedgone.txt" })
        {
            await File.WriteAllTextAsync(Path.Combine(repo, file), file);
        }

        Directory.CreateDirectory(Path.Combine(repo, "assumedfolder"));
        await File.WriteAllTextAsync(Path.Combine(repo, "assumedfolder", "inside.txt"), "inside");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Files");

        // Nothing committed after this, so all of it is staged against HEAD.
        var head = GitRun.Output(repo, "rev-parse", "HEAD");
        var blob = GitRun.Output(repo, "rev-parse", "HEAD:link.txt");
        Git(repo, "rm", "-q", "--cached", "intended.txt");
        Git(repo, "add", "-N", "intended.txt");
        Git(repo, "update-index", "--cacheinfo", $"120000,{blob},link.txt");
        Git(repo, "update-index", "--cacheinfo", $"160000,{head},sub.txt");
        Git(repo, "update-index", "--add", "--cacheinfo", $"160000,{head},asfile");
        await File.WriteAllTextAsync(Path.Combine(repo, "asfile"), "a file where a submodule is");
        File.Delete(Path.Combine(repo, "nested.txt"));
        Directory.CreateDirectory(Path.Combine(repo, "nested.txt"));
        Git(Path.Combine(repo, "nested.txt"), "init", "-q");
        var committed = Path.Combine(repo, "committed.txt");
        File.Delete(committed);
        Directory.CreateDirectory(committed);
        Git(committed, "init", "-q");
        Git(committed, "-c", "user.name=T", "-c", "user.email=t@example.com", "commit", "-q", "--allow-empty", "-m", "First");
        Git(repo, "update-index", "--assume-unchanged", "assumedfolder/inside.txt");
        Directory.Delete(Path.Combine(repo, "assumedfolder"), true);
        Git(repo, "update-index", "--assume-unchanged", "assumed.txt", "assumedgone.txt");
        Git(repo, "update-index", "--skip-worktree", "skipped.txt", "skippedgone.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "assumed.txt"), "changed but not looked at");
        await File.WriteAllTextAsync(Path.Combine(repo, "skipped.txt"), "changed but not looked at");
        File.Delete(Path.Combine(repo, "assumedgone.txt"));
        File.Delete(Path.Combine(repo, "skippedgone.txt"));

        await GitRun.Agree(repo);
    }

    // A junction is a folder to git for Windows, where a file is tracked or where nothing is; a
    // link, where Windows lets one be made, a file of its own.
    [Test]
    public async Task ReadsJunctionsAndLinksAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "was-a-file"), "file");
        await File.WriteAllTextAsync(Path.Combine(repo, "was-linked"), "file");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "File");
        File.Delete(Path.Combine(repo, "was-a-file"));
        File.Delete(Path.Combine(repo, "was-linked"));
        var target = scratch.At("Target");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "inside.txt"), "inside");
        foreach (var junction in new[] { "was-a-file", "untracked-junction" })
        {
            await Assert.That(Link(Path.Combine(repo, junction), target, "/J")).IsTrue();
        }

        // Without developer mode, or administrator, Windows makes no link: then the file is gone.
        if (!Link(Path.Combine(repo, "was-linked"), Path.Combine(target, "inside.txt"), null))
        {
            await File.WriteAllTextAsync(Path.Combine(repo, "was-linked"), "file");
        }

        await GitRun.Agree(repo);
    }

    // As mklink makes one: a junction with /J, which needs no privilege, a link without.
    static bool Link(string path, string target, string? kind)
    {
        var startInfo = new ProcessStartInfo("cmd")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true
        };
        startInfo.ArgumentList.Add("/c");
        startInfo.ArgumentList.Add("mklink");
        if (kind != null)
        {
            startInfo.ArgumentList.Add(kind);
        }

        startInfo.ArgumentList.Add(path);
        startInfo.ArgumentList.Add(target);
        using var process = Process.Start(startInfo)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode == 0;
    }

    // Names longer than a short buffer holds, in letters beyond ASCII, as folders and files.
    [Test]
    public async Task ReadsLongNamesAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        // Past MAX_PATH, which git for Windows only goes beyond told to.
        Git(repo, "config", "core.longpaths", "true");
        var name = new string('é', 200);
        Directory.CreateDirectory(Path.Combine(repo, name));
        await File.WriteAllTextAsync(Path.Combine(repo, name, name + ".txt"), "long");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Long");
        await File.WriteAllTextAsync(Path.Combine(repo, name, name + ".txt"), "changed");

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files.Count).IsEqualTo(1);
    }

    // Times compared as core.checkStat and core.trustctime say: minimal, a file's creation time
    // not looked at, as git then doesn't.
    [Test]
    [Arguments("core.checkStat", "minimal")]
    [Arguments("core.trustctime", "false")]
    public async Task ComparesTimesAsConfigured(string key, string value)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", key, value);
        await File.WriteAllTextAsync(Path.Combine(repo, "second.txt"), "second");
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Second");
        File.SetCreationTimeUtc(Path.Combine(repo, "second.txt"), DateTime.UtcNow.AddDays(-1));
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed!");

        await GitRun.Agree(repo);
    }

    // Renames found as status.renames, else diff.renames, says: not at all where turned off; and
    // a repository asking for copies, which aren't looked for here, left to git, as is one
    // where git compares the run bit of files.
    [Test]
    [Arguments("status.renames", "false", false)]
    [Arguments("diff.renames", "false", false)]
    [Arguments("status.renames", "true", false)]
    [Arguments("status.renames", "copies", true)]
    [Arguments("core.fileMode", "true", true)]
    public async Task FindsRenamesAsConfigured(string key, string value, bool leftToGit)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", key, value);
        Git(repo, "mv", "tracked.txt", "renamed.txt");

        if (leftToGit)
        {
            await GitRun.LeftToGit(repo);
            return;
        }

        await GitRun.Agree(repo);
    }

    // Copies, which git status finds with status.renames, or diff.renames, set to copies or to
    // copy, as git takes either, in any case: a file copied from one changed, both staged, which
    // git has as copied, and nothing deleted, so the repository is left to git. Before, only
    // copies was taken, and only where a file was deleted too, so a copy was read as added.
    [Test]
    [Arguments("status.renames", "copy")]
    [Arguments("status.renames", "Copies")]
    [Arguments("diff.renames", "COPY")]
    [Arguments("diff.renames", "copies")]
    public async Task LeavesCopiesToGit(string key, string value)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", key, value);
        File.Copy(Path.Combine(repo, "tracked.txt"), Path.Combine(repo, "copied.txt"));
        await File.AppendAllTextAsync(Path.Combine(repo, "tracked.txt"), " and more");
        Git(repo, "add", ".");

        await GitRun.LeftToGit(repo);
        await Assert.That(GitState.FromGit(repo, Cancel.None)!.Files).Contains(new GitFile("copied.txt", GitChange.Renamed));
    }

    // status.renames and diff.renames as git status reads them: diff.renames only the first time,
    // so the first of two wins, and not over status.renames, which, set without a value, is on;
    // set to what git refuses, git status fails, so the repository is left to git rather than
    // its renames found here, nothing to find them in or not.
    [Test]
    public async Task TakesRenamesSettingsAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "--add", "diff.renames", "false");
        Git(repo, "config", "--add", "diff.renames", "true");
        Git(repo, "mv", "tracked.txt", "renamed.txt");
        var firstDiff = await GitRun.Agree(repo);
        await Assert.That(firstDiff.Files.Count).IsEqualTo(2);

        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), "[status]\n\trenames\n");
        var statusWithoutValue = await GitRun.Agree(repo);
        await Assert.That(statusWithoutValue.Files).IsEquivalentTo([new GitFile("renamed.txt", GitChange.Renamed)]);

        Git(repo, "config", "status.renames", "maybe");
        await Assert.That(GitState.FromGit(repo, Cancel.None)).IsNull();
        await GitRun.LeftToGit(repo);

        Git(repo, "mv", "renamed.txt", "tracked.txt");
        await Assert.That(GitState.FromGit(repo, Cancel.None)).IsNull();
        await GitRun.LeftToGit(repo);
    }

    // core.fileMode not set, as a repository made other than by git for Windows' git init can
    // have it, which git takes as on: a file staged as one that runs, against its file, which on
    // Windows can't say whether it does, is a change of mode to git, and isn't staged alone, so
    // the repository is left to it, rather than read as with core.fileMode off.
    [Test]
    public async Task TakesFileModeNotSetAsOn()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "--unset", "core.filemode");
        Git(repo, "update-index", "--chmod=+x", "tracked.txt");

        await GitRun.LeftToGit(repo);
        await Assert.That(GitState.FromGit(repo, Cancel.None)!.Files).IsEquivalentTo([new GitFile("tracked.txt", GitChange.Modified)]);
    }

    // An index git splits, or one sparse checkout leaves sparse, isn't read here; one of version
    // 4 is, its paths each only what differs from the one before, however much that is.
    [Test]
    public async Task ReadsTheIndexAsGitWritesIt()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        // Past MAX_PATH, which git for Windows only goes beyond told to.
        Git(repo, "config", "core.longpaths", "true");
        var deep = string.Join('/', Enumerable.Range(0, 12).Select(_ => $"folder{_:00}longname"));
        foreach (var start in new[] { "a", "b" })
        {
            var folder = Path.Combine(repo, start, deep);
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "file.txt"), start);
        }

        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Deep");
        Git(repo, "update-index", "--index-version", "4");
        await File.WriteAllTextAsync(Path.Combine(repo, "b", deep, "file.txt"), "changed");
        await GitRun.Agree(repo);

        // Apart: from version 4, git splits it only when asked on its own.
        Git(repo, "update-index", "--index-version", "2");
        Git(repo, "update-index", "--split-index");
        await GitRun.LeftToGit(repo);

        Git(repo, "update-index", "--no-split-index");
        Git(repo, "sparse-checkout", "set", "--cone", "--sparse-index", "a");
        await GitRun.LeftToGit(repo);
    }

    static void WriteIndex(string gitDir, byte[] bytes)
    {
        var path = Path.Combine(gitDir, "index");
        File.SetAttributes(path, FileAttributes.Normal);
        File.WriteAllBytes(path, bytes);
    }

    // A file whose time isn't that staged, but whose content is, as npm install, a formatter or
    // a build leaves one it writes again unchanged: hashed once, and found unchanged on each read
    // after without being read again, as nothing writes the index.
    [Test]
    // Counts what another git config would have hashed again: RepositoryCloneTests sets it process wide.
    [NotInParallel("gitConfigEnvironment")]
    public async Task HashesAFileTouchedButUnchangedOnce()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-5));
        using var hashed = new HashCount(tracked);

        for (var read = 0; read < 3; read++)
        {
            await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();
        }

        await Assert.That(hashed.Count).IsEqualTo(1);
    }

    // A file found unchanged, then changed, to the same length: hashed again, as its time isn't
    // what it was, and found changed; changed back, found unchanged, and not hashed again.
    [Test]
    // Counts what another git config would have hashed again: RepositoryCloneTests sets it process wide.
    [NotInParallel("gitConfigEnvironment")]
    public async Task SeesAChangeToAFileFoundUnchanged()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-5));
        using var hashed = new HashCount(tracked);
        await GitRun.Agree(repo);

        await File.WriteAllTextAsync(tracked, "changed!");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-4));
        var changed = await GitRun.Agree(repo);
        await Assert.That(changed.Files).IsEquivalentTo([new GitFile("tracked.txt", GitChange.Modified)]);
        await Assert.That(hashed.Count).IsEqualTo(2);

        await File.WriteAllTextAsync(tracked, "original");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-3));
        await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();
        await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();
        await Assert.That(hashed.Count).IsEqualTo(3);
    }

    // Staging another file, which writes the index, forgets what was found of every file, as
    // what the index has of them may have changed with it: the file is hashed again.
    [Test]
    // Counts what another git config would have hashed again: RepositoryCloneTests sets it process wide.
    [NotInParallel("gitConfigEnvironment")]
    public async Task ForgetsFilesFoundUnchangedOnceTheIndexChanges()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-5));
        using var hashed = new HashCount(tracked);
        await GitRun.Agree(repo);
        await GitRun.Agree(repo);
        await Assert.That(hashed.Count).IsEqualTo(1);

        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");
        Git(repo, "add", "new.txt");
        var staged = await GitRun.Agree(repo);

        await Assert.That(staged.Files).IsEquivalentTo([new GitFile("new.txt", GitChange.Added)]);
        await Assert.That(hashed.Count).IsEqualTo(2);
    }

    // How a file found unchanged is hashed changing, it is hashed again, as git would hash it
    // now: a .gitattributes making its CRLFs LFs has it changed, and a filter for it, once the
    // config gives it one to run, leaves the repository to git.
    [Test]
    // Counts what another git config would have hashed again: RepositoryCloneTests sets it process wide.
    [NotInParallel("gitConfigEnvironment")]
    public async Task HashesAFileFoundUnchangedAgainOnceHowItIsHashedChanges()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "core.autocrlf", "false");
        var lines = Path.Combine(repo, "lines.txt");
        await File.WriteAllTextAsync(lines, "one\r\ntwo\r\n");
        Git(repo, "add", "lines.txt");
        Git(repo, "commit", "-q", "-m", "Lines");
        File.SetLastWriteTimeUtc(lines, DateTime.UtcNow.AddMinutes(-5));
        using var hashed = new HashCount(lines);
        await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();

        var attributes = Path.Combine(repo, ".gitattributes");
        await File.WriteAllTextAsync(attributes, "*.txt text\n");
        var text = await GitRun.Agree(repo);
        await Assert.That(text.Files).Contains(new GitFile("lines.txt", GitChange.Modified));
        await Assert.That(hashed.Count).IsEqualTo(2);

        await File.WriteAllTextAsync(attributes, "*.txt filter=upper\n");
        await Assert.That((await GitRun.Agree(repo)).Files).IsEquivalentTo([new GitFile(".gitattributes", GitChange.Untracked)]);
        await GitRun.Agree(repo);
        await Assert.That(hashed.Count).IsEqualTo(3);

        // Read in process twice, as FromFiles, then FromFaster.
        Git(repo, "config", "filter.upper.clean", "tr a-z A-Z");
        await GitRun.LeftToGit(repo);
        await Assert.That(hashed.Count).IsEqualTo(5);
    }

    // A file something else has open to write to, a database or a log in use say, or to delete,
    // is read to be hashed all the same, sharing it for both as git does: read sharing it only
    // with other readers, it couldn't be opened, which left the repository to git on every read,
    // and while it was being read nothing else could write to it or delete it.
    [Test]
    [Arguments("write")]
    [Arguments("delete")]
    public async Task HashesAFileOpenForWritingOrDeleting(string held)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        File.SetLastWriteTimeUtc(tracked, DateTime.UtcNow.AddMinutes(-5));
        const uint genericWrite = 0x4000_0000;
        const uint delete = 0x0001_0000;
        var access = genericWrite;
        if (held == "delete")
        {
            access = delete;
        }

        using var handle = CoreNativeMethods.CreateFile(tracked, access, CoreNativeMethods.FileShareAll, IntPtr.Zero, CoreNativeMethods.OpenExisting, 0, IntPtr.Zero);
        await Assert.That(handle.IsInvalid).IsFalse();

        await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();
    }

    // A read cancelled while it hashes stops at the file it is on, rather than hashing the rest
    // for a state nothing waits for, and what it had found unchanged by then is kept: the read
    // that follows hashes only the files that one hadn't reached.
    [Test]
    // Counts what another git config would have hashed again: RepositoryCloneTests sets it process wide.
    [NotInParallel("gitConfigEnvironment")]
    public async Task AReadCancelledWhileHashingStopsAndKeepsWhatItFound()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        string[] names = ["file0.txt", "file1.txt", "file2.txt", "file3.txt", "file4.txt", "file5.txt"];
        foreach (var name in names)
        {
            await File.WriteAllTextAsync(Path.Combine(repo, name), name);
        }

        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Files");
        foreach (var name in names)
        {
            File.SetLastWriteTimeUtc(Path.Combine(repo, name), DateTime.UtcNow.AddMinutes(-5));
        }

        using var source = new CancelSource();
        var hashed = new List<string>();

        // Cancelled as the third file is about to be read, by this test's read alone.
        void Counted(string path)
        {
            var name = Path.GetFileName(path);
            if (!Locations.IsWithin(path, repo) ||
                !names.Contains(name))
            {
                return;
            }

            lock (hashed)
            {
                hashed.Add(name);
                if (hashed.Count == 3)
                {
                    source.Cancel();
                }
            }
        }

        WorkingTree.Hashing += Counted;
        try
        {
            await Assert.That(InProcessState.FromFiles(repo, source.Token)).IsNull();
            await Assert.That(hashed).IsEquivalentTo(names[..3], CollectionOrdering.Matching);

            await Assert.That((await GitRun.Agree(repo)).Files).IsEmpty();
            await Assert.That(hashed).IsEquivalentTo(names, CollectionOrdering.Matching);
        }
        finally
        {
            WorkingTree.Hashing -= Counted;
        }
    }

    // The times a file is read to be hashed, in process, by this test or any other running.
    sealed class HashCount : IDisposable
    {
        readonly string path;
        int count;

        public HashCount(string path)
        {
            this.path = Path.GetFullPath(path);
            WorkingTree.Hashing += Counted;
        }

        public int Count => Volatile.Read(ref count);

        void Counted(string hashed)
        {
            if (string.Equals(Path.GetFullPath(hashed), path, StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Increment(ref count);
            }
        }

        public void Dispose() =>
            WorkingTree.Hashing -= Counted;
    }

    // The index read again as git left it is the one read before, rather than every path in it
    // read anew; once git writes another, that one. Where git writes no checksum, with
    // index.skipHash, it is read anew each time: one written in the same tick of the clock, as
    // long, couldn't be told from it.
    [Test]
    public async Task IndexReadAgainAsGitLeftItIsTheOneRead()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var gitDir = Path.Combine(repo, ".git");

        var first = IndexFile.Read(gitDir);
        await Assert.That(IndexFile.Read(gitDir)).IsSameReferenceAs(first);

        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");
        Git(repo, "add", "new.txt");
        var staged = IndexFile.Read(gitDir);
        await Assert.That(staged).IsNotSameReferenceAs(first);
        await Assert.That(staged.Entries.Length).IsEqualTo(first.Entries.Length + 1);
        await Assert.That(IndexFile.Read(gitDir)).IsSameReferenceAs(staged);

        Git(repo, "config", "index.skipHash", "true");
        await File.WriteAllTextAsync(Path.Combine(repo, "other.txt"), "other");
        Git(repo, "add", "other.txt");
        var unhashed = IndexFile.Read(gitDir);
        await Assert.That(unhashed.Entries.Length).IsEqualTo(staged.Entries.Length + 1);
        await Assert.That(IndexFile.Read(gitDir)).IsNotSameReferenceAs(unhashed);
    }

    // An index cut short, of a version not known, with more entries than it holds, or more than
    // it has room for, as many as an int goes to, flagged extended in version 2, a path without
    // its end, or a version 4 path dropping more than the one before had, is refused. The
    // count was taken as it was, and that many entries made ready before any was read, which
    // ran out of memory.
    [Test]
    [Arguments("short")]
    [Arguments("signature")]
    [Arguments("version")]
    [Arguments("count")]
    [Arguments("huge")]
    [Arguments("extended")]
    [Arguments("unended")]
    [Arguments("drop")]
    [Arguments("unended4")]
    public async Task RefusesBrokenIndexes(string breaking)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var gitDir = Path.Combine(repo, ".git");
        if (breaking is "drop" or "unended4")
        {
            Git(repo, "update-index", "--index-version", "4");
        }

        var bytes = await File.ReadAllBytesAsync(Path.Combine(gitDir, "index"));
        switch (breaking)
        {
            case "short":
                bytes = bytes[..10];
                break;
            case "signature":
                bytes[0] = (byte)'X';
                break;
            case "version":
                bytes[7] = 5;
                break;
            case "count":
                bytes[11] = 200;
                break;
            case "huge":
                BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), int.MaxValue);
                break;
            case "extended":
                bytes[12 + 60] |= 0x40;
                break;
            case "unended":
                Array.Fill(bytes, (byte)'x', 12 + 62, bytes.Length - 12 - 62);
                break;
            case "drop":
                bytes[12 + 62] = 0x7f;
                break;
            case "unended4":
                Array.Fill(bytes, (byte)'x', 12 + 63, bytes.Length - 12 - 63);
                break;
        }

        WriteIndex(gitDir, bytes);

        await Assert.That(() => IndexFile.Read(gitDir)).Throws<GitFilesException>();
        await Assert.That(InProcessState.FromFiles(repo, Cancel.None)).IsNull();
    }

    // A .gitattributes in a conflict and since deleted, that says how a file is hashed: git
    // reads ours, staged second, from the index, which has the file's CRLFs made LFs, so it
    // isn't what was staged. The file is from well before it was staged: written the same moment
    // as the index, git can't tell whether it has changed since, so hashes it at the next commit,
    // when ours says how already, and stages what that comes to.
    [Test]
    public async Task HashesByOurAttributesInAConflict()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "core.autocrlf", "false");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitattributes"), "# base\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "lines.txt"), "one\r\ntwo\r\n");
        File.SetLastWriteTimeUtc(Path.Combine(repo, "lines.txt"), DateTime.UtcNow.AddMinutes(-10));
        Git(repo, "add", ".");
        Git(repo, "commit", "-q", "-m", "Base");
        Git(repo, "switch", "-q", "-c", "side");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitattributes"), "# theirs\n");
        Git(repo, "commit", "-q", "-am", "Theirs");
        Git(repo, "switch", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitattributes"), "*.txt text\n");
        Git(repo, "commit", "-q", "-am", "Ours");
        await Assert.That(GitRun.Run(repo, "merge", "side").Succeeded).IsFalse();
        File.Delete(Path.Combine(repo, ".gitattributes"));
        File.SetLastWriteTimeUtc(Path.Combine(repo, "lines.txt"), DateTime.UtcNow.AddMinutes(-5));

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files).Contains(new GitFile("lines.txt", GitChange.Modified));
    }

    // Untracked files all, those ignored left out, in folders not tracked and below them.
    [Test]
    public async Task ListsUntrackedFilesAllButIgnored()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "status.showUntrackedFiles", "all");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "*.log\n");
        Directory.CreateDirectory(Path.Combine(repo, "new", "deeper"));
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "kept.txt"), "kept");
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "left.log"), "left out");
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "deeper", "left.log"), "left out");

        var state = await GitRun.Agree(repo);

        await Assert.That(state.Files.Select(_ => _.Path)).IsEquivalentTo([".gitignore", "new/kept.txt"], CollectionOrdering.Matching);
    }

    // A folder with a .git that is no repository, an empty folder, a file of junk, a file
    // naming a git folder that is gone, as a worktree's or submodule's folder left behind
    // has, is a folder like any other to git: gone into, its .git passed over, its files
    // untracked. Any .git made it a repository here, listed as one, whole, an empty one too.
    // A repository is still one.
    [Test]
    [Arguments("normal")]
    [Arguments("all")]
    public async Task AFolderWhoseGitIsNoRepositoryIsAFolder(string untracked)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "status.showUntrackedFiles", untracked);
        Directory.CreateDirectory(Path.Combine(repo, "empty", ".git"));
        Directory.CreateDirectory(Path.Combine(repo, "junk"));
        await File.WriteAllTextAsync(Path.Combine(repo, "junk", ".git"), "junk");
        await File.WriteAllTextAsync(Path.Combine(repo, "junk", "file.txt"), "file");
        Directory.CreateDirectory(Path.Combine(repo, "gone"));
        await File.WriteAllTextAsync(Path.Combine(repo, "gone", ".git"), "gitdir: /nowhere\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "gone", "file.txt"), "file");
        Directory.CreateDirectory(Path.Combine(repo, "odd", ".git"));
        await File.WriteAllTextAsync(Path.Combine(repo, "odd", ".git", "inside.txt"), "inside");
        await File.WriteAllTextAsync(Path.Combine(repo, "odd", "file.txt"), "file");
        Directory.CreateDirectory(Path.Combine(repo, "real"));
        Git(Path.Combine(repo, "real"), "init", "-q");
        await File.WriteAllTextAsync(Path.Combine(repo, "real", "file.txt"), "file");
        Git(repo, "worktree", "add", "-q", Path.Combine(repo, "tree"), "-b", "tree");

        var state = await GitRun.Agree(repo);

        string[] expected = ["gone", "junk", "odd", "real", "tree"];
        if (untracked == "all")
        {
            expected = ["gone/file.txt", "junk/file.txt", "odd/file.txt", "real", "tree"];
        }

        await Assert.That(state.Files.Select(_ => _.Path.TrimEnd('/'))).IsEquivalentTo(expected);
    }

    // Folders of a repository nothing ignores, and a cache tree without the folder asked for.
    [Test]
    public async Task TakesNothingAsIgnoredWhereNothingIs()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var bin = Path.Combine(repo, "bin");
        var tree = new IndexFile.CacheTree
        {
            EntryCount = 1
        };

        await Assert.That(InProcessState.Ignored(repo, [bin])[bin]).IsFalse();
        await Assert.That(tree.Child("missing"u8)).IsNull();
    }

    // Cancelled before it starts, nothing is read.
    [Test]
    public async Task ReadsNothingCancelled()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        using var source = new CancelSource();
        await source.CancelAsync();

        await Assert.That(InProcessState.FromFiles(repo, source.Token)).IsNull();
        await Assert.That(InProcessHistory.Read(repo, 0, 10, source.Token)).IsNull();
    }

    // Which folders git ignores, as not ignored at all where the repository can't be read here.
    [Test]
    public async Task TakesNothingAsIgnoredInARepositoryItCantRead()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "bin/\n");
        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), "[broken\n");
        var bin = Path.Combine(repo, "bin");
        var plain = scratch.At("Plain");
        Directory.CreateDirectory(plain);

        await Assert.That(InProcessState.Ignored(repo, [bin])[bin]).IsFalse();
        await Assert.That(InProcessState.Ignored(plain, [Path.Combine(plain, "bin")]).Values).IsEquivalentTo([false]);
    }

    // A folder ignored, named in other than ASCII, that holds a file git tracks all the same,
    // isn't taken as ignored, its name compared as text, as one in ASCII is as bytes.
    [Test]
    public async Task AFolderNamedInOtherThanAsciiHoldingATrackedFileIsntIgnored()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "Ausgabe-Ä/\nnur-Ö/\n");
        var output = Path.Combine(repo, "Ausgabe-Ä");
        var only = Path.Combine(repo, "nur-Ö");
        Directory.CreateDirectory(Path.Combine(output, "Debug"));
        Directory.CreateDirectory(Path.Combine(only, "Debug"));
        await File.WriteAllTextAsync(Path.Combine(output, "tracked.txt"), "tracked");
        Git(repo, "add", "--force", "Ausgabe-Ä/tracked.txt");

        var found = InProcessState.Ignored(repo, [Path.Combine(output, "Debug"), Path.Combine(only, "Debug")]);

        await Assert.That(found[output]).IsFalse();
        await Assert.That(found[only]).IsTrue();
    }

    // Folders ignored whose names begin as other paths the index has do: a file a-b or a.txt
    // beside a folder a, each of which the index has before what is in a, as it has paths in
    // the order of their bytes, and a folder whose name another's starts with, out and output.
    // Each is ignored unless it is the one holding a file git tracks, however many beside it
    // begin as it does, and whatever case the index has its name in.
    [Test]
    public async Task AFolderIgnoredIsToldFromPathsThatBeginAsItDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "a/\nc/\nout/\noutput/\nlib/\nlibrary/\nMIXED/\n");
        string[] tracked = ["a-b", "a.txt", "c-b", "c.txt"];
        string[] forced = ["a/b", "output/kept.txt", "lib/kept.txt", "Mixed/Case/kept.txt"];
        foreach (var file in tracked.Concat(forced))
        {
            var path = Path.Combine(repo, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, file);
        }

        Git(repo, ["add", .. tracked]);
        Git(repo, ["add", "--force", .. forced]);
        string[] asked = ["a", @"a\deep", "c", "out", "output", "lib", "library", @"MIXED\case", @"MIXED\other"];

        var found = InProcessState.Ignored(repo, [.. asked.Select(_ => Path.Combine(repo, _))]);

        var said = found
            .OrderBy(_ => _.Key, StringComparer.Ordinal)
            .Select(_ => $"{Path.GetRelativePath(repo, _.Key)}: {_.Value}")
            .ToList();
        await Assert.That(said)
            .IsEquivalentTo(
                [
                    "MIXED: False",
                    @"MIXED\case: False",
                    @"MIXED\other: True",
                    "a: False",
                    @"a\deep: True",
                    "c: True",
                    "lib: False",
                    "library: True",
                    "out: True",
                    "output: False"
                ],
                CollectionOrdering.Matching);
    }

    // Where the index can't be read here, split say, no folder is taken as ignored: not the one
    // asked of, nor the one it is in that git ignores, which holds a file git tracks all the
    // same. Given as ignored, a change to that file went unheard.
    [Test]
    public async Task TakesNothingAsIgnoredWhereTheIndexCantBeRead()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "bin/\n");
        var bin = Path.Combine(repo, "bin");
        var debug = Path.Combine(bin, "Debug");
        Directory.CreateDirectory(debug);
        await File.WriteAllTextAsync(Path.Combine(bin, "tracked.txt"), "tracked");
        Git(repo, "add", "--force", "bin/tracked.txt");
        Git(repo, "update-index", "--split-index");

        var found = InProcessState.Ignored(repo, [debug]);

        await Assert.That(found.Where(_ => _.Value).Select(_ => _.Key)).IsEmpty();
        await Assert.That(found[debug]).IsFalse();
    }
}
