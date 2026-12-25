// The git commands of the Git menu and the toolbar, run by the git the user has installed, as
// the Windows head runs them: each for the repository the folder shown is in, or, in a folder
// of the code folder that is in none, for every repository in it.

sealed partial class Browser
{
    // How the last git command started here ended, which the status line says until the next.
    string lastOutcome = "";

    /// <summary>
    /// The git command started last, done once the window has been told how it ended, which is
    /// what a test waits on.
    /// </summary>
    internal Task GitDone { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// What a command is run on: the repository the folder shown is in, or the repositories in
    /// a folder of the code folder. <paramref name="Folder"/> is what the Actions panel says it
    /// is run on: the repository, or the folder holding several.
    /// </summary>
    sealed record Target(IReadOnlyList<string> Repos, string Folder)
    {
        public bool Several => Repos.Count > 1;

        /// <summary>
        /// As a question says it: “work”, or how many there are in the folder holding them.
        /// </summary>
        public string Described
        {
            get
            {
                if (Several)
                {
                    return $"the {Repos.Count} repositories in “{BrowserTab.NameOf(Folder)}”";
                }

                return $"“{BrowserTab.NameOf(Repos[0])}”";
            }
        }

        /// <summary>
        /// The repositories by name, the first few of many.
        /// </summary>
        public string Names
        {
            get
            {
                const int named = 8;
                var names = string.Join(", ", Repos.Take(named).Select(BrowserTab.NameOf));
                if (Repos.Count > named)
                {
                    return $"{names}, and {Repos.Count - named} more";
                }

                return names;
            }
        }
    }

    void Fetch() =>
        For("Fetch", _ => Git("Fetch", _, (progress, cancel) => CodeCommands.Fetch(_.Repos, progress, cancel)));

    void Pull() =>
        For("Pull", _ => Git("Pull", _, (progress, cancel) => CodeCommands.Pull(_.Repos, progress, cancel)));

    /// <summary>
    /// Push commits what is uncommitted first, asking for the message, which doubles as the
    /// question, then pushes, publishing a branch that tracks none, as the Windows head's does.
    /// With nothing to commit it only pushes, asking first where it is several repositories it
    /// would push. What there is to commit is looked for off the main thread, as git status in a
    /// big repository takes a moment, and in a folder of them a moment each.
    /// </summary>
    void Push() =>
        For(
            "Push",
            _ => Read(
                () => CodeCommands.FindToCommit(_.Repos),
                found => Push(_, found)));

    void Push(Target target, CodeCommands.ToCommit found)
    {
        var (changed, untracked) = found;
        string? message = null;
        if (changed)
        {
            var answer = head.Prompt(
                "Commit and Push",
                PushQuestion(target, untracked),
                CodeCommands.DefaultCommitMessage,
                "Commit and Push");
            message = answer?.Trim();
            if (message is not {Length: > 0})
            {
                return;
            }
        }
        else if (target.Several &&
                 head.Ask(
                     $"Push {target.Described} to origin?",
                     $"Nothing is uncommitted, so only what is committed goes: {target.Names}.",
                     ["Push", "Cancel"],
                     false) != 0)
        {
            return;
        }

        Git("Push", target, (progress, cancel) => CodeCommands.Push(target.Repos, message, progress, cancel));
    }

    // What Push says it will commit: how many new files go in, as git doesn't track them yet and
    // a stray one would go in too, and the repositories of their own inside, which it leaves out.
    static string PushQuestion(Target target, CodeCommands.Untracked untracked)
    {
        var pushes = "pushes to origin";
        if (target.Several)
        {
            pushes = "pushes each to origin";
        }

        var question = $"Commits all changes in {target.Described} and {pushes}.";
        if (untracked.NewFiles > 0)
        {
            question = $"Commits all changes in {target.Described}, including {GitState.CountOf(untracked.NewFiles, "new file")}, and {pushes}.";
        }

        if (untracked.Repos.Count == 0)
        {
            return question;
        }

        // Each from the repository it is in, or, of several, from the folder holding them, so
        // it says which repository it is in.
        var inside = string.Join(", ", untracked.Repos.Select(_ => Path.GetRelativePath(target.Folder, _)));
        return $"{question}\n\nLeaves out what is a repository of its own inside, which git would commit only as a link to its commit: {inside}.";
    }

    /// <summary>
    /// Discard puts back every uncommitted change and deletes what git doesn't track, having
    /// asked, the files as they are going to the Trash first. In a folder below the top of the
    /// repository, only what is in that folder; in a folder of repositories, the whole of each.
    /// </summary>
    void Discard()
    {
        var folder = Tab.Folder;
        For("Discard", Start);

        void Start(Target target)
        {
            if (target.Several)
            {
                DiscardEach(target);
                return;
            }

            // Read now: what the Git column says is as of when the folder was last read.
            var repo = target.Repos[0];
            Read(
                () => reader(repo, Cancel.None),
                _ => Discard(target, folder, _));
        }
    }

    void Discard(Target target, string folder, GitState? state)
    {
        var repo = target.Repos[0];
        var name = BrowserTab.NameOf(repo);
        if (state is {Changes: 0})
        {
            Tell("Nothing to discard", $"“{name}” has no uncommitted changes.");
            return;
        }

        List<string> folders = [];
        var where = $"“{name}”";
        if (Locations.IsWithin(folder, repo) &&
            !Locations.Same(folder, repo))
        {
            folders = [folder];
            where = $"“{Path.GetRelativePath(repo, folder)}” in “{name}”";
        }

        if (!MayDiscard(where, "Files git doesn’t track are deleted too. The files as they are now go to the Trash first."))
        {
            return;
        }

        var discarding = new CodeCommands.Discarding(repo, folders);
        Git("Discard", target, (progress, cancel) => CodeCommands.Discard([discarding], ToTrash, progress, cancel));
    }

    void DiscardEach(Target target)
    {
        if (!MayDiscard(target.Described, $"In {target.Names}. Files git doesn’t track are deleted too. The files as they are now go to the Trash first."))
        {
            return;
        }

        var discarding = target.Repos
            .Select(_ => new CodeCommands.Discarding(_, []))
            .ToList();
        Git("Discard", target, (progress, cancel) => CodeCommands.Discard(discarding, ToTrash, progress, cancel));
    }

    // Cancel first, so it is what Return picks: nothing is discarded by a key pressed in passing.
    bool MayDiscard(string where, string message) =>
        head.Ask(
            $"Discard every uncommitted change in {where}?",
            message,
            ["Cancel", "Discard"],
            true) == 1;

    // On the main thread, which is where AppKit is asked for anything. The first that won't go
    // ends it, as nothing is discarded unless all went.
    Task<bool> ToTrash(IReadOnlyList<string> paths)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.OnMain(() =>
        {
            try
            {
                done.SetResult(paths.All(_ => head.Trash(_) != null));
            }
            catch (Exception exception)
            {
                done.SetException(exception);
            }
        });
        return done.Task;
    }

    /// <summary>
    /// Sync fork is for a fork, a repository with an upstream remote: in a folder of
    /// repositories, for the forks among them, which are looked for with the rest of the work.
    /// </summary>
    void SyncFork() =>
        For("Sync fork", SyncFork);

    void SyncFork(Target target)
    {
        if (target.Several)
        {
            Git(
                "Sync fork",
                target,
                async (progress, cancel) =>
                {
                    var forks = await Task.Run(
                        () => target.Repos
                            .Where(CodeCommands.IsFork)
                            .ToList(),
                        cancel);
                    return await CodeCommands.SyncFork(forks, progress, cancel);
                },
                none: "No forks: no repository has an upstream remote");
            return;
        }

        var repo = target.Repos[0];
        if (!CodeCommands.IsFork(repo))
        {
            Tell(
                $"“{BrowserTab.NameOf(repo)}” isn’t a fork",
                "Sync fork is for a repository with an upstream remote, the repository it was made from.");
            return;
        }

        Git("Sync fork", target, (progress, cancel) => CodeCommands.SyncFork(target.Repos, progress, cancel));
    }

    void SwitchToDefault() =>
        For("Switch to default branch", SwitchToDefault);

    void SwitchToDefault(Target target)
    {
        if (!target.Several &&
            CodeCommands.OnDefaultBranch(target.Repos[0]))
        {
            Tell("Already on the default branch", $"{target.Described} has it checked out.");
            return;
        }

        Git("Switch to default branch", target, (progress, cancel) => CodeCommands.SwitchToDefaultBranch(target.Repos, progress, cancel));
    }

    void UpdateFromDefault() =>
        For("Update from default branch", UpdateFromDefault);

    void UpdateFromDefault(Target target)
    {
        if (!target.Several &&
            CodeCommands.OnDefaultBranch(target.Repos[0]))
        {
            Tell("Already on the default branch", "Pull brings it up to date.");
            return;
        }

        Git("Update from default branch", target, (progress, cancel) => GitMerging.UpdateFromDefault(target.Repos, progress, cancel));
    }

    /// <summary>
    /// Tag asks for the tag's name, offering the one after the latest, then tags the commit
    /// checked out and pushes the tag, with the branch's commits origin hasn't got. For the one
    /// repository the folder is in: a folder of them has no one commit to tag.
    /// </summary>
    void Tag()
    {
        if (One("Tag") is { } repo)
        {
            Read(
                () => reader(repo, Cancel.None),
                _ => Tag(repo, _));
        }
    }

    void Tag(string repo, GitState? state)
    {
        var message = $"Tags the commit checked out in “{BrowserTab.NameOf(repo)}”, and pushes the tag to origin.";
        if (state is {Ahead: > 0})
        {
            message += " Commits not yet pushed go with it.";
        }

        if (state is {Changes: > 0})
        {
            message += " Uncommitted changes aren’t in the tag.";
        }

        var name = head.Prompt("Tag", message, RepoVersion.NextTag(state?.Tag) ?? "", "Tag and Push")?.Trim();
        if (name is not {Length: > 0})
        {
            return;
        }

        Git("Tag", new([repo], repo), (progress, cancel) => CodeCommands.Tag([repo], name, progress, cancel));
    }

    /// <summary>
    /// Create pull request opens the page on the site origin is on that creates one from the
    /// branch, offers to push a branch origin hasn't got first, or says why there is none to
    /// create, as <see cref="PullRequest"/> has it for the Windows head too.
    /// </summary>
    void CreatePullRequest()
    {
        if (One("Create pull request") is { } repo)
        {
            // The site from the repository's config, which is quick to read: git is asked only for the state.
            Read(
                () => reader(repo, Cancel.None),
                _ => CreatePullRequest(repo, _, RemoteSite.OfRepo(repo)));
        }
    }

    void CreatePullRequest(string repo, GitState? state, RemoteSite? site)
    {
        var name = site?.PullRequestName ?? "pull request";
        if (state == null)
        {
            Tell($"Create {name}", "Git couldn’t read the repository.");
            return;
        }

        switch (PullRequest.For(state, site))
        {
            case PullRequest.Open open:
                head.Open(open.Url);
                return;
            case PullRequest.PushFirst push when site != null:
                var text = $"A {name} is made from a branch origin has. Push it, as origin/{push.Branch}, then create the {name}?";
                if (state.Changes > 0)
                {
                    text += " Uncommitted changes aren’t pushed.";
                }

                if (head.Ask($"{push.Branch} isn’t on origin yet", text, ["Push, Then Create", "Cancel"], false) == 0)
                {
                    Git(
                        "Push",
                        new([repo], repo),
                        (progress, cancel) => CodeCommands.Push([repo], null, progress, cancel),
                        () => head.Open(site.PullRequestUrl(push.Branch)));
                }

                return;
            case PullRequest.Cannot cannot:
                Tell($"Create {name}", cannot.Why);
                return;
        }
    }

    /// <summary>
    /// Runs a command on what the folder shown has for it: the repository it is in, or, where
    /// it is in none and is the code folder, or in it, every repository up to two levels below
    /// it, as the Windows head finds them. Those are looked for off the main thread, as it
    /// reads folders. Nothing is run, having said why, where there is no repository, or a
    /// command is under way in one already.
    /// </summary>
    void For(string title, Action<Target> run)
    {
        var tab = Tab;
        if (tab.Git.Repo is { } repo)
        {
            Start(new([repo], repo));
            return;
        }

        var folder = tab.Folder;
        if (settings.CodeDirectory is not { } code)
        {
            Tell(
                $"“{tab.Title}” isn’t in a git repository",
                $"{title} is for a folder in one. Once Settings has a code folder, it is for every repository in a folder of that too.");
            return;
        }

        if (!Locations.IsWithin(folder, code))
        {
            Tell(
                $"“{tab.Title}” isn’t in a git repository",
                $"{title} is for a folder in one, or for a folder of the code folder, where it is for every repository in it.");
            return;
        }

        Read(
            () => CodeCommands.FindRepos(folder, code),
            _ => Found(folder, _));

        void Found(string holder, List<string> repos)
        {
            switch (repos)
            {
                case []:
                    Tell(
                        $"No git repositories in “{BrowserTab.NameOf(holder)}”",
                        $"{title} looks for them in it and in the folders in it.");
                    return;
                case [var only]:
                    Start(new(repos, only));
                    return;
                default:
                    Start(new(repos, holder));
                    return;
            }
        }

        void Start(Target target)
        {
            if (!Busy(title, target.Repos))
            {
                run(target);
            }
        }
    }

    // The repository the folder shown is in, for a command that is for one alone. Null, having
    // said why, where it is in none, or a command is under way in it already.
    string? One(string title)
    {
        var tab = Tab;
        if (tab.Git.Repo is not { } repo)
        {
            Tell($"“{tab.Title}” isn’t in a git repository", $"{title} is for a folder in one.");
            return null;
        }

        if (Busy(title, [repo]))
        {
            return null;
        }

        return repo;
    }

    // Whether a command is under way on any of the repositories already, having said so. One at
    // a time in a repository: two would trip over git's locks, and a question would be asked of
    // files about to change. Whatever started it: one begun from the Actions panel, to pull
    // then push say, is in the log as one begun here is.
    bool Busy(string title, IReadOnlyList<string> repos)
    {
        var running = actions()
            .FirstOrDefault(_ => _.State == ActionLog.State.Running &&
                                 _.Folders.Any(folder => repos.Any(repo => Overlap(repo, folder))));
        if (running == null)
        {
            return false;
        }

        Tell(
            $"{running.Title} is still under way in “{running.FolderName}”",
            $"{title} can be run once it has finished.");
        return true;
    }

    // A folder that is another, in it, or holds it.
    static bool Overlap(string one, string other) =>
        Locations.IsWithin(one, other) ||
        Locations.IsWithin(other, one);

    void Tell(string title, string message) =>
        head.Ask(title, message, ["OK"], false);

    // What a command asks of the disk or of git before it starts, off the main thread, with
    // nothing waiting on it having ended.
    void Read<T>(Func<T> read, Action<T> done) =>
        work.Run(
            read,
            done,
            static () =>
            {
            });

    /// <summary>
    /// Runs a git command, off the main thread, as an entry of the list of actions, which the
    /// Actions panel shows with how far it has got, and can cancel. Nothing is said as it ends
    /// but in the panel and the status line, as on Windows: its line there has everything it
    /// reported, and what can be done about it. Once it is done the folders it was run on are
    /// read again. <paramref name="then"/> is what follows one that went well,
    /// <paramref name="none"/> what it says where it found nothing to run on, and
    /// <paramref name="ended"/> what follows it however it went.
    /// </summary>
    void Git(
        string title,
        Target target,
        Func<IProgress<string>, Cancel, Task<List<CodeCommands.RepoResult>>> run,
        Action? then = null,
        string none = "No git repositories",
        Func<List<CodeCommands.RepoResult>, ActionLog.Outcome>? outcome = null,
        Action? ended = null)
    {
        // Asked again, as a question answered since the command was picked may have started another.
        if (Busy(title, target.Repos))
        {
            return;
        }

        Act(
            title,
            [target.Folder],
            async (progress, cancel) =>
            {
                var results = await run(progress, cancel);
                if (outcome != null)
                {
                    return outcome(results);
                }

                return CodeCommands.GitOutcome(results, none);
            },
            entry =>
            {
                Finished(entry, then);
                ended?.Invoke();
            });
    }

    /// <summary>
    /// Runs anything that takes a while as an entry of the list of actions, with
    /// <paramref name="ended"/> called on the main thread once it has ended, however it ended.
    /// </summary>
    void Act(string title, IReadOnlyList<string> folders, Func<IProgress<string>, Cancel, Task<ActionLog.Outcome>> run, Action<ActionLog.Entry> ended)
    {
        lastOutcome = "";
        Dirty = true;
        GitDone = Start();

        async Task Start()
        {
            var entry = await ActionLog.Run(title, folders, run);
            var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            work.OnMain(() =>
            {
                try
                {
                    ended(entry);
                }
                finally
                {
                    told.SetResult();
                }
            });
            await told.Task;
        }
    }

    /// <summary>
    /// Runs a command that is one repository's, as <see cref="Git"/> runs one on several.
    /// </summary>
    void GitIn(string title, string repo, Func<Cancel, CodeCommands.RepoResult> run, Action? then = null, Action? ended = null) =>
        Git(
            title,
            new([repo], repo),
            (_, cancel) => Task.Run(
                () =>
                {
                    List<CodeCommands.RepoResult> results = [run(cancel)];
                    return results;
                },
                cancel),
            then,
            ended: ended);

    void Finished(ActionLog.Entry entry, Action? then)
    {
        lastOutcome = Outcome(entry);
        Ended(entry);
        if (entry.State == ActionLog.State.Succeeded)
        {
            then?.Invoke();
        }
    }

    // How an action ended, in a few words. One cancelled didn't go well, and leaves the panel
    // after a while as one that did, which one that failed never does.
    static string Outcome(ActionLog.Entry entry)
    {
        if (entry.State == ActionLog.State.Succeeded)
        {
            return $"{entry.Title} done";
        }

        if (entry.AgesOut)
        {
            return $"{entry.Title} cancelled";
        }

        return $"{entry.Title} failed";
    }

    // The right of the status line: the git command under way and what it is run on, how many
    // where there are several, or how the last one ended. On the one line there is for it: what
    // the log has to say of those still running is paragraphs, for a question asked before
    // Lode exits.
    string Status()
    {
        var running = actions()
            .Where(_ => _.State == ActionLog.State.Running)
            .ToList();
        return running switch
        {
            [] => lastOutcome,
            [var only] => only.ToString(),
            _ => $"{running.Count} actions running…"
        };
    }
}
