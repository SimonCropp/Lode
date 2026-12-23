/// <summary>
/// Preview NuGet updates' dialog: every update found, under the file it is in, with when the
/// version it moves to was published and the
/// <see href="https://learn.microsoft.com/nuget/consume-packages/minimum-package-publish-age">minimum publish age</see>
/// it is held to, each ticked to be made but those whose version hasn't reached it. Where
/// nuget.config sets a minimum publish age for the source a version was found in, or exempts the
/// package from it, nuget.config decides: a version newer than any that has reached it is offered
/// all the same, unticked, to be picked knowingly. Elsewhere the minimum publish age picked here
/// holds it, which ticks them again by it, and is kept in the settings for next time. One ticked
/// that hasn't reached its minimum publish age, by hand, is warned of under the list. Under that,
/// how many are ticked has a box that ticks every one, whatever its age, or unticks them all where
/// every one is ticked, and Reset puts the minimum publish age and the ticks back as they were when
/// it opened. Those selected, one or several, or every one by Ctrl+A, are copied, by right-click
/// or Ctrl+C. Update makes those ticked, then builds where Build afterwards is ticked.
/// </summary>
class NugetPreviewForm : Form
{
    /// <summary>
    /// The minimum publish ages offered, in whole hours, as nuget.config's minPublishAgeHours has
    /// them. One the settings have of another length is offered too.
    /// </summary>
    internal static IReadOnlyList<int> MinPublishAgeChoices { get; } = [0, 24, 48, 72, 168, 336, 720];

    /// <summary>
    /// The minimum publish ages to offer where <paramref name="hours"/> is the one picked: those
    /// always offered, and it among them where it isn't one, from a settings file edited by hand say.
    /// </summary>
    internal static List<int> MinPublishAges(int hours)
    {
        List<int> ages = [.. MinPublishAgeChoices];
        if (!ages.Contains(hours))
        {
            ages.Add(hours);
            ages.Sort();
        }

        return ages;
    }

    DateTimeOffset now;
    List<int> minPublishAges;
    ComboBox minPublishAge;
    ListView list;
    TableLayoutPanel warningRow;
    Label warning;
    CheckBox count;
    Button reset;
    CheckBox build;
    Button accept;

    // Which of the minimum publish ages was picked as the dialog opened, which ticked those that
    // had reached it, for Reset to put back.
    int openedMinPublishAge;

    /// <param name="folder">What the files are shown relative to: the folder, or the one holding
    /// the folders.</param>
    /// <param name="changes">Each update found, as PackageUpdateLib's preview found it.</param>
    /// <param name="minPublishAgeHours">The minimum publish age to start with, in hours, as the
    /// settings have it, for the updates nuget.config sets none for.</param>
    /// <param name="now">What a version's age is measured from.</param>
    /// <param name="buildAfterwards">Whether Build afterwards starts ticked.</param>
    public NugetPreviewForm(string folder, IReadOnlyList<PackageChange> changes, int minPublishAgeHours, DateTimeOffset now, bool buildAfterwards = false)
    {
        this.now = now;
        minPublishAgeHours = Math.Max(0, minPublishAgeHours);
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Preview NuGet updates";
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new(9);
        ClientSize = new(900, 500);
        MinimumSize = new(480, 320);

        var description = new WrappingLabel
        {
            Name = "description",
            Text = Description(changes.Count),
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };

        // Picked here only for the updates nuget.config sets none for, so not at all where it sets
        // one for every update
        var anyUnset = changes.Any(_ => _.MinPublishAge == null);
        minPublishAges = MinPublishAges(minPublishAgeHours);
        minPublishAge = new()
        {
            Name = "minPublishAge",
            AccessibleName = "Minimum publish age",
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 120,
            Enabled = anyUnset
        };
        minPublishAge.Items.AddRange([.. minPublishAges.Select(AgeText)]);
        minPublishAge.SelectedIndex = minPublishAges.IndexOf(minPublishAgeHours);
        var minPublishAgeLabel = new Label
        {
            Text = "Minimum publish age:",
            AutoSize = true,
            Margin = new(0, 3, 6, 3)
        };
        var minPublishAgeNote = new Label
        {
            Name = "minPublishAgeNote",
            Text = MinPublishAgeNote(anyUnset),
            AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new(9, 3, 3, 3)
        };
        var minPublishAgeRow = DialogLayout.Row(minPublishAgeLabel, minPublishAge, minPublishAgeNote);
        minPublishAgeRow.Padding = Padding.Empty;
        minPublishAgeRow.Margin = new(3, 0, 3, 6);

        list = new()
        {
            Name = "updates",
            AccessibleName = "Updates",
            View = View.Details,
            CheckBoxes = true,
            FullRowSelect = true,
            HideSelection = false,
            ShowItemToolTips = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            Dock = DockStyle.Fill,
            Margin = new(3, 0, 3, 6)
        };
        list.Columns.Add("Package", 240);
        list.Columns.Add("From", 90);
        list.Columns.Add("To", 180);
        list.Columns.Add("Published", 110);
        list.Columns.Add("Min age", 140);
        foreach (var file in changes.GroupBy(_ => _.File, StringComparer.OrdinalIgnoreCase))
        {
            var relative = Path.GetRelativePath(folder, file.Key);
            var group = new ListViewGroup(relative)
            {
                Name = relative
            };
            list.Groups.Add(group);
            foreach (var change in file)
            {
                list.Items.Add(
                    new ListViewItem([change.Package, change.From.ToString(), To(change), Published(change, now), ""], group)
                    {
                        Tag = change,
                        ToolTipText = file.Key
                    });
            }
        }

        DialogLayout.IndentUnderGroups(list, list.Items.Cast<ListViewItem>());

        // Shown only while an update is ticked whose version hasn't reached its minimum publish age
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
            AccessibleDescription = "Ticks every update, or unticks them all where every one is ticked",
            AutoSize = true,
            AutoCheck = false,
            Anchor = AnchorStyles.Left,
            Margin = new(3, 3, 3, 3)
        };
        count.Click += (_, _) => TickAll(count.CheckState != CheckState.Checked);
        reset = new()
        {
            Name = "reset",
            Text = "Reset",
            AccessibleDescription = "Puts the minimum publish age and the ticks back as they were when the dialog opened",
            AutoSize = true,
            Anchor = AnchorStyles.Left,
            Margin = new(9, 3, 3, 3)
        };
        DialogLayout.SizeToText(reset);
        reset.Click += (_, _) => Reset();
        build = new()
        {
            Name = "build",
            Text = "Build afterwards",
            Checked = buildAfterwards,
            AccessibleName = "Build each solution afterwards",
            AutoSize = true,
            Anchor = AnchorStyles.Right,
            Margin = new(3, 3, 3, 3)
        };
        var countRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 3,
            RowCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        countRow.ColumnStyles.Add(new(SizeType.AutoSize));
        countRow.ColumnStyles.Add(new(SizeType.Percent, 100));
        countRow.ColumnStyles.Add(new(SizeType.AutoSize));
        countRow.Controls.Add(count, 0, 0);
        countRow.Controls.Add(reset, 1, 0);
        countRow.Controls.Add(build, 2, 0);

        accept = new()
        {
            Name = "accept",
            Text = "Update",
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
        layout.Controls.Add(minPublishAgeRow, 0, 1);
        layout.Controls.Add(list, 0, 2);
        layout.Controls.Add(warningRow, 0, 3);
        layout.Controls.Add(countRow, 0, 4);
        layout.Controls.Add(buttons, 0, 5);
        Controls.Add(layout);

        openedMinPublishAge = minPublishAge.SelectedIndex;
        TickByMinPublishAge();
        minPublishAge.SelectedIndexChanged += (_, _) => TickByMinPublishAge();
        list.ItemChecked += (_, _) =>
        {
            if (!inBulk)
            {
                ShowTicks();
            }
        };
        list.MouseUp += OnListMouseUp;
        list.KeyDown += OnListKeyDown;
    }

    /// <summary>
    /// The minimum publish age picked, in hours.
    /// </summary>
    public int MinPublishAgeHours => minPublishAges[minPublishAge.SelectedIndex];

    /// <summary>
    /// The updates ticked, in the order they were found.
    /// </summary>
    public IReadOnlyList<PackageChange> Picked =>
        list.Items
            .Cast<ListViewItem>()
            .Where(_ => _.Checked)
            .Select(_ => (PackageChange) _.Tag!)
            .ToList();

    /// <summary>
    /// Whether each solution is built after its update.
    /// </summary>
    public bool Build => build.Checked;

    // Each update ticked where its version has reached the minimum publish age it is held to, and
    // that age shown, as it is first shown and whenever another is picked, what was ticked by hand
    // giving way to it.
    void TickByMinPublishAge()
    {
        var hours = MinPublishAgeHours;
        InBulk(() =>
        {
            foreach (ListViewItem item in list.Items)
            {
                var change = (PackageChange) item.Tag!;
                item.SubItems[4].Text = HeldTo(change, hours);
                item.Checked = HasReachedMinPublishAge(change, hours, now);
            }
        });
        ShowTicks();
    }

    // Set while rows are ticked or unticked all together, each of which the list tells of: what
    // is ticked is shown once they all are, by the caller, rather than counted again for each,
    // which for Tick all on 1,000 updates was 2 million messages to the list.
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

    // Every update ticked, or every one unticked, whatever its age, as ticking how many are ticks
    // them, unticking them where every one is.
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

    // The minimum publish age picked as the dialog opened, and the ticks it gave, whatever has been
    // picked or ticked since.
    void Reset()
    {
        if (minPublishAge.SelectedIndex != openedMinPublishAge)
        {
            // Which ticks them again by it, as picking it does
            minPublishAge.SelectedIndex = openedMinPublishAge;
            return;
        }

        TickByMinPublishAge();
    }

    // How many are ticked, its box ticked where every one is, part ticked where some are, those
    // ticked whose versions haven't reached their minimum publish age warned of, Update only while
    // any are ticked, and Reset only while the minimum publish age or the ticks aren't as the
    // dialog opened with.
    void ShowTicks()
    {
        var hours = MinPublishAgeHours;
        var openedHours = minPublishAges[openedMinPublishAge];
        var changed = minPublishAge.SelectedIndex != openedMinPublishAge;
        List<string> tooNew = [];
        var warned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ListViewItem item in list.Items)
        {
            var change = (PackageChange) item.Tag!;
            if (item.Checked != HasReachedMinPublishAge(change, openedHours, now))
            {
                changed = true;
            }

            if (item.Checked &&
                !HasReachedMinPublishAge(change, hours, now) &&
                warned.Add(change.Package))
            {
                tooNew.Add(change.Package);
            }
        }

        warning.Text = Warning(tooNew);
        warningRow.Visible = tooNew.Count > 0;
        reset.Enabled = changed;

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

    // An update right-clicked has the menu of those selected: of them all where it is one of them,
    // as several are, otherwise of it alone, selected in their place.
    void OnListMouseUp(object? sender, MouseEventArgs args)
    {
        if (args.Button != MouseButtons.Right)
        {
            return;
        }

        if (list.HitTest(args.Location).Item is not { } item)
        {
            return;
        }

        if (!item.Selected)
        {
            list.SelectedItems.Clear();
            item.Selected = true;
        }

        item.Focused = true;
        ShowMenu(args.Location);
    }

    // Ctrl+A selects every update, Ctrl+C copies those selected, and the menu key or Shift+F10
    // shows their menu, under the one with the focus, or the first of them where it isn't one.
    void OnListKeyDown(object? sender, KeyEventArgs args)
    {
        switch (args.KeyData)
        {
            case Keys.Control | Keys.A:
                SelectAll();
                break;
            case Keys.Control | Keys.C:
                CopyRows();
                break;
            case Keys.Apps:
            case Keys.Shift | Keys.F10:
                if (list.SelectedItems.Count > 0)
                {
                    var under = list.SelectedItems[0];
                    if (list.FocusedItem is { Selected: true } focused)
                    {
                        under = focused;
                    }

                    var bounds = under.Bounds;
                    ShowMenu(new(bounds.Left + 20, bounds.Bottom));
                }

                break;
            default:
                return;
        }

        args.Handled = true;
        args.SuppressKeyPress = true;
    }

    void SelectAll()
    {
        list.BeginUpdate();
        foreach (ListViewItem item in list.Items)
        {
            item.Selected = true;
        }

        list.EndUpdate();
    }

    void ShowMenu(Point location)
    {
        if (RowMenu() is not { } menu)
        {
            return;
        }

        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(list, location);
    }

    /// <summary>
    /// The right-click menu of the updates selected: Copy, their rows, and Copy package name, or
    /// names where they are of more than one. None where none is selected.
    /// </summary>
    internal ExplorerMenu? RowMenu()
    {
        var selected = SelectedChanges();
        if (selected.Count == 0)
        {
            return null;
        }

        var menu = new ExplorerMenu();
        menu.Items.Add(
            new ToolStripMenuItem("Copy", null, (_, _) => CopyRows())
            {
                ShortcutKeyDisplayString = "Ctrl+C"
            });
        var names = "Copy package name";
        if (PackageNames(selected).Count() > 1)
        {
            names = "Copy package names";
        }

        menu.Items.Add(names, null, (_, _) => Copy(PackageNames(SelectedChanges())));
        return menu;
    }

    List<PackageChange> SelectedChanges() =>
        list.SelectedItems
            .Cast<ListViewItem>()
            .Select(_ => (PackageChange) _.Tag!)
            .ToList();

    // Each package once, though it is updated in several files.
    static IEnumerable<string> PackageNames(IEnumerable<PackageChange> changes) =>
        changes
            .Select(_ => _.Package)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    // The rows selected, a line each, as the list shows them, then the file each is in, as its
    // group heads it, so that the same package in several files can be told apart, a cell to a
    // tab, so that they paste into a spreadsheet a cell at a time.
    void CopyRows() =>
        Copy(
            list.SelectedItems
                .Cast<ListViewItem>()
                .Select(RowText));

    static string RowText(ListViewItem item)
    {
        var cells = item.SubItems
            .Cast<ListViewItem.ListViewSubItem>()
            .Select(_ => _.Text)
            .Append(item.Group!.Header);
        return string.Join('\t', cells);
    }

    // Nothing where none is selected, leaving what is on the clipboard.
    static void Copy(IEnumerable<string> lines)
    {
        var text = string.Join(Environment.NewLine, lines);
        if (text.Length > 0)
        {
            FolderView.SetClipboardText(text);
        }
    }

    // The columns as wide as what is in them, but no narrower than their headings, once the list
    // has been scaled for the screen, then the dialog as wide as they need.
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        DialogLayout.FitColumns(list);
        FitToColumns(WorkingArea);
    }

    /// <summary>
    /// What the dialog widens into, as it is shown: the working area of the screen it is on.
    /// </summary>
    protected virtual Rectangle WorkingArea => Screen.FromControl(this).WorkingArea;

    /// <summary>
    /// The dialog widened until its columns fit, no wider than <paramref name="area"/>: see
    /// <see cref="DialogLayout.WidenToColumns"/>.
    /// </summary>
    internal void FitToColumns(Rectangle area) =>
        DialogLayout.WidenToColumns(this, list, area);

    /// <summary>
    /// What the dialog says above the minimum publish age: how many updates were found, what to
    /// do, and that those too new start unticked, and why.
    /// </summary>
    internal static string Description(int updates)
    {
        var found = "1 update found.";
        if (updates != 1)
        {
            found = $"{updates} updates found.";
        }

        return $"{found} Tick those to make. One to a version that hasn't reached its minimum publish age starts unticked, as a version only just published is the likeliest to be pulled again, or to have been published by someone who shouldn't have.";
    }

    /// <summary>
    /// What the warning under the list says of the packages ticked whose versions haven't reached
    /// their minimum publish age: up to three by name, then how many more. Nothing where there are
    /// none.
    /// </summary>
    internal static string Warning(IReadOnlyList<string> packages)
    {
        if (packages.Count == 0)
        {
            return "";
        }

        if (packages.Count == 1)
        {
            return $"{packages[0]} is ticked, though it hasn't reached its minimum publish age.";
        }

        string names;
        if (packages.Count > 3)
        {
            names = $"{string.Join(", ", packages.Take(3))} and {packages.Count - 3} more";
        }
        else
        {
            names = $"{string.Join(", ", packages.Take(packages.Count - 1))} and {packages[^1]}";
        }

        return $"{names} are ticked, though they haven't reached their minimum publish age.";
    }

    /// <summary>
    /// What the note beside the minimum publish age says: that it holds updates where nuget.config
    /// sets none, or, where it sets one for every update, that it decides them all.
    /// </summary>
    internal static string MinPublishAgeNote(bool anyUnset)
    {
        if (anyUnset)
        {
            return "Where nuget.config sets none.";
        }

        return "nuget.config sets it for every update here.";
    }

    /// <summary>
    /// A minimum publish age, in hours, as the drop-down offers it: None, 1 day, 7 days, or in
    /// hours where it isn't whole days.
    /// </summary>
    internal static string AgeText(int hours)
    {
        if (hours == 0)
        {
            return "None";
        }

        if (hours % 24 == 0)
        {
            var days = hours / 24;
            if (days == 1)
            {
                return "1 day";
            }

            return $"{days} days";
        }

        if (hours == 1)
        {
            return "1 hour";
        }

        return $"{hours} hours";
    }

    /// <summary>
    /// The minimum publish age an update is held to, as its row shows it: nuget.config's, where it
    /// sets one for the source the version was found in or exempts the package, otherwise the one
    /// picked, of <paramref name="hours"/>.
    /// </summary>
    internal static string HeldTo(PackageChange change, int hours)
    {
        if (change.MinPublishAge is not { } age)
        {
            return AgeText(hours);
        }

        if (age <= TimeSpan.Zero)
        {
            return "Exempt in nuget.config";
        }

        return $"{AgeText((int) age.TotalHours)} in nuget.config";
    }

    /// <summary>
    /// Whether <paramref name="change"/> moves to a version that has reached the minimum publish age
    /// it is held to, from when it was published to <paramref name="now"/>: nuget.config's, where it
    /// sets one for its source, which PackageUpdateLib offers a version that hasn't reached all the
    /// same, where it is newer than any that has, so it can be picked knowingly; otherwise
    /// <paramref name="hours"/>. One exempt, or held to none, has. One whose source doesn't say when
    /// it was published never has, as NuGet doesn't take it to have either.
    /// </summary>
    internal static bool HasReachedMinPublishAge(PackageChange change, int hours, DateTimeOffset now)
    {
        var age = change.MinPublishAge ?? TimeSpan.FromHours(hours);
        if (age <= TimeSpan.Zero)
        {
            return true;
        }

        if (change.Published is not { } published)
        {
            return false;
        }

        return now - published >= age;
    }

    /// <summary>
    /// What an update moves to: the version, or for a migration, the package that replaces it
    /// and its version.
    /// </summary>
    internal static string To(PackageChange change)
    {
        if (change.Kind == PackageChangeKind.Migration)
        {
            return $"{change.Alternative} {change.To}";
        }

        return change.To.ToString();
    }

    /// <summary>
    /// When the version an update moves to was published, as long ago as History says it: "3
    /// days ago". Unknown where the source doesn't say.
    /// </summary>
    internal static string Published(PackageChange change, DateTimeOffset now)
    {
        if (change.Published is not { } published)
        {
            return "Unknown";
        }

        var ago = GitBranches.Ago(published, now);
        if (ago == "just now")
        {
            return ago;
        }

        return $"{ago} ago";
    }

    /// <summary>
    /// What the dialog shows, for tests: the minimum publish age, greyed out or not, each file and
    /// its updates, ticked or not, the warning of those ticked too new, where there are any, then
    /// how many are ticked, its box ticked, part ticked or not, and whether it builds afterwards.
    /// </summary>
    internal IEnumerable<string> Describe()
    {
        var greyed = "";
        if (!minPublishAge.Enabled)
        {
            greyed = " (disabled)";
        }

        yield return $"Minimum publish age: {AgeText(MinPublishAgeHours)}{greyed}";
        foreach (ListViewGroup group in list.Groups)
        {
            yield return group.Header;
            foreach (ListViewItem item in group.Items)
            {
                var mark = " ";
                if (item.Checked)
                {
                    mark = "x";
                }

                var cells = item.SubItems
                    .Cast<ListViewItem.ListViewSubItem>()
                    .Select(_ => _.Text);
                yield return $"  [{mark}] {string.Join(" | ", cells)}";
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
        var builds = " ";
        if (build.Checked)
        {
            builds = "x";
        }

        yield return $"[{builds}] {build.Text}";
    }

    /// <summary>
    /// The minimum publish age drop-down, the list of updates, how many are ticked, Reset and Build
    /// afterwards, for tests to pick as someone would.
    /// </summary>
    internal ComboBox MinPublishAge => minPublishAge;

    internal ListView Updates => list;

    internal CheckBox CountBox => count;

    internal Button ResetButton => reset;

    internal CheckBox BuildBox => build;
}
