/// <summary>
/// The status bar's worktree drop-up: the worktrees grouped and filtered, what each has to
/// commit, push and pull, the keys, and what it gives once closed. The worktrees are made up, so
/// no repository is needed.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class WorktreePickerTests
{
    internal const string Main = @"C:\Code\OfficeHost";
    internal const string Agent = @"C:\Code\OfficeHost\.claude\worktrees\protocol-client-e9f80e";

    // As OfficeHost was: the main worktree on main, with one a coding agent added inside it, on a
    // branch of its own, then one added beside it, one detached, and one whose folder has gone.
    internal static readonly GitWorktrees.Listing Listing = new(
    [
        new(Main, "ddb0cf9aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "main", Main: true),
        new(Agent, "914490dbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "simon/protocol-client-e9f80e", Main: false),
        new(@"C:\Code\OfficeHost-sharepoint", "2e98fe9ccccccccccccccccccccccccccccccccc", "fix-sharepoint-module-build", Main: false),
        new(@"C:\Code\OfficeHost-bisect", "1234567ddddddddddddddddddddddddddddddddd", null, Main: false, Locked: true),
        new(@"C:\Code\OfficeHost-old", "7654321eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee", "old", Main: false, Missing: true)
    ]);

    // What OfficeHost's worktree held: a change, and two commits on a branch not yet published.
    internal static readonly GitState AgentState = new GitState("simon/protocol-client-e9f80e", "914490d", 0, 0, [new(".editorconfig", GitChange.Modified)])
    {
        Unpublished = true,
        Worktrees = 2
    };

    internal static readonly GitState SharepointState = new GitState("fix-sharepoint-module-build", "2e98fe9", 2, 1, [])
    {
        UpstreamName = "origin/fix-sharepoint-module-build",
        Worktrees = 2
    };

    // A row as the tests show it: a heading in capitals, a worktree indented under it, the one
    // the bar is about ticked, and a message as it is.
    static IEnumerable<string> Describe(IEnumerable<WorktreePicker.Row> rows, string current = Main) =>
        rows.Select(_ =>
        {
            if (_.Heading)
            {
                return _.Text.ToUpperInvariant();
            }

            if (_.Worktree is not { } worktree)
            {
                return _.Text;
            }

            var tick = "  ";
            if (worktree.Path == current)
            {
                tick = "✓ ";
            }

            return $"  {tick}{worktree.Name}  [{WorktreePicker.Note(worktree, null)}]";
        });

    [Test]
    public Task Rows() =>
        Verify(
                new
                {
                    finding = Describe(WorktreePicker.RowsFor(null, "")),
                    all = Describe(WorktreePicker.RowsFor(Listing, "")),
                    // By its branch as well as its name; only the groups with a match keep their
                    // headings.
                    byBranch = Describe(WorktreePicker.RowsFor(Listing, "sharepoint")),
                    byName = Describe(WorktreePicker.RowsFor(Listing, "protocol")),
                    noMatch = Describe(WorktreePicker.RowsFor(Listing, "zzz")),
                    none = Describe(WorktreePicker.RowsFor(new([]), "")),
                    failed = Describe(WorktreePicker.RowsFor(new([], "fatal: not a git repository\nmore"), ""))
                })
            .Snapshot(
                """
                {
                  finding: [
                    Finding worktrees…
                  ],
                  all: [
                    MAIN WORKTREE,
                      ✓ OfficeHost  [main],
                    LINKED WORKTREES,
                        protocol-client-e9f80e  [simon/protocol-client-e9f80e],
                        OfficeHost-sharepoint  [fix-sharepoint-module-build],
                        OfficeHost-bisect  [locked · Detached at 1234567],
                        OfficeHost-old  [missing · old]
                  ],
                  byBranch: [
                    LINKED WORKTREES,
                        OfficeHost-sharepoint  [fix-sharepoint-module-build]
                  ],
                  byName: [
                    LINKED WORKTREES,
                        protocol-client-e9f80e  [simon/protocol-client-e9f80e]
                  ],
                  noMatch: [
                    No worktree matches
                  ],
                  none: [
                    No worktrees
                  ],
                  failed: [
                    Couldn't read the worktrees: fatal: not a git repository
                  ]
                }
                """);

    // Once read, what each has to commit, publish, push and pull, as the status bar says them,
    // after its branch.
    [Test]
    public async Task NotesSayWhatEachHasToDo()
    {
        await Assert.That(WorktreePicker.Note(Listing.Worktrees[1], AgentState)).IsEqualTo("simon/protocol-client-e9f80e · 1 change · not published");
        await Assert.That(WorktreePicker.Note(Listing.Worktrees[2], SharepointState)).IsEqualTo("fix-sharepoint-module-build · 2 ahead · 1 behind");
        await Assert.That(WorktreePicker.Note(Listing.Worktrees[0], new("main", "ddb0cf9", 0, 0, []))).IsEqualTo("main");
    }

    static async Task<WorktreePicker> Open(string search = "", string current = Main)
    {
        var picker = new WorktreePicker(current)
        {
            Location = new(-20000, -20000),
            Search = search
        };
        picker.Show();
        await picker.Fill(Task.FromResult(Listing));
        return picker;
    }

    // Until the worktrees are found it says so; then the one the bar is about is highlighted.
    [Test]
    public async Task OpensOnTheWorktreeShown()
    {
        using var picker = new WorktreePicker(Agent)
        {
            Location = new(-20000, -20000)
        };
        picker.Show();
        await Assert.That(picker.Rows.Select(_ => _.Text)).IsEquivalentTo(["Finding worktrees…"]);
        await Assert.That(picker.SelectedRow).IsEqualTo(-1);

        var finding = new TaskCompletionSource<GitWorktrees.Listing>();
        var filling = picker.Fill(finding.Task);
        finding.SetResult(Listing);
        await filling;

        await Assert.That(picker.Rows[picker.SelectedRow].Text).IsEqualTo("protocol-client-e9f80e");
    }

    // Each is read once found, but for a missing one, which has nothing to read.
    [Test]
    public async Task ReadsWhatEachHasToDo()
    {
        var read = new List<string>();
        using var picker = new WorktreePicker(Main)
        {
            Location = new(-20000, -20000)
        };
        picker.Show();

        await picker.Fill(
            Task.FromResult(Listing),
            (folder, _) =>
            {
                lock (read)
                {
                    read.Add(folder);
                }

                return AgentState;
            });

        await Assert.That(read).IsEquivalentTo(Listing.Worktrees.Where(_ => !_.Missing).Select(_ => _.Path));
    }

    // Up and down step over the headings, and stop at the ends.
    [Test]
    public async Task ArrowsSkipHeadings()
    {
        using var picker = await Open();

        picker.Press(Keys.Up);
        await Assert.That(picker.Rows[picker.SelectedRow].Text).IsEqualTo("OfficeHost");
        picker.Press(Keys.Down);
        await Assert.That(picker.Rows[picker.SelectedRow].Text).IsEqualTo("protocol-client-e9f80e");
        picker.Press(Keys.PageDown);
        await Assert.That(picker.Rows[picker.SelectedRow].Text).IsEqualTo("OfficeHost-old");
    }

    [Test]
    public async Task EnterPicksTheHighlightedWorktree()
    {
        using var picker = await Open("protocol");

        picker.Press(Keys.Enter);

        await Assert.That(picker.Chosen?.Path).IsEqualTo(Agent);
        await Assert.That(picker.NewWorktreeName).IsNull();
        await Assert.That(picker.Visible).IsFalse();
    }

    // Already there, so nowhere to go.
    [Test]
    public async Task PickingTheWorktreeShownOnlyCloses()
    {
        using var picker = await Open();

        picker.Press(Keys.Enter);

        await Assert.That(picker.Chosen).IsNull();
        await Assert.That(picker.Visible).IsFalse();
    }

    [Test]
    public async Task EscapeCloses()
    {
        using var picker = await Open();

        picker.Press(Keys.Escape);

        await Assert.That(picker.Chosen).IsNull();
        await Assert.That(picker.NewWorktreeName).IsNull();
        await Assert.That(picker.Visible).IsFalse();
    }

    // A right-click entry closes the list, then runs, so a dialog it opens has the window to
    // itself. A heading has none.
    [Test]
    public async Task RightClickEntriesRunOnceClosed()
    {
        var renamed = new List<string>();
        using var picker = new WorktreePicker(Main)
        {
            Location = new(-20000, -20000),
            MenuFor = (_, worktree) =>
            [
                new("Rename…", () => renamed.Add(worktree.Name)),
                null,
                new("Delete…", () => { })
            ]
        };
        picker.Show();
        await picker.Fill(Task.FromResult(Listing));
        var heading = picker.Rows.ToList().FindIndex(_ => _.Heading);
        var agent = picker.Rows.ToList().FindIndex(_ => _.Worktree?.Path == Agent);

        await Assert.That(picker.MenuAt(heading)).IsEmpty();
        var menu = picker.MenuAt(agent);
        await Assert.That(menu.Select(_ => _?.Text)).IsEquivalentTo(["Rename…", null, "Delete…"], CollectionOrdering.Matching);

        menu[0]!.Action();

        await Assert.That(picker.Visible).IsFalse();
        await Assert.That(picker.Chosen).IsNull();
        await Assert.That(renamed).IsEmpty();
        picker.FollowUp!();
        await Assert.That(renamed).IsEquivalentTo(["protocol-client-e9f80e"]);
    }
}
