// The git panes, on the right edge of the window, as the Windows head has them: Changes, for what
// is uncommitted, and History, for the branch's commits. They share the one place as tabs along
// its top, and what each says of a repository is read off the main thread, again whenever the
// folder shown is.

sealed partial class Browser
{
    const float paneTabsHeight = 30;
    const float paneRowHeight = 24;
    const float commitRowHeight = 40;
    const int changesScroller = 4;
    const int historyScroller = 5;
    const int commitFilesScroller = 6;

    public enum GitPane
    {
        None,
        Changes,
        History
    }

    // How much room there is beside the sidebar for Changes to show without being asked for:
    // enough for the rows to still have over half of it.
    const float roomForOffered = 700;

    // The pane asked for, or none.
    GitPane paneAsked;

    /// <summary>
    /// Whether Changes shows by itself in a repository, until it is put away, as the windows of
    /// Lode running have it: who has just made a repository, with nothing committed yet, sees
    /// what is to be. Not a window on its own, as a test of one is.
    /// </summary>
    public bool OffersChanges { get; set; }

    /// <summary>
    /// The pane shown, for whichever tab is in front: the one asked for, or Changes, in a
    /// repository, where there is room for it beside the rows.
    /// </summary>
    public GitPane Pane
    {
        get
        {
            if (paneAsked == GitPane.None &&
                Size.Width - ListLeft < roomForOffered)
            {
                return GitPane.None;
            }

            return PaneToRead;
        }
    }

    // The pane shown, were there room for it: read for even where there isn't, as the window can
    // be made wider without anything being read again.
    GitPane PaneToRead
    {
        get
        {
            if (paneAsked == GitPane.None &&
                OffersChanges &&
                !settings.GitPanePutAway &&
                Tabs.Count > 0 &&
                Tab is {Found: null, Git.Repo: not null})
            {
                return GitPane.Changes;
            }

            return paneAsked;
        }
    }

    // A pane asked for, or, with none, put away, which is kept: Changes put away doesn't come
    // back by itself, in this repository or another, until a pane is asked for again.
    void AskForPane(GitPane pane)
    {
        paneAsked = pane;
        var away = pane == GitPane.None;
        if (settings.GitPanePutAway != away)
        {
            settings.GitPanePutAway = away;
            settings.Save();
        }

        Dirty = true;
    }

    /// <summary>
    /// What the panes last read of a repository, and where each was left in it: kept for each
    /// while Lode runs, so going to another repository and back loses none of it.
    /// </summary>
    sealed class RepoPanes
    {
        public GitChanges Changes { get; set; } = GitChanges.Empty;

        public bool ChangesRead { get; set; }

        public IReadOnlyList<GitStashes.Stash> Stashes { get; set; } = [];

        public bool StashesShown { get; set; }

        /// <summary>
        /// The first line of Changes shown: whole lines are scrolled, so none is cut.
        /// </summary>
        public int ChangesFirst { get; set; }

        /// <summary>
        /// The files of Changes picked, by their paths.
        /// </summary>
        public HashSet<string> PickedPaths { get; } = new(StringComparer.Ordinal);

        /// <summary>
        /// The file of Changes the keyboard is on, whose diff is shown, and the one a run of
        /// them picked with Shift is from.
        /// </summary>
        public string? FocusPath { get; set; }

        public string? AnchorPath { get; set; }

        /// <summary>
        /// How many lines of Changes fitted when it was last drawn: what a file is brought into
        /// view by.
        /// </summary>
        public int ChangesFit { get; set; }

        /// <summary>
        /// The diff shown in place of the rows: of the file picked in Changes, or of one the
        /// commit picked in History changed.
        /// </summary>
        public DiffShown? Diff { get; set; }

        public List<GitCommit> Commits { get; set; } = [];

        public bool HistoryRead { get; set; }

        /// <summary>
        /// Whether the branch's first commit has been read, so there are no more to read.
        /// </summary>
        public bool AllCommits { get; set; }

        public bool ReadingMore { get; set; }

        public HashSet<string> Unpushed { get; set; } = [];

        /// <summary>
        /// Whether the branch tracks none and no remote's branch has its last commit: its
        /// commits are then not pushed, though none is ahead of anything.
        /// </summary>
        public bool NeverPushed { get; set; }

        /// <summary>
        /// Whether the co-authors box was asked for. It is shown too for as long as it says
        /// anything.
        /// </summary>
        public bool CoAuthoring { get; set; }

        /// <summary>
        /// Who has committed to the repository lately, to suggest as co-authors. Null until
        /// they are read.
        /// </summary>
        public IReadOnlyList<CoAuthors.Author>? Authors { get; set; }

        public bool AuthorsAsked { get; set; }

        /// <summary>
        /// Which of the authors suggested is lit, and whether Escape put the suggestions away.
        /// </summary>
        public int Suggested { get; set; }

        public bool SuggestionsHidden { get; set; }

        public int HistoryFirst { get; set; }

        public GitCommit? Picked { get; set; }

        /// <summary>
        /// The files the commit picked changed. Null while they are being read.
        /// </summary>
        public List<Change>? PickedFiles { get; set; }

        public int FilesFirst { get; set; }

        // Counts the reads asked for, so what one found is dropped where another was asked
        // for since.
        public int Asked { get; set; }

        public float Wheel { get; set; }
    }

    Dictionary<string, RepoPanes> repoPanes = new(StringComparer.OrdinalIgnoreCase);

    RepoPanes PanesOf(string repo)
    {
        if (!repoPanes.TryGetValue(repo, out var found))
        {
            found = new();
            repoPanes[repo] = found;
        }

        return found;
    }

    /// <summary>
    /// How wide the pane is: under half the room beside the places, where the rows are left
    /// enough to read, and otherwise all of it, in place of the rows.
    /// </summary>
    float PaneWidth
    {
        get
        {
            // None beside the settings, nor beside what Find in Files found, which is of no
            // one repository.
            if (Pane == GitPane.None ||
                ShowingOptions ||
                Tab.Found != null)
            {
                return 0;
            }

            var room = Math.Max(0, Size.Width - ListLeft);
            if (room < 520)
            {
                return room;
            }

            return (float) Math.Round(Math.Clamp(room * 0.42f, 280, 420));
        }
    }

    public RectangleF PaneBounds
    {
        get
        {
            var width = PaneWidth;
            return new(Size.Width - width, Top, width, Math.Max(0, Size.Height - Top - statusHeight - BottomHeight));
        }
    }

    /// <summary>
    /// Shows a pane, or, asked for the one showing, puts it away.
    /// </summary>
    void ShowPane(GitPane pane)
    {
        if (Pane == pane)
        {
            AskForPane(GitPane.None);
            return;
        }

        AskForPane(pane);
        ShowingOptions = false;

        // Asked for, the keys are for it: down picks the first file.
        paneKeys = true;
        ReadPane(Tab);
    }

    /// <summary>
    /// Reads what the pane shown says of the repository the tab in front is in. Asked for
    /// whenever the tab's folder is read, a pane is shown, or another tab comes to the front.
    /// </summary>
    void ReadPane(BrowserTab tab)
    {
        if (Tabs.Count == 0 ||
            tab != Tab ||
            tab.Git.Repo is not { } repo)
        {
            return;
        }

        var pane = PaneToRead;
        if (pane == GitPane.None)
        {
            return;
        }

        if (pane == GitPane.Changes)
        {
            ReadChanges(repo);
            return;
        }

        ReadHistory(repo);
    }

    void DrawPane(Canvas canvas, BrowserTab tab)
    {
        var bounds = PaneBounds;
        if (bounds.Width < 1)
        {
            return;
        }

        var palette = Palette;
        canvas.Fill(bounds, palette.Background);
        var content = new RectangleF(bounds.X, bounds.Y + paneTabsHeight, bounds.Width, Math.Max(0, bounds.Height - paneTabsHeight));
        var count = 0;
        if (tab.Git.Repo is { } repo)
        {
            var state = PanesOf(repo);
            count = state.Changes.Files.Count;
            if (Pane == GitPane.Changes)
            {
                DrawChanges(canvas, repo, state, content);
            }
            else
            {
                DrawHistory(canvas, repo, state, content);
            }
        }
        else
        {
            canvas.Text(new(content.X + 16, content.Y + 30, content.Width - 32, 24), $"“{tab.Title}” isn’t in a git repository", palette.Dim, flags: ItemFlags.Center);
        }

        DrawPaneTabs(canvas, bounds, count);
        canvas.Fill(new(bounds.X, bounds.Y, 1, bounds.Height), palette.Edge);
        hits.Add(new(bounds, HitKind.Pane));
    }

    void DrawPaneTabs(Canvas canvas, RectangleF bounds, int changed)
    {
        var palette = Palette;
        var strip = new RectangleF(bounds.X, bounds.Y, bounds.Width, paneTabsHeight);
        canvas.Fill(strip, palette.Chrome);
        canvas.Fill(new(strip.X, strip.Bottom - 1, strip.Width, 1), palette.Edge);
        var changes = "Changes";
        if (changed > 0)
        {
            changes = $"Changes ({changed:N0})";
        }

        var x = strip.X + 8;
        x = PaneTab(canvas, x, strip, changes, GitPane.Changes);
        PaneTab(canvas, x, strip, "History", GitPane.History);

        var close = new RectangleF(strip.Right - 26, strip.Y + 6.5f, 20, 20);
        if (Hovered(close))
        {
            canvas.Fill(close, palette.Hover, 4);
        }

        canvas.Symbol(RectangleF.Inflate(close, -5, -5), "xmark", palette.Dim);
        hits.Add(new(close, HitKind.PaneClose));
    }

    float PaneTab(Canvas canvas, float x, RectangleF strip, string text, GitPane pane)
    {
        var palette = Palette;
        var shown = Pane == pane;
        var font = shown ? FontRole.Bold : FontRole.Body;
        var width = head.Width(text, font) + 24;
        var bounds = new RectangleF(x, strip.Y + 3, width, strip.Height - 3);
        if (shown)
        {
            canvas.Fill(bounds, palette.Background, 5);
        }
        else if (Hovered(bounds))
        {
            canvas.Fill(bounds, palette.Hover, 5);
        }

        canvas.Text(bounds, text, shown ? palette.Text : palette.Dim, font, ItemFlags.Center);
        hits.Add(new(bounds, HitKind.PaneTab, (int) pane));
        return x + width + 4;
    }

    // A button of a pane: lit where it is the one Return would press, were there a key for it.
    void PaneButton(Canvas canvas, RectangleF bounds, string text, bool main, bool enabled, Hit hit)
    {
        var palette = Palette;
        var hovered = enabled && Hovered(bounds);
        if (main && enabled)
        {
            canvas.Fill(bounds, hovered ? palette.Selection : palette.Accent, 6);
            canvas.Text(bounds, text, palette.SelectedText, flags: ItemFlags.Center);
        }
        else
        {
            canvas.Fill(bounds, hovered ? palette.Hover : palette.Chrome, 6);
            canvas.Stroke(bounds, palette.Edge, 6);
            canvas.Text(bounds, text, enabled ? palette.Text : palette.Dim, flags: ItemFlags.Center);
        }

        if (enabled)
        {
            hits.Add(hit with
            {
                Bounds = bounds
            });
        }
    }

    void ClickPane(Hit hit, InputEvent input)
    {
        switch (hit.Kind)
        {
            case HitKind.PaneTab:
                if (Pane != (GitPane) hit.Index)
                {
                    ShowPane((GitPane) hit.Index);
                }

                return;
            case HitKind.PaneClose:
                AskForPane(GitPane.None);
                return;
            case HitKind.Pane:
                return;
        }

        if (Tab.Git.Repo is not { } repo)
        {
            return;
        }

        var state = PanesOf(repo);
        if (!ClickChanges(repo, state, hit, input))
        {
            ClickHistory(repo, state, hit);
        }
    }

    void PaneMenu(Hit hit, InputEvent input)
    {
        if (Tab.Git.Repo is not { } repo)
        {
            return;
        }

        var state = PanesOf(repo);
        switch (hit.Item)
        {
            case Change change when hit.Kind is HitKind.PaneLine or HitKind.PaneTick:
                // On one of several picked the menu is for them all, and on another for it alone.
                if (!state.PickedPaths.Contains(change.Path))
                {
                    PickChange(state, change.Path);
                }

                var picked = PickedChanges(state);
                if (picked.Select(_ => _.Path).Distinct().Count() > 1)
                {
                    SeveralChangesMenu(repo, state, picked, input);
                }
                else
                {
                    ChangeMenu(repo, state, change, input);
                }

                break;
            case GitStashes.Stash stash:
                StashMenu(repo, state, stash, input);
                break;
            case GitCommit commit:
                CommitMenu(repo, state, commit, input);
                break;
            default:
                if (hit.Kind == HitKind.PaneTickAll)
                {
                    AllChangesMenu(repo, state, input);
                }

                break;
        }
    }

    // A wheel over the pane scrolls what the pointer is over, by whole lines.
    bool WheelPane(InputEvent input, float lines)
    {
        var bounds = PaneBounds;
        if (bounds.Width < 1 ||
            !bounds.Contains(input.X, input.Y))
        {
            return false;
        }

        if (Tab.Git.Repo is not { } repo)
        {
            return true;
        }

        var state = PanesOf(repo);
        var height = paneRowHeight;
        var overFiles = Pane == GitPane.History && CommitFilesArea(state, PaneContent).Contains(input.X, input.Y);
        if (Pane == GitPane.History &&
            !overFiles)
        {
            height = commitRowHeight;
        }

        state.Wheel += lines;
        var rows = (int) (state.Wheel / height);
        state.Wheel -= rows * height;
        if (rows == 0)
        {
            return true;
        }

        if (Pane == GitPane.Changes)
        {
            state.ChangesFirst += rows;
        }
        else if (overFiles)
        {
            state.FilesFirst += rows;
        }
        else
        {
            state.HistoryFirst += rows;
        }

        return true;
    }

    RectangleF PaneContent
    {
        get
        {
            var bounds = PaneBounds;
            return new(bounds.X, bounds.Y + paneTabsHeight, bounds.Width, Math.Max(0, bounds.Height - paneTabsHeight));
        }
    }

    bool ScrollPaneTo(int scroller, int value)
    {
        if (scroller is not (changesScroller or historyScroller or commitFilesScroller))
        {
            return false;
        }

        if (Tab.Git.Repo is not { } repo)
        {
            return true;
        }

        var state = PanesOf(repo);
        switch (scroller)
        {
            case changesScroller:
                state.ChangesFirst = (int) Math.Round(value / paneRowHeight);
                break;
            case historyScroller:
                state.HistoryFirst = (int) Math.Round(value / commitRowHeight);
                break;
            default:
                state.FilesFirst = (int) Math.Round(value / paneRowHeight);
                break;
        }

        return true;
    }

    // The mark of what happened to a file, in its colour, as the Git column says it.
    void DrawChangeMark(Canvas canvas, RectangleF row, float x, Change change, bool selected)
    {
        var palette = Palette;
        var colour = selected ? palette.SelectedText : palette.Of(change.Kind);
        canvas.Text(new(x, row.Y, 16, row.Height), GitCells.LetterOf(change.Kind), colour, FontRole.Bold, ItemFlags.Center);
    }

    static string PathText(Change change)
    {
        if (change.OldPath is { } old)
        {
            return $"{old} → {change.Path}";
        }

        return change.Path;
    }
}
