using static CodeCommandsTests;

/// <summary>
/// Preview NuGet updates: its dialog, what it ticks by the minimum publish age, nuget.config's or
/// the settings', and gives back, and the whole of it gone through as the user goes through it,
/// found, asked and answered, then updated, against a local feed in the temp folder, which gives a
/// version the last write time of its nupkg as its publish date.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class NugetPreviewTests
{
    static DateTimeOffset now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    const string folder = @"C:\Code\CountryData";

    // An update of each kind, published 2, 12, 400 and 40 days ago, one its source didn't say when
    // it was, one 3 days old from a source nuget.config holds to 72 hours, and one a day old of a
    // package nuget.config exempts.
    static IReadOnlyList<PackageChange> changes =
    [
        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "Verify", "33.8.0", "33.9.0", now.AddDays(-2)),
        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "Polyfill", "9.0.0", "9.1.0", now.AddDays(-12)),
        Change(PackageChangeKind.Migration, @"src\Directory.Packages.props", "WindowsAzure.Storage", "9.3.3", "12.24.0", now.AddDays(-400)) with
        {
            Alternative = "Azure.Storage.Blobs"
        },
        Change(PackageChangeKind.VersionOverride, @"src\Tests\Tests.csproj", "NUnit", "3.13.0", "4.3.2", now.AddDays(-40)),
        Change(PackageChangeKind.Tool, @".config\dotnet-tools.json", "dotnet-ef", "9.0.0", "10.0.0", null),
        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "Humanizer.Core", "2.14.1", "3.0.1", now.AddDays(-3)) with
        {
            MinPublishAge = TimeSpan.FromHours(72)
        },
        Change(PackageChangeKind.Version, @"src\Directory.Packages.props", "Contoso.Core", "1.0.0", "1.1.0", now.AddDays(-1)) with
        {
            MinPublishAge = TimeSpan.Zero
        }
    ];

    static PackageChange Change(PackageChangeKind kind, string file, string package, string from, string to, DateTimeOffset? published) =>
        new(kind, Path.Combine(folder, file), package, NuGetVersion.Parse(from), NuGetVersion.Parse(to))
        {
            Published = published
        };

    // Under the file each is in, each ticked but the one published 2 days ago, short of the 7 days,
    // and the tool, whose source didn't say when, so has never reached it. Humanizer.Core, 3 days
    // old, and Contoso.Core, a day old, are ticked all the same, as nuget.config decides for them:
    // Humanizer.Core has reached its 72 hours, and Contoso.Core is exempt.
    [Test]
    public Task TicksThoseThatHaveReachedTheMinimumPublishAge()
    {
        using var form = new NugetPreviewForm(folder, changes, 168, now);
        return Verify(string.Join('\n', form.Describe()))
            .Snapshot(
                """
                Minimum publish age: 7 days
                src\Directory.Packages.props
                  [ ] Verify | 33.8.0 | 33.9.0 | 2 days ago | 7 days
                  [x] Polyfill | 9.0.0 | 9.1.0 | 12 days ago | 7 days
                  [x] WindowsAzure.Storage | 9.3.3 | Azure.Storage.Blobs 12.24.0 | 1 year ago | 7 days
                  [x] Humanizer.Core | 2.14.1 | 3.0.1 | 3 days ago | 3 days in nuget.config
                  [x] Contoso.Core | 1.0.0 | 1.1.0 | 1 day ago | Exempt in nuget.config
                src\Tests\Tests.csproj
                  [x] NUnit | 3.13.0 | 4.3.2 | 1 month ago | 7 days
                .config\dotnet-tools.json
                  [ ] dotnet-ef | 9.0.0 | 10.0.0 | Unknown | 7 days
                [-] 5 of 7 ticked
                [ ] Build afterwards
                """);
    }

    // Another minimum publish age ticks them again by it, over what was ticked by hand: none, every
    // one; 30 days, only those older, and those nuget.config decides for. With none ticked, Update
    // can't be pressed.
    [Test]
    public async Task AnotherMinimumPublishAgeTicksThemAgain()
    {
        using var form = new NugetPreviewForm(folder, changes, 168, now);
        form.Updates.Items[1].Checked = false;
        var choices = NugetPreviewForm.MinPublishAgeChoices.ToList();

        form.MinPublishAge.SelectedIndex = choices.IndexOf(0);
        var none = form.Picked.Select(_ => _.Package).ToList();
        form.MinPublishAge.SelectedIndex = choices.IndexOf(720);
        var month = form.Picked.Select(_ => _.Package).ToList();

        await Assert.That(none).IsEquivalentTo(["Verify", "Polyfill", "WindowsAzure.Storage", "Humanizer.Core", "Contoso.Core", "NUnit", "dotnet-ef"], CollectionOrdering.Matching);
        await Assert.That(month).IsEquivalentTo(["WindowsAzure.Storage", "Humanizer.Core", "Contoso.Core", "NUnit"], CollectionOrdering.Matching);
        await Assert.That(form.MinPublishAgeHours).IsEqualTo(720);

        using var tooNew = new NugetPreviewForm(folder, [changes[0]], 168, now);
        await Assert.That(tooNew.Picked).IsEmpty();
        await Assert.That(((Button) tooNew.AcceptButton!).Enabled).IsFalse();
    }

    // How many are ticked has a box, part ticked while some are. Clicked, it ticks every one, those
    // short of the minimum publish age too; clicked again, with every one ticked, it unticks them
    // all, and Update can't be pressed. Ticked one by one, the box follows.
    [Test]
    public async Task TheCountTicksThemAll()
    {
        using var form = new NugetPreviewForm(folder, changes, 168, now);
        // A list says an item was ticked only once it has a window, as it has shown
        _ = form.Updates.Handle;
        var accept = (Button) form.AcceptButton!;
        var box = form.CountBox;
        var part = box.CheckState;

        Click(box, EventArgs.Empty);
        var all = (form.Picked.Count, box.CheckState, accept.Enabled, box.Text);
        Click(box, EventArgs.Empty);
        var none = (form.Picked.Count, box.CheckState, accept.Enabled, box.Text);
        form.Updates.Items[0].Checked = true;
        var one = box.CheckState;
        foreach (ListViewItem item in form.Updates.Items)
        {
            item.Checked = true;
        }

        await Assert.That(part).IsEqualTo(CheckState.Indeterminate);
        await Assert.That(all).IsEqualTo((7, CheckState.Checked, true, "7 of 7 ticked"));
        await Assert.That(none).IsEqualTo((0, CheckState.Unchecked, false, "0 of 7 ticked"));
        await Assert.That(one).IsEqualTo(CheckState.Indeterminate);
        await Assert.That(box.CheckState).IsEqualTo(CheckState.Checked);

        using var tooNew = new NugetPreviewForm(folder, [changes[0]], 168, now);
        await Assert.That(tooNew.CountBox.CheckState).IsEqualTo(CheckState.Unchecked);
        Click(tooNew.CountBox, EventArgs.Empty);
        await Assert.That(tooNew.Picked.Select(_ => _.Package)).IsEquivalentTo(["Verify"]);
    }

    // A box or button clicked, as clicking it does, without its dialog shown.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnClick")]
    static extern void Click(Control control, EventArgs e);

    // A key pressed in a control, as pressing it does, without its dialog shown.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnKeyDown")]
    static extern void KeyDown(Control control, KeyEventArgs e);

    // NUnit's update in two files, both selected, has their rows copied, a line each, each with the
    // file it is in, a cell to a tab, and NUnit's name copied once. Ctrl+A selects Verify's too, so
    // the menu offers the names, and Ctrl+C copies the three rows. With none selected, there is no
    // menu.
    [Test]
    public async Task CopiesTheRowsSelected()
    {
        var elsewhere = changes[3] with
        {
            File = Path.Combine(folder, @"src\Other\Other.csproj")
        };
        using var form = new NugetPreviewForm(folder, [changes[0], changes[3], elsewhere], 168, now);
        _ = form.Updates.Handle;
        var none = form.RowMenu();
        form.Updates.Items[1].Selected = true;
        form.Updates.Items[2].Selected = true;
        var copied = new List<string>();
        var setClipboardText = FolderView.SetClipboardText;
        FolderView.SetClipboardText = copied.Add;
        List<string> oneName;
        List<string> twoNames;
        try
        {
            using (var menu = form.RowMenu()!)
            {
                oneName = [.. menu.Items.Cast<ToolStripItem>().Select(_ => _.Text!)];
                menu.Items[0].PerformClick();
                menu.Items[1].PerformClick();
            }

            KeyDown(form.Updates, new(Keys.Control | Keys.A));
            using (var menu = form.RowMenu()!)
            {
                twoNames = [.. menu.Items.Cast<ToolStripItem>().Select(_ => _.Text!)];
            }

            KeyDown(form.Updates, new(Keys.Control | Keys.C));
        }
        finally
        {
            FolderView.SetClipboardText = setClipboardText;
        }

        var verify = string.Join('\t', "Verify", "33.8.0", "33.9.0", "2 days ago", "7 days", @"src\Directory.Packages.props");
        var nunit = string.Join('\t', "NUnit", "3.13.0", "4.3.2", "1 month ago", "7 days", @"src\Tests\Tests.csproj");
        var nunitElsewhere = string.Join('\t', "NUnit", "3.13.0", "4.3.2", "1 month ago", "7 days", @"src\Other\Other.csproj");
        await Assert.That(none).IsNull();
        await Assert.That(oneName).IsEquivalentTo(["Copy", "Copy package name"], CollectionOrdering.Matching);
        await Assert.That(twoNames).IsEquivalentTo(["Copy", "Copy package names"], CollectionOrdering.Matching);
        await Assert.That(copied).IsEquivalentTo(
            [
                string.Join(Environment.NewLine, nunit, nunitElsewhere),
                "NUnit",
                string.Join(Environment.NewLine, verify, nunit, nunitElsewhere)
            ],
            CollectionOrdering.Matching);
    }

    // Verify, 2 days old, and dotnet-ef, whose source didn't say when, ticked by hand short of the 7
    // days, are warned of under the list.
    [Test]
    public Task TickedTooNewIsWarnedOf()
    {
        using var form = new NugetPreviewForm(folder, changes, 168, now);
        _ = form.Updates.Handle;
        form.Updates.Items[0].Checked = true;
        form.Updates.Items[6].Checked = true;
        return Verify(string.Join('\n', form.Describe()))
            .Snapshot(
                """
                Minimum publish age: 7 days
                src\Directory.Packages.props
                  [x] Verify | 33.8.0 | 33.9.0 | 2 days ago | 7 days
                  [x] Polyfill | 9.0.0 | 9.1.0 | 12 days ago | 7 days
                  [x] WindowsAzure.Storage | 9.3.3 | Azure.Storage.Blobs 12.24.0 | 1 year ago | 7 days
                  [x] Humanizer.Core | 2.14.1 | 3.0.1 | 3 days ago | 3 days in nuget.config
                  [x] Contoso.Core | 1.0.0 | 1.1.0 | 1 day ago | Exempt in nuget.config
                src\Tests\Tests.csproj
                  [x] NUnit | 3.13.0 | 4.3.2 | 1 month ago | 7 days
                .config\dotnet-tools.json
                  [x] dotnet-ef | 9.0.0 | 10.0.0 | Unknown | 7 days
                Warning: Verify and dotnet-ef are ticked, though they haven't reached their minimum publish age.
                [x] 7 of 7 ticked
                [ ] Build afterwards
                """);
    }

    // A version short of the minimum publish age nuget.config holds its source to starts unticked,
    // whatever is picked here, none included, and is warned of once ticked, the warning gone again
    // once it is unticked.
    [Test]
    public async Task ShortOfNuGetConfigsMinimumPublishAgeStartsUnticked()
    {
        var tooNew = changes[5] with
        {
            Published = now.AddDays(-1)
        };
        using var form = new NugetPreviewForm(folder, [tooNew, changes[1]], 0, now);
        _ = form.Updates.Handle;
        var opened = form.Describe().ToList();
        form.Updates.Items[0].Checked = true;
        var ticked = form.Describe().ToList();
        form.Updates.Items[0].Checked = false;

        await Assert.That(opened).IsEquivalentTo(
            [
                "Minimum publish age: None",
                @"src\Directory.Packages.props",
                "  [ ] Humanizer.Core | 2.14.1 | 3.0.1 | 1 day ago | 3 days in nuget.config",
                "  [x] Polyfill | 9.0.0 | 9.1.0 | 12 days ago | None",
                "[-] 1 of 2 ticked",
                "[ ] Build afterwards"
            ],
            CollectionOrdering.Matching);
        await Assert.That(ticked).Contains("Warning: Humanizer.Core is ticked, though it hasn't reached its minimum publish age.");
        await Assert.That(form.Describe()).IsEquivalentTo(opened, CollectionOrdering.Matching);
    }

    // Reset can be pressed only while the minimum publish age or the ticks aren't as the dialog
    // opened with, by hand ticked back included, and puts them back, over another minimum publish
    // age and every one ticked too. Build afterwards, not one of the updates, is left as it is.
    [Test]
    public async Task ResetPutsTheTicksBack()
    {
        using var form = new NugetPreviewForm(folder, changes, 168, now);
        _ = form.Updates.Handle;
        form.BuildBox.Checked = true;
        var reset = form.ResetButton;
        var opened = form.Describe().ToList();
        var atFirst = reset.Enabled;

        form.Updates.Items[0].Checked = true;
        form.Updates.Items[1].Checked = false;
        var ticked = reset.Enabled;
        Click(reset, EventArgs.Empty);
        var tickedReset = form.Describe().ToList();

        form.Updates.Items[1].Checked = false;
        form.Updates.Items[1].Checked = true;
        var tickedBack = reset.Enabled;

        form.MinPublishAge.SelectedIndex = NugetPreviewForm.MinPublishAgeChoices.ToList().IndexOf(720);
        Click(form.CountBox, EventArgs.Empty);
        var picked = reset.Enabled;
        Click(reset, EventArgs.Empty);

        await Assert.That(atFirst).IsFalse();
        await Assert.That(ticked).IsTrue();
        await Assert.That(tickedReset).IsEquivalentTo(opened, CollectionOrdering.Matching);
        await Assert.That(tickedBack).IsFalse();
        await Assert.That(picked).IsTrue();
        await Assert.That(form.Describe()).IsEquivalentTo(opened, CollectionOrdering.Matching);
        await Assert.That(form.MinPublishAgeHours).IsEqualTo(168);
        await Assert.That(reset.Enabled).IsFalse();
    }

    [Test]
    public Task Warning() =>
        Verify(
                new
                {
                    one = NugetPreviewForm.Warning(["Verify"]),
                    three = NugetPreviewForm.Warning(["Verify", "Polyfill", "NUnit"]),
                    five = NugetPreviewForm.Warning(["Verify", "Polyfill", "NUnit", "dotnet-ef", "Humanizer.Core"])
                })
            .Snapshot(
                """
                {
                  one: Verify is ticked, though it hasn't reached its minimum publish age.,
                  three: Verify, Polyfill and NUnit are ticked, though they haven't reached their minimum publish age.,
                  five: Verify, Polyfill, NUnit and 2 more are ticked, though they haven't reached their minimum publish age.
                }
                """);

    static PackageChange longName = changes[1] with
    {
        Package = "Contoso.Extensions.DependencyInjection.Abstractions.Testing.Fakes"
    };

    // A package name too long for the list as it first is widens the dialog until every column
    // fits.
    [Test]
    public async Task WidensToFitItsColumns()
    {
        using var form = new QuietForm(folder, [longName, .. changes], 24, now);
        form.Show();
        var list = form.Updates;
        var columns = list.Columns.Cast<ColumnHeader>().Sum(_ => _.Width);

        await Assert.That(columns).IsLessThanOrEqualTo(list.ClientSize.Width);
        await Assert.That(form.ClientSize.Width).IsGreaterThan(form.LogicalToDeviceUnits(900));
    }

    // With only so much room on the screen, the dialog grows only into it, and stays within it,
    // and with none, isn't made narrower.
    [Test]
    public async Task WidensNoFurtherThanTheScreen()
    {
        using var form = new QuietForm(folder, [longName, .. changes], 24, now);
        form.Show();
        form.Width = form.MinimumSize.Width;
        var narrow = form.Bounds;

        form.FitToColumns(narrow with { Width = narrow.Width + 50 });
        var grown = form.Bounds;
        form.FitToColumns(new(narrow.Location, new(100, 100)));

        await Assert.That(grown).IsEqualTo(narrow with { Width = narrow.Width + 50 });
        await Assert.That(form.Bounds).IsEqualTo(grown);
    }

    // Where nuget.config decides for every update, the minimum publish age is greyed out, and its
    // note says why.
    [Test]
    public Task NuGetConfigDecidingForEveryOneGreysItOut()
    {
        using var form = new NugetPreviewForm(folder, [changes[5], changes[6]], 168, now);
        var note = form.Controls.Find("minPublishAgeNote", true)[0];
        return Verify(string.Join('\n', form.Describe().Append(note.Text)))
            .Snapshot(
                """
                Minimum publish age: 7 days (disabled)
                src\Directory.Packages.props
                  [x] Humanizer.Core | 2.14.1 | 3.0.1 | 3 days ago | 3 days in nuget.config
                  [x] Contoso.Core | 1.0.0 | 1.1.0 | 1 day ago | Exempt in nuget.config
                [x] 2 of 2 ticked
                [ ] Build afterwards
                nuget.config sets it for every update here.
                """);
    }

    // A minimum publish age the settings have that isn't among those offered, from a settings file
    // edited by hand, is offered too, in its place among them, in hours where it isn't whole days.
    [Test]
    public async Task AMinimumPublishAgeNotOfferedIsAdded()
    {
        using var days = new NugetPreviewForm(folder, changes, 120, now);
        using var hours = new NugetPreviewForm(folder, changes, 36, now);

        await Assert.That(days.MinPublishAge.Items.Cast<string>()).IsEquivalentTo(["None", "1 day", "2 days", "3 days", "5 days", "7 days", "14 days", "30 days"], CollectionOrdering.Matching);
        await Assert.That(days.MinPublishAgeHours).IsEqualTo(120);
        await Assert.That(hours.MinPublishAge.Items.Cast<string>()).IsEquivalentTo(["None", "1 day", "36 hours", "2 days", "3 days", "7 days", "14 days", "30 days"], CollectionOrdering.Matching);
        await Assert.That(hours.MinPublishAgeHours).IsEqualTo(36);
    }

    [Test]
    public Task Description() =>
        Verify(
                new
                {
                    one = NugetPreviewForm.Description(1),
                    several = NugetPreviewForm.Description(12)
                })
            .Snapshot(
                """
                {
                  one: 1 update found. Tick those to make. One to a version that hasn't reached its minimum publish age starts unticked, as a version only just published is the likeliest to be pulled again, or to have been published by someone who shouldn't have.,
                  several: 12 updates found. Tick those to make. One to a version that hasn't reached its minimum publish age starts unticked, as a version only just published is the likeliest to be pulled again, or to have been published by someone who shouldn't have.
                }
                """);

    [Test]
    public async Task AgeText() =>
        await Assert.That(new[]
            {
                0,
                1,
                36,
                24,
                168
            }.Select(NugetPreviewForm.AgeText))
            .IsEquivalentTo(["None", "1 hour", "36 hours", "1 day", "7 days"], CollectionOrdering.Matching);

    // A minimum publish age counts from when the version was published: one published 7 days ago
    // less a minute hasn't reached 7 days, one 7 days ago has. With none, every one has. One
    // nuget.config holds to its own is held to that instead, whatever the one picked: 3 days old
    // has reached 72 hours, a day old or under hasn't, and neither has one whose source didn't say
    // when. One it exempts has, however young, and whether its source said when or not.
    [Test]
    public Task HasReachedTheMinimumPublishAgeToTheMinute()
    {
        var justShort = changes[0] with
        {
            Published = now.AddDays(-7).AddMinutes(1)
        };
        var justReached = changes[0] with
        {
            Published = now.AddDays(-7)
        };
        var heldADay = changes[5] with
        {
            Published = now.AddDays(-1)
        };
        var heldBack = changes[5] with
        {
            Published = now.AddHours(-6)
        };
        var heldUnknown = changes[5] with
        {
            Published = null
        };
        var exemptUnknown = changes[6] with
        {
            Published = null
        };
        (string Published, PackageChange Change, int Hours)[] published =
        [
            ("7 days less a minute ago, 7 days picked", justShort, 168),
            ("7 days ago, 7 days picked", justReached, 168),
            ("7 days less a minute ago, none picked", justShort, 0),
            ("not said, none picked", changes[4], 0),
            ("not said, 7 days picked", changes[4], 168),
            ("3 days ago, held to 72 hours, 30 days picked", changes[5], 720),
            ("a day ago, held to 72 hours, none picked", heldADay, 0),
            ("6 hours ago, held to 72 hours, none picked", heldBack, 0),
            ("not said, held to 72 hours, none picked", heldUnknown, 0),
            ("a day ago, exempt, 30 days picked", changes[6], 720),
            ("not said, exempt, 7 days picked", exemptUnknown, 168)
        ];

        return Verify(published.ToDictionary(_ => _.Published, _ => NugetPreviewForm.HasReachedMinPublishAge(_.Change, _.Hours, now)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  7 days less a minute ago, 7 days picked: false,
                  7 days ago, 7 days picked: true,
                  7 days less a minute ago, none picked: true,
                  not said, none picked: true,
                  not said, 7 days picked: false,
                  3 days ago, held to 72 hours, 30 days picked: true,
                  a day ago, held to 72 hours, none picked: false,
                  6 hours ago, held to 72 hours, none picked: false,
                  not said, held to 72 hours, none picked: false,
                  a day ago, exempt, 30 days picked: true,
                  not said, exempt, 7 days picked: true
                }
                """);
    }

    // Alpha's update, 10 days old, is ticked, and Beta's, 6 hours old, isn't, under the 1 day minimum
    // publish age there is at first, so Update makes Alpha's alone, and Beta is left as it was.
    [Test]
    public async Task UpdatesWhatIsTicked()
    {
        using var code = new Scratch();
        var repo = await Solution(code);
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(form =>
        {
            Shown = [.. form.Describe()];
            return DialogResult.OK;
        });

        var entry = await Preview(settings, repo);

        await Assert.That(Shown).IsEquivalentTo(
            [
                "Minimum publish age: 1 day",
                "Directory.Packages.props",
                "  [x] Alpha | 1.0.0 | 2.0.0 | 10 days ago | 1 day",
                "  [ ] Beta | 1.0.0 | 1.1.0 | 6 hours ago | 1 day",
                "[-] 1 of 2 ticked",
                "[ ] Build afterwards"
            ],
            CollectionOrdering.Matching);
        await Assert.That(entry.ToString()).IsEqualTo("Update NuGets – Repo: 1 package updated");
        await Assert.That(entry.Details).IsEqualTo("Directory.Packages.props\n  Alpha: 1.0.0 -> 2.0.0".ReplaceLineEndings());
        var props = await File.ReadAllTextAsync(Path.Combine(repo, "Directory.Packages.props"));
        await Assert.That(props).Contains("""<PackageVersion Include="Alpha" Version="2.0.0" />""");
        await Assert.That(props).Contains("""<PackageVersion Include="Beta" Version="1.0.0" />""");
    }

    // nuget.config holds the feed to 48 hours, and decides for Alpha's 2.0.0, 10 days old, which is
    // ticked though the settings hold updates to 30 days, and for Beta's 1.1.0, 6 hours old, which is
    // offered all the same, being newer than any that has reached it, but unticked, so Update leaves
    // Beta as it was. The settings' minimum publish age, deciding for none, is greyed out.
    [Test]
    public async Task NuGetConfigsMinimumPublishAgeDecides()
    {
        using var code = new Scratch();
        var repo = await Solution(code, minPublishAgeHours: 48);
        var settings = new Settings
        {
            CodeDirectory = code.Root,
            NuGetMinPublishAgeHours = 720
        };
        using var answers = new Answering(form =>
        {
            Shown = [.. form.Describe()];
            return DialogResult.OK;
        });

        var entry = await Preview(settings, repo);

        await Assert.That(Shown).IsEquivalentTo(
            [
                "Minimum publish age: 30 days (disabled)",
                "Directory.Packages.props",
                "  [x] Alpha | 1.0.0 | 2.0.0 | 10 days ago | 2 days in nuget.config",
                "  [ ] Beta | 1.0.0 | 1.1.0 | 6 hours ago | 2 days in nuget.config",
                "[-] 1 of 2 ticked",
                "[ ] Build afterwards"
            ],
            CollectionOrdering.Matching);
        await Assert.That(entry.ToString()).IsEqualTo("Update NuGets – Repo: 1 package updated");
        var props = await File.ReadAllTextAsync(Path.Combine(repo, "Directory.Packages.props"));
        await Assert.That(props).Contains("""<PackageVersion Include="Alpha" Version="2.0.0" />""");
        await Assert.That(props).Contains("""<PackageVersion Include="Beta" Version="1.0.0" />""");
    }

    // Beta's 1.1.0, 6 hours old, short of the 48 hours nuget.config holds the feed to, ticked by hand
    // all the same, is warned of, and made.
    [Test]
    public async Task TickedShortOfNuGetConfigsMinimumPublishAgeIsMade()
    {
        using var code = new Scratch();
        var repo = await Solution(code, minPublishAgeHours: 48);
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(form =>
        {
            _ = form.Updates.Handle;
            form.Updates.Items[1].Checked = true;
            Shown = [.. form.Describe()];
            return DialogResult.OK;
        });

        var entry = await Preview(settings, repo);

        await Assert.That(Shown).Contains("Warning: Beta is ticked, though it hasn't reached its minimum publish age.");
        await Assert.That(entry.ToString()).IsEqualTo("Update NuGets – Repo: 2 packages updated");
        var props = await File.ReadAllTextAsync(Path.Combine(repo, "Directory.Packages.props"));
        await Assert.That(props).Contains("""<PackageVersion Include="Alpha" Version="2.0.0" />""");
        await Assert.That(props).Contains("""<PackageVersion Include="Beta" Version="1.1.0" />""");
    }

    // Cancelled, nothing is updated, but the minimum publish age picked, none, is kept for next time.
    [Test]
    public async Task CancelledUpdatesNothingButKeepsTheMinimumPublishAge()
    {
        using var code = new Scratch();
        var repo = await Solution(code);
        var props = Path.Combine(repo, "Directory.Packages.props");
        var before = await File.ReadAllTextAsync(props);
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(form =>
        {
            form.MinPublishAge.SelectedIndex = 0;
            return DialogResult.Cancel;
        });

        var entry = await Preview(settings, repo);

        await Assert.That(entry.ToString()).IsEqualTo("Update NuGets – Repo: Cancelled");
        await Assert.That(await File.ReadAllTextAsync(props)).IsEqualTo(before);
        await Assert.That(settings.NuGetMinPublishAgeHours).IsEqualTo(0);
    }

    // Nothing to update, nothing is asked.
    [Test]
    public async Task NothingToUpdateAsksNothing()
    {
        using var code = new Scratch();
        var repo = code.At("Empty");
        Directory.CreateDirectory(repo);
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ => throw new InvalidOperationException("Asked"));

        var entry = await Preview(settings, repo);

        await Assert.That(entry.ToString()).IsEqualTo("Update NuGets – Empty: Nothing to update");
    }

#if DEBUG
    // As the readme shows it: what was found in CountryData, under the 1 day minimum publish age
    // there is at first, and nuget.config's where it sets one.
    [Test]
    public async Task Dialog()
    {
        using var form = new QuietForm(folder, changes, 24, now);
        form.Show();
        Application.DoEvents();
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }
#endif

    sealed class QuietForm(string folder, IReadOnlyList<PackageChange> changes, int minPublishAgeHours, DateTimeOffset now) :
        NugetPreviewForm(folder, changes, minPublishAgeHours, now)
    {
        protected override bool ShowWithoutActivation => true;

        // A screen 1920 wide, rather than the one it is on, which on the build's runner is only
        // 1024 wide. WinForms still keeps the dialog no wider than the real screen and 20 more, so
        // 1044 there, which the columns a long name needs have to fit within.
        protected override Rectangle WorkingArea => new(0, 0, 1920, 1080);

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
        }
    }

    // What the dialog showed, in the last test to answer it.
    static List<string> Shown { get; set; } = [];

    static async Task<ActionLog.Entry> Preview(Settings settings, string repo)
    {
        using var owner = new Control();
        return await CodeMenu.PreviewNugets(owner, settings, [repo]);
    }

    // Preview NuGet updates' dialog answered as the test says, then what answered it before put
    // back, and the Actions panel emptied.
    sealed class Answering : IDisposable
    {
        Func<Form, Control, Task<DialogResult>> showing = CodeMenu.ShowingForm;

        public Answering(Func<NugetPreviewForm, DialogResult> answer) =>
            CodeMenu.ShowingForm = (form, _) => Task.FromResult(answer((NugetPreviewForm) form));

        public void Dispose()
        {
            CodeMenu.ShowingForm = showing;
            ActionLog.Reset();
        }
    }

    // A repository with a solution using central packages, Alpha and Beta, each a version behind
    // a local feed: Alpha's newest 10 days old, Beta's 6 hours old. With minPublishAgeHours,
    // nuget.config holds the feed to it. Each made in the same scratch shares the feed.
    internal static async Task<string> Solution(Scratch code, int? minPublishAgeHours = null, string name = "Repo")
    {
        var feed = code.At("feed");
        if (!Directory.Exists(feed))
        {
            Directory.CreateDirectory(feed);
            var old = DateTime.UtcNow.AddDays(-100);
            WritePackage(feed, "Alpha", "1.0.0", old);
            WritePackage(feed, "Alpha", "2.0.0", DateTime.UtcNow.AddDays(-10));
            WritePackage(feed, "Beta", "1.0.0", old);
            WritePackage(feed, "Beta", "1.1.0", DateTime.UtcNow.AddHours(-6));
        }

        var repo = code.At(name);
        Directory.CreateDirectory(repo);
        var minPublishAge = "";
        if (minPublishAgeHours != null)
        {
            minPublishAge = $" minPublishAgeHours=\"{minPublishAgeHours}\"";
        }

        await File.WriteAllTextAsync(
            Path.Combine(repo, "nuget.config"),
            $"""
             <?xml version="1.0" encoding="utf-8"?>
             <configuration>
               <packageSources>
                 <clear />
                 <add key="local" value="{feed}"{minPublishAge} />
               </packageSources>
             </configuration>
             """);
        await File.WriteAllTextAsync(Path.Combine(repo, "Repo.slnx"), "<Solution />");
        await File.WriteAllTextAsync(
            Path.Combine(repo, "Directory.Packages.props"),
            """
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="Alpha" Version="1.0.0" />
                <PackageVersion Include="Beta" Version="1.0.0" />
              </ItemGroup>
            </Project>
            """);
        return repo;
    }

    // A package in a local folder feed, as old as published says.
    static void WritePackage(string feed, string id, string version, DateTime published)
    {
        var path = Path.Combine(feed, $"{id}.{version}.nupkg");
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry($"{id}.nuspec").Open()))
        {
            writer.Write(
                $"""
                 <?xml version="1.0" encoding="utf-8"?>
                 <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">
                   <metadata>
                     <id>{id}</id>
                     <version>{version}</version>
                     <authors>Lode</authors>
                     <description>Test package</description>
                   </metadata>
                 </package>
                 """);
        }

        File.SetLastWriteTimeUtc(path, published);
    }
}
