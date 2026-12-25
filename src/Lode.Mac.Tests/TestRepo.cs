/// <summary>
/// A repository made for a test in its window's folder, with one commit on main, pushed to its
/// origin, a bare repository beside it, and shown in a tab of the window. The git is the one
/// installed, which the window's commands run too, and what the window says of the repository is
/// read from it, not what a test says git would say.
/// </summary>
sealed class TestRepo
{
    string root;
    int clones;

    /// <summary>
    /// The repository's own folder.
    /// </summary>
    public string Folder { get; }

    /// <summary>
    /// The bare repository that is its origin.
    /// </summary>
    public string Origin { get; }

    /// <summary>
    /// The bare repository origin is a fork of, once <see cref="MakeFork"/> has made it one.
    /// </summary>
    public string Upstream { get; }

    /// <summary>
    /// When the commits and stashes made from here on are dated, as git reads a date, in the
    /// machine's own time, for a test that shows when one was made. Now where it is not given.
    /// </summary>
    public string? Date { get; set; }

    TestRepo(string root, string folder, string origin, string upstream)
    {
        this.root = root;
        Folder = folder;
        Origin = origin;
        Upstream = upstream;
    }

    /// <summary>
    /// The repository in the window's folder. With a <paramref name="date"/>, its first commit
    /// is made then too, as are those after it, which gives every commit the sha it has on any
    /// run on the machine.
    /// </summary>
    public static async Task<TestRepo> In(TestWindow window, string? date = null)
    {
        var root = window.Root;
        var repo = new TestRepo(root, Path.Combine(root, "work"), Path.Combine(root, "origin.git"), Path.Combine(root, "upstream.git"))
        {
            Date = date
        };
        await repo.Make(window);
        window.Browser.Open([repo.Folder]);
        return repo;
    }

    /// <summary>
    /// A repository in a folder of them, the code folder say, with its origin outside that
    /// folder, where it is not taken for one of them. Shown in no tab: the test opens the
    /// folder holding it.
    /// </summary>
    public static async Task<TestRepo> Under(TestWindow window, string holder, string name)
    {
        var root = window.Root;
        var origins = Path.Combine(root, "origins");
        var repo = new TestRepo(root, Path.Combine(root, holder, name), Path.Combine(origins, $"{name}.git"), Path.Combine(origins, $"{name} upstream.git"));
        await repo.Make(window);
        return repo;
    }

    // What the window says of it is read from it, and the commands run on it are in the log
    // the process shares, which the window reads in place of the test's own.
    async Task Make(TestWindow window)
    {
        window.Reader = InProcessState.FromFaster;
        window.ReadTheLog();
        Directory.CreateDirectory(Origin);
        await Run(Origin, "init", "--quiet", "--bare", "--initial-branch=main");
        Directory.CreateDirectory(Folder);
        await Run(Folder, "init", "--quiet", "--initial-branch=main");
        await Identify(Folder);
        await Commit("readme.md", "As committed", "Initial");
        await Git("remote", "add", "origin", Origin);
        await Git("push", "--quiet", "--set-upstream", "origin", "main");
        // As clone records it, which is where the default branch is read from.
        await Git("remote", "set-head", "origin", "main");
    }

    // Who commits, which a runner has nobody set for, and nothing signed, whatever the machine's
    // own config has, nor a line ending changed on the way in or out. And a pull merges, which
    // Git for Windows sets for the whole machine and macOS's git leaves unsaid: there, a pull of
    // a branch that has diverged is refused until it is said.
    static async Task Identify(string repo)
    {
        await Run(repo, "config", "user.name", "Lode Tests");
        await Run(repo, "config", "user.email", "tests@lode.invalid");
        await Run(repo, "config", "commit.gpgsign", "false");
        await Run(repo, "config", "tag.gpgsign", "false");
        await Run(repo, "config", "core.autocrlf", "false");
        await Run(repo, "config", "pull.rebase", "false");
    }

    /// <summary>
    /// Runs git in the repository, giving what it wrote.
    /// </summary>
    public Task<string> Git(params string[] arguments) =>
        Run(Folder, Date, arguments);

    /// <summary>
    /// Runs git in origin, to read what was pushed to it.
    /// </summary>
    public Task<string> AtOrigin(params string[] arguments) =>
        Run(Origin, arguments);

    public Task Write(string relative, string text)
    {
        var path = Path.Combine(Folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return File.WriteAllTextAsync(path, text);
    }

    /// <summary>
    /// Gives the files checked out the date every other file of a test has, for a drawing of
    /// the folder that is the same on every run, with git told, so none reads as changed.
    /// </summary>
    public Task<string> Dated()
    {
        var when = new DateTime(2025, 3, 14, 9, 26, 0);
        foreach (var file in Directory.EnumerateFiles(Folder))
        {
            File.SetLastWriteTime(file, when);
        }

        // The folders shown too, but for .git, which git writes to as it is asked anything.
        foreach (var folder in Directory.EnumerateDirectories(Folder).Where(_ => Path.GetFileName(_) != ".git"))
        {
            Directory.SetLastWriteTime(folder, when);
        }

        return Git("status");
    }

    public Task<string> Read(string relative) =>
        File.ReadAllTextAsync(Path.Combine(Folder, relative));

    public bool Has(string relative) =>
        File.Exists(Path.Combine(Folder, relative));

    public async Task Commit(string relative, string text, string message)
    {
        await Write(relative, text);
        await Git("add", "--", relative);
        await Git("commit", "--quiet", "-m", message);
    }

    /// <summary>
    /// Commits a file on origin's main, from another clone of it, as someone else's push would.
    /// </summary>
    public Task CommitAtOrigin(string file, string message) =>
        CommitAt(Origin, file, message);

    /// <summary>
    /// Commits a file on upstream's main, which a fork's Sync fork is to bring in.
    /// </summary>
    public Task CommitAtUpstream(string file, string message) =>
        CommitAt(Upstream, file, message);

    async Task CommitAt(string bare, string file, string message)
    {
        var clone = Path.Combine(root, "clones", $"{Path.GetFileName(Folder)} {++clones}");
        Directory.CreateDirectory(Path.GetDirectoryName(clone)!);
        await Run(root, "clone", "--quiet", bare, clone);
        await Identify(clone);
        await File.WriteAllTextAsync(Path.Combine(clone, file), message);
        await Run(clone, "add", "--", file);
        await Run(clone, "commit", "--quiet", "-m", message);
        await Run(clone, "push", "--quiet", "origin", "main");
    }

    /// <summary>
    /// Makes the repository a fork: gives it an upstream remote, a bare repository with what
    /// origin has, as the one a fork was made from has what the fork started with.
    /// </summary>
    public async Task MakeFork()
    {
        await Run(root, "clone", "--quiet", "--bare", Origin, Upstream);
        await Git("remote", "add", "upstream", Upstream);
        await Git("fetch", "--quiet", "upstream");
        await Git("remote", "set-head", "upstream", "main");
    }

    /// <summary>
    /// Has origin's address be one on GitHub, which is what says where its pull requests are
    /// made, with git told to go to the bare repository for that address all the same, so
    /// nothing leaves the machine.
    /// </summary>
    public async Task OnGitHub()
    {
        const string address = "https://github.com/lode-tests/work.git";
        var local = Origin.Replace('\\', '/');
        await Git("config", $"url.{local}.insteadOf", address);
        await Git("remote", "set-url", "origin", address);
        // Looked at before anything is pushed: an address git took as written would be GitHub's.
        var pushedTo = await Git("remote", "get-url", "--push", "origin");
        if (pushedTo != local)
        {
            throw new InvalidOperationException($"Origin would be pushed to at {pushedTo}, not {local}.");
        }
    }

    static Task<string> Run(string folder, params string[] arguments) =>
        Run(folder, null, arguments);

    static async Task<string> Run(string folder, string? date, string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = folder,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        if (date != null)
        {
            startInfo.Environment["GIT_AUTHOR_DATE"] = date;
            startInfo.Environment["GIT_COMMITTER_DATE"] = date;
        }

        using var process = Process.Start(startInfo)!;
        // Both read as they come, so git never waits on a pipe that is full.
        var errors = process.StandardError.ReadToEndAsync();
        var output = await process.StandardOutput.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {await errors}");
        }

        return output.TrimEnd().Replace("\r\n", "\n");
    }
}
