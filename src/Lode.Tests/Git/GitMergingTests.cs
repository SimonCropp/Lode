/// <summary>
/// Merging, squashing and rebasing against another branch, and bringing in the default branch,
/// against throwaway repositories in the temp folder.
/// </summary>
public class GitMergingTests
{
    static string Git(string repo, params string[] arguments) =>
        CodeCommandsTests.Scratch.Git(repo, arguments);

    // Commits a file of its own on a new branch, feature, then goes back to main.
    static async Task Branch(string repo, string branch = "feature", string file = "feature.txt", string text = "feature")
    {
        Git(repo, "switch", "-c", branch);
        await Commit(repo, file, text);
        Git(repo, "switch", "main");
    }

    static async Task Commit(string repo, string file, string text)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, file), text);
        Git(repo, "add", file);
        Git(repo, "commit", "-m", $"{file} {text}");
    }

    static GitMerging.Preview Preview(string repo, string current, string branch, GitMerging.Kind kind) =>
        GitMerging.Of(repo, current, branch, kind, Cancel.None);

    // As GitHub Desktop says it: how many commits it brings in, or that there is nothing to.
    [Test]
    public async Task MergeBringsInTheBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo);
        await Commit(repo, "main.txt", "main");

        var preview = Preview(repo, "main", "feature", GitMerging.Kind.Merge);
        var result = GitMerging.Merge(repo, "feature", squash: false, Cancel.None);

        await Verify(
                new
                {
                    preview,
                    result,
                    parents = Git(repo, "log", "-1", "--format=%P").Split(' ').Length,
                    files = CodeCommandsTests.Files(repo),
                    previewOnceMerged = Preview(repo, "main", "feature", GitMerging.Kind.Merge)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  preview: {
                    Text: This will merge 1 commit from feature into main.,
                    CanGo: true
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Merge made by the 'ort' strategy.
                 feature.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 feature.txt
                  },
                  parents: 2,
                  files: {
                    feature.txt: feature,
                    main.txt: main,
                    tracked.txt: original
                  },
                  previewOnceMerged: {
                    Text: main is already up to date with feature.,
                    CanGo: false
                  }
                }
                """);
    }

    // A branch a tag shares its name with is merged, and rebased onto, as the branch: git
    // takes the short name for the tag, and says it is ambiguous, which the preview read in
    // place of the counts, "Couldn't compare", so the branch couldn't be brought in at all;
    // and would have merged the tag's commit under the branch's name.
    [Test]
    public async Task ABranchATagSharesItsNameWithIsMergedAsTheBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        Git(repo, "switch", "-c", "release");
        await Commit(repo, "one.txt", "one");
        Git(repo, "tag", "release");
        await Commit(repo, "two.txt", "two");
        var tip = Git(repo, "rev-parse", "HEAD");
        Git(repo, "switch", "main");
        await Commit(repo, "main.txt", "main");

        var merge = Preview(repo, "main", "release", GitMerging.Kind.Merge);
        var rebase = Preview(repo, "main", "release", GitMerging.Kind.Rebase);
        var result = GitMerging.Merge(repo, "release", squash: false, Cancel.None);

        await Assert.That(Git(repo, "rev-parse", "HEAD^2")).IsEqualTo(tip);
        await Verify(
                new
                {
                    merge,
                    rebase,
                    result
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  merge: {
                    Text: This will merge 2 commits from release into main.,
                    CanGo: true
                  },
                  rebase: {
                    Text: This will update main by applying its 1 commit on top of release. Should one conflict, the rebase is undone.,
                    CanGo: true
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Merge made by the 'ort' strategy.
                 one.txt | 1 +
                 two.txt | 1 +
                 2 files changed, 2 insertions(+)
                 create mode 100644 one.txt
                 create mode 100644 two.txt
                  }
                }
                """);
    }

    // Found before merging, as git would merge them, without touching the folder. A merge is
    // left part way, for them to be settled in Changes; a squash, which leaves no merge under way
    // there, can't be pressed, and done anyway is undone, the folder as it was.
    [Test]
    public async Task AMergeThatWouldConflictIsLeftToSettle()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, file: "tracked.txt", text: "feature");
        await Commit(repo, "tracked.txt", "main");
        var head = Git(repo, "rev-parse", "HEAD");

        var previewed = new
        {
            merge = Preview(repo, "main", "feature", GitMerging.Kind.Merge),
            squash = Preview(repo, "main", "feature", GitMerging.Kind.Squash),
            status = Git(repo, "status", "--porcelain")
        };

        var squashed = new
        {
            result = GitMerging.Merge(repo, "feature", squash: true, Cancel.None),
            status = Git(repo, "status", "--porcelain")
        };

        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        var merged = new
        {
            result = GitMerging.Merge(repo, "feature", squash: false, Cancel.None),
            merging = GitChanges.IsMerging(repo),
            conflicted = Git(repo, "diff", "--name-only", "--diff-filter=U")
        };

        await Verify(
                new
                {
                    previewed,
                    squashed,
                    merged
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  previewed: {
                    merge: {
                      Text:
                There will be 1 conflicted file when merging feature into main, to settle in Changes before committing the merge.
                tracked.txt,
                      CanGo: true
                    },
                    squash: {
                      Text:
                There will be 1 conflicted file when squashing feature into main, so it can't be squashed here: merge it instead, settling them in Changes.
                tracked.txt,
                      CanGo: false
                    },
                    status:
                  },
                  squashed: {
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: false,
                      Output:
                Squashing feature would conflict. It was undone: merge it yourself, settling the conflicts.
                In conflict:
                tracked.txt
                    },
                    status:
                  },
                  merged: {
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: false,
                      Output:
                Merging feature left 1 conflicted file, to settle in Changes: pick a side for each, or settle its markers in the editor, then commit the merge. Abort merge there puts the branch back.
                In conflict:
                tracked.txt
                    },
                    merging: true,
                    conflicted: tracked.txt
                  }
                }
                """);
    }

    // A file that would conflict is named as it is, letters beyond ASCII too, before merging
    // and after: git, left to itself, writes such a name in quotes, each of its bytes in octal,
    // "\303\251t\303\251.txt" for été.txt.
    [Test]
    public async Task AFileThatWouldConflictIsNamedAsItIs()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, file: "été.txt", text: "feature");
        await Commit(repo, "été.txt", "main");

        var preview = Preview(repo, "main", "feature", GitMerging.Kind.Merge);
        var squashed = GitMerging.Merge(repo, "feature", squash: true, Cancel.None);
        var merged = GitMerging.Merge(repo, "feature", squash: false, Cancel.None);

        await Assert.That(preview.Text).EndsWith("to settle in Changes before committing the merge.\nété.txt");
        await Assert.That(squashed.Output).EndsWith("In conflict:\nété.txt");
        await Assert.That(merged.Output).EndsWith("In conflict:\nété.txt");
    }

    // Part way through a merge already, its conflicts settled, another would be refused by git,
    // and that one undone with it: it says what to do with the one under way instead.
    [Test]
    public async Task MergeLeavesAMergeNotFinished()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, file: "tracked.txt", text: "feature");
        await Branch(repo, branch: "other", file: "other.txt", text: "other");
        await Commit(repo, "tracked.txt", "main");
        GitMerging.Merge(repo, "feature", squash: false, Cancel.None);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled");
        Git(repo, "add", "tracked.txt");

        var result = GitMerging.Merge(repo, "other", squash: false, Cancel.None);

        await Verify(
                new
                {
                    result,
                    merging = GitChanges.IsMerging(repo),
                    files = CodeCommandsTests.Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: It is part way through a merge, so nothing was merged. Settle its conflicts in Changes and commit it, or abort it there.
                  },
                  merging: true,
                  files: {
                    tracked.txt: settled
                  }
                }
                """);
    }

    // The branch's commits as one commit, with git's message for it, listing them.
    [Test]
    public async Task SquashMakesOneCommit()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo);
        Git(repo, "switch", "feature");
        await Commit(repo, "second.txt", "second");
        Git(repo, "switch", "main");

        var preview = Preview(repo, "main", "feature", GitMerging.Kind.Squash);
        var result = GitMerging.Merge(repo, "feature", squash: true, Cancel.None);

        await Verify(
                new
                {
                    preview,
                    result,
                    parents = Git(repo, "log", "-1", "--format=%P").Split(' ').Length,
                    commits = Git(repo, "rev-list", "--count", "HEAD"),
                    subject = Git(repo, "log", "-1", "--format=%s"),
                    files = CodeCommandsTests.Files(repo),
                    status = Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  preview: {
                    Text: This will squash 2 commits from feature into one commit on main.,
                    CanGo: true
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Updating {Sha}..{Sha}
                Fast-forward
                Squash commit -- not updating HEAD
                 feature.txt | 1 +
                 second.txt  | 1 +
                 2 files changed, 2 insertions(+)
                 create mode 100644 feature.txt
                 create mode 100644 second.txt
                [main {Sha}] Squashed commit of the following:
                 2 files changed, 2 insertions(+)
                 create mode 100644 feature.txt
                 create mode 100644 second.txt
                  },
                  parents: 1,
                  commits: 2,
                  subject: Squashed commit of the following:,
                  files: {
                    feature.txt: feature,
                    second.txt: second,
                    tracked.txt: original
                  },
                  status:
                }
                """);
    }

    // The newest commit on the branch checked out, as History lists it.
    static GitCommit Newest(string repo) =>
        GitHistory.Read(repo, 0, 1, Cancel.None)![0];

    // History's Cherry-pick, comparing with another branch: the commit picked, of a branch the
    // one checked out hasn't merged, made again on top of it, by its author and with its whole
    // message, and none of that branch's other commits. Not with uncommitted changes, which
    // settling its conflicts would take into it, but for files git doesn't track.
    [Test]
    public async Task CherryPickMakesTheCommitAgainOnTheBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        Git(repo, "switch", "-c", "feature");
        await Commit(repo, "first.txt", "first");
        await File.WriteAllTextAsync(Path.Combine(repo, "picked.txt"), "picked");
        Git(repo, "add", "picked.txt");
        Git(repo, "-c", "user.name=Ada Lovelace", "-c", "user.email=ada@example.com", "commit", "-m", "Picked", "-m", "Its body.");
        var picked = Newest(repo);
        Git(repo, "switch", "main");
        await Commit(repo, "main.txt", "main");
        var head = Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");

        var refused = GitMerging.CherryPick(repo, picked, Cancel.None);
        var headOnceRefused = Git(repo, "rev-parse", "HEAD");
        Git(repo, "checkout", "--", "tracked.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "new");
        var result = GitMerging.CherryPick(repo, picked, Cancel.None);

        await Assert.That(headOnceRefused).IsEqualTo(head);
        await Assert.That(Git(repo, "rev-parse", "HEAD^")).IsEqualTo(head);
        await Verify(
                new
                {
                    refused,
                    result,
                    commit = Git(repo, "log", "-1", "--format=%an <%ae>%n%B"),
                    files = CodeCommandsTests.Files(repo),
                    status = Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(picked.ShortSha, "{Picked}"))
            .Snapshot(
                """
                {
                  refused: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                There are uncommitted changes, so nothing was cherry-picked: commit or stash them first.
                M tracked.txt
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                [main {Sha}] Picked
                 Author: Ada Lovelace <ada@example.com>
                 Date: {Date}
                 1 file changed, 1 insertion(+)
                 create mode 100644 picked.txt
                  },
                  commit:
                Ada Lovelace <ada@example.com>
                Picked

                Its body.,
                  files: {
                    main.txt: main,
                    picked.txt: picked,
                    tracked.txt: original,
                    untracked.txt: new
                  },
                  status: ?? untracked.txt
                }
                """);
    }

    // One that conflicts is left part way, for the conflicts to be settled in Changes, which has
    // it as the commit cherry-picked onto the branch, git's sides the branch checked out and the
    // commit. Aborted, the branch and its files are as they were. Settled and continued, the files
    // go in the commit, with its own message, no editor waited for, and nothing else does: a
    // change to another file, made meanwhile, stays uncommitted.
    [Test]
    public async Task ACherryPickThatConflictsIsLeftToSettle()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Commit(repo, "other.txt", "other");
        Git(repo, "switch", "-c", "feature");
        await Commit(repo, "tracked.txt", "feature");
        var picked = Newest(repo);
        Git(repo, "switch", "main");
        await Commit(repo, "tracked.txt", "main");
        var head = Git(repo, "rev-parse", "HEAD");

        var result = GitMerging.CherryPick(repo, picked, Cancel.None);
        var changes = GitChanges.Read(repo, Cancel.None)!;
        var conflicted = new
        {
            result,
            changes.Merging,
            changes.CherryPicking,
            changes.MergeSummary,
            changes.ConflictsLeft,
            mergeBar = ChangesPane.MergeBarText(changes),
            sides = ChangesPane.SideNames(changes)
        };

        var aborted = new
        {
            result = GitChanges.Abort(repo, Cancel.None),
            GitChanges.Read(repo, Cancel.None)!.Merging,
            status = Git(repo, "status", "--porcelain"),
            files = CodeCommandsTests.Files(repo)
        };

        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        GitMerging.CherryPick(repo, picked, Cancel.None);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled");
        await File.WriteAllTextAsync(Path.Combine(repo, "other.txt"), "changed meanwhile");
        var settled = GitChanges.Read(repo, Cancel.None)!;
        var continued = new
        {
            settled.Conflicted,
            result = GitChanges.Commit(repo, settled.Files, settled.Merging, "Not this", Cancel.None),
            GitChanges.Read(repo, Cancel.None)!.Merging,
            message = Git(repo, "log", "-1", "--format=%B"),
            committed = Git(repo, "show", "HEAD:tracked.txt"),
            status = Git(repo, "status", "--porcelain")
        };

        await Assert.That(Git(repo, "rev-parse", "HEAD^")).IsEqualTo(head);
        await Verify(
                new
                {
                    conflicted,
                    aborted,
                    continued
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(picked.ShortSha, "{Picked}"))
            .Snapshot(
                """
                {
                  conflicted: {
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: false,
                      Output:
                Cherry-picking {Picked} left 1 conflicted file, to settle in Changes: pick a side for each, or settle its markers in the editor, then continue the cherry-pick. Abort cherry-pick there puts the branch back.
                In conflict:
                tracked.txt
                    },
                    Merging: true,
                    CherryPicking: {
                      Commit: {Picked}
                    },
                    ConflictsLeft: 1,
                    mergeBar: Cherry-picking {Picked} onto main: 1 conflicted file left. Right-click one to pick a side, or settle its markers in the editor.,
                    sides: {
                      Item1: main,
                      Item2: {Picked}
                    }
                  },
                  aborted: {
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                    },
                    Merging: false,
                    status: ,
                    files: {
                      other.txt: other,
                      tracked.txt: main
                    }
                  },
                  continued: {
                    Conflicted: false,
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                [main {Sha}] tracked.txt feature
                 Date: {Date}
                 1 file changed, 1 insertion(+), 1 deletion(-)
                    },
                    Merging: false,
                    message: tracked.txt feature,
                    committed: settled,
                    status: M other.txt
                  }
                }
                """);
    }

    // Undoing a merge that conflicted could take an uncommitted change with it, so there must
    // be none, but for files git doesn't track.
    [Test]
    public async Task MergeRefusesWithUncommittedChanges()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        var head = Git(repo, "rev-parse", "HEAD");

        var result = GitMerging.Merge(repo, "feature", squash: false, Cancel.None);
        var rebase = GitMerging.Rebase(repo, "feature", forcePush: false, Cancel.None);

        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        Git(repo, "checkout", "--", "tracked.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "new");
        var withUntracked = GitMerging.Merge(repo, "feature", squash: false, Cancel.None);

        await Verify(
                new
                {
                    result,
                    rebase,
                    withUntracked
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                There are uncommitted changes, so nothing was merged: commit or stash them first.
                M tracked.txt
                  },
                  rebase: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                There are uncommitted changes, so nothing was rebased: commit or stash them first.
                M tracked.txt
                  },
                  withUntracked: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Updating {Sha}..{Sha}
                Fast-forward
                 feature.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 feature.txt
                  }
                }
                """);
    }

    // The branch's own commits applied on top of the other, as GitHub Desktop says it, or a fast
    // forward where it has none of its own.
    [Test]
    public async Task RebaseAppliesTheCommitsOnTop()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo);
        await Commit(repo, "main.txt", "main");
        Git(repo, "switch", "-c", "behind", "HEAD~1");
        Git(repo, "switch", "feature");

        var preview = Preview(repo, "feature", "main", GitMerging.Kind.Rebase);
        var result = GitMerging.Rebase(repo, "main", forcePush: false, Cancel.None);

        var rebased = new
        {
            result,
            ahead = Git(repo, "rev-list", "--count", "main..HEAD"),
            behind = Git(repo, "rev-list", "--count", "HEAD..main"),
            preview = Preview(repo, "feature", "main", GitMerging.Kind.Rebase)
        };
        Git(repo, "switch", "behind");

        await Verify(
                new
                {
                    preview,
                    rebased,
                    behindPreview = Preview(repo, "behind", "main", GitMerging.Kind.Rebase)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  preview: {
                    Text: This will update feature by applying its 1 commit on top of main. Should one conflict, the rebase is undone.,
                    CanGo: true
                  },
                  rebased: {
                    result: {
                      Repo: {Code}\Repo,
                      Succeeded: true,
                      Output:
                Rebasing (1/1)
                Successfully rebased and updated refs/heads/feature.
                    },
                    ahead: 1,
                    behind: 0,
                    preview: {
                      Text: feature is already up to date with main.,
                      CanGo: false
                    }
                  },
                  behindPreview: {
                    Text: This will fast-forward behind by 1 commit to match main.,
                    CanGo: true
                  }
                }
                """);
    }

    // feature, with a commit pushed to origin, checked out, and a commit on main it hasn't, to
    // be rebased onto.
    static async Task<string> PushedFeature(CodeCommandsTests.Scratch code)
    {
        var repo = code.CreateRepo("Repo");
        Git(repo, "switch", "-c", "feature");
        await Commit(repo, "feature.txt", "feature");
        Git(repo, "push", "-u", "origin", "feature");
        Git(repo, "switch", "main");
        await Commit(repo, "main.txt", "main");
        Git(repo, "switch", "feature");
        return repo;
    }

    // A commit on origin's feature from another clone, as a teammate would push one.
    static async Task<string> PushFromAnotherClone(CodeCommandsTests.Scratch code)
    {
        var other = code.Clone("Repo", "Other");
        Git(other, "switch", "feature");
        await Commit(other, "teammate.txt", "teammate");
        Git(other, "push", "origin", "feature");
        return Git(other, "rev-parse", "HEAD");
    }

    // Rewriting commits origin has needs a force push, which it says, and does once asked,
    // overwriting origin's branch with the one rebased.
    [Test]
    public async Task RebasingAPushedBranchForcePushes()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await PushedFeature(code);

        var preview = Preview(repo, "feature", "main", GitMerging.Kind.Rebase);
        var result = GitMerging.Rebase(repo, "main", forcePush: true, Cancel.None);

        await Assert.That(Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(Git(repo, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    preview,
                    result
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  preview: {
                    Text:
                This will update feature by applying its 1 commit on top of main. Should one conflict, the rebase is undone.

                Origin has 1 commit of feature that this rewrites, so pushing it afterwards needs force, and anyone else's copy of feature is left behind.,
                    CanGo: true,
                    OnOrigin: 1
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Rebasing (1/1)
                Successfully rebased and updated refs/heads/feature.
                To {Code}\origins\Repo.git
                 + {Sha}...{Sha} feature -> feature (forced update)
                  }
                }
                """);
    }

    // A teammate's commit on origin's branch, fetched but not pulled: origin is where it was last
    // fetched, so a lease alone would pass, and the push delete it. Force push isn't offered,
    // and asked for anyway, nothing is rebased, nor pushed.
    [Test]
    public async Task RebaseDoesNotForcePushOverCommitsNotPulled()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await PushedFeature(code);
        var teammate = await PushFromAnotherClone(code);
        Git(repo, "fetch", "origin");
        var head = Git(repo, "rev-parse", "HEAD");

        var preview = Preview(repo, "feature", "main", GitMerging.Kind.Rebase);
        var result = GitMerging.Rebase(repo, "main", forcePush: true, Cancel.None);

        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);
        await Assert.That(Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(teammate);
        await Verify(
                new
                {
                    preview,
                    result
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  preview: {
                    Text:
                This will update feature by applying its 1 commit on top of main. Should one conflict, the rebase is undone.

                Origin has 1 commit on feature not pulled yet, which a force push would delete, so force pushing afterwards isn't offered: pull first, then rebase.,
                    CanGo: true
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output: Origin has 1 commit on feature not pulled yet, which a force push would delete, so nothing was rebased: pull first, then rebase.
                  }
                }
                """);
    }

    // Fetched while rebasing, as a fetch in another window could, a teammate's commit would pass
    // the lease too: the push refuses it, as the branch never had it, leaving the branch rebased
    // and origin's as the teammate pushed it. The hook fetches once the rebase is done, before
    // the push.
    [Test]
    public async Task RebaseDoesNotForcePushOverCommitsFetchedWhileRebasing()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await PushedFeature(code);
        var teammate = await PushFromAnotherClone(code);
        await File.WriteAllTextAsync(Path.Combine(repo, ".git", "hooks", "post-rewrite"), "#!/bin/sh\ngit fetch --quiet origin\n");

        var result = GitMerging.Rebase(repo, "main", forcePush: true, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("feature -> feature (remote ref updated since checkout)");
        await Assert.That(Git(repo, "rev-parse", "origin/feature")).IsEqualTo(teammate);
        await Assert.That(Git(repo, "rev-list", "--count", "HEAD..main")).IsEqualTo("0");
        await Assert.That(Git(code.Origin("Repo"), "rev-parse", "feature")).IsEqualTo(teammate);
    }

    [Test]
    public async Task ARebaseThatConflictsIsUndone()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, file: "tracked.txt", text: "feature");
        await Commit(repo, "tracked.txt", "main");
        Git(repo, "switch", "feature");
        var head = Git(repo, "rev-parse", "HEAD");

        var result = GitMerging.Rebase(repo, "main", forcePush: false, Cancel.None);

        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);
        await Verify(
                new
                {
                    result,
                    branch = Git(repo, "symbolic-ref", "--short", "HEAD"),
                    status = Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: false,
                    Output:
                Rebasing onto main would conflict. The rebase was undone: rebase it yourself, settling the conflicts.
                In conflict:
                tracked.txt
                  },
                  branch: feature,
                  status:
                }
                """);
    }

    // Origin's default branch as fetched now, merged into the branch checked out, and nothing
    // pushed; the default branch itself is left to Pull.
    [Test]
    public async Task UpdateFromDefaultMergesOriginsDefaultBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.Clone("Repo", "Other");
        await Commit(other, "other.txt", "other");
        Git(other, "push", "origin", "main");
        var onMain = (await GitMerging.UpdateFromDefault([repo])).Single();
        var mainHead = Git(repo, "rev-parse", "HEAD");
        Git(repo, "switch", "-c", "feature");
        await Commit(repo, "feature.txt", "feature");

        var result = (await GitMerging.UpdateFromDefault([repo])).Single();

        await Assert.That(mainHead).IsNotEqualTo(Git(other, "rev-parse", "HEAD"));
        await Verify(
                new
                {
                    onMain,
                    result,
                    files = CodeCommandsTests.Files(repo),
                    featureOnOrigin = Git(code.Origin("Repo"), "branch", "--list", "feature")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  onMain: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output: main is the default branch: Pull brings it up to date.
                  },
                  result: {
                    Repo: {Code}\Repo,
                    Succeeded: true,
                    Output:
                Merge made by the 'ort' strategy.
                 other.txt | 1 +
                 1 file changed, 1 insertion(+)
                 create mode 100644 other.txt
                  },
                  files: {
                    feature.txt: feature,
                    other.txt: other,
                    tracked.txt: original
                  },
                  featureOnOrigin:
                }
                """);
    }

    // A fork's default branch is upstream's, the repository it was made from.
    [Test]
    public async Task UpdateFromDefaultInAForkMergesUpstreams()
    {
        using var code = new CodeCommandsTests.Scratch();
        var fork = code.CreateFork("Repo");
        Git(fork, "switch", "-c", "feature");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await GitMerging.UpdateFromDefault([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(fork, "merge-base", "--is-ancestor", upstream, "HEAD")).IsEqualTo("");
    }

    // A tag named upstream/main is what git takes the short name for: upstream's branch is
    // merged all the same, not the tag's old commit.
    [Test]
    public async Task UpdateFromDefaultMergesPastATagOfTheSameName()
    {
        using var code = new CodeCommandsTests.Scratch();
        var fork = code.CreateFork("Repo");
        Git(fork, "tag", "upstream/main");
        Git(fork, "switch", "-c", "feature");
        var upstream = code.CommitUpstream("Repo", "upstream.txt", "upstream");

        var result = (await GitMerging.UpdateFromDefault([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(fork, "merge-base", "--is-ancestor", upstream, "HEAD")).IsEqualTo("");
    }
}
