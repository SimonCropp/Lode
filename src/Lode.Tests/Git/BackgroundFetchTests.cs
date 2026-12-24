/// <summary>
/// The background fetch of the repositories open in tabs: on its interval, as its clock says,
/// once at a time for each repository, not while the Actions panel runs anything on one, nor
/// when it is off, and never asking anything. From scratch repositories, fetched for real, or
/// with the fetch stood in for, to see when it runs.
/// </summary>
public class BackgroundFetchTests
{
    static BackgroundFetch Fetcher(Settings settings, IReadOnlyList<string> open, TimeProvider time, Func<string, Cancel, CodeCommands.RepoResult> fetch, Func<IReadOnlyList<string>>? busy = null, List<IReadOnlyList<string>>? fetched = null) =>
        new(settings, () => open, time, busy ?? (() => []), _ => fetched?.Add(_), fetch);

    static Settings InCode(CodeCommandsTests.Scratch code) =>
        new()
        {
            CodeDirectory = code.Root
        };

    // A fetch stood in for, counting the repositories it is asked to fetch.
    sealed class Counting
    {
        public ConcurrentQueue<string> Fetched { get; } = new();

        public CodeCommands.RepoResult Fetch(string repo, Cancel cancel)
        {
            Fetched.Enqueue(repo);
            return new(repo, true, "");
        }
    }

    // Each repository open is fetched once it is due: at once, never fetched before, then once
    // the interval has gone by since, and not before. What origin has comes in, as the status
    // bar's behind counts it, and those fetched are given, to be read again.
    [Test]
    public async Task FetchesTheRepositoriesOpenOnItsInterval()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        var clock = new Clock(DateTimeOffset.UtcNow);
        var settings = InCode(code);
        settings.FetchMinutes = 30;
        var fetched = new List<IReadOnlyList<string>>();
        using var fetcher = Fetcher(settings, [repo], clock, CodeCommands.FetchQuietly, fetched: fetched);

        var first = Commit(elsewhere, "first");
        await fetcher.Tick();
        var atOnce = OriginMain(repo);
        var second = Commit(elsewhere, "second");
        clock.Now += TimeSpan.FromMinutes(29);
        await fetcher.Tick();
        var notYet = OriginMain(repo);
        clock.Now += TimeSpan.FromMinutes(2);
        await fetcher.Tick();
        var due = OriginMain(repo);

        await Assert.That(atOnce).IsEqualTo(first);
        await Assert.That(notYet).IsEqualTo(first);
        await Assert.That(due).IsEqualTo(second);
        await Assert.That(fetched.Select(_ => string.Join(", ", _))).IsEquivalentTo([repo, repo]);
    }

    // A fetch made anywhere else, in a terminal say, counts, as FETCH_HEAD says when it was, so
    // the repository waits the interval from then.
    [Test]
    public async Task AFetchFromElsewhereCounts()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "fetch");
        var clock = new Clock(DateTimeOffset.UtcNow);
        var counting = new Counting();
        using var fetcher = Fetcher(InCode(code), [repo], clock, counting.Fetch);

        await fetcher.Tick();
        var fetchedElsewhere = counting.Fetched.Count;
        clock.Now += TimeSpan.FromMinutes(61);
        await fetcher.Tick();

        await Assert.That(fetchedElsewhere).IsEqualTo(0);
        await Assert.That(counting.Fetched).IsEquivalentTo([repo]);
    }

    // One that fails, offline say, is tried again only once the interval has gone by, not at
    // every tick.
    [Test]
    public async Task AFailedFetchWaitsTheInterval()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var clock = new Clock(DateTimeOffset.UtcNow);
        var tries = 0;
        using var fetcher = Fetcher(
            InCode(code),
            [repo],
            clock,
            (_, _) =>
            {
                Interlocked.Increment(ref tries);
                return new(repo, false, "fatal: unable to access");
            });

        await fetcher.Tick();
        clock.Now += TimeSpan.FromMinutes(1);
        await fetcher.Tick();
        var beforeDue = tries;
        clock.Now += TimeSpan.FromMinutes(60);
        await fetcher.Tick();

        await Assert.That(beforeDue).IsEqualTo(1);
        await Assert.That(tries).IsEqualTo(2);
    }

    // Off, as Options sets it, nothing is fetched, however long it has been.
    [Test]
    public async Task NothingWhenOff()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var clock = new Clock(DateTimeOffset.UtcNow);
        var counting = new Counting();
        var settings = InCode(code);
        settings.FetchInBackground = false;
        using var fetcher = Fetcher(settings, [repo], clock, counting.Fetch);

        await fetcher.Tick();
        clock.Now += TimeSpan.FromDays(3);
        await fetcher.Tick();

        await Assert.That(counting.Fetched).IsEmpty();
    }

    // Each folder open stands for the repository it is in, so two tabs in one, at its top and
    // in a folder inside it, are one fetch. Lode's git is all in the code folder: a repository
    // outside it isn't fetched, nor is any without a code folder.
    [Test]
    public async Task OnlyTheRepositoriesTheFoldersAreInInTheCodeFolder()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var inside = Path.Combine(repo, "src");
        Directory.CreateDirectory(inside);
        Directory.CreateDirectory(code.At("Code"));
        var clock = new Clock(DateTimeOffset.UtcNow);
        var counting = new Counting();
        var settings = new Settings
        {
            CodeDirectory = code.At("Code")
        };
        using var fetcher = Fetcher(settings, [inside, repo, code.At("Code")], clock, counting.Fetch);

        await fetcher.Tick();
        settings.CodeDirectory = null;
        await fetcher.Tick();
        var outside = counting.Fetched.ToList();
        settings.CodeDirectory = code.Root;
        await fetcher.Tick();

        await Assert.That(outside).IsEmpty();
        await Assert.That(counting.Fetched).IsEquivalentTo([repo]);
    }

    // On by default, hourly, as GitHub Desktop fetches; the minutes Options takes, between five
    // and a day, whatever the settings file says.
    [Test]
    public async Task OnHourlyByDefault()
    {
        var settings = new Settings();

        await Assert.That(settings.FetchInBackground).IsTrue();
        await Assert.That(BackgroundFetch.Interval(settings)).IsEqualTo(TimeSpan.FromHours(1));
        await Assert.That(BackgroundFetch.Interval(new() {FetchMinutes = 0})).IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(BackgroundFetch.Interval(new() {FetchMinutes = 100_000})).IsEqualTo(TimeSpan.FromDays(1));
    }

    // A repository is fetched once at a time: a tick while its fetch is still going leaves it,
    // and its worktree too, which shares its branches, as two tabs on it are one. Once that fetch
    // has ended, and it is due again, it is fetched again.
    [Test]
    public async Task NeverTwiceAtOnce()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var worktree = code.At("Repo-feature");
        CodeCommandsTests.Scratch.Git(repo, "worktree", "add", "-b", "feature", worktree);
        var clock = new Clock(DateTimeOffset.UtcNow);
        var started = new ConcurrentQueue<string>();
        var release = new TaskCompletionSource();
        using var fetcher = Fetcher(
            InCode(code),
            [repo, worktree, repo],
            clock,
            (fetching, cancel) =>
            {
                started.Enqueue(fetching);
                release.Task.Wait(cancel);
                return new(fetching, true, "");
            });

        var first = fetcher.Tick();
        await WaitFor(() => !started.IsEmpty);
        clock.Now += TimeSpan.FromHours(2);
        await fetcher.Tick().WaitAsync(TimeSpan.FromSeconds(30));
        var whileFetching = started.ToList();
        release.SetResult();
        await first;
        clock.Now += TimeSpan.FromHours(2);
        await fetcher.Tick();

        await Assert.That(whileFetching).IsEquivalentTo([repo]);
        await Assert.That(started).IsEquivalentTo([repo, repo]);
    }

    // A fetch that hangs, on a connection that stalled say, holds none of the others: each is
    // given to be read again as its own fetch ends, and the one that hangs is stopped once it
    // has gone on too long, then given too. Held till all had ended, none was read again, nor
    // fetched again, for as long as the one hung, which was for ever.
    [Test]
    public async Task AFetchThatHangsHoldsNoOther()
    {
        using var code = new CodeCommandsTests.Scratch();
        var quick = code.CreateRepo("Quick");
        var hung = code.CreateRepo("Hung");
        var stopped = new TaskCompletionSource();
        var fetched = new ConcurrentQueue<(string Repo, bool HungStopped)>();
        using var fetcher = new BackgroundFetch(
            InCode(code),
            () => [quick, hung],
            new Clock(DateTimeOffset.UtcNow),
            () => [],
            repos =>
            {
                foreach (var repo in repos)
                {
                    fetched.Enqueue((repo, stopped.Task.IsCompleted));
                }
            },
            (repo, cancel) =>
            {
                if (repo == hung)
                {
                    cancel.WaitHandle.WaitOne();
                    stopped.SetResult();
                    return new(repo, false, "Stopped");
                }

                return new(repo, true, "");
            },
            longest: TimeSpan.FromSeconds(2));

        await fetcher.Tick().WaitAsync(TimeSpan.FromSeconds(30));

        await Assert.That(fetched).IsEquivalentTo([(quick, false), (hung, true)], CollectionOrdering.Matching);
    }

    // A Pull begun after the tick asked what was running, with more due than are fetched at
    // once say, has the repository's turn, and its worktree's: the background fetch waits for
    // it to end, rather than fetch beside it, the two racing to write origin's branches and
    // FETCH_HEAD, and the pull failing. And a Pull begun as the background fetch is going
    // waits for that.
    [Test]
    public async Task TakesTurnsWithAPull()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var worktree = code.At("Repo-feature");
        CodeCommandsTests.Scratch.Git(repo, "worktree", "add", "-b", "feature", worktree);
        var started = new ConcurrentQueue<string>();
        var release = new TaskCompletionSource();
        using var fetcher = Fetcher(
            InCode(code),
            [repo],
            new Clock(DateTimeOffset.UtcNow),
            (fetching, cancel) =>
            {
                started.Enqueue(fetching);
                release.Task.Wait(cancel);
                return new(fetching, true, "");
            });

        Task tick;
        using (FetchTurn.Take(worktree, Cancel.None))
        {
            tick = fetcher.Tick();
            await Task.Delay(500);
            await Assert.That(started).IsEmpty();
        }

        await WaitFor(() => !started.IsEmpty);
        var pull = CodeCommands.Pull([worktree]);
        await Task.Delay(500);
        var pulledBeside = pull.IsCompleted;
        release.SetResult();
        await tick;
        await pull.WaitAsync(TimeSpan.FromSeconds(60));

        await Assert.That(pulledBeside).IsFalse();
    }

    // Every fetch of Lode's waits its turn, not Pull's and Fetch's alone: the one the status
    // bar's branches make as they open, Sync fork's and Update from default's. Each ran beside
    // a background fetch, or a Pull, still going, and one of the two failed to lock a ref.
    [Test]
    public async Task EveryFetchWaitsItsTurn()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        Task<CodeCommands.RepoResult> branches;
        Task<List<CodeCommands.RepoResult>> sync;
        bool besideBranches;
        bool besideSync;
        using (FetchTurn.Take(repo, Cancel.None))
        {
            branches = Task.Run(() => CodeCommands.FetchRemoteQuietly(repo, "origin", Cancel.None));
            sync = CodeCommands.SyncFork([repo]);
            await Task.Delay(1500);
            besideBranches = branches.IsCompleted;
            besideSync = sync.IsCompleted;
        }

        await branches.WaitAsync(TimeSpan.FromSeconds(60));
        await sync.WaitAsync(TimeSpan.FromSeconds(60));

        await Assert.That(besideBranches).IsFalse();
        await Assert.That(besideSync).IsFalse();
    }

    // A fetch the user asked for waits its turn only so long, then goes ahead without it: a
    // background fetch stalled, on a connection that dropped say, has no end, and every Pull
    // after it waited for as long as it hung, with nothing said. What gave up holds nothing,
    // and letting go of it leaves the turn with what has it.
    [Test]
    public async Task AFetchWaitsItsTurnOnlySoLong()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        using var stalled = FetchTurn.Take(repo, Cancel.None);
        var waited = Stopwatch.StartNew();

        using (var gaveUp = FetchTurn.Take(repo, Cancel.None, TimeSpan.FromMilliseconds(200)))
        {
            await Assert.That(gaveUp.Has).IsFalse();
        }

        using var still = FetchTurn.Take(repo, Cancel.None, TimeSpan.Zero);
        await Assert.That(still.Has).IsFalse();
        await Assert.That(waited.Elapsed).IsLessThan(TimeSpan.FromSeconds(10));
        await Assert.That(FetchTurn.Patience).IsEqualTo(TimeSpan.FromSeconds(30));
    }

    // A fetch that has the repository's turn and never lets go of it, the one the status bar's
    // branches make as they open, stalled, say, holds the background fetch only so long: how
    // long a background fetch goes on counts from before it waits its turn. It isn't fetched
    // beside whatever has the turn, and once it is due again, and the turn free, it is fetched.
    // The wait had no end, and what stops a background fetch began only after it, so the
    // repository was never fetched in the background again.
    [Test]
    public async Task WaitsItsTurnOnlySoLong()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var clock = new Clock(DateTimeOffset.UtcNow);
        var counting = new Counting();
        var ended = new ConcurrentQueue<string>();
        using var fetcher = new BackgroundFetch(
            InCode(code),
            () => [repo],
            clock,
            () => [],
            _ =>
            {
                foreach (var fetched in _)
                {
                    ended.Enqueue(fetched);
                }
            },
            counting.Fetch,
            longest: TimeSpan.FromSeconds(1));

        List<string> whileHeld;
        using (FetchTurn.Take(repo, Cancel.None))
        {
            await fetcher.Tick().WaitAsync(TimeSpan.FromSeconds(20));
            whileHeld = counting.Fetched.ToList();
        }

        var gaveUp = ended.ToList();
        clock.Now += TimeSpan.FromHours(2);
        await fetcher.Tick().WaitAsync(TimeSpan.FromSeconds(20));

        await Assert.That(whileHeld).IsEmpty();
        await Assert.That(gaveUp).IsEquivalentTo([repo]);
        await Assert.That(counting.Fetched).IsEquivalentTo([repo]);
    }

    // Not while the Actions panel runs anything on it, one of Lode's git actions say: on a
    // worktree of it, which shares its branches, or a folder inside it, or one holding it. Once
    // those have ended, it is. The Actions panel is every window's, so this takes turns with the
    // window tests.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task NotWhileAGitActionRunsOnIt()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var worktree = code.At("Repo-feature");
        CodeCommandsTests.Scratch.Git(repo, "worktree", "add", "-b", "feature", worktree);
        var inside = code.CreateRepo("Inside");
        code.CreateRepo("Held");
        var held = code.Clone("Held", Path.Combine("Group", "Held"));
        var clock = new Clock(DateTimeOffset.UtcNow);
        var counting = new Counting();
        using var fetcher = Fetcher(InCode(code), [repo, inside, held], clock, counting.Fetch, BackgroundFetch.RunningFolders);
        var release = new TaskCompletionSource<ActionLog.Outcome>();
        List<ActionLog.Entry> ended;
        try
        {
            var running = new[]
            {
                ActionLog.Run("Git pull", worktree, () => release.Task),
                ActionLog.Run("Git push", Path.Combine(inside, "src"), () => release.Task),
                ActionLog.Run("Git fetch", code.At("Group"), () => release.Task)
            };
            await fetcher.Tick();
            var whileRunning = counting.Fetched.ToList();
            release.SetResult(new(true, "Done", ""));
            ended = [.. await Task.WhenAll(running)];
            await fetcher.Tick();

            await Assert.That(whileRunning).IsEmpty();
        }
        finally
        {
            ActionLog.Reset();
        }

        await Assert.That(ended.Select(_ => _.State)).IsEquivalentTo([ActionLog.State.Succeeded, ActionLog.State.Succeeded, ActionLog.State.Succeeded]);
        await Assert.That(counting.Fetched).IsEquivalentTo([repo, inside, held]);
    }

    // Nobody asked for it, so it never asks anything: git fails where it would have to ask for a
    // password, rather than showing a prompt, and doesn't run the program core.askPass names, or
    // GIT_ASKPASS, the user's or an editor's terminal's, which would; and the credential helper,
    // Git Credential Manager say, is told not to ask either, by its own setting and switch. It
    // fails at once, as nothing waits on an answer. Given a program to ask, git would: the
    // origin really does want a password. Git from 2.47 reads credential.interactive too, and
    // so fails before it would prompt, as it can't get a password; an older git reaches the
    // prompt, and fails there as terminal prompts are disabled.
    [Test]
    public async Task NeverAsks()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        using var site = new SignInWanted();
        var asked = code.At("asked.log");
        var helped = code.At("helped.log");
        var askPass = code.At("askpass.sh");
        await File.WriteAllTextAsync(askPass, $"#!/bin/sh\necho \"$1\" >> '{Slashed(asked)}'\necho someone\n");
        CodeCommandsTests.Scratch.Git(repo, "remote", "set-url", "origin", site.Url);
        CodeCommandsTests.Scratch.Git(repo, "config", "http.proxy", "");
        CodeCommandsTests.Scratch.Git(repo, "config", "core.askPass", Slashed(askPass));
        // In place of every helper the user's config has, one that says how it was asked, and
        // has nothing to give.
        CodeCommandsTests.Scratch.Git(repo, "config", "--add", "credential.helper", "");
        CodeCommandsTests.Scratch.Git(repo, "config", "--add", "credential.helper", $"!f() {{ echo \"$1 $GCM_INTERACTIVE $(git config --get credential.interactive)\" >> '{Slashed(helped)}'; }}; f");
        var started = Stopwatch.StartNew();

        var quiet = await Task.Run(() => CodeCommands.FetchQuietly(repo, Cancel.None)).WaitAsync(TimeSpan.FromSeconds(60));
        var took = started.Elapsed;
        var askedQuietly = File.Exists(asked);
        var helperAsked = await File.ReadAllLinesAsync(helped);
        var allowed = CodeCommands.Git(repo, Cancel.None, network: true, null, ["fetch"], new Dictionary<string, string> {["GIT_ASKPASS"] = Slashed(askPass)});

        await Assert.That(quiet.Succeeded).IsFalse();
        await Assert.That(quiet.Output).Contains("unable to get password from user").Or.Contains("terminal prompts disabled");
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(30));
        await Assert.That(askedQuietly).IsFalse();
        await Assert.That(helperAsked[0]).IsEqualTo("get never false");
        await Assert.That(allowed.Succeeded).IsFalse();
        await Assert.That(File.Exists(asked)).IsTrue();
    }

    static string Slashed(string path) =>
        path.Replace('\\', '/');

    /// <summary>
    /// Stands in for a site that wants signing in: every request is answered 401, asking for a
    /// password, on the loopback address, so nothing leaves the machine.
    /// </summary>
    sealed class SignInWanted : IDisposable
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        CancelSource stopping = new();

        public SignInWanted()
        {
            listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/octo/repo.git";
            _ = Answer();
        }

        public string Url { get; }

        async Task Answer()
        {
            while (!stopping.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await listener.AcceptTcpClientAsync(stopping.Token);
                }
                catch (Exception exception)
                    when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                    return;
                }

                _ = Task.Run(() => Refuse(client));
            }
        }

        // Once the request's head has come, to its blank line.
        static async Task Refuse(TcpClient client)
        {
            using (client)
            {
                try
                {
                    var stream = client.GetStream();
                    var head = new StringBuilder();
                    var buffer = new byte[4096];
                    while (!head.ToString().Contains("\r\n\r\n", StringComparison.Ordinal))
                    {
                        var read = await stream.ReadAsync(buffer);
                        if (read == 0)
                        {
                            return;
                        }

                        head.Append(Encoding.ASCII.GetString(buffer, 0, read));
                    }

                    await stream.WriteAsync("HTTP/1.1 401 Unauthorized\r\nWWW-Authenticate: Basic realm=\"Lode tests\"\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                }
                catch (IOException)
                {
                    // Git gave up on it first.
                }
            }
        }

        public void Dispose()
        {
            stopping.Cancel();
            listener.Stop();
            stopping.Dispose();
        }
    }

    static string Commit(string repo, string file)
    {
        File.WriteAllText(Path.Combine(repo, $"{file}.txt"), file);
        CodeCommandsTests.Scratch.Git(repo, "add", ".");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-m", file);
        CodeCommandsTests.Scratch.Git(repo, "push", "origin", "main");
        return CodeCommandsTests.Scratch.Git(repo, "rev-parse", "HEAD");
    }

    static string OriginMain(string repo) =>
        CodeCommandsTests.Scratch.Git(repo, "rev-parse", "origin/main");

    static async Task WaitFor(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();
        while (!condition())
        {
            if (waited.Elapsed > TimeSpan.FromSeconds(30))
            {
                throw new TimeoutException();
            }

            await Task.Delay(10);
        }
    }
}
