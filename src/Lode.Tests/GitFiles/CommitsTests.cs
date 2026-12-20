/// <summary>
/// Commits read in process as git log reads them, however they are written, git the oracle; and
/// the tag git describe chooses, and how far branches are apart, over histories of every shape.
/// </summary>
public class CommitsTests
{
    static List<string> Lines(List<GitCommit>? commits)
    {
        if (commits == null)
        {
            return ["none"];
        }

        return commits
            .Select(_ => $"{_.Sha} [{string.Join(' ', _.Parents)}] {_.Author} {_.When.ToUnixTimeSeconds()} [{string.Join(' ', _.Tags)}] {_.Subject}")
            .ToList();
    }

    // Commits as git hash-object writes them, one on another, HEAD's branch moved to the last.
    static void Chain(string repo, IEnumerable<string> bodies)
    {
        var tree = GitRun.Output(repo, "rev-parse", "HEAD^{tree}");
        var parent = GitRun.Output(repo, "rev-parse", "HEAD");
        foreach (var body in bodies)
        {
            parent = GitRun.WriteObject(repo, "commit", $"tree {tree}\nparent {parent}\n{body}");
        }

        GitRun.Output(repo, "update-ref", "refs/heads/main", parent);
    }

    // So many commits for Chain, each a second after the last.
    static IEnumerable<string> Dated(int count, long from) =>
        Enumerable.Range(0, count)
            .Select(_ => $"author A <a@example.com> {from + _} +0000\ncommitter C <c@example.com> {from + _} +0000\n\nCommit {_}\n");

    // The tag as each read finds it, and how many commits it read finding it, as a new read
    // reads them, the commit checked out read before the tag is looked for.
    static (string? Tag, int Read) Described(string repo)
    {
        using var repository = GitRepository.Open(repo)!;
        var commits = new Commits(repository);
        var (tag, _) = InProcessState.Tag(repository, commits, commits.Node(repository.Head!.Value));
        return (tag, commits.Count);
    }

    // So many commits, a second apart from at, on the ref, by git fast-import: on what it names
    // already, given from, or else starting a history of their own.
    static void Imported(string repo, string reference, int count, long at, string? from = null)
    {
        var stream = new StringBuilder();
        for (var index = 0; index < count; index++)
        {
            stream.Append($"commit {reference}\ncommitter C <c@example.com> {at + index} +0000\ndata 2\nc\n");
            if (index == 0 &&
                from != null)
            {
                stream.Append($"from {from}\n");
            }
        }

        var import = GitRun.Run(repo, null, Encoding.UTF8.GetBytes(stream.ToString()), "fast-import", "--quiet");
        if (!import.Succeeded)
        {
            throw new($"git fast-import failed: {import.Error}");
        }
    }

    // What of the commit checked out no branch of the remote's has, as git rev-list HEAD --not
    // --remotes lists it, for whether a branch tracking none was pushed, is walked only as far
    // as that takes. A branch of the remote's sharing none of its history, gh-pages say, was
    // walked to its start, 3,000 commits here, on every read of History; and what upstream has
    // that the branch hasn't, newer than what the branch was made from, which origin has, was
    // walked through before it, 3,000 more.
    [Test]
    public async Task WhatNoRemoteBranchHasIsWalkedNoFurtherThanItTakes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        GitRun.Output(repo, "update-ref", "refs/remotes/origin/main", "main");
        Imported(repo, "refs/remotes/origin/gh-pages", 3_000, 1_500_000_000);
        Imported(repo, "refs/remotes/upstream/main", 3_000, now + 60, "refs/heads/main^0");
        Imported(repo, "refs/heads/feature", 1, now + 300_000, "refs/heads/main^0");
        GitRun.Output(repo, "switch", "-q", "feature");
        using var repository = GitRepository.Open(repo)!;
        var commits = new Commits(repository);

        var head = commits.Node(repository.Head!.Value);
        var headOnly = commits.LeftOnly(head, repository.RemoteBranches().Select(commits.Node).ToList());

        await Assert.That(headOnly.Select(_ => commits.IdOf(_).ToString())).IsEquivalentTo(GitRun.Output(repo, "rev-list", "HEAD", "--not", "--remotes").Split('\n'));
        await Assert.That(headOnly).IsEquivalentTo([head]);
        await Assert.That(commits.Count).IsLessThan(50);
    }

    // How far a fork is behind upstream is counted again only once either moves: 3,000 commits
    // behind, they were walked again on every read that followed a save.
    [Test]
    public async Task HowFarBehindIsCountedAgainOnlyOnceEitherMoves()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Imported(repo, "refs/remotes/upstream/main", 3_000, 1_900_000_000, "refs/heads/main^0");
        GitRun.Output(repo, "symbolic-ref", "refs/remotes/upstream/HEAD", "refs/remotes/upstream/main");

        var (first, firstAllocated) = Read(repo);
        var (again, againAllocated) = Read(repo);
        Imported(repo, "refs/remotes/upstream/main", 1, 1_900_100_000, "refs/remotes/upstream/main^0");
        var (moved, _) = Read(repo);

        await Assert.That((first.ForkBehind, again.ForkBehind, moved.ForkBehind)).IsEqualTo((3_000, 3_000, 3_001));
        await Assert.That(againAllocated * 4).IsLessThan(firstAllocated);
    }

    static (GitState State, long Allocated) Read(string repo)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var state = InProcessState.FromFiles(repo, Cancel.None)!;
        return (state, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // A walk takes room for the commits it reads from the commit graph, rather than for every
    // commit in it: one read of 20,000 took 80 KB, on the large object heap, on every read of
    // the repository.
    [Test]
    public async Task AWalkTakesRoomForWhatItReads()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var stream = new StringBuilder();
        for (var index = 0; index < 20_000; index++)
        {
            stream.Append($"commit refs/heads/main\ncommitter C <c@example.com> {1_600_000_000 + index} +0000\ndata 2\nc\n");
            if (index == 0)
            {
                stream.Append("from refs/heads/main^0\n");
            }
        }

        var import = GitRun.Run(repo, null, Encoding.UTF8.GetBytes(stream.ToString()), "fast-import", "--quiet");
        await Assert.That(import.Succeeded).IsTrue();
        GitRun.Output(repo, "commit-graph", "write", "--reachable");
        using var repository = GitRepository.Open(repo)!;
        var commits = new Commits(repository);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var head = commits.Node(repository.Head!.Value);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        await Assert.That(repository.Graph!.Count).IsGreaterThan(20_000);
        await Assert.That(commits.IdOf(head)).IsEqualTo(repository.Head!.Value);
        await Assert.That(allocated).IsLessThan(10_000);
    }

    // Authors without an email, without its closing bracket, with spaces before it, without a
    // date or with one that isn't a number; or no author at all, or no committer, or a header
    // before the author's or between it and the committer's, or no header but the tree and
    // parents; messages after blank lines, with spaces and CRLFs, without a blank line before
    // them, or none at all, or no line break at the end; signed, and in UTF-8 by name. With a
    // .mailmap, so each author's email is read too. And a commit with no line break after its
    // last header, which has no subject: git reads past the end of that commit for one, and
    // gives whatever follows it in memory, empty mostly, the parent's subject at times, and now
    // and then bytes of git's own, so git's answer for it is taken with no subject, as it has none.
    [Test]
    public async Task ReadsCommitsAsGitLogDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".mailmap"), "Mapped <a@example.com>\n");
        Chain(
            repo,
            [
                "author No Email 1600000000 +0000\ncommitter C <c@example.com> 1600000000 +0000\n\nNo brackets\n",
                "author Open <bracket 1600000001 +0000\ncommitter C <c@example.com> 1600000001 +0000\n\nNo closing bracket\n",
                "author Spaces   <s@example.com> 1600000002 +0000\ncommitter C <c@example.com> 1600000002 +0000\n\n\n \n  Leading lines and spaces  \r\nsecond line\t\n\nThe body.\n",
                "author No Date <d@example.com>\ncommitter C <c@example.com> 1600000003 +0000\n\nNo date\n",
                "author Junk Date <j@example.com> notanumber +0000\ncommitter C <c@example.com> 1600000004 +0000\n\nJunk date\n",
                "author H <h@example.com> 1600000005 +0000\ncommitter C <c@example.com> 1600000005 +0000\n",
                "author G <g@example.com> 1600000006 +0000\ncommitter C <c@example.com> 1600000006 +0000\nencoding utf8\ngpgsig -----BEGIN PGP SIGNATURE-----\n \n abc\n -----END PGP SIGNATURE-----\n\nSigned\n",
                "committer C <c@example.com> 1600000007 +0000\n\nNo author\n",
                "author A <a@example.com> 1600000008 +0000\n\nNo committer\n",
                "author A <a@example.com> 1600000009 +0000\ncommitter Broken 1600000009 +0000\n\nCommitter without a bracket\n",
                "extra header\nauthor A <a@example.com> 1600000010 +0000\ncommitter C <c@example.com> 1600000010 +0000\n\nAn extra header first\n",
                "author A <a@example.com> 1600000011 +0000\ncommitter C <c@example.com> 1600000011 +0000\n\nNo line break at the end",
                "author A <a@example.com> 1600000012 +0000\ncommitter C <c@example.com> 1600000012 +0000\n\n\n\n",
                "\nOnly a tree and parents\n",
                "author A <a@example.com> 1600000014 +0000\nother header\ncommitter C <c@example.com> 1600000014 +0000\n\nA header between\n",
                "author A <a@example.com> 1600000013 +0000"
            ]);

        var git = GitHistory.Read(repo, 0, 100, Cancel.None)!;
        git[0] = git[0] with
        {
            Subject = ""
        };

        await Assert.That(Lines(InProcessHistory.Read(repo, 0, 100, Cancel.None))).IsEquivalentTo(Lines(git), CollectionOrdering.Matching);
    }

    // A message in another encoding git would turn into UTF-8, so the history is left to git.
    [Test]
    public async Task LeavesOtherEncodingsToGit()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Chain(repo, ["author A <a@example.com> 1600000000 +0000\ncommitter C <c@example.com> 1600000000 +0000\nencoding ISO-8859-1\n\nCafé\n"]);

        await Assert.That(InProcessHistory.Read(repo, 0, 100, Cancel.None)).IsNull();
        await Assert.That(Lines(InProcessHistory.ReadFaster(repo, 0, 100, Cancel.None))).IsEquivalentTo(Lines(GitHistory.Read(repo, 0, 100, Cancel.None)), CollectionOrdering.Matching);
    }

    // A commit without its tree first, or with a parent that isn't an id, isn't one.
    [Test]
    [Arguments("parent 0123456789abcdef0123456789abcdef01234567\nauthor A <a@example.com> 1 +0000\n\nNo tree\n")]
    [Arguments("tree nothex\n\nBad tree\n")]
    [Arguments("tree 0123456789abcdef0123456789abcdef01234567\nparent nothex\n\nBad parent\n")]
    [Arguments("")]
    public async Task RefusesBrokenCommits(string text) =>
        await Assert.That(() => new CommitInfo(Encoding.UTF8.GetBytes(text))).Throws<GitFilesException>();

    // The most recent tag as git describe --tags finds it: going back past more than ten tags,
    // where it stops looking; across a merge, tags on each side, the one fewest commits back; of
    // two annotated on one commit, the one tagged later.
    [Test]
    public async Task DescribesAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        void Commit(string file, long time)
        {
            File.WriteAllText(Path.Combine(repo, file), file);
            CodeCommandsTests.Scratch.Git(repo, "add", file);
            var environment = new Dictionary<string, string>
            {
                ["GIT_AUTHOR_DATE"] = $"{time} +0000",
                ["GIT_COMMITTER_DATE"] = $"{time} +0000"
            };
            var result = GitRun.Run(repo, environment, null, "commit", "-q", "-m", file);
            if (!result.Succeeded)
            {
                throw new(result.Error);
            }
        }

        for (var index = 0; index < 13; index++)
        {
            Commit($"many{index}.txt", 1_600_000_000 + index * 60);
            CodeCommandsTests.Scratch.Git(repo, "tag", $"many{index:00}");
        }

        Commit("untagged.txt", 1_600_001_000);
        var many = await GitRun.Agree(repo);

        CodeCommandsTests.Scratch.Git(repo, "switch", "-q", "-c", "side");
        Commit("side1.txt", 1_600_002_000);
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "side-tag", "-m", "Side");
        Commit("side2.txt", 1_600_003_000);
        Commit("side3.txt", 1_600_003_500);
        CodeCommandsTests.Scratch.Git(repo, "switch", "-q", "main");
        Commit("main1.txt", 1_600_002_500);
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "main-tag", "-m", "Main");
        Commit("main2.txt", 1_600_004_000);
        CodeCommandsTests.Scratch.Git(repo, "merge", "-q", "--no-ff", "-m", "Merge", "side");
        var merged = await GitRun.Agree(repo);

        var older = new Dictionary<string, string>
        {
            ["GIT_COMMITTER_DATE"] = "1600005000 +0000"
        };
        var newer = new Dictionary<string, string>
        {
            ["GIT_COMMITTER_DATE"] = "1600006000 +0000"
        };
        GitRun.Run(repo, newer, null, "tag", "-a", "b-newer", "-m", "Newer");
        GitRun.Run(repo, older, null, "tag", "-a", "a-older", "-m", "Older");
        GitRun.Run(repo, older, null, "tag", "-a", "c-oldest", "-m", "Oldest");
        var annotated = await GitRun.Agree(repo);

        await Assert.That(many.Tag).IsNotNull();
        await Assert.That(merged.Tag).IsNotNull();
        await Assert.That(annotated.Tag).IsEqualTo("b-newer");
    }

    // Where git describe stops looking, which decides which tag is nearest. With every tag
    // there is found, it looks no further, so the commits before count against none: a tag
    // on a branch merged in is as near as one on main found after it, and, found first, is the
    // one. And an annotated tag found with nothing left to walk ends the search only where
    // the commit it is at has the nearest tags in its history; otherwise its parents are
    // walked too, and count against a tag of another history merged in.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DescribesAsGitDoesWhereTheSearchEnds(bool unrelated)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        void Run(params string[] arguments)
        {
            time += 60;
            var environment = new Dictionary<string, string>
            {
                ["GIT_AUTHOR_DATE"] = $"{time} +0000",
                ["GIT_COMMITTER_DATE"] = $"{time} +0000"
            };
            var result = GitRun.Run(repo, environment, null, arguments);
            if (!result.Succeeded)
            {
                throw new(result.Error);
            }
        }

        void Commit(string file)
        {
            File.WriteAllText(Path.Combine(repo, file), file);
            Run("add", file);
            Run("commit", "-q", "-m", file);
        }

        if (unrelated)
        {
            Commit("a1.txt");
            Run("tag", "-a", "annotated", "-m", "Annotated");
            Commit("a2.txt");
            Run("switch", "-q", "-c", "away");
            Commit("away.txt");
            Run("tag", "unreached");
            Run("switch", "-q", "--orphan", "other");
            Commit("other.txt");
            Run("tag", "light");
            Run("switch", "-q", "main");
            Run("merge", "-q", "--no-ff", "--allow-unrelated-histories", "-m", "Merge", "other");
        }
        else
        {
            var first = GitRun.Output(repo, "rev-parse", "HEAD");
            Commit("x1.txt");
            Commit("x2.txt");
            Commit("b.txt");
            Run("tag", "on-main");
            Commit("y1.txt");
            Run("switch", "-q", "-c", "side", first);
            Commit("a.txt");
            Run("tag", "on-side");
            Run("switch", "-q", "main");
            Run("merge", "-q", "--no-ff", "-m", "Merge", "side");
        }

        var described = await GitRun.Agree(repo);

        await Assert.That(described.Tag).IsNotNull();
    }

    // A tag of a tag is the commit the last is of; a tag of a tree, or of a blob, describes no
    // commit; a tag with nothing after its headers is one all the same.
    [Test]
    public async Task PeelsTagsAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "inner", "-m", "Inner");
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "outer", "-m", "Outer", "inner");
        CodeCommandsTests.Scratch.Git(repo, "tag", "tree-tag", "HEAD^{tree}");
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "blob-tag", "-m", "Blob", "HEAD:tracked.txt");
        var head = GitRun.Output(repo, "rev-parse", "HEAD");
        var bare = GitRun.WriteObject(repo, "tag", $"object {head}\ntype commit\ntag bare\ntagger T <t@example.com> 1600000000 +0000");
        GitRun.Output(repo, "update-ref", "refs/tags/bare", bare);
        var loose = await GitRun.Agree(repo);

        CodeCommandsTests.Scratch.Git(repo, "pack-refs", "--all");
        var packed = await GitRun.Agree(repo);

        await Assert.That(loose.Tag).IsEqualTo(packed.Tag);
        await Assert.That(Lines(InProcessHistory.Read(repo, 0, 10, Cancel.None))).IsEquivalentTo(Lines(GitHistory.Read(repo, 0, 10, Cancel.None)), CollectionOrdering.Matching);
    }

    // With no tags there is none to find, so nothing is walked, as git describe gives up at
    // once. Walked, a long history without a commit graph, as a fresh clone has until gc writes
    // one, had every commit's object inflated, back to the first, on every read.
    [Test]
    public async Task DescribesNothingWithoutWalkingWhereThereAreNoTags()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        Chain(repo, Dated(50, 1_600_000_000));

        var (tag, read) = Described(repo);

        await Assert.That(tag).IsNull();
        await Assert.That(read).IsEqualTo(1);
        await Assert.That((await GitRun.Agree(repo)).Tag).IsNull();
    }

    // Tags only on a branch not merged, none the commit checked out reaches, are found to be so
    // only by walking all of its history. Walked once, it isn't again while that commit is
    // checked out and the tags are as they were, as for each read after a save.
    [Test]
    public async Task DescribesAgainWithoutWalkingWhileWhatItIsFoundFromIsTheSame()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "switch", "-q", "-c", "side");
        await File.WriteAllTextAsync(Path.Combine(repo, "side.txt"), "side");
        CodeCommandsTests.Scratch.Git(repo, "add", "side.txt");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-q", "-m", "Side");
        CodeCommandsTests.Scratch.Git(repo, "tag", "side-light");
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "side-annotated", "-m", "Side");
        CodeCommandsTests.Scratch.Git(repo, "switch", "-q", "main");
        Chain(repo, Dated(20, 1_600_000_000));

        var first = Described(repo);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "saved");
        var second = Described(repo);

        await Assert.That(first.Tag).IsNull();
        await Assert.That(first.Read).IsEqualTo(21);
        await Assert.That(second).IsEqualTo((null, 1));
        await Assert.That((await GitRun.Agree(repo)).Tag).IsNull();
    }

    // Found again as git describe finds it whenever what it is found from changes: a tag made,
    // light or annotated, deleted, packed, made beside those packed, deleted once packed, moved,
    // and a commit made, the side branch merged, whose tag it then reaches.
    [Test]
    public async Task DescribesAsGitDoesAsTagsAndCommitsChange()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var initial = GitRun.Output(repo, "rev-parse", "HEAD");

        // A hundred seconds apart, so which is walked first is as each was made.
        var time = 2_000_000_000L;
        void Run(params string[] arguments)
        {
            time += 100;
            var environment = new Dictionary<string, string>
            {
                ["GIT_AUTHOR_DATE"] = $"{time} +0000",
                ["GIT_COMMITTER_DATE"] = $"{time} +0000"
            };
            var result = GitRun.Run(repo, environment, null, arguments);
            if (!result.Succeeded)
            {
                throw new(result.Error);
            }
        }

        void Commit(string file)
        {
            File.WriteAllText(Path.Combine(repo, file), file);
            CodeCommandsTests.Scratch.Git(repo, "add", file);
            Run("commit", "-q", "-m", file);
        }

        Commit("main1.txt");
        Commit("main2.txt");
        Commit("main3.txt");
        Run("switch", "-q", "-c", "side", initial);
        Commit("side.txt");
        Run("tag", "side-light");
        Run("switch", "-q", "main");

        var found = new List<string?>();
        async Task Agree() =>
            found.Add((await GitRun.Agree(repo)).Tag);

        await Agree();
        await Agree();
        Run("tag", "older", "HEAD~2");
        await Agree();
        Run("tag", "-a", "newer", "-m", "Newer", "HEAD~1");
        await Agree();
        Run("tag", "-d", "newer");
        await Agree();
        Run("pack-refs", "--all");
        await Agree();
        Run("tag", "-a", "beside", "-m", "Beside", "HEAD~1");
        await Agree();
        Run("tag", "-d", "beside");
        await Agree();
        Run("tag", "-d", "older");
        await Agree();
        Run("tag", "-a", "moved", "-m", "Moved", "HEAD~2");
        Run("tag", "near", "HEAD~1");
        await Agree();
        Run("tag", "-f", "near", initial);
        await Agree();
        Commit("main4.txt");
        await Agree();
        Run("merge", "-q", "--no-ff", "-m", "Merge", "side");
        await Agree();

        await Assert.That(found)
            .IsEquivalentTo(
                [null, null, "older", "newer", "older", "older", "beside", "older", null, "near", "moved", "moved", "side-light"],
                CollectionOrdering.Matching);
    }

    // What a loose annotated tag is of is read once, not again on each read after: with a commit
    // made since, the tag is found again without its object, gone here, as git never could.
    [Test]
    public async Task PeelsALooseTagOnce()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "tag", "-a", "annotated", "-m", "Annotated");
        var before = (await GitRun.Agree(repo)).Tag;
        var tag = GitRun.Output(repo, "rev-parse", "refs/tags/annotated");
        var file = Path.Combine(repo, ".git", "objects", tag[..2], tag[2..]);
        File.SetAttributes(file, FileAttributes.Normal);
        File.Delete(file);
        Chain(repo, Dated(1, 1_600_000_000));

        var after = InProcessState.FromFiles(repo, Cancel.None)?.Tag;

        await Assert.That(before).IsEqualTo("annotated");
        await Assert.That(after).IsEqualTo("annotated");
    }

    // A tag that is corrupt, of an object not there, or of tags thirty-three deep, past where they
    // are followed here, leaves the repository to git.
    [Test]
    [Arguments("corrupt")]
    [Arguments("missing")]
    [Arguments("deep")]
    public async Task LeavesTagsItCantFollowToGit(string kind)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        switch (kind)
        {
            case "corrupt":
                var corrupt = GitRun.WriteObject(repo, "tag", "not a tag at all\n");
                await File.WriteAllTextAsync(Path.Combine(repo, ".git", "refs", "tags", "corrupt"), corrupt + "\n");
                break;
            case "missing":
                await File.WriteAllTextAsync(Path.Combine(repo, ".git", "refs", "tags", "missing"), "0123456789abcdef0123456789abcdef01234567\n");
                break;
            case "deep":
                var target = GitRun.Output(repo, "rev-parse", "HEAD");
                for (var depth = 0; depth < 33; depth++)
                {
                    target = GitRun.WriteObject(repo, "tag", $"object {target}\ntype {(depth == 0 ? "commit" : "tag")}\ntag t{depth}\ntagger T <t@example.com> 1600000000 +0000\n\nDeep\n");
                }

                await File.WriteAllTextAsync(Path.Combine(repo, ".git", "refs", "tags", "deep"), target + "\n");
                break;
        }

        await Assert.That(InProcessState.FromFiles(repo, Cancel.None)).IsNull();
    }

    // Ahead and behind, and the commits not pushed, where both sides have merged branches of their
    // own since they parted, some commits dated before those they follow.
    [Test]
    public async Task CountsHowFarBranchesAreApartAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var other = scratch.Clone("Repo", "Other");

        static void Work(string where, string name, int time)
        {
            foreach (var branch in new[] { $"{name}-a", $"{name}-b" })
            {
                CodeCommandsTests.Scratch.Git(where, "switch", "-q", "-c", branch, "main");
                File.WriteAllText(Path.Combine(where, $"{branch}.txt"), branch);
                CodeCommandsTests.Scratch.Git(where, "add", ".");
                var environment = new Dictionary<string, string>
                {
                    ["GIT_COMMITTER_DATE"] = $"{1_600_000_000 + time} +0000"
                };
                GitRun.Run(where, environment, null, "commit", "-q", "-m", branch);
                time -= 100;
            }

            CodeCommandsTests.Scratch.Git(where, "switch", "-q", "main");
            CodeCommandsTests.Scratch.Git(where, "merge", "-q", "--no-ff", "-m", $"{name} a", $"{name}-a");
            CodeCommandsTests.Scratch.Git(where, "merge", "-q", "--no-ff", "-m", $"{name} b", $"{name}-b");
        }

        Work(other, "theirs", 5000);
        CodeCommandsTests.Scratch.Git(other, "push", "-q");
        Work(repo, "mine", 3000);
        CodeCommandsTests.Scratch.Git(repo, "fetch", "-q");

        var state = await GitRun.Agree(repo);

        await Assert.That((state.Ahead, state.Behind)).IsEqualTo((4, 4));
        await Assert.That(InProcessHistory.Unpushed(repo, Cancel.None)!.Order()).IsEquivalentTo(GitHistory.Unpushed(repo, Cancel.None).Order(), CollectionOrdering.Matching);
    }

    // Ahead and behind where commits are dated before their parents, as a rebase or a clock out
    // of step leaves them: Z on base and dated after it, Y on Z and dated before both, the merge
    // of Y and Z, and upstream's commit on Y, dated before Y. Taken by date, Z and base are
    // taken as the merge's alone, and Y is found to be upstream's too only once nothing else of
    // interest is left to take, so Z waits to be taken again, and base, upstream's too for git,
    // counted as ahead. Where the merge is of Y and W instead, W on base and dated after it, and
    // Z is dated before base, Z waits without ever having been taken. With a commit graph and
    // without.
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CountsHowFarApartWithCommitsDatedBeforeTheirParents(bool zNeverTaken, bool graph)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tree = GitRun.Output(repo, "rev-parse", "HEAD^{tree}");
        string Commit(string subject, int time, params string[] parents)
        {
            var body = new StringBuilder($"tree {tree}\n");
            foreach (var parent in parents)
            {
                body.Append($"parent {parent}\n");
            }

            var when = 1_600_000_000 + time;
            body.Append($"author A <a@example.com> {when} +0000\ncommitter C <c@example.com> {when} +0000\n\n{subject}\n");
            return GitRun.WriteObject(repo, "commit", body.ToString());
        }

        var baseCommit = Commit("base", 10);
        string head;
        string upstream;
        int ahead;
        if (zNeverTaken)
        {
            var commitZ = Commit("Z", 1, baseCommit);
            var commitY = Commit("Y", 5, commitZ);
            var commitW = Commit("W", 30, baseCommit);
            head = Commit("Merge", 40, commitY, commitW);
            upstream = Commit("Upstream", 50, commitY);
            ahead = 2;
        }
        else
        {
            var commitZ = Commit("Z", 30, baseCommit);
            var commitY = Commit("Y", 5, commitZ);
            head = Commit("Merge", 40, commitY, commitZ);
            upstream = Commit("Upstream", 3, commitY);
            ahead = 1;
        }

        GitRun.Output(repo, "update-ref", "refs/heads/main", head);
        GitRun.Output(repo, "update-ref", "refs/remotes/origin/main", upstream);
        if (graph)
        {
            GitRun.Output(repo, "commit-graph", "write", "--reachable");
            await Assert.That(File.Exists(Path.Combine(repo, ".git", "objects", "info", "commit-graph"))).IsTrue();
        }

        var state = await GitRun.Agree(repo);

        await Assert.That(GitRun.Output(repo, "rev-list", "--left-right", "--count", "HEAD...@{u}")).IsEqualTo($"{ahead}\t1");
        await Assert.That((state.Ahead, state.Behind)).IsEqualTo((ahead, 1));
        await Assert.That(InProcessHistory.Unpushed(repo, Cancel.None)!.Order()).IsEquivalentTo(GitHistory.Unpushed(repo, Cancel.None).Order(), CollectionOrdering.Matching);
    }
}
