/// <summary>
/// The worktrees of a repository, as GitHub Desktop lists them: the main one, the folder the
/// repository was cloned or made in, then those added to it, each a folder of its own sharing
/// its commits and branches, with a branch of its own checked out. Runs the git the user has
/// installed, as <see cref="CodeCommands"/> does.
/// </summary>
static class GitWorktrees
{
    /// <summary>
    /// A worktree: its folder, the commit checked out, null before the first, and the branch,
    /// null when detached. <paramref name="Main"/> for the repository's own folder, which git
    /// lists first, and which can't be moved or removed. <paramref name="Locked"/> where git
    /// won't move or remove it till it is unlocked, as one on a drive not always there is.
    /// <paramref name="Missing"/> where its folder has gone, deleted by hand say, which git still
    /// counts, its branch as checked out, till it is removed or pruned.
    /// </summary>
    public sealed record Worktree(string Path, string? Commit, string? Branch, bool Main, bool Locked = false, bool Missing = false)
    {
        /// <summary>
        /// The worktree's name, as GitHub Desktop names one: its folder's.
        /// </summary>
        public string Name => System.IO.Path.GetFileName(Path);

        /// <summary>
        /// What it has checked out, as GitHub Desktop says it: the branch, or the commit, short,
        /// when detached. Empty before the first commit, detached at none.
        /// </summary>
        public string CheckedOut
        {
            get
            {
                if (Branch != null)
                {
                    return Branch;
                }

                if (Commit is { Length: >= 7 })
                {
                    return $"Detached at {Commit[..7]}";
                }

                return "";
            }
        }
    }

    /// <summary>
    /// The worktrees, the main one first, then those added, as git lists them.
    /// <paramref name="Error"/> says why there are none, when git failed.
    /// </summary>
    public sealed record Listing(IReadOnlyList<Worktree> Worktrees, string? Error = null)
    {
        public Worktree? Main => Worktrees.FirstOrDefault(_ => _.Main);

        /// <summary>
        /// The worktree whose folder is <paramref name="folder"/>, or null where none is.
        /// </summary>
        public Worktree? At(string folder) =>
            Worktrees.FirstOrDefault(_ => SameFolder(_.Path, folder));
    }

    /// <summary>
    /// The repository's worktrees, as git has them now: the one at <paramref name="repo"/> and
    /// every other it shares its commits with.
    /// </summary>
    public static Listing Read(string repo, Cancel cancel)
    {
        var result = CodeCommands.Git(repo, cancel, network: false, "worktree", "list", "--porcelain", "-z");
        if (!result.Succeeded)
        {
            return new([], result.Output);
        }

        // Git has each folder with every link in its path followed: here each is as it is
        // reached from this one, so the worktree shown is the one at the folder shown, and one
        // gone to is under the folders this one is under.
        var links = FolderLinks.To(repo);
        return new(
            Parse(result.Output)
                .Select(_ => _ with
                {
                    Path = links.Reached(_.Path)
                })
                .ToList());
    }

    /// <summary>
    /// The worktrees in what git worktree list --porcelain -z said: for each, a line naming its
    /// folder, then lines for its HEAD, its branch or that it is detached, and whether it is
    /// bare, locked or prunable, each ending in a NUL, and another NUL after its last. The main
    /// worktree first, which for a bare repository is its git folder. After the last, a line
    /// break and whatever git warned of, which CodeCommands.Git adds. A worktree whose folder
    /// has gone is missing, as git says it is prunable, or as it isn't there.
    /// </summary>
    internal static List<Worktree> Parse(string output)
    {
        var worktrees = new List<Worktree>();
        string? path = null;
        string? commit = null;
        string? branch = null;
        var bare = false;
        var locked = false;
        var prunable = false;
        foreach (var line in output.Split('\0'))
        {
            if (line.StartsWith("worktree ", StringComparison.Ordinal))
            {
                Add();
                path = line["worktree ".Length..];
                continue;
            }

            if (path == null)
            {
                continue;
            }

            if (line.StartsWith("HEAD ", StringComparison.Ordinal))
            {
                var head = line["HEAD ".Length..];
                if (head.Any(_ => _ != '0'))
                {
                    commit = head;
                }

                continue;
            }

            if (line.StartsWith("branch ", StringComparison.Ordinal))
            {
                branch = line["branch ".Length..];
                const string localPrefix = "refs/heads/";
                if (branch.StartsWith(localPrefix, StringComparison.Ordinal))
                {
                    branch = branch[localPrefix.Length..];
                }

                continue;
            }

            if (line == "bare")
            {
                bare = true;
                continue;
            }

            if (line == "locked" ||
                line.StartsWith("locked ", StringComparison.Ordinal))
            {
                locked = true;
                continue;
            }

            if (line == "prunable" ||
                line.StartsWith("prunable ", StringComparison.Ordinal))
            {
                prunable = true;
            }
        }

        Add();
        return worktrees;

        void Add()
        {
            if (path != null)
            {
                var folder = Normalize(path);
                var main = worktrees.Count == 0;
                var missing = prunable ||
                              (!bare && !Directory.Exists(folder));
                worktrees.Add(new(folder, commit, branch, main, locked, missing));
            }

            path = null;
            commit = null;
            branch = null;
            bare = false;
            locked = false;
            prunable = false;
        }
    }

    // Git for Windows writes a folder with forward slashes, c:/Code/Lode, which is made the
    // folder Windows has, as the rest of Lode has it.
    static string Normalize(string path)
    {
        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception)
            when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    internal static bool SameFolder(string first, string second) =>
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// How many worktrees the repository at <paramref name="repo"/> is one of, the main one
    /// counted: 1 where none has been added, or where it can't be told. Read from the files git
    /// keeps, without running git, for the status bar to know whether to show them.
    /// </summary>
    public static int Count(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return 1;
            }

            return CountIn(CodeCommands.CommonDirectory(git));
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return 1;
        }
    }

    /// <summary>
    /// How many worktrees the repository whose shared git folder is <paramref name="common"/>
    /// has, the main one counted: one more for each git folder in its worktrees folder that
    /// names its worktree, there or missing, as git worktree list lists them.
    /// </summary>
    public static int CountIn(string common)
    {
        var folder = Path.Combine(common, "worktrees");
        try
        {
            if (!Directory.Exists(folder))
            {
                return 1;
            }

            var count = 1;
            foreach (var own in Directory.EnumerateDirectories(folder))
            {
                if (File.Exists(Path.Combine(own, "gitdir")))
                {
                    count++;
                }
            }

            return count;
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            return 1;
        }
    }

    /// <summary>
    /// Adds a worktree at <paramref name="folder"/> with a new branch, <paramref name="branch"/>,
    /// made at the commit checked out in <paramref name="repo"/>, as GitHub Desktop's Add
    /// worktree makes one for a name no branch has. What is uncommitted stays where it is.
    /// </summary>
    public static CodeCommands.RepoResult AddWithNewBranch(string repo, string branch, string folder, Cancel cancel) =>
        CodeCommands.GitToItsEnd(repo, cancel, "worktree", "add", "-b", branch, "--", folder);

    /// <summary>
    /// Moves a worktree from <paramref name="from"/> to <paramref name="to"/>, renaming it,
    /// with git run in <paramref name="from"/>'s main worktree: Windows won't rename a folder
    /// a process, git itself, has as its working folder. Its branch and changes go with it.
    /// Where there is a folder at <paramref name="to"/> already, it stays where it is, and
    /// says so: git moves a worktree into a folder that is there, as mv does, rather than to it,
    /// so one renamed to another folder's name would go inside that folder.
    /// </summary>
    public static CodeCommands.RepoResult Move(string main, string from, string to, Cancel cancel)
    {
        if (Directory.Exists(to) &&
            !SameFolder(from, to))
        {
            return new(main, false, $"There is a folder named {Path.GetFileName(to)} there already.");
        }

        // To its own name in another case, Feature to feature, the folder there already is
        // itself, which git would move it into, and can't: by way of a name nothing has. Should
        // the second move fail, it goes back to where it was.
        if (Directory.Exists(to) &&
            !string.Equals(from, to, StringComparison.Ordinal))
        {
            var between = $"{to}.{Guid.NewGuid():N}";
            var aside = CodeCommands.GitToItsEnd(main, cancel, "worktree", "move", "--", from, between);
            if (!aside.Succeeded)
            {
                return aside;
            }

            var moved = CodeCommands.GitToItsEnd(main, Cancel.None, "worktree", "move", "--", between, to);
            if (!moved.Succeeded)
            {
                CodeCommands.GitToItsEnd(main, Cancel.None, "worktree", "move", "--", between, from);
            }

            return moved;
        }

        return CodeCommands.GitToItsEnd(main, cancel, "worktree", "move", "--", from, to);
    }

    /// <summary>
    /// Removes the worktree at <paramref name="folder"/>, its folder deleted and its branch
    /// left, with git run in the main worktree, <paramref name="main"/>, as Move is. Git
    /// refuses one with changes not committed, or files it doesn't track, unless
    /// <paramref name="force"/>, which loses them. It refuses any worktree of a repository with
    /// a submodule too, and that one is forced where it has nothing to lose. Forced or not, one
    /// with a submodule whose repository has a commit none of its remotes has stays, and says
    /// which: that repository is deleted with the worktree, and the commit with it. One whose
    /// folder has gone is forgotten, but for one with such a submodule, whose repository git
    /// still keeps.
    /// </summary>
    public static CodeCommands.RepoResult Remove(string main, string folder, bool force, Cancel cancel)
    {
        if (force)
        {
            return OnlyInASubmodule(main, folder, cancel) ??
                   CodeCommands.GitToItsEnd(main, cancel, "worktree", "remove", "--force", "--", folder);
        }

        // One whose folder has gone git forgets unforced, and deletes what it kept for it, its
        // submodules' repositories among that, whatever only they have.
        if (!Directory.Exists(folder) &&
            OnlyInASubmodule(main, folder, cancel) is { } only)
        {
            return only;
        }

        var removed = CodeCommands.GitToItsEnd(main, cancel, "worktree", "remove", "--", folder);

        // Git refuses every worktree of a repository with a submodule unless forced, whatever
        // is in it. With nothing uncommitted there or in a submodule, whatever the config says
        // of leaving submodules out, no file git doesn't track, and no commit only a
        // submodule's repository has, forcing it loses nothing.
        if (!removed.Succeeded &&
            removed.Output.Contains("containing submodules", StringComparison.Ordinal) &&
            CodeCommands.Listed(folder, cancel, "status", "--porcelain", "--ignore-submodules=none") is {Succeeded: true, Output.Length: 0})
        {
            return OnlyInASubmodule(main, folder, cancel) ??
                   CodeCommands.GitToItsEnd(main, cancel, "worktree", "remove", "--force", "--", folder);
        }

        return removed;
    }

    // Why the worktree at folder stays, where a submodule of it has a commit none of its remotes
    // has, a stash among them, or can't be asked: null where none has. A worktree's submodules
    // keep their repositories in its own git folder, which goes with it, forced, though the
    // worktree's status is clean: its branch stayed, at a commit naming one of the submodule's
    // that was nowhere any more.
    static CodeCommands.RepoResult? OnlyInASubmodule(string main, string folder, Cancel cancel)
    {
        var submodules = SubmoduleRepositories(folder, cancel, main);
        foreach (var (name, repository) in submodules.Repositories)
        {
            // Told which its git folder and worktree are: a submodule's repository names its
            // worktree, and where that has gone with the worktree's folder, git, left to find
            // it, stops at its not being there.
            var only = CodeCommands.GitOutput(repository, cancel, ["--git-dir", repository, "--work-tree", repository, "rev-list", "-n", "1", "--all", "--not", "--remotes"]);
            if (only.Succeeded &&
                only.Output.Trim().Length == 0)
            {
                continue;
            }

            // Cancelled, the removal says so itself.
            if (cancel.IsCancellationRequested)
            {
                return null;
            }

            if (!only.Succeeded)
            {
                return new(main, false, $"Its submodule {name} couldn't be asked what it has that its remotes don't, so it wasn't deleted: {only.Error}");
            }

            // Its folder gone, there is no submodule to push from, only the repository git
            // keeps for it.
            if (!Directory.Exists(folder))
            {
                return new(main, false, $"Its submodule {name} has commits, or a stash, that none of its remotes has, which would be lost with it. Git keeps them in {repository}: push them from there, with git's --git-dir and --work-tree naming it, as its folder has gone, then remove it.");
            }

            return new(main, false, $"Its submodule {name} has commits, or a stash, that none of its remotes has, which would be lost with it. Push them from {name}, then delete it.");
        }

        if (submodules.Error is { } error &&
            !cancel.IsCancellationRequested)
        {
            return new(main, false, $"Its submodules couldn't be listed, so it wasn't deleted: {error}");
        }

        return null;
    }

    // The git folder the main worktree keeps for the worktree at folder, in its worktrees folder,
    // found by the gitdir file in each, which names the worktree's own .git: for one whose
    // folder has gone, which has no .git to say. Null with none.
    static string? KeptFor(string main, string folder)
    {
        if (CodeCommands.GitDirectory(main) is not { } git)
        {
            return null;
        }

        var worktrees = Path.Combine(CodeCommands.CommonDirectory(git), "worktrees");
        if (!Directory.Exists(worktrees))
        {
            return null;
        }

        // Git names the worktree with every link in its path followed, and the folder asked
        // about is as it is reached.
        var links = FolderLinks.To(main);
        var wanted = Normalize(folder);
        foreach (var own in Directory.EnumerateDirectories(worktrees))
        {
            var named = Path.Combine(own, "gitdir");
            if (File.Exists(named) &&
                Path.GetDirectoryName(File.ReadAllText(named).Trim()) is { Length: > 0 } worktree &&
                links.Reached(Normalize(worktree)).Equals(wanted, StringComparison.OrdinalIgnoreCase))
            {
                return own;
            }
        }

        return null;
    }

    /// <summary>
    /// The repositories of a worktree's submodules, each with the submodule's name.
    /// <paramref name="Error"/> says why they may not be all of them, where they couldn't be
    /// listed.
    /// </summary>
    internal sealed record Submodules(IReadOnlyList<(string Name, string Repository)> Repositories, string? Error = null);

    /// <summary>
    /// The repositories of the submodules of the worktree at <paramref name="folder"/> that are
    /// deleted with it, theirs in turn among them: those git keeps in the worktree's own git
    /// folder, checked out or not, as one deinitialized still is, and those kept in the
    /// submodule's own folder, as one cloned there by hand is. Where the worktree's folder has
    /// gone, those git keeps for it still, found from <paramref name="main"/>, the main
    /// worktree, and none without it.
    /// </summary>
    internal static Submodules SubmoduleRepositories(string folder, Cancel cancel, string? main = null)
    {
        var found = new List<(string Name, string Repository)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? error = null;
        try
        {
            if (!Path.Exists(Path.Combine(folder, ".git")))
            {
                // Its folder gone, deleted by hand say, git still keeps its submodules'
                // repositories, and deletes them as it forgets the worktree.
                if (main != null &&
                    KeptFor(main, folder) is { } kept)
                {
                    AddKept(Path.Combine(kept, "modules"), "");
                }

                return new(found);
            }

            if (CodeCommands.GitDirectory(folder) is { } git)
            {
                AddKept(Path.Combine(git, "modules"), "");
            }

            AddCheckedOut(folder, "");
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = exception.Message;
        }

        return new(found, error);

        void Add(string name, string repository)
        {
            if (seen.Add(Normalize(repository)))
            {
                found.Add((name, repository));
            }
        }

        // Every repository under a modules folder: one for each submodule, in a folder named as
        // the submodule is, feature/lib say, with its own submodules' in a modules folder of its
        // own.
        void AddKept(string modules, string prefix)
        {
            if (!Directory.Exists(modules))
            {
                return;
            }

            foreach (var child in Directory.EnumerateDirectories(modules))
            {
                var name = prefix + Path.GetFileName(child);
                if (File.Exists(Path.Combine(child, "HEAD")))
                {
                    Add(name, child);
                    AddKept(Path.Combine(child, "modules"), $"{name}/");
                    continue;
                }

                AddKept(child, $"{name}/");
            }
        }

        // The submodules checked out in a worktree, by the commits its index has in place of
        // files, as git itself counts them, so one .gitmodules doesn't name is found too.
        void AddCheckedOut(string worktree, string prefix)
        {
            var staged = CodeCommands.GitOutput(worktree, cancel, ["ls-files", "--stage", "-z"]);
            if (!staged.Succeeded)
            {
                error ??= staged.Error;
                return;
            }

            foreach (var entry in staged.Output.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            {
                var tab = entry.IndexOf('\t');
                if (tab < 0 ||
                    !entry.StartsWith("160000 ", StringComparison.Ordinal))
                {
                    continue;
                }

                var path = entry[(tab + 1)..];
                var submodule = Path.Combine(worktree, path);
                if (!Path.Exists(Path.Combine(submodule, ".git")) ||
                    CodeCommands.GitDirectory(submodule) is not { } repository)
                {
                    continue;
                }

                // One kept in the worktree's git folder is found there, and one kept anywhere
                // else stays when the worktree goes.
                if (Locations.IsWithin(Normalize(repository), Normalize(folder)))
                {
                    Add(prefix + path, repository);
                }

                AddCheckedOut(submodule, $"{prefix}{path}/");
            }
        }
    }

    /// <summary>
    /// Where a new worktree for <paramref name="branch"/>, a local branch's name, goes unless
    /// told otherwise: beside the main worktree, <paramref name="main"/>, named for it and the
    /// branch, as <see cref="GitBranches.WorktreeFolder"/> names one, Lode-feature say.
    /// </summary>
    internal static string FolderFor(string main, string branch)
    {
        var name = $"{Path.GetFileName(main)}-{branch.Replace('/', '-')}";
        return Path.Combine(Path.GetDirectoryName(main) ?? main, name);
    }

    /// <summary>
    /// The worktree at <paramref name="repo"/>, with what <paramref name="state"/> says it has
    /// checked out, from the files git keeps, without running git: for the status bar's
    /// right-click menu, which opens at once. Locked where its git folder has git's lock in it.
    /// </summary>
    internal static Worktree Of(string repo, GitState? state)
    {
        var main = !IsAdded(repo);
        var locked = false;
        if (!main)
        {
            try
            {
                locked = CodeCommands.GitDirectory(repo) is { } git &&
                         File.Exists(Path.Combine(git, "locked"));
            }
            catch (Exception exception)
                when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
            }
        }

        return new(Normalize(repo), state?.Commit, state?.Branch, main, locked);
    }

    /// <summary>
    /// Whether <paramref name="repo"/> is a worktree added to a repository, rather than its main
    /// one, without running git. Not a submodule, nor a folder that isn't a repository.
    /// </summary>
    internal static bool IsAdded(string repo) =>
        !SameFolder(MainFolder(repo), repo);

    /// <summary>
    /// The main worktree of the repository at <paramref name="repo"/>, without running git: the
    /// folder its shared .git is in. <paramref name="repo"/> itself where that is it, where the
    /// shared git folder isn't a .git, a bare repository's say, or where it can't be read.
    /// </summary>
    internal static string MainFolder(string repo)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return repo;
            }

            var common = Path.TrimEndingDirectorySeparator(CodeCommands.CommonDirectory(git));
            if (!Path.GetFileName(common).Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                Path.GetDirectoryName(common) is not { } main)
            {
                return repo;
            }

            return main;
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return repo;
        }
    }
}
