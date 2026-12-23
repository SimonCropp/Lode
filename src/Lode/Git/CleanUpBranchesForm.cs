/// <summary>
/// Clean up branches' dialog: every local branch found, under its repository where there are
/// several, with how long ago it was last committed to, how it stands with its remote, how far it
/// is from the default branch, and why it looks done with or not, as
/// <see cref="BranchCleanup.Suggest"/> weighs it. None starts ticked. Tick suggested ticks those
/// that look done with: those merged into the default branch, or whose changes are in it, those
/// deleted from their remote, and those stale that their remote has. How long without a commit
/// makes a branch stale is picked here, which says why again by it, and is kept in the settings
/// for next time. One ticked with commits neither its default branch nor its remote has is warned
/// of under the list. Under that, how many are ticked has a box that ticks every one, or unticks
/// them all where every one is ticked, and Include remote branches, off each time, which lists
/// those only on the remote and deletes each ticked from its remote too. Delete asks again,
/// listing those ticked, before they are deleted.
/// </summary>
class CleanUpBranchesForm : Form
{
    /// <summary>
    /// How long without a commit makes a branch stale, in days, as offered: 3 months at first, as
    /// GitHub's branches page has it. One the settings have of another length is offered too.
    /// </summary>
    internal static IReadOnlyList<int> StaleChoices { get; } = [14, 30, 90, 180, 365];

    /// <summary>
    /// The lengths to offer where <paramref name="days"/> is the one picked: those always offered,
    /// and it among them where it isn't one, from a settings file edited by hand say.
    /// </summary>
    internal static List<int> StaleAges(int days)
    {
        List<int> ages = [.. StaleChoices];
        if (!ages.Contains(days))
        {
            ages.Add(days);
            ages.Sort();
        }

        return ages;
    }

    DateTimeOffset now;
    List<int> staleAges;
    ComboBox stale;
    ListView list;
    TableLayoutPanel warningRow;
    Label warning;
    CheckBox count;
    Button suggested;
    CheckBox includeRemote;
    Button accept;
    List<ListViewItem> rows;

    // Whether each branch looks done with, by its place in the list, by the length picked.
    List<bool> doneWith = [];

    /// <param name="branches">Each branch to weigh, as <see cref="BranchCleanup.Read"/> read it,
    /// those of each repository together.</param>
    /// <param name="staleDays">How long without a commit makes a branch stale to start with, in
    /// days, as the settings have it.</param>
    /// <param name="now">What how long ago is measured from.</param>
    /// <param name="omitted">The local branches left out, kept for good or checked out, named in
    /// the description.</param>
    public CleanUpBranchesForm(IReadOnlyList<BranchCleanup.Branch> branches, int staleDays, DateTimeOffset now, IReadOnlyList<string>? omitted = null)
    {
        this.now = now;
        staleDays = Math.Max(1, staleDays);
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Clean up branches";
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(9);
        ClientSize = new(860, 460);
        MinimumSize = new(480, 320);

        var repos = branches
            .Select(_ => _.Repo)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var description = new WrappingLabel
        {
            Name = "description",
            Text = Description(branches.Count(_ => !_.OnlyRemote), repos, omitted ?? [], branches.Count(_ => _.OnlyRemote)),
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };

        staleAges = StaleAges(staleDays);
        stale = new()
        {
            Name = "stale",
            AccessibleName = "Stale after",
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120
        };
        stale.Items.AddRange([.. staleAges.Select(BranchCleanup.StaleText)]);
        stale.SelectedIndex = staleAges.IndexOf(staleDays);
        var staleLabel = new Label
        {
            Text = "Stale after:",
            AutoSize = true,
            Margin = new(0, 3, 6, 3)
        };
        var staleNote = new Label
        {
            Name = "staleNote",
            Text = "without a commit.",
            AutoSize = true,
            Margin = new(3, 3, 3, 3)
        };
        var staleRow = DialogLayout.Row(staleLabel, stale, staleNote);
        staleRow.Padding = Padding.Empty;
        staleRow.Margin = new(3, 0, 3, 6);

        list = new()
        {
            Name = "branches",
            AccessibleName = "Branches",
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
            ShowItemToolTips = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };
        list.Columns.Add("Branch", 200);
        list.Columns.Add("Last commit", 100);
        list.Columns.Add("Remote", 160);
        list.Columns.Add(DifferenceHeading(branches), 140);
        list.Columns.Add("Why", 220);

        // Under its repository only where there are several: with one, the description names it.
        var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
        if (repos.Count > 1)
        {
            foreach (var repo in repos)
            {
                var group = new ListViewGroup(Path.GetFileName(repo))
                {
                    Name = repo
                };
                list.Groups.Add(group);
                groups[repo] = group;
            }
        }

        // Every branch's row, made once, those only on the remote listed only while Include
        // remote branches is ticked
        rows = branches
            .Select(_ => new ListViewItem(
                [_.Name, BranchCleanup.LastCommit(_, now), BranchCleanup.RemoteText(_), BranchCleanup.Difference(_), ""],
                groups.GetValueOrDefault(_.Repo))
            {
                Tag = _,
                ToolTipText = _.Repo
            })
            .ToList();
        if (groups.Count > 0)
        {
            DialogLayout.IndentUnderGroups(list, rows);
        }

        // Shown only while a branch is ticked with commits neither its default branch nor its
        // remote has
        using (var icon = SystemIcons.GetStockIcon(StockIconId.Warning, StockIconOptions.SmallIcon))
        {
            var image = icon.ToBitmap();
            Disposed += (_, _) => image.Dispose();
            var warningIcon = new PictureBox
            {
                Image = image,
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new(16, 16),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Margin = new(0, 2, 6, 0)
            };
            warning = new WrappingLabel
            {
                Name = "warning",
                Dock = DockStyle.Fill,
                Margin = Padding.Empty
            };
            warningRow = new()
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Dock = DockStyle.Fill,
                Margin = new(3, 0, 3, 6),
                Visible = false
            };
            warningRow.ColumnStyles.Add(new(SizeType.AutoSize));
            warningRow.ColumnStyles.Add(new(SizeType.Percent, 100));
            warningRow.Controls.Add(warningIcon, 0, 0);
            warningRow.Controls.Add(warning, 1, 0);
        }

        // How many are ticked, as a box that ticks them all, as the list's own are ticked by hand
        count = new()
        {
            Name = "count",
            AccessibleDescription = "Ticks every branch, or unticks them all where every one is ticked",
            AutoSize = true,
            AutoCheck = false,
            Anchor = AnchorStyles.Left,
            Margin = new(3, 3, 3, 3)
        };
        count.Click += (_, _) => TickAll(count.CheckState != CheckState.Checked);

        suggested = new()
        {
            Name = "suggested",
            Text = "Tick suggested",
            AccessibleDescription = "Ticks the branches that look done with, as Why says, leaving the rest as they are",
            AutoSize = true
        };
        suggested.Click += (_, _) => TickSuggested();

        // Off each time the dialog opens, as what it deletes is gone for everyone
        includeRemote = new()
        {
            Name = "includeRemote",
            Text = "Include remote branches",
            AccessibleDescription = "Lists the branches only on the remote, and deletes each ticked branch from its remote too, where the remote still has it by the same name, never the default branch or main, master or develop",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new(12, 3, 3, 3)
        };
        var countRow = DialogLayout.Row(count, suggested, includeRemote);
        countRow.Padding = Padding.Empty;

        accept = new()
        {
            Name = "accept",
            Text = "Delete",
            AccessibleName = "Delete the branches ticked",
            DialogResult = DialogResult.OK,
            AutoSize = true
        };
        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };
        DialogLayout.SizeToText(accept);
        DialogLayout.SizeToText(cancel);
        AcceptButton = accept;
        CancelButton = cancel;
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = new(0, 9, 0, 0)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            RowCount = 6,
            Dock = DockStyle.Fill
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(description, 0, 0);
        layout.Controls.Add(staleRow, 0, 1);
        layout.Controls.Add(list, 0, 2);
        layout.Controls.Add(warningRow, 0, 3);
        layout.Controls.Add(countRow, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
        Controls.Add(layout);

        ShowRows();
        ShowWhy();
        stale.SelectedIndexChanged += (_, _) => ShowWhy();
        list.ItemChecked += (_, _) =>
        {
            if (!inBulk)
            {
                ShowTicks();
            }
        };
        includeRemote.CheckedChanged += (_, _) =>
        {
            ShowRows();
            ShowWhy();
            FitColumns();
        };
    }

    // The rows listed: every local branch's, and those only on the remote while Include remote
    // branches is ticked, unticked as they go, so none is deleted unseen.
    void ShowRows() =>
        InBulk(() =>
        {
            list.Items.Clear();
            foreach (var row in rows)
            {
                var branch = (BranchCleanup.Branch) row.Tag!;
                if (!branch.OnlyRemote ||
                    includeRemote.Checked)
                {
                    list.Items.Add(row);
                }
                else
                {
                    row.Checked = false;
                }
            }
        });

    // Set while rows are ticked, unticked or added back all together, each of which the list
    // tells of: what is ticked is shown once they all are, by the caller, rather than counted
    // again for each, which for Tick all on 1,000 branches was 2 million messages to the list.
    bool inBulk;

    void InBulk(Action change)
    {
        inBulk = true;
        list.BeginUpdate();
        try
        {
            change();
        }
        finally
        {
            list.EndUpdate();
            inBulk = false;
        }
    }

    /// <summary>
    /// How long without a commit makes a branch stale, in days, as picked.
    /// </summary>
    public int StaleDays => staleAges[stale.SelectedIndex];

    /// <summary>
    /// The branches ticked, in the order they are listed.
    /// </summary>
    public IReadOnlyList<BranchCleanup.Branch> Picked =>
        list.Items
            .Cast<ListViewItem>()
            .Where(_ => _.Checked)
            .Select(_ => (BranchCleanup.Branch) _.Tag!)
            .ToList();

    /// <summary>
    /// Whether those ticked are to be deleted from their remote too, as Include remote branches
    /// is ticked.
    /// </summary>
    public bool IncludeRemote => includeRemote.Checked;

    // Why each branch looks done with or doesn't, as it is first shown and whenever another length
    // is picked, what is ticked left as it is.
    void ShowWhy()
    {
        var days = StaleDays;
        doneWith = [];
        list.BeginUpdate();
        foreach (ListViewItem item in list.Items)
        {
            var suggestion = BranchCleanup.Suggest((BranchCleanup.Branch) item.Tag!, days, now);
            item.SubItems[4].Text = suggestion.Why;
            doneWith.Add(suggestion.Delete);
        }

        list.EndUpdate();
        ShowTicks();
    }

    // Those that look done with ticked, those ticked already, by hand say, left ticked.
    void TickSuggested()
    {
        InBulk(() =>
        {
            for (var index = 0; index < list.Items.Count; index++)
            {
                if (doneWith[index])
                {
                    list.Items[index].Checked = true;
                }
            }
        });
        ShowTicks();
    }

    // Every branch ticked, or every one unticked, as ticking how many are ticks them, unticking
    // them where every one is.
    void TickAll(bool tick)
    {
        InBulk(() =>
        {
            foreach (ListViewItem item in list.Items)
            {
                item.Checked = tick;
            }
        });
        ShowTicks();
    }

    // How many are ticked, its box ticked where every one is, part ticked where some are, those
    // ticked with commits nowhere else warned of, Tick suggested only while one that looks done
    // with isn't ticked, and Delete only while any are ticked.
    void ShowTicks()
    {
        List<string> losing = [];
        var warned = new HashSet<string>(StringComparer.Ordinal);
        var suggestedLeft = false;
        for (var index = 0; index < list.Items.Count; index++)
        {
            // The list tells of a tick as it adds a row back, before the row is all there
            if (list.Items[index] is not {Tag: BranchCleanup.Branch branch} item)
            {
                continue;
            }

            if (item.Checked &&
                BranchCleanup.LosesCommits(branch) &&
                warned.Add(branch.Name))
            {
                losing.Add(branch.Name);
            }

            // Rows come and go before ShowWhy has weighed them again
            if (!item.Checked &&
                index < doneWith.Count &&
                doneWith[index])
            {
                suggestedLeft = true;
            }
        }

        suggested.Enabled = suggestedLeft;

        // Nothing to tick, as every branch is only on the remote and Include remote branches
        // isn't ticked, neither is shown
        var any = list.Items.Count > 0;
        count.Visible = any;
        suggested.Visible = any;

        warning.Text = Warning(losing);
        warningRow.Visible = losing.Count > 0;

        var ticked = list.CheckedItems.Count;
        count.Text = $"{ticked} of {list.Items.Count} ticked";
        if (ticked == 0)
        {
            count.CheckState = CheckState.Unchecked;
        }
        else if (ticked == list.Items.Count)
        {
            count.CheckState = CheckState.Checked;
        }
        else
        {
            count.CheckState = CheckState.Indeterminate;
        }

        accept.Enabled = ticked > 0;
    }

    // The columns as wide as what is in them, but no narrower than their headings, once the list
    // has been scaled for the screen, then the dialog as wide as they need.
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        FitColumns();
    }

    // Again whenever rows come or go, as those only on the remote do, which may be all of them,
    // leaving the columns as narrow as their headings as the dialog opened.
    void FitColumns()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        DialogLayout.FitColumns(list);
        DialogLayout.WidenToColumns(this, list, WorkingArea);
    }

    /// <summary>
    /// What the dialog widens into, as it is shown: the working area of the screen it is on.
    /// </summary>
    protected virtual Rectangle WorkingArea => Screen.FromControl(this).WorkingArea;

    /// <summary>
    /// What the dialog says above how long makes a branch stale: how many branches, where, those
    /// left out by name, how many more are only on the remote, what to do, which Tick suggested
    /// ticks, that each is deleted here only unless Include remote branches is ticked, and the
    /// commit each was at kept.
    /// </summary>
    internal static string Description(int branches, IReadOnlyList<string> repos, IReadOnlyList<string> omitted, int onlyRemote = 0)
    {
        var remoteOnly = "";
        if (onlyRemote > 0)
        {
            remoteOnly = $" {onlyRemote:N0} more only on the remote.";
        }

        var notListed = "";
        if (omitted.Count > 0)
        {
            var names = omitted
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.OrdinalIgnoreCase);
            notListed = $" Not listed, as kept or checked out: {string.Join(", ", names)}.";
        }

        var where = $"{repos.Count:N0} repositories";
        if (repos.Count == 1)
        {
            where = Path.GetFileName(repos[0]);
        }

        return $"""
            {BranchCleanup.Branches(branches)} in {where}.{notListed}{remoteOnly}
            Tick those to delete. Tick suggested ticks those that look done with:
            • Merged into the default branch, or every change in it
            • Deleted from their remote, as a merged pull request's is
            • Stale, with every commit on their remote
            Deleted here only. Include remote branches lists those only on the remote, and deletes those ticked from their remote too.
            The commit each was at is in the Actions panel, to get it back.
            """;
    }

    /// <summary>
    /// The heading of how far each branch is from the default branch: against it by name, main
    /// say, where every repository's has the same name, otherwise against the default branch.
    /// </summary>
    internal static string DifferenceHeading(IReadOnlyList<BranchCleanup.Branch> branches)
    {
        var names = branches
            .Select(_ => _.Default)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (names is [var name])
        {
            return $"Against {name}";
        }

        return "Against default";
    }

    /// <summary>
    /// What the warning under the list says of the branches ticked with commits neither their
    /// default branch nor their remote has: up to three by name, then how many more. Nothing
    /// where there are none.
    /// </summary>
    internal static string Warning(IReadOnlyList<string> branches)
    {
        if (branches.Count == 0)
        {
            return "";
        }

        if (branches.Count == 1)
        {
            return $"{branches[0]} is ticked, though it has commits neither its default branch nor its remote has.";
        }

        string names;
        if (branches.Count > 3)
        {
            names = $"{string.Join(", ", branches.Take(3))} and {branches.Count - 3} more";
        }
        else
        {
            names = $"{string.Join(", ", branches.Take(branches.Count - 1))} and {branches[^1]}";
        }

        return $"{names} are ticked, though they have commits neither their default branch nor their remote has.";
    }

    /// <summary>
    /// What the dialog shows, for tests: how long makes a branch stale, each repository, where
    /// there are several, and its branches, ticked or not, the warning of those ticked with
    /// commits nowhere else, where there are any, then how many are ticked, its box ticked, part
    /// ticked or not.
    /// </summary>
    internal IEnumerable<string> Describe()
    {
        yield return $"Stale after: {BranchCleanup.StaleText(StaleDays)}";
        yield return string.Join(" | ", list.Columns.Cast<ColumnHeader>().Select(_ => _.Text));
        if (list.Groups.Count == 0)
        {
            foreach (ListViewItem item in list.Items)
            {
                yield return Row(item, "");
            }
        }

        foreach (ListViewGroup group in list.Groups)
        {
            yield return group.Header;
            foreach (ListViewItem item in group.Items)
            {
                yield return Row(item, "  ");
            }
        }

        if (warning.Text.Length > 0)
        {
            yield return $"Warning: {warning.Text}";
        }

        var all = count.CheckState switch
        {
            CheckState.Checked => "x",
            CheckState.Indeterminate => "-",
            _ => " "
        };
        yield return $"[{all}] {count.Text}";

        static string Row(ListViewItem item, string indent)
        {
            var mark = " ";
            if (item.Checked)
            {
                mark = "x";
            }

            var cells = item.SubItems
                .Cast<ListViewItem.ListViewSubItem>()
                .Select(_ => _.Text);
            return $"{indent}[{mark}] {string.Join(" | ", cells)}";
        }
    }

    /// <summary>
    /// How long makes a branch stale, the list of branches, how many are ticked, and Tick
    /// suggested, for tests to pick as someone would.
    /// </summary>
    internal ComboBox Stale => stale;

    internal ListView Branches => list;

    internal CheckBox CountBox => count;

    internal Button Suggested => suggested;

    internal CheckBox IncludeRemoteBox => includeRemote;
}
