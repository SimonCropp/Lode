/// <summary>
/// What Changes shows in place of its files when nothing is uncommitted, as GitHub Desktop's No
/// local changes does: saying so, and, where there is something to do next, suggesting it, the
/// commits to pull, those not pushed, or, in a fork, those to sync, with a button that asks about
/// them as the status bar's part does. Where a pull or sync of them would conflict, and so was
/// undone, leaving them there still, it says so, with a button to have the conflicts resolved,
/// and, for a pull, one to pull again and settle them here. Where git couldn't read what is
/// uncommitted, what git said.
/// </summary>
sealed class NoChanges : Panel
{
    // Pixels at 100% scale.
    const int top = 28;
    const int cardInset = 12;
    const int buttonHeight = 28;

    const string noneHeading = "No local changes";
    const string noneText = "Nothing in the repository is uncommitted.";

    Label heading = new()
    {
        AutoSize = true,
        UseMnemonic = false,
        Text = noneHeading
    };

    Label text = new()
    {
        AutoSize = true,
        UseMnemonic = false,
        Text = noneText
    };

    // The suggestion, in a box with rounded corners, the button under what it says.
    Panel card = new()
    {
        Visible = false
    };

    Label suggestionText = new()
    {
        AutoSize = true,
        UseMnemonic = false
    };

    AccentButton button = new();

    // Pulls again, leaving the conflicts the last pull was undone for to be settled here. After
    // the button that asks to pull, which stays where it is, so that one clicked again and again
    // doesn't become this one under the pointer.
    AccentButton settleButton = new()
    {
        Text = "Pull and settle",
        AccessibleDescription = "Pull again, leaving the conflicts here to settle, then commit",
        Visible = false
    };

    // Has those conflicts resolved, as the pull's line in the Actions panel offers.
    AccentButton resolveButton = new()
    {
        Visible = false
    };

    ToolTip tip = new();
    Font headingFont;
    string? repo;
    GitState? state;
    Suggestion? suggestion;

    // The line in the Actions panel of the pull or sync that would conflict, null for none.
    ActionLog.Entry? undone;
    string? failure;
    bool laying;

    /// <summary>
    /// The suggestion's button was clicked, for the part of the repository's state it is about to
    /// be asked about.
    /// </summary>
    public event Action<GitState.PartKind>? ActRequested;

    /// <summary>
    /// What to do next, and the part of the state it is about.
    /// </summary>
    internal sealed record Suggestion(string Text, string Button, GitState.PartKind Part)
    {
        /// <summary>
        /// What the button to have the conflicts resolved says, where doing it last would have
        /// conflicted: Resolve with Claude say. Null with none to resolve.
        /// </summary>
        public string? Resolve { get; init; }

        /// <summary>
        /// Whether it can be done again and its conflicts left here to settle: a pull that would
        /// have conflicted.
        /// </summary>
        public bool Settle { get; init; }
    }

    public NoChanges()
    {
        BackColor = ExplorerStyle.Window;
        headingFont = HeadingFont(Font);
        heading.Font = headingFont;
        heading.ForeColor = DesktopStyle.Text;
        text.ForeColor = DesktopStyle.SecondaryText;
        suggestionText.ForeColor = DesktopStyle.Text;
        card.BackColor = ExplorerStyle.Window;
        card.Paint += PaintCard;
        card.Resize += (_, _) => card.Invalidate();
        card.Controls.Add(suggestionText);
        card.Controls.Add(button);
        card.Controls.Add(settleButton);
        card.Controls.Add(resolveButton);
        tip.SetToolTip(settleButton, settleButton.AccessibleDescription);
        settleButton.Click += (_, _) =>
        {
            if (undone is { } entry &&
                repo is { } settling)
            {
                GitStatusActions.Settle(settling, entry);
            }
        };
        resolveButton.Click += (_, _) =>
        {
            if (undone is {Resolve: { } resolve} entry)
            {
                entry.StartNext(resolve);
            }
        };
        ActionLog.Changed += Suggest;
        button.Click += (_, _) =>
        {
            if (suggestion is { } asked)
            {
                ActRequested?.Invoke(asked.Part);
            }
        };
        Controls.Add(heading);
        Controls.Add(text);
        Controls.Add(card);
    }

    // Desktop's heading, larger and semibold.
    static Font HeadingFont(Font font) =>
        DesktopStyle.Semibold(font, font.SizeInPoints * 1.4f);

    protected override void OnFontChanged(EventArgs args)
    {
        base.OnFontChanged(args);
        headingFont.Dispose();
        headingFont = HeadingFont(Font);
        heading.Font = headingFont;
    }

    /// <summary>
    /// The suggestion showing, null for none. For tests.
    /// </summary>
    internal Suggestion? Suggested => suggestion;

    internal Button SuggestionButton => button;

    internal Button SettleButton => settleButton;

    internal Button ResolveButton => resolveButton;

    /// <summary>
    /// What the heading and the text under it say. For tests.
    /// </summary>
    internal (string Heading, string Text) Said => (heading.Text, text.Text);

    /// <summary>
    /// What git said where it couldn't read what is uncommitted, in place of saying nothing is,
    /// and with no suggestion, as what is uncommitted isn't known; null to say nothing is again.
    /// </summary>
    public void ShowFailure(string? why)
    {
        if (why == failure)
        {
            return;
        }

        failure = why;
        heading.Text = noneHeading;
        text.Text = noneText;
        if (why != null)
        {
            heading.Text = "Git couldn't read the changes";
            text.Text = why;
        }

        card.Visible = suggestion != null && why == null;
        PerformLayout();
    }

    /// <summary>
    /// Suggests what to do next for the state of <paramref name="repo"/> as last read.
    /// </summary>
    public void ShowState(string? repo, GitState? state)
    {
        this.repo = repo;
        this.state = state;
        Suggest();
    }

    // Again as the Actions panel's lines change too: a pull that would conflict leaves the state
    // as it was, so nothing else says it ended.
    void Suggest()
    {
        var next = SuggestionFor(state);
        undone = null;
        if (next != null &&
            Undone(next.Part) is var (entry, conflict))
        {
            undone = entry;
            next = Conflicted(next, conflict, entry.Resolve?.Text);
        }

        if (next == suggestion)
        {
            return;
        }

        suggestion = next;
        card.Visible = next != null && failure == null;
        if (next != null)
        {
            suggestionText.Text = next.Text;
            button.Text = next.Button;
            button.AccessibleDescription = next.Text;
            resolveButton.Text = next.Resolve ?? "";
            resolveButton.Visible = next.Resolve != null;
            settleButton.Visible = next.Settle;
        }

        PerformLayout();
    }

    // The latest line of the Actions panel for a pull, or a sync, of the repository that would
    // conflict, bringing in the part given, while the branch it was undone on is where it was.
    // Once it has moved, or another is checked out, it is no longer known to.
    (ActionLog.Entry Entry, CodeCommands.Conflict Conflict)? Undone(GitState.PartKind part)
    {
        foreach (var entry in ActionLog.Entries.Reverse())
        {
            foreach (var result in entry.Conflicts)
            {
                if (result.Conflict is { } conflict &&
                    conflict.Part == part &&
                    conflict.Commit == state?.Commit &&
                    conflict.Branch == state?.Branch &&
                    Locations.Same(result.Repo, repo))
                {
                    return (entry, conflict);
                }
            }
        }

        return null;
    }

    // How many files in conflict are named.
    const int named = 3;

    /// <summary>
    /// <paramref name="suggestion"/>, saying that doing it last was undone, for the files that
    /// would conflict, with <paramref name="resolve"/> the button to have them resolved, null for
    /// none.
    /// </summary>
    internal static Suggestion Conflicted(Suggestion suggestion, CodeCommands.Conflict conflict, string? resolve)
    {
        var what = "pull";
        if (suggestion.Part == GitState.PartKind.ForkBehind)
        {
            what = "sync";
        }

        var files = string.Join('\n', conflict.Files.Take(named));
        if (conflict.Files.Count > named)
        {
            files += $"\nand {conflict.Files.Count - named} more";
        }

        return suggestion with
        {
            Text = $"{suggestion.Text}\n\nThe last {what} was undone, as it would conflict in:\n{files}",
            Resolve = resolve,
            Settle = conflict.Part == GitState.PartKind.Behind
        };
    }

    /// <summary>
    /// What to do next, with nothing uncommitted: bring in the commits to pull, which, where
    /// there are commits to push too, Pull then push sends after them; send those not pushed; or,
    /// in a fork, bring in those of the repository it was made from. None where there is nothing
    /// to do.
    /// </summary>
    internal static Suggestion? SuggestionFor(GitState? state)
    {
        if (state == null)
        {
            return null;
        }

        if (state is
            {
                Behind: > 0,
                Ahead: > 0
            })
        {
            return new(
                $"{GitState.CountOf(state.Behind, "commit")} to pull, and {GitState.CountOf(state.Ahead, "commit")} here to push after them, as of the last fetch.",
                "Pull…",
                GitState.PartKind.Behind);
        }

        if (state.Behind > 0)
        {
            return new($"{GitState.CountOf(state.Behind, "commit")} to pull, as of the last fetch.", "Pull…", GitState.PartKind.Behind);
        }

        if (state.Ahead > 0)
        {
            return new($"{GitState.CountOf(state.Ahead, "commit")} not pushed yet.", "Push…", GitState.PartKind.Ahead);
        }

        // Tracking none, it is neither ahead nor behind.
        if (state is {Unpublished: true, Branch: { } branch})
        {
            return new($"{branch} isn't on origin yet.", "Publish…", GitState.PartKind.Unpublished);
        }

        if (state.ForkBehind > 0)
        {
            return new(
                $"{GitState.CountOf(state.ForkBehind, "commit")} on the repository this was forked from to bring in, as of the last fetch.",
                "Sync fork…",
                GitState.PartKind.ForkBehind);
        }

        return null;
    }

    // Down from the top, each as wide as the pane, the text wrapping to fit.
    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        if (laying)
        {
            return;
        }

        laying = true;
        try
        {
            var inset = LogicalToDeviceUnits(DesktopStyle.Inset);
            var width = Math.Max(1, ClientSize.Width - inset * 2);
            heading.MaximumSize = new(width, 0);
            heading.Location = new(inset, LogicalToDeviceUnits(top));
            text.MaximumSize = new(width, 0);
            text.Location = new(inset, heading.Bottom + LogicalToDeviceUnits(6));
            if (suggestion == null)
            {
                return;
            }

            var padding = LogicalToDeviceUnits(cardInset);
            suggestionText.MaximumSize = new(Math.Max(1, width - padding * 2), 0);
            suggestionText.Location = new(padding, padding);
            var height = LogicalToDeviceUnits(buttonHeight);
            button.SetBounds(padding, suggestionText.Bottom + LogicalToDeviceUnits(10), WidthOf(button), height);
            var last = button;
            if (suggestion.Settle)
            {
                last = Place(settleButton, last);
            }

            if (suggestion.Resolve != null)
            {
                last = Place(resolveButton, last);
            }

            card.SetBounds(inset, text.Bottom + LogicalToDeviceUnits(18), width, last.Bottom + padding);

            // Beside the one before it, or under it in a pane too narrow for both.
            AccentButton Place(AccentButton placing, AccentButton after)
            {
                var gap = LogicalToDeviceUnits(8);
                var placingWidth = WidthOf(placing);
                var at = new Point(after.Right + gap, after.Top);
                if (at.X + placingWidth > width - padding)
                {
                    at = new(padding, after.Bottom + gap);
                }

                placing.SetBounds(at.X, at.Y, placingWidth, height);
                return placing;
            }
        }
        finally
        {
            laying = false;
        }
    }

    int WidthOf(AccentButton of) =>
        TextRenderer.MeasureText(of.Text, of.Font).Width + LogicalToDeviceUnits(32);

    // A rounded border, as Desktop draws round its suggestions.
    void PaintCard(object? sender, PaintEventArgs args)
    {
        var graphics = args.Graphics;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = ExplorerStyle.RoundedRectangle(new(0, 0, card.Width - 1, card.Height - 1), LogicalToDeviceUnits(DesktopStyle.Radius));
        using var pen = PaintWith.Pen(DesktopStyle.Border);
        graphics.DrawPath(pen, shape);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ActionLog.Changed -= Suggest;
            tip.Dispose();
            headingFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
