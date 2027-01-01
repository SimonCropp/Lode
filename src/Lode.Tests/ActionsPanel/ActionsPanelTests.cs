/// <summary>
/// The log of running and finished commands, and the panel under the tree that shows it. The
/// log is shared by every window, so these take turns with the other window tests and empty it
/// when done.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class ActionsPanelTests
{
    [After(Test)]
    public void Empty() =>
        ActionLog.Reset();

    // An entry for several folders names both of two, or the first of more and how many others;
    // its details name every one.
    [Test]
    public async Task AnEntryForSeveralFolders()
    {
        var one = new ActionLog.Entry("Git pull", [@"C:\Code\Lode"]);
        var drive = new ActionLog.Entry("Git pull", [@"D:\"]);
        var two = new ActionLog.Entry("Git pull", [@"C:\Code\Lode", @"C:\Code\Verify"]);
        var three = new ActionLog.Entry("Git pull", [@"C:\Code\Lode", @"C:\Code\Verify", @"C:\Code\Polyfill"]);

        await Assert.That(one.FolderName).IsEqualTo("Lode");
        await Assert.That(one.Where).IsEqualTo(@"C:\Code\Lode");
        await Assert.That(drive.FolderName).IsEqualTo(@"D:\");
        await Assert.That(two.FolderName).IsEqualTo("Lode and Verify");
        await Assert.That(three.FolderName).IsEqualTo("Lode and 2 more");
        await Assert.That(three.Where).IsEqualTo("Lode, Verify, Polyfill");
    }

    // A minute after it finished, an entry that went well, or was cancelled, leaves the list, so
    // it needn't be cleared by hand. One that failed stays, to be seen, as does one still
    // running, and one that finished since.
    [Test]
    public async Task FinishedEntriesAgeOut()
    {
        var clock = new Clock(new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));
        ActionLog.Time = clock;
        try
        {
            static Task<ActionLog.Outcome> Ended(bool succeeded) =>
                Task.FromResult(new ActionLog.Outcome(succeeded, "", ""));

            await ActionLog.Run("Git pull", @"C:\Code\Done", () => Ended(true));
            await ActionLog.Run("Git pull", @"C:\Code\Failed", () => Ended(false));
            var cancelling = ActionLog.Run(
                "Git pull",
                [@"C:\Code\Cancelled"],
                async (_, cancel) =>
                {
                    await Task.Delay(Timeout.Infinite, cancel);
                    return new(true, "", "");
                });
            ActionLog.Entries[^1].Cancel();
            await cancelling;
            _ = ActionLog.Run("Git pull", @"C:\Code\Running", () => new TaskCompletionSource<ActionLog.Outcome>().Task);
            clock.Now += TimeSpan.FromSeconds(59);
            await ActionLog.Run("Git pull", @"C:\Code\Since", () => Ended(true));

            static List<string> Names() =>
                ActionLog.Entries.Select(_ => _.FolderName).ToList();

            ActionLog.AgeOut();
            var before = Names();
            clock.Now += TimeSpan.FromSeconds(1);
            ActionLog.AgeOut();

            await Assert.That(before).IsEquivalentTo(["Done", "Failed", "Cancelled", "Running", "Since"], CollectionOrdering.Matching);
            await Assert.That(Names()).IsEquivalentTo(["Failed", "Running", "Since"], CollectionOrdering.Matching);
        }
        finally
        {
            ActionLog.Time = TimeProvider.System;
        }
    }

    // One that went well, but reported something to come back for, the commit a deleted branch
    // was at, says it stays, and does, until cleared.
    [Test]
    public async Task AnEntryThatSaysItStaysDoesNotAgeOut()
    {
        var clock = new Clock(new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero));
        ActionLog.Time = clock;
        try
        {
            await ActionLog.Run(
                "Git delete branch feature",
                @"C:\Code\Lode",
                () => Task.FromResult(
                    new ActionLog.Outcome(true, "Done", "Deleted branch feature (was 1a2b3c4).")
                    {
                        Stays = true
                    }));
            clock.Now += TimeSpan.FromHours(1);
            ActionLog.AgeOut();

            await Assert.That(ActionLog.Entries.Select(_ => _.Details)).IsEquivalentTo(["Deleted branch feature (was 1a2b3c4)."]);
        }
        finally
        {
            ActionLog.Time = TimeProvider.System;
        }
    }

    // Work that can be stopped can be cancelled while it runs. It ends as failed, "Cancelled",
    // with what it did till then in its details. Work that can't be stopped can't be cancelled.
    [Test]
    public async Task ARunningEntryCanBeCancelled()
    {
        var run = ActionLog.Run(
            "Git pull",
            [@"C:\Code\Lode"],
            async (_, cancel) =>
            {
                await Task.Delay(Timeout.Infinite, cancel).ContinueWith(_ => { }, TaskScheduler.Default);
                return new(true, "Done", "Lode: done");
            });
        var entry = ActionLog.Entries.Single();
        var couldCancel = entry.CanCancel;

        entry.Cancel();
        var whileStopping = (entry.Summary, entry.CanCancel);
        await run;
        _ = ActionLog.Run("Git pull", @"C:\Code\Other", () => new TaskCompletionSource<ActionLog.Outcome>().Task);

        await Assert.That(couldCancel).IsTrue();
        await Assert.That(whileStopping).IsEqualTo(("Cancelling…", false));
        await Assert.That(entry.State).IsEqualTo(ActionLog.State.Failed);
        await Assert.That(entry.Summary).IsEqualTo("Cancelled");
        await Assert.That(entry.Details).IsEqualTo("Lode: done");
        await Assert.That(ActionLog.Entries[^1].CanCancel).IsFalse();
    }

    // Cancel clicked as the work ends, once it has ended on its thread but before its outcome is
    // taken here, comes too late to stop anything: the work did all it was to, an extract with
    // its undo recorded say, so it stands as it went, rather than as Cancelled, and there is
    // nothing left to cancel.
    [Test]
    public async Task CancelOnceTheWorkHasEndedLeavesItsOutcome()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        var run = ActionLog.Run("Extract", [@"C:\Zips\Photos.zip"], (_, _) => finish.Task);
        var entry = ActionLog.Entries.Single();

        // Ended on a thread of its own, its outcome posted here, where it waits, this thread
        // being busy till Cancel is clicked.
        Task.Run(() => finish.SetResult(new(true, "Extracted Photos.zip", @"Extracted Photos.zip to C:\Zips\Photos"))).Wait();
        var couldCancel = entry.CanCancel;
        entry.Cancel();
        var summary = entry.Summary;
        await run;

        await Assert.That(entry.State).IsEqualTo(ActionLog.State.Succeeded);
        await Assert.That(entry.Summary).IsEqualTo("Extracted Photos.zip");
        await Assert.That(entry.Details).IsEqualTo(@"Extracted Photos.zip to C:\Zips\Photos");
        await Assert.That(couldCancel).IsFalse();
        await Assert.That(summary).IsEqualTo("Running…");
    }

    // Work that stops when cancelled by throwing, and throws OperationCanceledException for
    // something else first, a request that timed out say, fails as that, not as cancelled, though
    // Cancel was clicked before its outcome was taken.
    [Test]
    public async Task ATimeoutOnceTheWorkHasEndedIsNotCancelled()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        var run = ActionLog.Run("Git clone", [@"C:\Code\Lode"], (_, _) => finish.Task);
        var entry = ActionLog.Entries.Single();

        Task.Run(() => finish.SetException(new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing."))).Wait();
        entry.Cancel();
        await run;

        await Assert.That(entry.State).IsEqualTo(ActionLog.State.Failed);
        await Assert.That(entry.Summary).IsEqualTo("Failed");
        await Assert.That(entry.Details).StartsWith("The request was canceled due to");
    }

    // What Exit says of the entries still running, which exiting would stop part way. Not of
    // those finished.
    [Test]
    public async Task RunningMessage()
    {
        var none = ActionLog.RunningMessage();
        await ActionLog.Run("Git pull", @"C:\Code\Done", () => Task.FromResult(new ActionLog.Outcome(true, "Done", "")));
        var onlyFinished = ActionLog.RunningMessage();
        _ = ActionLog.Run("Git purge", @"C:\Code\Lode", () => new TaskCompletionSource<ActionLog.Outcome>().Task);
        var one = ActionLog.RunningMessage();
        foreach (var name in new[] { "Verify", "Polyfill", "Argon", "Delta", "Replicant" })
        {
            _ = ActionLog.Run("Update NuGets", $@"C:\Code\{name}", () => new TaskCompletionSource<ActionLog.Outcome>().Task);
        }

        await Verify(
            new
            {
                none,
                onlyFinished,
                one,
                many = ActionLog.RunningMessage()
            })
            .Snapshot(
                """
                {
                  one:
                This is still running:

                  Git purge – Lode

                Exiting now stops it part way, which can leave files half written or half deleted.,
                  many:
                These 6 are still running:

                  Git purge – Lode
                  Update NuGets – Verify
                  Update NuGets – Polyfill
                  Update NuGets – Argon
                  Update NuGets – Delta
                  and 1 more

                Exiting now stops them part way, which can leave files half written or half deleted.
                }
                """);
    }

    [Test]
    public async Task AnEntryRunsThenRecordsTheOutcome()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        var run = ActionLog.Run("Git pull", @"C:\Code\Lode", () => finish.Task);
        var running = Describe();

        finish.SetResult(new(false, "1 of 2 failed", "Bad: FAILED"));
        await run;

        await Verify(
            new
            {
                running,
                finished = Describe()
            })
            .Snapshot(
                """
                {
                  running: [
                    {
                      line: Git pull – Lode: Running…,
                      state: Running,
                      Details:
                    }
                  ],
                  finished: [
                    {
                      line: Git pull – Lode: 1 of 2 failed,
                      state: Failed,
                      Details: Bad: FAILED
                    }
                  ]
                }
                """);
    }

    // What the work reports is the summary while it runs; the outcome replaces it, and a
    // report arriving after that is dropped.
    [Test]
    public async Task ProgressShowsUntilTheEntryEnds()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        IProgress<string>? reporter = null;
        var run = ActionLog.Run(
            "Git pull",
            @"C:\Code",
            progress =>
            {
                reporter = progress;
                return finish.Task;
            });

        await Task.Run(() => reporter!.Report("2 of 12: Lode"));
        await Pump.Until(() => ActionLog.Entries[0].Summary != "Running…");
        var running = Describe();

        finish.SetResult(new(true, "12 repositories done", ""));
        await run;
        reporter!.Report("12 of 12: Verify");
        Application.DoEvents();

        await Verify(
            new
            {
                running,
                finished = Describe()
            })
            .Snapshot(
                """
                {
                  running: [
                    {
                      line: Git pull – Code: 2 of 12: Lode,
                      state: Running,
                      Details:
                    }
                  ],
                  finished: [
                    {
                      line: Git pull – Code: 12 repositories done,
                      state: Succeeded,
                      Details:
                    }
                  ]
                }
                """);
    }

    // Work that throws still ends as a failed entry, rather than taking Lode down.
    [Test]
    public async Task WorkThatThrowsFails()
    {
        await ActionLog.Run("Update NuGets", @"C:\Code\Lode", () => throw new InvalidOperationException("No network"));

        await Verify(Describe())
            .Snapshot(
                """
                [
                  {
                    line: Update NuGets – Lode: Failed,
                    state: Failed,
                    Details: No network
                  }
                ]
                """);
    }

    [Test]
    public async Task ClearLeavesRunningEntries()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        await ActionLog.Run("Git pull", @"C:\Code\Done", () => Task.FromResult(new ActionLog.Outcome(true, "Done", "")));
        _ = ActionLog.Run("Update NuGets", @"C:\Code\Busy", () => finish.Task);

        ActionLog.ClearFinished();

        await Verify(Describe())
            .Snapshot(
                """
                [
                  {
                    line: Update NuGets – Busy: Running…,
                    state: Running,
                    Details:
                  }
                ]
                """);
        finish.SetResult(new(true, "Done", ""));
    }

    [Test]
    public async Task PanelShowsOnlyWithEntries()
    {
        using var panel = CreatePanel();
        var empty = panel.Visible;

        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        _ = ActionLog.Run("Update NuGets", @"C:\Code\Busy", () => finish.Task);
        var whileRunning = new
        {
            panel.Visible,
            clearEnabled = Clear(panel).Enabled,
            panel.Spinning
        };

        finish.SetResult(new(true, "5 packages updated", ""));
        await Pump.Until(() => ActionLog.Entries[0].State != ActionLog.State.Running);
        var finished = new
        {
            panel.Visible,
            clearEnabled = Clear(panel).Enabled,
            panel.Spinning,
            lines = Lines(panel)
        };

        ActionLog.ClearFinished();

        await Verify(
            new
            {
                empty,
                whileRunning,
                finished,
                afterClear = panel.Visible
            })
            .Snapshot(
                """
                {
                  empty: false,
                  whileRunning: {
                    Visible: true,
                    clearEnabled: false,
                    Spinning: true
                  },
                  finished: {
                    Visible: true,
                    clearEnabled: true,
                    Spinning: false,
                    lines: [
                      Update NuGets – Busy: 5 packages updated
                    ]
                  },
                  afterClear: false
                }
                """);
    }

    // The window minimized while an action runs, its ring stops turning, as nobody sees it, and
    // turns again as the window comes back.
    [Test]
    public async Task TheRingStopsWhileTheWindowIsMinimized()
    {
        using var panel = CreatePanel();
        var form = panel.FindForm()!;
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        _ = ActionLog.Run("Update NuGets", @"C:\Code\Busy", () => finish.Task);
        var running = panel.Spinning;

        form.WindowState = FormWindowState.Minimized;
        var minimized = panel.Spinning;
        form.WindowState = FormWindowState.Normal;
        var back = panel.Spinning;

        finish.SetResult(new(true, "Done", ""));
        await Pump.Until(() => ActionLog.Entries[0].State != ActionLog.State.Running);

        await Assert.That((running, minimized, back)).IsEqualTo((true, false, true));
    }

    // Scrolled down, the list goes back to the top as an action is started, to show it, though a
    // line further down is selected. It stays where it is as one finishes, or leaves.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AnActionStartedIsScrolledTo(bool select)
    {
        using var panel = CreatePanel();
        var list = (ListBox) panel.Controls.Find("actions", true)[0];
        for (var index = 1; index <= 10; index++)
        {
            await ActionLog.Run($"Git pull {index}", @"C:\Code\Lode", () => Task.FromResult(new ActionLog.Outcome(true, "Done", "")));
        }

        if (select)
        {
            list.SelectedIndex = 9;
        }

        list.TopIndex = 4;
        var scrolled = list.TopIndex;

        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        var run = ActionLog.Run("Git push", @"C:\Code\Lode", () => finish.Task);
        var started = list.TopIndex;

        finish.SetResult(new(true, "Done", ""));
        await run;
        var finished = list.TopIndex;

        list.TopIndex = 3;
        ActionLog.Remove(ActionLog.Entries[^1]);
        var removed = list.TopIndex;

        await Assert.That((scrolled, started, finished, removed)).IsEqualTo((4, 0, 0, 3));
        await Assert.That(list.SelectedItem?.ToString()).IsEqualTo(select ? "Git pull 1 – Lode: Done" : null);
    }

    static Task<ActionLog.Entry> RunRefused(Action start) =>
        ActionLog.Run(
            "Git push",
            @"C:\Code\Polyfill",
            () => Task.FromResult(
                new ActionLog.Outcome(
                    false,
                    "Refused: pull first",
                    """
                    Polyfill: FAILED
                      origin/main has 1 commit main hasn't, so it refused the push.
                      Pull, then push again.
                      To https://github.com/SimonCropp/Polyfill.git
                      ! [rejected]          main -> main (fetch first)
                    """)
                {
                    Nexts = [new("Pull, then push", start)]
                }));

    static ActionsPanel.ActionDetailsForm ShowDetails(ActionLog.Entry entry)
    {
        var form = new ActionsPanel.ActionDetailsForm(entry)
        {
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        Application.DoEvents();
        return form;
    }

    // Opened while the action runs, the details go on to say how it ended, and what can be done
    // about it: they said it was running for as long as they were open, and asked for again,
    // were only brought forward.
    [Test]
    public async Task DetailsOpenedWhileRunningShowHowItEnded()
    {
        var finish = new TaskCompletionSource<ActionLog.Outcome>();
        var running = ActionLog.Run("Git push", @"C:\Code\Polyfill", () => finish.Task);
        using var form = ShowDetails(ActionLog.Entries.Single());
        var details = form.Controls.Find("details", true).Single();
        var whileRunning = details.Text;

        finish.SetResult(
            new(false, "Refused: pull first", "origin/main has a commit main hasn't.")
            {
                Nexts = [new("Pull, then push", () => { })]
            });
        await running;
        Application.DoEvents();

        await Assert.That(whileRunning).IsEqualTo("Running…");
        await Assert.That(details.Text).IsEqualTo($"Refused: pull first{Environment.NewLine}{Environment.NewLine}origin/main has a commit main hasn't.");
        await Assert.That(form.Controls.Find("next", true).Single().Text).IsEqualTo("Pull, then push");
    }

    // What can be done about it is under what it reported. Started, the details close, and the
    // entry goes, what was started having one of its own.
    [Test]
    public async Task DetailsOfferWhatCanBeDone()
    {
        var started = 0;
        var entry = await RunRefused(() => started++);
        using var form = ShowDetails(entry);
        var button = form.Controls.Find("next", true).Single();

        await Assert.That(button.Text).IsEqualTo("Pull, then push");
        await Assert.That(form.AcceptButton).IsNull();

        ((Button) button).PerformClick();

        await Assert.That(started).IsEqualTo(1);
        await Assert.That(form.IsDisposed).IsTrue();
        await Assert.That(ActionLog.Entries).IsEmpty();
    }

    // Cleared from the list, details still open can start it, though only the once.
    [Test]
    public async Task WhatCanBeDoneStartsOnce()
    {
        var started = 0;
        var entry = await RunRefused(() => started++);
        ActionLog.ClearFinished();

        var next = entry.Nexts.Single();
        entry.StartNext(next);
        entry.StartNext(next);

        await Assert.That(started).IsEqualTo(1);
        await Assert.That(entry.Nexts).IsEmpty();
    }

    // Of several that can be done, each has its button, the most pressing rightmost. One started,
    // the entry stays, offering the rest, and goes once the last is started.
    [Test]
    public async Task SeveralCanBeDone()
    {
        var started = new List<string>();
        var entry = await ActionLog.Run(
            "Git pull",
            @"C:\Code",
            () => Task.FromResult(
                new ActionLog.Outcome(false, "2 of 3 failed, 1 to pull first", "")
                {
                    Nexts =
                    [
                        new("Pull, then push", () => started.Add("pull")),
                        new("Resolve with Claude", () => started.Add("resolve"))
                    ]
                }));
        using (var form = ShowDetails(entry))
        {
            var buttons = form.Controls.Find("next", true);
            await Assert.That(buttons.Select(_ => _.Text)).IsEquivalentTo(["Pull, then push", "Resolve with Claude"]);
            await Assert.That(buttons[0].Left).IsGreaterThan(buttons[1].Left);
        }

        entry.StartNext(entry.Nexts[0]);

        await Assert.That(started).IsEquivalentTo(["pull"]);
        await Assert.That(ActionLog.Entries).Contains(entry);
        await Assert.That(entry.Nexts.Select(_ => _.Text)).IsEquivalentTo(["Resolve with Claude"]);

        entry.StartNext(entry.Nexts[0]);

        await Assert.That(started).IsEquivalentTo(["pull", "resolve"]);
        await Assert.That(ActionLog.Entries).IsEmpty();
    }

    // A pull that would conflict run again, to the same end, is one line, the latest, rather than
    // one for each time it was tried. One of other folders, or once the branch has moved, is
    // another line.
    [Test]
    [NotInParallel(["windows", nameof(Assistants)])]
    public async Task APullThatWouldConflictAgainIsOneLine()
    {
        static Task<ActionLog.Entry> Pull(string repo, string commit) =>
            ActionLog.Run(
                "Git pull",
                repo,
                () => Task.FromResult(
                    CodeCommands.GitOutcome(
                    [
                        new(repo, false, "Would conflict")
                        {
                            Conflict = new("git pull", "merge", ["tracked.txt"])
                            {
                                Part = GitState.PartKind.Behind,
                                Branch = "main",
                                Commit = commit
                            }
                        }
                    ])));

        var first = await Pull(@"C:\Code\Lode", "abc");
        var again = await Pull(@"C:\Code\Lode", "abc");
        await Assert.That(ActionLog.Entries).DoesNotContain(first);
        await Assert.That(ActionLog.Entries).IsEquivalentTo([again]);

        var other = await Pull(@"C:\Code\Verify", "abc");
        var moved = await Pull(@"C:\Code\Lode", "def");
        await Assert.That(ActionLog.Entries).IsEquivalentTo([again, other, moved]);
    }

    // With nothing to be done about it, only what it reported.
    [Test]
    public async Task DetailsWithNothingToBeDone()
    {
        var entry = await ActionLog.Run("Git push", @"C:\Code\Lode", () => Task.FromResult(new ActionLog.Outcome(false, "1 of 1 failed", "")));
        using var form = ShowDetails(entry);

        await Assert.That(form.Controls.Find("next", true)).IsEmpty();
    }

#if DEBUG
    [Test]
    public async Task Details()
    {
        var entry = await RunRefused(() => { });
        using var form = ShowDetails(entry);
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }
#endif

    // Visible means "would be shown", so the panel sits on a form that is shown, off screen.
    static ActionsPanel CreatePanel()
    {
        var form = new Form
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        var panel = new ActionsPanel();
        form.Controls.Add(panel);
        form.Show();
        panel.Disposed += (_, _) => form.Dispose();
        return panel;
    }

    static LinkLabel Clear(Control panel) =>
        (LinkLabel) panel.Controls.Find("clearActions", true)[0];

    static List<string> Lines(Control panel) =>
        ((ListBox) panel.Controls.Find("actions", true)[0]).Items
        .Cast<object>()
        .Select(_ => _.ToString()!)
        .ToList();

    static List<object> Describe() =>
        ActionLog.Entries
            .Select(object (_) => new
            {
                line = _.ToString(),
                state = _.State.ToString(),
                _.Details
            })
            .ToList();
}
