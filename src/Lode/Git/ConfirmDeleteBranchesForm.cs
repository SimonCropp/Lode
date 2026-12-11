/// <summary>
/// Clean up branches' last word before deleting: every branch ticked, listed, with the remote
/// branch deleted with it where it is to go from its remote too, and Delete to go ahead or Cancel
/// to delete nothing. Cancel is where focus starts, so Enter deletes nothing.
/// </summary>
class ConfirmDeleteBranchesForm : Form
{
    ListBox list;

    /// <param name="picked">The branches ticked, as Clean up branches' dialog gives them.</param>
    /// <param name="fromRemote">Whether they are to be deleted from their remote too.</param>
    public ConfirmDeleteBranchesForm(IReadOnlyList<BranchCleanup.Branch> picked, bool fromRemote)
    {
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Delete branches";
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(9);
        ClientSize = new(520, 340);
        MinimumSize = new(360, 240);

        var description = new WrappingLabel
        {
            Name = "description",
            Text = Description(picked, fromRemote),
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };

        list = new()
        {
            Name = "branches",
            AccessibleName = "Branches to delete",
            IntegralHeight = false,
            SelectionMode = SelectionMode.None,
            HorizontalScrollbar = true,
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };
        list.Items.AddRange([.. Lines(picked, fromRemote)]);

        var accept = new Button
        {
            Name = "accept",
            Text = "Delete",
            AccessibleName = "Delete these branches",
            DialogResult = DialogResult.OK,
            AutoSize = true
        };
        var cancel = new Button
        {
            Name = "cancel",
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };
        DialogLayout.SizeToText(accept);
        DialogLayout.SizeToText(cancel);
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
            RowCount = 3,
            Dock = DockStyle.Fill
        };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.Controls.Add(description, 0, 0);
        layout.Controls.Add(list, 0, 1);
        layout.Controls.Add(buttons, 0, 2);
        Controls.Add(layout);

        ActiveControl = cancel;
    }

    /// <summary>
    /// What the dialog asks above the list: the branch, or how many, that the remote branches
    /// listed are deleted for everyone, where any are, then how each is got back.
    /// </summary>
    internal static string Description(IReadOnlyList<BranchCleanup.Branch> picked, bool fromRemote)
    {
        var remote = 0;
        if (fromRemote)
        {
            remote = picked.Count(_ => BranchCleanup.RemoteToDelete(_) != null);
        }

        var one = picked.Count == 1;
        var ask = $"Delete these {BranchCleanup.Branches(picked.Count)}?";
        var getBack = "The commit each was at will be in the Actions panel, to get them back.";
        if (one)
        {
            ask = "Delete this branch?";
            getBack = "The commit it was at will be in the Actions panel, to get it back.";
        }

        if (remote == 0)
        {
            return $"{ask}\n{getBack}";
        }

        var everyone = $"The {remote:N0} remote branches listed are deleted for everyone.";
        if (remote == 1)
        {
            everyone = "The remote branch listed is deleted for everyone.";
        }

        return $"{ask}\n{everyone}\n{getBack}";
    }

    /// <summary>
    /// A line for each branch: its name, after its repository's where there are several, and the
    /// remote branch deleted with it, where it is to go from its remote too. One only on the
    /// remote is named as the remote branch, origin/feature say.
    /// </summary>
    internal static IEnumerable<string> Lines(IReadOnlyList<BranchCleanup.Branch> picked, bool fromRemote)
    {
        var several = picked
            .Select(_ => _.Repo)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Skip(1)
            .Any();
        foreach (var branch in picked)
        {
            var line = branch.Name;
            if (several)
            {
                line = $"{Path.GetFileName(branch.Repo)}: {line}";
            }

            // One only on the remote is named as the remote branch already
            if (fromRemote &&
                !branch.OnlyRemote &&
                BranchCleanup.RemoteToDelete(branch) is { } remote)
            {
                line += $", and {remote}";
            }

            yield return line;
        }
    }

    /// <summary>
    /// What the dialog lists, for tests.
    /// </summary>
    internal IEnumerable<string> Listed => list.Items.Cast<string>();
}
