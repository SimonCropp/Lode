// The History pane: the commits of the branch checked out, newest first, read a page at a time
// as the list nears its end, and under them the files the commit picked changed. Read by the
// core, in process where it can, as the Windows head's is.

sealed partial class Browser
{
    const float commitHeadHeight = 46;

    const int commitCopySha = 1;
    const int commitCopyMessage = 2;
    const int commitBranch = 3;
    const int commitCheckout = 4;
    const int commitView = 5;
    const int commitAmend = 6;
    const int commitPush = 7;

    void ReadHistory(string repo)
    {
        var state = PanesOf(repo);
        var asked = ++state.Asked;

        // As many as were listed, so a list scrolled a long way down stays where it was.
        var count = Math.Max(GitHistory.Page, state.Commits.Count);
        Read(
            () => (Commits: InProcessHistory.ReadFaster(repo, 0, count, Cancel.None), Unpushed: InProcessHistory.UnpushedFaster(repo, Cancel.None), NeverPushed: GitHistory.NeverPushed(repo, Cancel.None)),
            read =>
            {
                if (state.Asked != asked)
                {
                    return;
                }

                state.Commits = read.Commits ?? [];
                state.AllCommits = state.Commits.Count < count;
                state.Unpushed = read.Unpushed;
                state.NeverPushed = read.NeverPushed;
                state.HistoryRead = true;
                state.ReadingMore = false;

                // The commit picked stays picked while it is still on the branch.
                if (state.Picked is { } picked &&
                    state.Commits.All(_ => _.Sha != picked.Sha))
                {
                    state.Picked = null;
                    state.PickedFiles = null;
                }

                Dirty = true;
            });
    }

    // The next page, asked for as the list is drawn near its end.
    void ReadMoreHistory(string repo, RepoPanes state)
    {
        if (state.AllCommits ||
            state.ReadingMore ||
            !state.HistoryRead)
        {
            return;
        }

        state.ReadingMore = true;
        var asked = state.Asked;
        var skip = state.Commits.Count;
        Read(
            () => InProcessHistory.ReadFaster(repo, skip, GitHistory.Page, Cancel.None),
            more =>
            {
                // Read afresh meanwhile: that read has them all, or will ask again.
                if (state.Asked != asked ||
                    state.Commits.Count != skip)
                {
                    return;
                }

                state.ReadingMore = false;
                if (more == null ||
                    more.Count < GitHistory.Page)
                {
                    state.AllCommits = true;
                }

                if (more != null)
                {
                    state.Commits.AddRange(more);
                }

                Dirty = true;
            });
    }

    // Where the files of the commit picked go: the foot of the pane, as tall as they need up
    // to under half of it. Empty with none picked.
    static RectangleF CommitFilesArea(RepoPanes state, RectangleF content)
    {
        if (state.Picked == null)
        {
            return new(content.X, content.Bottom, content.Width, 0);
        }

        var files = state.PickedFiles?.Count ?? 1;
        var wanted = commitHeadHeight + Math.Max(1, files) * paneRowHeight;
        var most = commitHeadHeight + Math.Max(1, (int) ((content.Height * 0.45f - commitHeadHeight) / paneRowHeight)) * paneRowHeight;
        var height = Math.Min(wanted, most);
        return new(content.X, content.Bottom - height, content.Width, height);
    }

    void DrawHistory(Canvas canvas, string repo, RepoPanes state, RectangleF content)
    {
        var palette = Palette;
        var foot = CommitFilesArea(state, content);
        var area = new RectangleF(content.X, content.Y, content.Width, Math.Max(0, foot.Y - content.Y));
        var commits = state.Commits;
        if (commits.Count == 0)
        {
            var message = state.HistoryRead ? "No commits yet" : "Reading the commits…";
            canvas.Text(new(area.X + 16, area.Y + 30, area.Width - 32, 24), message, palette.Dim, flags: ItemFlags.Center);
        }

        var shown = Math.Max(0, (int) (area.Height / commitRowHeight));
        state.HistoryFirst = Math.Clamp(state.HistoryFirst, 0, Math.Max(0, commits.Count - shown));
        var scroller = commits.Count > shown ? head.ScrollerWidth : 0;
        var time = Now;
        var last = Math.Min(commits.Count, state.HistoryFirst + shown);
        for (var index = state.HistoryFirst; index < last; index++)
        {
            var row = new RectangleF(area.X + 1, area.Y + (index - state.HistoryFirst) * commitRowHeight, area.Width - 1 - scroller, commitRowHeight);
            DrawCommit(canvas, state, commits[index], row, time);
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                historyScroller,
                new(area.Right - scroller, area.Y, scroller, shown * commitRowHeight),
                (int) (state.HistoryFirst * commitRowHeight),
                (int) (shown * commitRowHeight),
                (int) (commits.Count * commitRowHeight)));
        }

        // Within a few rows of the last read: the next page is asked for.
        if (last >= commits.Count - 5)
        {
            ReadMoreHistory(repo, state);
        }

        if (state.Picked is { } picked)
        {
            DrawCommitFiles(canvas, state, picked, foot);
        }
    }

    void DrawCommit(Canvas canvas, RepoPanes state, GitCommit commit, RectangleF row, DateTimeOffset time)
    {
        var palette = Palette;
        var selected = state.Picked?.Sha == commit.Sha;
        var lit = RectangleF.Inflate(row, -4, -1);
        if (selected)
        {
            canvas.Fill(lit, palette.Selection, 5);
        }
        else if (Hovered(row))
        {
            canvas.Fill(lit, palette.Hover, 5);
        }

        var text = selected ? palette.SelectedText : palette.Text;
        var dim = selected ? palette.SelectedText : palette.Dim;
        var right = row.Right - 10;

        // An arrow for one not pushed yet.
        if (state.Unpushed.Contains(commit.Sha))
        {
            canvas.Symbol(new(right - 12, row.Y + 6, 12, 12), "arrow.up", selected ? palette.SelectedText : palette.Accent);
            right -= 18;
        }

        canvas.Text(new(row.X + 12, row.Y + 2, Math.Max(0, right - row.X - 12), 20), commit.Subject, text);
        var said = $"{commit.Author} · {GitBranches.Ago(commit.When, time)}";
        if (commit.Tags.Count > 0)
        {
            said = $"{said} · {string.Join(", ", commit.Tags)}";
        }

        canvas.Text(new(row.X + 12, row.Y + 20, Math.Max(0, row.Right - 10 - row.X - 12), 16), said, dim, FontRole.Small);
        hits.Add(new(row, HitKind.PaneLine, Item: commit));
    }

    void DrawCommitFiles(Canvas canvas, RepoPanes state, GitCommit commit, RectangleF foot)
    {
        var palette = Palette;
        canvas.Fill(foot, palette.Chrome);
        canvas.Fill(new(foot.X, foot.Y, foot.Width, 1), palette.Edge);
        canvas.Text(new(foot.X + 12, foot.Y + 4, foot.Width - 24, 20), commit.Subject, palette.Text, FontRole.Bold);
        var files = state.PickedFiles;
        var counted = "Reading the files…";
        if (files != null)
        {
            counted = GitState.CountOf(files.Count, "changed file");
        }

        canvas.Text(new(foot.X + 12, foot.Y + 24, foot.Width - 24, 16), $"{commit.ShortSha} · {commit.Author} · {Formatting.Modified(commit.When.LocalDateTime)} · {counted}", palette.Dim, FontRole.Small);
        if (files == null)
        {
            return;
        }

        var area = new RectangleF(foot.X, foot.Y + commitHeadHeight, foot.Width, Math.Max(0, foot.Height - commitHeadHeight));
        var shown = Math.Max(0, (int) (area.Height / paneRowHeight));
        state.FilesFirst = Math.Clamp(state.FilesFirst, 0, Math.Max(0, files.Count - shown));
        var scroller = files.Count > shown ? head.ScrollerWidth : 0;
        for (var index = state.FilesFirst; index < Math.Min(files.Count, state.FilesFirst + shown); index++)
        {
            var row = new RectangleF(area.X + 1, area.Y + (index - state.FilesFirst) * paneRowHeight, area.Width - 1 - scroller, paneRowHeight);
            if (Hovered(row))
            {
                canvas.Fill(RectangleF.Inflate(row, -4, -1), palette.Hover, 5);
            }

            DrawChangeMark(canvas, row, row.X + 10, files[index], false);
            canvas.Text(new(row.X + 32, row.Y, Math.Max(0, row.Width - 42), row.Height), PathText(files[index]), palette.Text, flags: ItemFlags.TruncateMiddle);
            hits.Add(new(row, HitKind.PaneFile, Item: files[index]));
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                commitFilesScroller,
                new(area.Right - scroller, area.Y, scroller, shown * paneRowHeight),
                (int) (state.FilesFirst * paneRowHeight),
                (int) (shown * paneRowHeight),
                (int) (files.Count * paneRowHeight)));
        }
    }

    void ClickHistory(string repo, RepoPanes state, Hit hit)
    {
        if (hit is {Kind: HitKind.PaneLine, Item: GitCommit commit})
        {
            PickCommit(repo, state, commit);
            return;
        }

        // A file of the commit picked: what the commit changed in it, in place of the rows.
        if (hit is {Kind: HitKind.PaneFile, Item: Change file} &&
            state.Picked is { } picked)
        {
            ShowDiff(repo, state, file, picked);
        }
    }

    // Picked again, a commit is let go, and its files put away.
    void PickCommit(string repo, RepoPanes state, GitCommit commit)
    {
        // The diff of a file of the commit picked before goes with it.
        if (state.Diff?.Commit != null)
        {
            state.Diff = null;
        }

        if (state.Picked?.Sha == commit.Sha)
        {
            state.Picked = null;
            state.PickedFiles = null;
            return;
        }

        state.Picked = commit;
        state.PickedFiles = null;
        state.FilesFirst = 0;
        Read(
            () => InProcessHistory.FilesOfFaster(repo, commit, Cancel.None),
            files =>
            {
                if (state.Picked?.Sha != commit.Sha)
                {
                    return;
                }

                state.PickedFiles = files ?? [];
                Dirty = true;
            });
    }

    void CommitMenu(string repo, RepoPanes state, GitCommit commit, InputEvent input)
    {
        if (state.Picked?.Sha != commit.Sha)
        {
            PickCommit(repo, state, commit);
        }

        var site = RemoteSite.OfRepo(repo);
        var items = new List<MenuEntry>
        {
            new(commitCopySha, "Copy SHA"),
            new(commitCopyMessage, "Copy Message"),
            MenuEntry.Line()
        };

        if (CanPush(state, commit))
        {
            items.Add(new(commitPush, "Push"));
        }

        // The last commit, while it isn't pushed, can be made again.
        if (CanRewrite(state, commit))
        {
            items.Add(new(commitAmend, "Amend Commit…"));
        }

        items.AddRange(
        [
            new(commitBranch, "Create Branch from Commit…"),
            new(commitCheckout, "Checkout Commit…")
        ]);
        if (site != null)
        {
            items.Add(MenuEntry.Line());
            items.Add(new(commitView, $"View on {site.Name}"));
        }

        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case commitCopySha:
                head.CopyText(commit.Sha);
                break;
            case commitCopyMessage:
                Read(
                    () => GitHistory.Message(repo, commit.Sha) ?? commit.Subject,
                    head.CopyText);
                break;
            case commitPush:
                PushCommits(repo);
                break;
            case commitAmend:
                AmendCommit(repo, commit);
                break;
            case commitBranch:
                BranchAt(repo, commit);
                break;
            case commitCheckout:
                CheckoutCommit(repo, commit);
                break;
            case commitView when site != null:
                head.Open(site.CommitUrl(commit.Sha));
                break;
        }
    }

    // One the branch tracked hasn't got, or, on a branch yet to be published, the last, the only
    // one known to be on no remote's branch.
    bool CanPush(RepoPanes state, GitCommit commit) =>
        state.Unpushed.Contains(commit.Sha) ||
        Tab.Git.State is {Unpublished: true} &&
        CanRewrite(state, commit);

    // What is committed, all of it, publishing a branch that tracks none. Nothing is asked, as
    // the Git menu's Push asks nothing of one repository with nothing to commit: what is
    // uncommitted stays so.
    void PushCommits(string repo) =>
        Git("Push", new([repo], repo), (progress, cancel) => CodeCommands.Push([repo], null, progress, cancel));

    void BranchAt(string repo, GitCommit commit)
    {
        var answer = head.Prompt(
            "Create Branch from Commit",
            $"A branch made at {commit.ShortSha}, “{commit.Subject}”, and switched to. What is uncommitted comes along.",
            "",
            "Create");
        if (answer?.Trim() is not {Length: > 0} name)
        {
            return;
        }

        GitIn("New branch", repo, cancel => GitBranches.Create(repo, name, cancel, commit.Sha));
    }

    // On no branch, which is said first: a commit made there is on none, and is lost to a
    // switch away unless a branch is made for it.
    void CheckoutCommit(string repo, GitCommit commit)
    {
        if (head.Ask(
                $"Check out {commit.ShortSha} on no branch?",
                $"“{commit.Subject}”. Commits made there are on no branch: make one from it to keep them, or switch back to a branch to leave.",
                ["Check Out", "Cancel"],
                false) != 0)
        {
            return;
        }

        GitIn("Checkout commit", repo, cancel => GitBranches.CheckoutCommit(repo, commit.Sha, cancel));
    }
}
