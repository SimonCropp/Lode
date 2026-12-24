/// <summary>
/// Clean up branches: its dialog, what Tick suggested ticks by how long makes a branch stale, and
/// what the dialog gives back,
/// and the whole of it gone through as the user goes through it, read, asked and answered, then
/// deleted, against throwaway repositories in the temp folder.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
// By then BranchCleanupTests, outside the windows lane, has made the repository Repo copies.
[LastInTheWindowsLane]
public class CleanUpBranchesFormTests
{
    static DateTimeOffset now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    const string repo = @"C:\Code\Lode";

    static BranchCleanup.Branch Branch(string name, int daysAgo, string? upstream = null, bool gone = false, int unpushed = 0, int? ahead = 1, int? files = 1, bool stashed = false, string? defaultBranch = "main", string repo = repo) =>
        new(repo, name, now.AddDays(-daysAgo), upstream, gone, unpushed, defaultBranch, ahead, files, stashed);

    // The longest since a commit first, as they are read: one of each way a branch can stand.
    static IReadOnlyList<BranchCleanup.Branch> branches =
    [
        Branch("old-pushed", 400, "origin/old-pushed"),
        Branch("stashed", 300, ahead: 0, files: null, stashed: true),
        Branch("old-local", 200),
        Branch("old-ahead", 120, "origin/old-ahead", unpushed: 2),
        Branch("merged", 60, "origin/merged", ahead: 0, files: null),
        Branch("quiet", 45, "origin/quiet"),
        Branch("squashed", 30, ahead: 3, files: 0),
        Branch("gone", 10, "origin/gone", gone: true, ahead: 2, files: 4),
        Branch("recent", 2, "origin/recent")
    ];

    // Those only on the remote are listed only while Include remote branches is ticked, and
    // unticked as it is, so none is deleted unseen.
    [Test]
    public async Task OnlyOnTheRemoteAreListedWhileFromRemoteIsTicked()
    {
        var onlyRemote = Branch("origin/spare", 20, "origin/spare", ahead: 0, files: null) with { OnlyRemote = true };
        using var form = new CleanUpBranchesForm([.. branches, onlyRemote], 90, now);

        await Assert.That(form.Branches.Items.Count).IsEqualTo(9);

        form.IncludeRemoteBox.Checked = true;
        await Assert.That(form.Branches.Items.Count).IsEqualTo(10);
        await Assert.That(form.Describe()).Contains("[ ] origin/spare | 20 days ago | Remote only | Merged | Merged into main");
        Click(form.Suggested, EventArgs.Empty);
        await Assert.That(form.Picked.Select(_ => _.Name)).Contains("origin/spare");

        form.IncludeRemoteBox.Checked = false;
        await Assert.That(form.Branches.Items.Count).IsEqualTo(9);
        await Assert.That(form.Picked.Select(_ => _.Name)).DoesNotContain("origin/spare");

        form.IncludeRemoteBox.Checked = true;
        await Assert.That(form.Picked.Select(_ => _.Name)).DoesNotContain("origin/spare");
    }

    // Every branch only on the remote, nothing is listed until Include remote branches is ticked,
    // and how many are ticked and Tick suggested aren't shown till then.
    [Test]
    public async Task NothingListedShowsNoCountNorTickSuggested()
    {
        var onlyRemote = Branch("origin/spare", 20, "origin/spare", ahead: 0, files: null) with { OnlyRemote = true };
        // Shown, off the screen, as Visible is false for every control of a form that isn't
        using var form = new QuietForm([onlyRemote], 90, now);
        form.Show();

        await Assert.That(form.CountBox.Visible).IsFalse();
        await Assert.That(form.Suggested.Visible).IsFalse();

        form.IncludeRemoteBox.Checked = true;
        await Assert.That(form.CountBox.Visible).IsTrue();
        await Assert.That(form.Suggested.Visible).IsTrue();
    }

    // The columns fitted again once those only on the remote are listed, as narrow as their
    // headings while nothing was.
    [Test]
    public async Task ColumnsFitThoseOnlyOnTheRemoteOnceListed()
    {
        var onlyRemote = Branch("origin/a-long-branch-name", 20, "origin/a-long-branch-name", ahead: 0, files: null) with { OnlyRemote = true };
        using var form = new QuietForm([onlyRemote], 90, now);
        form.Show();
        var empty = form.Branches.Columns[0].Width;

        form.IncludeRemoteBox.Checked = true;

        await Assert.That(form.Branches.Columns[0].Width).IsGreaterThan(empty);
        await Assert.That(form.Branches.Columns[2].Width).IsGreaterThanOrEqualTo(TextRenderer.MeasureText("Remote only", form.Branches.Font).Width);
    }

    // None starts ticked, so Delete can't be pressed, though why each looks done with or not is
    // said, and Tick suggested can be.
    [Test]
    public async Task NoneStartsTicked()
    {
        using var form = new CleanUpBranchesForm(branches, 90, now);
        var shown = form.Describe().ToList();

        await Assert.That(form.Picked).IsEmpty();
        await Assert.That(shown).Contains("[ ] merged | 2 months ago | origin/merged | Merged | Merged into main");
        await Assert.That(shown[^1]).IsEqualTo("[ ] 0 of 9 ticked");
        await Assert.That(((Button) form.AcceptButton!).Enabled).IsFalse();
        await Assert.That(form.Suggested.Enabled).IsTrue();
    }

    // Stale after 3 months, Tick suggested ticks merged, squashed and gone, whatever their age,
    // and old-pushed, stale with every commit on origin. Gone's commits aren't all on main, and
    // origin has let its go, so it is warned of. With every one it ticks ticked, it can't be
    // pressed again.
    [Test]
    public async Task TickSuggestedTicksThoseDoneWith()
    {
        using var form = new CleanUpBranchesForm(branches, 90, now);
        Click(form.Suggested, EventArgs.Empty);

        await Assert.That(form.Suggested.Enabled).IsFalse();
        await Verify(string.Join('\n', form.Describe()))
            .Snapshot(
                """
                Stale after: 3 months
                Branch | Last commit | Remote | Against main | Why
                [x] old-pushed | 1 year ago | origin/old-pushed | 1 commit, 1 file | No commits in 3 months, and origin has every one
                [ ] stashed | 10 months ago | Not published | Merged | Has changes left on it, stashed
                [ ] old-local | 6 months ago | Not published | 1 commit, 1 file | No commits in 3 months, but never published
                [ ] old-ahead | 4 months ago | origin/old-ahead, 2 not pushed | 1 commit, 1 file | No commits in 3 months, but 2 commits aren't pushed
                [x] merged | 2 months ago | origin/merged | Merged | Merged into main
                [ ] quiet | 1 month ago | origin/quiet | 1 commit, 1 file | Committed to within 3 months
                [x] squashed | 1 month ago | Not published | Changes merged | Its changes are already in main, likely squash-merged
                [x] gone | 10 days ago | Deleted from origin | 2 commits, 4 files | Deleted from origin
                [ ] recent | 2 days ago | origin/recent | 1 commit, 1 file | Committed to within 3 months
                Warning: gone is ticked, though it has commits neither its default branch nor its remote has.
                [-] 4 of 9 ticked
                """);
    }

    // Another length says why by it, what is ticked left as it is: 1 month makes quiet stale too,
    // so Tick suggested ticks it as well, beside old-local, ticked by hand. 1 year leaves only
    // old-pushed stale. With none that looks done with, Tick suggested can't be pressed.
    [Test]
    public async Task AnotherStaleLengthSaysWhyByIt()
    {
        using var form = new CleanUpBranchesForm(branches, 90, now);
        var choices = CleanUpBranchesForm.StaleChoices.ToList();
        form.Branches.Items[2].Checked = true;

        form.Stale.SelectedIndex = choices.IndexOf(30);
        var quietWhy = form.Branches.Items[5].SubItems[4].Text;
        var untouched = form.Picked.Select(_ => _.Name).ToList();
        Click(form.Suggested, EventArgs.Empty);
        var month = form.Picked.Select(_ => _.Name).ToList();
        Click(form.CountBox, EventArgs.Empty);
        Click(form.CountBox, EventArgs.Empty);
        form.Stale.SelectedIndex = choices.IndexOf(365);
        Click(form.Suggested, EventArgs.Empty);
        var year = form.Picked.Select(_ => _.Name).ToList();

        await Assert.That(quietWhy).IsEqualTo("No commits in 1 month, and origin has every one");
        await Assert.That(untouched).IsEquivalentTo(["old-local"]);
        await Assert.That(month).IsEquivalentTo(["old-pushed", "old-local", "merged", "quiet", "squashed", "gone"], CollectionOrdering.Matching);
        await Assert.That(year).IsEquivalentTo(["old-pushed", "merged", "squashed", "gone"], CollectionOrdering.Matching);
        await Assert.That(form.StaleDays).IsEqualTo(365);

        using var recent = new CleanUpBranchesForm([branches[8]], 90, now);
        await Assert.That(recent.Suggested.Enabled).IsFalse();
    }

    // How many are ticked has a box, part ticked while some are. Clicked, it ticks every one;
    // clicked again, with every one ticked, it unticks them all, and Delete can't be pressed.
    // Ticked one by one, the box follows.
    [Test]
    public async Task TheCountTicksThemAll()
    {
        using var form = new CleanUpBranchesForm(branches, 90, now);
        // A list says an item was ticked only once it has a window, as it has shown
        _ = form.Branches.Handle;
        var accept = (Button) form.AcceptButton!;
        var box = form.CountBox;
        var start = box.CheckState;

        Click(box, EventArgs.Empty);
        var all = (form.Picked.Count, box.CheckState, accept.Enabled, box.Text);
        Click(box, EventArgs.Empty);
        var none = (form.Picked.Count, box.CheckState, accept.Enabled, box.Text);
        form.Branches.Items[0].Checked = true;
        var one = box.CheckState;

        await Assert.That(start).IsEqualTo(CheckState.Unchecked);
        await Assert.That(all).IsEqualTo((9, CheckState.Checked, true, "9 of 9 ticked"));
        await Assert.That(none).IsEqualTo((0, CheckState.Unchecked, false, "0 of 9 ticked"));
        await Assert.That(one).IsEqualTo(CheckState.Indeterminate);
    }

    // A box or button clicked, as clicking it does, without its dialog shown.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnClick")]
    static extern void Click(Control control, EventArgs e);

    // Old-local, never published, old-ahead, with commits not pushed, and gone, ticked by hand,
    // are warned of, and the warning goes once they are unticked.
    [Test]
    public async Task TickedWithCommitsNowhereElseIsWarnedOf()
    {
        using var form = new CleanUpBranchesForm(branches, 90, now);
        _ = form.Branches.Handle;
        form.Branches.Items[2].Checked = true;
        form.Branches.Items[3].Checked = true;
        form.Branches.Items[7].Checked = true;
        var ticked = form.Describe().ToList();
        form.Branches.Items[2].Checked = false;
        form.Branches.Items[3].Checked = false;
        form.Branches.Items[7].Checked = false;

        await Assert.That(ticked).Contains("Warning: old-local, old-ahead and gone are ticked, though they have commits neither their default branch nor their remote has.");
        await Assert.That(form.Describe().Any(_ => _.StartsWith("Warning:"))).IsFalse();
    }

    // Several repositories each have their own heading, and where their default branches have
    // other names, how far each is from it is against the default branch.
    [Test]
    public Task SeveralRepositoriesAreEachUnderTheirOwn()
    {
        using var form = new CleanUpBranchesForm(
            [
                Branch("merged", 60, ahead: 0, files: null),
                Branch("feature", 5, "origin/feature"),
                Branch("release", 200, "origin/release", ahead: 0, files: null, defaultBranch: "master", repo: @"C:\Code\Verify")
            ],
            90,
            now);
        return Verify(string.Join('\n', form.Describe()))
            .Snapshot(
                """
                Stale after: 3 months
                Branch | Last commit | Remote | Against default | Why
                Lode
                  [ ] merged | 2 months ago | Not published | Merged | Merged into main
                  [ ] feature | 5 days ago | origin/feature | 1 commit, 1 file | Committed to within 3 months
                Verify
                  [ ] release | 6 months ago | origin/release | Merged | Merged into master
                [ ] 0 of 3 ticked
                """);
    }

    // A length the settings have that isn't among those offered, from a settings file edited by
    // hand, is offered too, in its place among them.
    [Test]
    public async Task AStaleLengthNotOfferedIsAdded()
    {
        using var form = new CleanUpBranchesForm(branches, 45, now);

        await Assert.That(form.Stale.Items.Cast<string>()).IsEquivalentTo(["2 weeks", "1 month", "45 days", "3 months", "6 months", "1 year"], CollectionOrdering.Matching);
        await Assert.That(form.StaleDays).IsEqualTo(45);
    }

    [Test]
    public Task Description() =>
        Verify(
                new
                {
                    one = CleanUpBranchesForm.Description(1, [repo], ["main", "develop"]),
                    several = CleanUpBranchesForm.Description(12, [repo, @"C:\Code\Verify"], ["main", "master", "main"], 2)
                })
            .Snapshot(
                """
                {
                  one:
                1 branch in Lode. Not listed, as kept or checked out: develop, main.
                Tick those to delete. Tick suggested ticks those that look done with:
                • Merged into the default branch, or every change in it
                • Deleted from their remote, as a merged pull request's is
                • Stale, with every commit on their remote
                Deleted here only. Include remote branches lists those only on the remote, and deletes those ticked from their remote too.
                The commit each was at is in the Actions panel, to get it back.,
                  several:
                12 branches in 2 repositories. Not listed, as kept or checked out: main, master. 2 more only on the remote.
                Tick those to delete. Tick suggested ticks those that look done with:
                • Merged into the default branch, or every change in it
                • Deleted from their remote, as a merged pull request's is
                • Stale, with every commit on their remote
                Deleted here only. Include remote branches lists those only on the remote, and deletes those ticked from their remote too.
                The commit each was at is in the Actions panel, to get it back.
                }
                """);

    [Test]
    public Task Warning() =>
        Verify(
                new
                {
                    one = CleanUpBranchesForm.Warning(["gone"]),
                    three = CleanUpBranchesForm.Warning(["gone", "local", "ahead"]),
                    five = CleanUpBranchesForm.Warning(["gone", "local", "ahead", "spike", "draft"])
                })
            .Snapshot(
                """
                {
                  one: gone is ticked, though it has commits neither its default branch nor its remote has.,
                  three: gone, local and ahead are ticked, though they have commits neither their default branch nor their remote has.,
                  five: gone, local, ahead and 2 more are ticked, though they have commits neither their default branch nor their remote has.
                }
                """);

    // Tick suggested ticks merged, squashed and gone, as their work is on main or origin let them
    // go; the rest, committed to just now, it doesn't, so Delete deletes the three alone, and the
    // entry stays, with the commit each was at.
    [Test]
    public async Task DeletesWhatIsTicked()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = await BranchCleanupTests.Repo(code);
        var gone = CodeCommandsTests.Scratch.Git(made, "rev-parse", "--short", "gone");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ =>
        {
            Click(_.Suggested, EventArgs.Empty);
            Shown = [.. _.Picked.Select(_ => _.Name)];
            return DialogResult.OK;
        });

        var entry = await CleanUp(settings, made);

        await Assert.That(Shown.Order()).IsEquivalentTo(["gone", "merged", "squashed"], CollectionOrdering.Matching);
        await Assert.That(Confirmed.Order()).IsEquivalentTo(["gone", "merged", "squashed"], CollectionOrdering.Matching);
        await Assert.That(entry.ToString()).IsEqualTo("Git clean up branches – Repo: 3 branches deleted");
        await Assert.That(entry.Details).Contains($"Deleted branch gone (was {gone}).");
        await Assert.That(entry.AgesOut).IsFalse();
        await Assert.That(CodeCommandsTests.Scratch.Git(made, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["ahead", "current", "local", "main", "pushed", "worktree"]);
    }

    // Cancelled at the confirmation, after Delete, nothing is deleted.
    [Test]
    public async Task CancelledAtTheConfirmationDeletesNothing()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = await BranchCleanupTests.Repo(code);
        var before = CodeCommandsTests.Scratch.Git(made, "branch", "--format=%(refname:short)");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(
            _ =>
            {
                Click(_.Suggested, EventArgs.Empty);
                return DialogResult.OK;
            },
            confirm: DialogResult.Cancel);

        var entry = await CleanUp(settings, made);

        await Assert.That(Confirmed.Count).IsEqualTo(3);
        await Assert.That(entry.ToString()).IsEqualTo("Git clean up branches – Repo: Cancelled");
        await Assert.That(CodeCommandsTests.Scratch.Git(made, "branch", "--format=%(refname:short)")).IsEqualTo(before);
    }

    // Include remote branches ticked, pushed goes from origin too, and the confirmation
    // says so by it.
    [Test]
    public async Task DeletesFromTheRemoteTooWhereTicked()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = await BranchCleanupTests.Repo(code);
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ =>
        {
            foreach (ListViewItem item in _.Branches.Items)
            {
                item.Checked = item.Text is "pushed" or "merged";
            }

            _.IncludeRemoteBox.Checked = true;
            return DialogResult.OK;
        });

        var entry = await CleanUp(settings, made);

        await Assert.That(Confirmed.Order()).IsEquivalentTo(["merged", "pushed, and origin/pushed"], CollectionOrdering.Matching);
        await Assert.That(entry.ToString()).IsEqualTo("Git clean up branches – Repo: 2 branches deleted, 1 from the remote too");
        await Assert.That(CodeCommandsTests.Scratch.Git(made, "ls-remote", "--heads", "origin", "pushed")).IsEqualTo("");
    }

    [Test]
    public Task Confirmation() =>
        Verify(
                new
                {
                    one = ConfirmDeleteBranchesForm.Description([Branch("merged", 30, upstream: "origin/merged")], fromRemote: false),
                    oneRemote = ConfirmDeleteBranchesForm.Description([Branch("merged", 30, upstream: "origin/merged")], fromRemote: true),
                    several = ConfirmDeleteBranchesForm.Description([Branch("merged", 30, upstream: "origin/merged"), Branch("local", 30)], fromRemote: false),
                    someRemote = ConfirmDeleteBranchesForm.Description([Branch("merged", 30, upstream: "origin/merged"), Branch("quiet", 30, upstream: "origin/quiet"), Branch("local", 30)], fromRemote: true),
                    lines = ConfirmDeleteBranchesForm.Lines(
                    [
                        Branch("merged", 30, upstream: "origin/merged"),
                        Branch("gone", 30, upstream: "origin/gone", gone: true),
                        Branch("feature", 30, upstream: "origin/feature", repo: @"C:\Code\Verify")
                    ],
                    fromRemote: true)
                })
            .Snapshot(
                """
                {
                  one:
                Delete this branch?
                The commit it was at will be in the Actions panel, to get it back.,
                  oneRemote:
                Delete this branch?
                The remote branch listed is deleted for everyone.
                The commit it was at will be in the Actions panel, to get it back.,
                  several:
                Delete these 2 branches?
                The commit each was at will be in the Actions panel, to get them back.,
                  someRemote:
                Delete these 3 branches?
                The 2 remote branches listed are deleted for everyone.
                The commit each was at will be in the Actions panel, to get them back.,
                  lines: [
                    Lode: merged, and origin/merged,
                    Lode: gone,
                    Verify: feature, and origin/feature
                  ]
                }
                """);

    // Every repository in the folder is read, each under its own heading, and Tick suggested
    // ticks those that look done with in each.
    [Test]
    public async Task ReadsEveryRepositoryInTheFolder()
    {
        using var code = new CodeCommandsTests.Scratch();
        await BranchCleanupTests.Repo(code, "Alpha");
        await BranchCleanupTests.Repo(code, "Beta");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ =>
        {
            Click(_.Suggested, EventArgs.Empty);
            Shown = [.. _.Describe()];
            return DialogResult.Cancel;
        });

        await CleanUp(settings, code.Root);

        await Assert.That(Shown).Contains("Alpha");
        await Assert.That(Shown).Contains("Beta");
        await Assert.That(Shown).Contains("[-] 6 of 12 ticked");
    }

    // Cancelled, nothing is deleted, but the length picked, 1 year, is kept for next time.
    [Test]
    public async Task CancelledDeletesNothingButKeepsTheStaleLength()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = await BranchCleanupTests.Repo(code);
        var before = CodeCommandsTests.Scratch.Git(made, "branch", "--format=%(refname:short)");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ =>
        {
            _.Stale.SelectedIndex = CleanUpBranchesForm.StaleChoices.ToList().IndexOf(365);
            return DialogResult.Cancel;
        });

        var entry = await CleanUp(settings, made);

        await Assert.That(entry.ToString()).IsEqualTo("Git clean up branches – Repo: Cancelled");
        await Assert.That(CodeCommandsTests.Scratch.Git(made, "branch", "--format=%(refname:short)")).IsEqualTo(before);
        await Assert.That(settings.BranchStaleDays).IsEqualTo(365);
    }

    // Only the default branch, nothing is asked.
    [Test]
    public async Task NothingToWeighAsksNothing()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = code.CreateRepo("Repo");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var answers = new Answering(_ => throw new InvalidOperationException("Asked"));

        var entry = await CleanUp(settings, made);

        await Assert.That(entry.ToString()).IsEqualTo("Git clean up branches – Repo: No branches to clean up");
    }

#if DEBUG
    // As docs/git.md shows it: a repository's branches, stale after 3 months.
    [Test]
    public async Task Dialog()
    {
        using var form = new QuietForm(branches, 90, now, ["main", "develop", "wip"]);
        form.Show();
        Application.DoEvents();
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }

    // Several repositories, each branch set in from the heading of its own.
    [Test]
    public async Task SeveralRepositoriesDialog()
    {
        using var form = new QuietForm(
            [
                Branch("merged", 60, ahead: 0, files: null),
                Branch("feature", 5, "origin/feature"),
                Branch("release", 200, "origin/release", ahead: 0, files: null, defaultBranch: "master", repo: @"C:\Code\Verify")
            ],
            90,
            now);
        form.Show();
        Application.DoEvents();
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }

    // The confirmation, three ticked, from their remote too.
    [Test]
    public async Task ConfirmationDialog()
    {
        using var form = new QuietConfirmForm(
            [
                Branch("merged", 60, upstream: "origin/merged"),
                Branch("old-pushed", 400, upstream: "origin/old-pushed"),
                Branch("gone", 30, upstream: "origin/gone", gone: true)
            ],
            fromRemote: true);
        form.Show();
        Application.DoEvents();
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }
#endif

    sealed class QuietConfirmForm(IReadOnlyList<BranchCleanup.Branch> picked, bool fromRemote) :
        ConfirmDeleteBranchesForm(picked, fromRemote)
    {
        protected override bool ShowWithoutActivation => true;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
        }
    }

    sealed class QuietForm(IReadOnlyList<BranchCleanup.Branch> branches, int staleDays, DateTimeOffset now, IReadOnlyList<string>? omitted = null) :
        CleanUpBranchesForm(branches, staleDays, now, omitted)
    {
        protected override bool ShowWithoutActivation => true;

        // A screen 1920 wide, rather than the one it is on, which on the build's runner is only
        // 1024 wide.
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

    static async Task<ActionLog.Entry> CleanUp(Settings settings, string folder)
    {
        using var owner = new Control();
        return await CodeMenu.CleanUpBranches(owner, settings, [folder]);
    }

    // What the confirmation listed, in the last test to answer it. Empty where it wasn't asked.
    static List<string> Confirmed { get; set; } = [];

    // Clean up branches' dialog answered as the test says, and the confirmation after it with
    // confirm, Delete unless the test says otherwise, then what answered them before put back, and
    // the Actions panel emptied.
    sealed class Answering : IDisposable
    {
        Func<Form, Control, Task<DialogResult>> showing = CodeMenu.ShowingForm;

        public Answering(Func<CleanUpBranchesForm, DialogResult> answer, DialogResult confirm = DialogResult.OK)
        {
            Confirmed = [];
            CodeMenu.ShowingForm = (form, _) =>
            {
                if (form is ConfirmDeleteBranchesForm confirmation)
                {
                    Confirmed = [.. confirmation.Listed];
                    return Task.FromResult(confirm);
                }

                return Task.FromResult(answer((CleanUpBranchesForm) form));
            };
        }

        public void Dispose()
        {
            CodeMenu.ShowingForm = showing;
            ActionLog.Reset();
        }
    }
}
