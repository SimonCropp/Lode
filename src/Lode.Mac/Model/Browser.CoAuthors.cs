// Who else wrote the commit, and the last commit amended. The co-authors are typed under the
// description, each Name <email>, or picked from the authors of the repository's history, which
// are suggested as a name is typed; each goes in the commit as a Co-authored-by trailer, as
// GitHub Desktop adds them. Amend Commit, in History, puts the last commit's message back to
// change, and the commit then goes in its place.

sealed partial class Browser
{
    const float coAuthorsHeight = 32;
    const float amendNoticeHeight = 38;
    const float suggestionHeight = 22;
    const int paneStopAmending = 3;
    const int paneCoAuthors = 4;

    // Where each part of the foot of Changes is.
    readonly record struct CommitFoot(RectangleF Bounds, RectangleF Summary, RectangleF Toggle, RectangleF Description, RectangleF? CoAuthors, RectangleF? Notice, RectangleF Button);

    /// <summary>
    /// Whether the commit goes in place of the last, as Amend Commit asked: never part way
    /// through a merge, a rebase or a cherry-pick, which only going on with it can finish.
    /// </summary>
    static bool Amending(string repo, GitChanges changes) =>
        CommitDrafts.Of(repo).Amending != null &&
        changes is {Merging: false, Rebasing: null, CherryPicking: null};

    // The co-authors box is there once it is asked for, and for as long as it says anything.
    static bool ShowsCoAuthors(string repo, RepoPanes state) =>
        state.CoAuthoring ||
        CommitDrafts.Of(repo).CoAuthors.Length > 0;

    static CommitFoot FootOf(string repo, RepoPanes state, RectangleF content)
    {
        var coAuthoring = ShowsCoAuthors(repo, state);
        var amending = Amending(repo, state.Changes);
        var height = commitFootHeight;
        if (coAuthoring)
        {
            height += coAuthorsHeight;
        }

        if (amending)
        {
            height += amendNoticeHeight + 6;
        }

        var foot = new RectangleF(content.X, content.Bottom - height, content.Width, height);
        var wide = foot.Width - 20;
        var summary = new RectangleF(foot.X + 10, foot.Y + 9, Math.Max(40, wide - 32), 26);
        var toggle = new RectangleF(summary.Right + 6, summary.Y, 26, 26);
        var description = new RectangleF(summary.X, summary.Bottom + 6, wide, 62);
        var y = description.Bottom;
        RectangleF? coAuthors = null;
        if (coAuthoring)
        {
            coAuthors = new RectangleF(summary.X, y + 6, wide, 26);
            y += coAuthorsHeight;
        }

        RectangleF? notice = null;
        if (amending)
        {
            notice = new RectangleF(summary.X, y + 7, wide, amendNoticeHeight);
            y += amendNoticeHeight + 6;
        }

        return new(foot, summary, toggle, description, coAuthors, notice, new(summary.X, y + 7, wide, 27));
    }

    // The authors suggested for what is being typed at the end of the co-authors box, and where
    // in it that starts and ends: none once Escape put them away, until something more is typed.
    (int Start, int End, IReadOnlyList<CoAuthors.Author> Matches) Suggesting(string repo, RepoPanes state)
    {
        if (TypingIn != Typing.CoAuthors ||
            state.SuggestionsHidden ||
            state.Authors is not { } authors)
        {
            return (0, 0, []);
        }

        var text = CommitDrafts.Of(repo).CoAuthors;
        return CoAuthors.Suggest(authors, text, text.Length);
    }

    // The suggestions go up from the co-authors box, over the description and the summary:
    // their places, the best match nearest the box. Said before anything under them is drawn,
    // so a press on one is its own, and drawn after, over it all.
    List<(RectangleF Bounds, CoAuthors.Author Author)> SuggestionRows(string repo, RepoPanes state, CommitFoot foot)
    {
        var rows = new List<(RectangleF, CoAuthors.Author)>();
        if (foot.CoAuthors is not { } box)
        {
            return rows;
        }

        var (_, _, matches) = Suggesting(repo, state);
        var y = box.Y - 4;
        foreach (var author in matches)
        {
            y -= suggestionHeight;
            rows.Add((new(box.X, y, box.Width, suggestionHeight), author));
        }

        return rows;
    }

    // What the suggestions are on: from just over the last of them to just under the first.
    static RectangleF SuggestionsPanel(List<(RectangleF Bounds, CoAuthors.Author Author)> rows)
    {
        var first = rows[0].Bounds;
        var last = rows[^1].Bounds;
        return new(first.X, last.Y - 3, first.Width, first.Bottom - last.Y + 6);
    }

    void DrawSuggestions(Canvas canvas, RepoPanes state, List<(RectangleF Bounds, CoAuthors.Author Author)> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var palette = Palette;
        var panel = SuggestionsPanel(rows);
        canvas.Fill(panel, palette.Background, 6);
        canvas.Stroke(panel, palette.Edge, 6);
        var picked = Math.Clamp(state.Suggested, 0, rows.Count - 1);
        for (var index = 0; index < rows.Count; index++)
        {
            var (bounds, author) = rows[index];
            var color = palette.Text;
            var dim = palette.Dim;
            if (index == picked)
            {
                canvas.Fill(RectangleF.Inflate(bounds, -3, 0), palette.Selection, 4);
                color = palette.SelectedText;
                dim = palette.SelectedText;
            }
            else if (Hovered(bounds))
            {
                canvas.Fill(RectangleF.Inflate(bounds, -3, 0), palette.Hover, 4);
            }

            var name = Math.Min(head.Width(author.Name, FontRole.Body) + 2, bounds.Width - 20);
            canvas.Text(new(bounds.X + 10, bounds.Y, name, bounds.Height), author.Name, color);
            canvas.Text(new(bounds.X + 18 + name, bounds.Y, Math.Max(0, bounds.Right - bounds.X - 28 - name), bounds.Height), author.Email, dim, FontRole.Small);
        }
    }

    /// <param name="suggestions">
    /// Where the suggestions start, which are drawn over the foot after it. Null with none.
    /// </param>
    void DrawCommitFoot(Canvas canvas, string repo, RepoPanes state, CommitFoot foot, float? suggestions)
    {
        var palette = Palette;
        var changes = state.Changes;
        var draft = CommitDrafts.Of(repo);
        canvas.Fill(foot.Bounds, palette.Chrome);
        canvas.Fill(new(foot.Bounds.X, foot.Bounds.Y, foot.Bounds.Width, 1), palette.Edge);

        // The commit's summary, a line, and under it whatever more it says, of as many as wanted.
        // Part way through a merge the summary box says the one git wrote, which goes in where
        // nothing is typed over it. Under the suggestions both are drawn as any text is: the
        // platform's boxes would be over them.
        suggestionsTop = suggestions;
        DrawBox(canvas, foot.Summary, Typing.Summary, changes.MergeSummary ?? "Summary (required)");
        DrawBox(canvas, foot.Description, Typing.Description, "Description", multiline: true);
        suggestionsTop = null;

        // Beside the summary, what shows the co-authors box, lit while it is shown.
        var shown = foot.CoAuthors != null;
        if (shown)
        {
            canvas.Fill(foot.Toggle, palette.Accent, 6);
        }
        else
        {
            if (Hovered(foot.Toggle))
            {
                canvas.Fill(foot.Toggle, palette.Hover, 6);
            }

            canvas.Stroke(foot.Toggle, palette.Edge, 6);
        }

        var ink = palette.Dim;
        var tip = "Add co-authors";
        if (shown)
        {
            ink = palette.SelectedText;
            tip = "The co-authors go in the commit: clear them to hide them";
            if (draft.CoAuthors.Length == 0)
            {
                tip = "Hide the co-authors";
            }
        }

        canvas.Symbol(RectangleF.Inflate(foot.Toggle, -6, -6), "person.badge.plus", ink);
        canvas.Tip(foot.Toggle, tip);
        hits.Add(new(foot.Toggle, HitKind.PaneButton, paneCoAuthors));

        if (foot.CoAuthors is { } box)
        {
            DrawBox(canvas, box, Typing.CoAuthors, "Co-authors: Name <email>, …");

            // One typed that isn't Name <email> yet holds the commit back, and says so.
            if (CoAuthors.Parse(draft.CoAuthors) == null)
            {
                canvas.Stroke(box, palette.Deleted, 6);
                canvas.Tip(box, "Each co-author is Name <email>, apart by commas");
            }
        }

        var label = CommitText(changes);
        if (foot.Notice is { } notice)
        {
            // As GitHub Desktop says it over its button.
            label = "Amend Last Commit";
            canvas.Text(new(notice.X, notice.Y, notice.Width, 17), "Your changes will modify your most recent commit.", palette.Dim, FontRole.Small);
            var stop = "Stop Amending";
            var width = head.Width(stop, FontRole.Small) + 4;
            var link = new RectangleF(notice.X, notice.Y + 18, width, 17);
            canvas.Text(link, stop, palette.Accent, FontRole.Small);
            canvas.Text(new(link.Right + 2, link.Y, Math.Max(0, notice.Right - link.Right - 2), 17), "to make them a new commit.", palette.Dim, FontRole.Small);
            canvas.Tip(link, "The commit is a new one again, with what is typed kept");
            hits.Add(new(link, HitKind.PaneButton, paneStopAmending));
        }

        PaneButton(canvas, foot.Button, label, true, CanCommit(repo, changes), new(default, HitKind.PaneCommit));
    }

    // Where the suggestions start, while the summary and description are drawn under them.
    float? suggestionsTop;

    // A line of a box that the suggestions cover part of is not drawn, where it would be cut
    // along its length: one clear of them is, and one they cover whole is not seen either way.
    bool ClearOfSuggestions(RectangleF line) =>
        suggestionsTop is not { } top ||
        line.Bottom <= top;

    void ToggleCoAuthors(string repo, RepoPanes state)
    {
        if (ShowsCoAuthors(repo, state) &&
            CommitDrafts.Of(repo).CoAuthors.Length == 0)
        {
            state.CoAuthoring = false;
            if (TypingIn == Typing.CoAuthors)
            {
                TypingIn = Typing.Rows;
            }

            return;
        }

        state.CoAuthoring = true;
        state.SuggestionsHidden = false;
        TypingIn = Typing.CoAuthors;
        ReadAuthors(repo, state);
    }

    // Who has committed to the repository lately, to suggest: read the once, as the box is
    // first shown or typed in.
    void ReadAuthors(string repo, RepoPanes state)
    {
        if (state.AuthorsAsked)
        {
            return;
        }

        state.AuthorsAsked = true;
        Read(
            () => CoAuthors.Read(repo, Cancel.None),
            authors =>
            {
                state.Authors = authors;
                Dirty = true;
            });
    }

    void CoAuthorsTyped(string repo, string text)
    {
        var state = PanesOf(repo);
        var draft = CommitDrafts.Of(repo);
        CommitDrafts.SetMessage(repo, draft.Summary, draft.Description, text);
        state.SuggestionsHidden = false;
        state.Suggested = 0;
        ReadAuthors(repo, state);
    }

    // The keys the co-authors box has no use for: the arrows go through the suggestions, Return
    // and Tab take the one lit, and Escape puts them away, then leaves the box.
    void CoAuthorsKey(InputEvent input)
    {
        if (Tab.Git.Repo is not { } repo)
        {
            TypingIn = Typing.Rows;
            return;
        }

        var state = PanesOf(repo);
        var (_, _, matches) = Suggesting(repo, state);
        switch (input.Id)
        {
            case KeyCodes.Escape:
                if (matches.Count > 0)
                {
                    state.SuggestionsHidden = true;
                    return;
                }

                if (CommitDrafts.Of(repo).CoAuthors.Length == 0)
                {
                    state.CoAuthoring = false;
                }

                TypingIn = Typing.Rows;
                return;

            // The list goes up from the box, so up is further down it.
            case KeyCodes.Up when matches.Count > 0:
                state.Suggested = (Math.Clamp(state.Suggested, 0, matches.Count - 1) + 1) % matches.Count;
                return;
            case KeyCodes.Down when matches.Count > 0:
                state.Suggested = (Math.Clamp(state.Suggested, 0, matches.Count - 1) - 1 + matches.Count) % matches.Count;
                return;
            case KeyCodes.Return or KeyCodes.Enter or KeyCodes.Tab when matches.Count > 0:
                PickCoAuthor(repo, state, matches[Math.Clamp(state.Suggested, 0, matches.Count - 1)]);
                return;
            case KeyCodes.Tab:
                TypingIn = NextCommitBox(Typing.CoAuthors, input.Modifiers.HasFlag(InputModifiers.Shift));
                return;
        }
    }

    // An author picked goes in place of what was being typed, with a comma after for the next.
    void PickCoAuthor(string repo, RepoPanes state, CoAuthors.Author author)
    {
        var draft = CommitDrafts.Of(repo);
        var text = draft.CoAuthors;
        var (start, end, _) = CoAuthors.Suggest(state.Authors ?? [], text, text.Length);
        var (picked, _) = CoAuthors.Pick(text, start, end, author);
        CommitDrafts.SetMessage(repo, draft.Summary, draft.Description, picked);
        state.Suggested = 0;
        TypingIn = Typing.CoAuthors;
    }

    // Tab goes through the commit's boxes, those of them shown, and round.
    Typing NextCommitBox(Typing box, bool back)
    {
        List<Typing> boxes = [Typing.Summary, Typing.Description];
        if (Tab.Git.Repo is { } repo &&
            ShowsCoAuthors(repo, PanesOf(repo)))
        {
            boxes.Add(Typing.CoAuthors);
        }

        var step = 1;
        if (back)
        {
            step = -1;
        }

        return boxes[(boxes.IndexOf(box) + step + boxes.Count) % boxes.Count];
    }

    /// <summary>
    /// The last commit's message put back in the summary, description and co-authors, in
    /// place of what was typed, for the commit to go in its place: its Co-authored-by trailers
    /// go in the co-authors, which the commit puts back. Refused where it has been pushed, when
    /// changing it would mean pushing with force.
    /// </summary>
    void AmendCommit(string repo, GitCommit commit) =>
        Read(
            () => (Why: GitHistory.WhyNotRewrite(repo, commit.Sha, Cancel.None), Message: GitHistory.Message(repo, commit.Sha) ?? commit.Subject),
            read =>
            {
                if (read.Why is { } why)
                {
                    Tell("The commit can’t be amended", $"{Sentence(why)}.");
                    return;
                }

                var (summary, whole) = GitChanges.SplitMessage(read.Message);
                var (description, coAuthors) = CoAuthors.Take(whole);
                CommitDrafts.Of(repo).Amending = commit.Sha;
                CommitDrafts.SetMessage(repo, summary, description, coAuthors);
                if (Tab.Git.Repo is { } shown &&
                    Locations.Same(shown, repo))
                {
                    AskForPane(GitPane.Changes);
                    ShowingOptions = false;
                    TypingIn = Typing.Summary;
                    ReadChanges(repo);
                }

                Dirty = true;
            });

    static string Sentence(string text)
    {
        if (text.Length == 0)
        {
            return text;
        }

        return $"{char.ToUpperInvariant(text[0])}{text[1..]}";
    }

    // The last commit listed, while it isn't pushed: ahead of the branch tracked, or, tracking
    // none, on no remote's branch.
    static bool CanRewrite(RepoPanes state, GitCommit commit) =>
        state.Commits.Count > 0 &&
        state.Commits[0].Sha == commit.Sha &&
        (state.Unpushed.Contains(commit.Sha) || state.NeverPushed);
}
