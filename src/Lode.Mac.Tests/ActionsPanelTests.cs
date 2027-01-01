/// <summary>
/// The Actions panel: a line for each command started from Lode, under the folder's rows, with
/// what a click, a right click and the cross at its end do. Most are of actions the test makes
/// up, as the log would have them, so each stands as the test says.
/// </summary>
// One at a time, with every test that runs a command for real: taking an action off the list,
// and starting what can be done about one, go to the log of commands the process shares.
[NotInParallel(nameof(ActionLog))]
public class ActionsPanelTests
{
    const string refused = "work: FAILED\n  ! [rejected] main -> main (fetch first)";

    static ActionLog.Entry Running(TestWindow window, string title, string folder, string summary = "Running…") =>
        new(title, [Path.Combine(window.Root, folder)])
        {
            Summary = summary,
            Cancellation = new()
        };

    static ActionLog.Entry Done(TestWindow window, string title, string folder, string summary = "Done") =>
        new(title, [Path.Combine(window.Root, folder)])
        {
            State = ActionLog.State.Succeeded,
            Summary = summary,
            AgesOut = true
        };

    static ActionLog.Entry Failed(TestWindow window, string title, string folder, string summary, string details = "", params ActionLog.Next[] nexts) =>
        new(title, [Path.Combine(window.Root, folder)])
        {
            State = ActionLog.State.Failed,
            Summary = summary,
            Details = details,
            Nexts = nexts
        };

    [Test]
    public async Task WithNoActionsThereIsNoPanel()
    {
        using var window = TestWindow.Open();

        await Assert.That(window.Svg()).DoesNotContain(">Actions<");
    }

    // The newest first: one under way and saying how far it has got, one that failed, one
    // cancelled and one done, each with its own mark.
    [Test]
    public async Task TheActionsAreListedNewestFirst()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Done(window, "Fetch", "docs"));
        var cancelled = Failed(window, "Sync fork", "docs", "Cancelled");
        cancelled.AgesOut = true;
        window.Actions.Add(cancelled);
        window.Actions.Add(Failed(window, "Push", "repo", "Refused: pull first", refused));
        window.Actions.Add(Running(window, "Pull", "repo", "3 of 12 done"));

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task AClickOnALineShowsWhatItReported()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Failed(window, "Push", "repo", "Refused: pull first", refused));

        window.Click("Push – repo");

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Push – repo"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo($"Refused: pull first\n\n{refused}");
    }

    // An action that has reported nothing says where it is run.
    [Test]
    public async Task AnActionWithNothingReportedSaysWhereItIs()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Running(window, "Pull", "repo", "3 of 12 done"));

        window.Click("Pull – repo");

        await Assert.That(window.Head.Messages[^1]).IsEqualTo($"3 of 12 done\n\n{Path.Combine(window.Root, "repo")}");
    }

    // What can be done about how it ended is a button after OK, which is first, so a Return
    // pressed in passing starts nothing.
    [Test]
    public async Task WhatCanBeDoneAboutItIsStartedFromItsDetails()
    {
        using var window = TestWindow.Open();
        var started = 0;
        var entry = Failed(window, "Push", "repo", "Refused: pull first", refused, new ActionLog.Next("Pull, then push", () => started++));
        window.Actions.Add(entry);

        window.Click("Push – repo");
        var afterOk = started;
        window.Head.AskAnswers.Enqueue(1);
        window.Click("Push – repo");

        await Assert.That(afterOk).IsEqualTo(0);
        await Assert.That(started).IsEqualTo(1);
        await Assert.That(entry.Nexts).IsEmpty();
    }

    [Test]
    public async Task ItsDetailsCanBeCopied()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Failed(window, "Push", "repo", "Refused: pull first", refused));
        // OK, then Copy Details: there is nothing to be done about this one.
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Push – repo");

        await Assert.That(window.Head.Copied).IsEqualTo(refused);
    }

    // Stop, rather than Cancel, which an alert takes Escape for.
    [Test]
    public async Task AnActionUnderWayIsStoppedFromItsDetails()
    {
        using var window = TestWindow.Open();
        var entry = Running(window, "Pull", "repo");
        window.Actions.Add(entry);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Pull – repo");

        await Assert.That(entry.Summary).IsEqualTo("Cancelling…");
        await Assert.That(entry.CanCancel).IsFalse();
    }

    // A folder of repositories reports a line or more for each, more than an alert has room for.
    [Test]
    public async Task ALongReportIsCutShort()
    {
        using var window = TestWindow.Open();
        var details = string.Join(Environment.NewLine, Enumerable.Range(1, 30).Select(_ => $"repo{_}: done"));

        var report = Browser.Report(Failed(window, "Pull", "repo", "1 of 30 failed", details));

        await Assert.That(report).StartsWith("1 of 30 failed\n\nrepo1: done\nrepo2: done\n");
        await Assert.That(report).EndsWith("repo24: done\n…\n6 more lines, which Copy Details has.");
    }

    [Test]
    public async Task ARightClickOffersWhatCanBeDoneWithALine()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Failed(window, "Push", "repo", "Refused: pull first", refused, new ActionLog.Next("Pull, then push", Nothing)));
        window.Actions.Add(Running(window, "Pull", "docs"));

        window.RightClick("Push – repo");
        window.RightClick("Pull – docs");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Show Details | Pull, then push | - | Copy Details | Cancel (greyed) | Remove | - | Clear Finished",
            "menu: Show Details | - | Copy Details (greyed) | Cancel | Remove (greyed) | - | Clear Finished"
        ]);

        static void Nothing()
        {
        }
    }

    // The cross is there only under the pointer, as a tab's is.
    [Test]
    public async Task TheCrossAtALinesEndShowsUnderThePointer()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Running(window, "Pull", "repo"));
        var before = window.Svg();

        window.Hover("Pull – repo");
        var over = window.Browser.Draw();

        await Assert.That(before).DoesNotContain("xmark");
        await Assert.That(over.Items.Count(_ => _.Text == "xmark")).IsEqualTo(1);
        await Assert.That(over.Tips.Select(_ => _.Text)).Contains("Cancel");
    }

    [Test]
    public async Task TheCrossStopsAnActionUnderWay()
    {
        using var window = TestWindow.Open();
        var entry = Running(window, "Pull", "repo");
        window.Actions.Add(entry);

        window.Hover("Pull – repo");
        window.Click("xmark");

        await Assert.That(entry.Summary).IsEqualTo("Cancelling…");
    }

    // Of actions in the log itself, which is where taking one off the list takes it from.
    [Test]
    public async Task TheCrossRemovesAFinishedActionAndClearTheRest()
    {
        using var window = TestWindow.Open();
        window.ReadTheLog();
        var docs = Path.Combine(window.Root, "docs");
        await ActionLog.Run("Fetch", docs, static () => Task.FromResult(new ActionLog.Outcome(true, "Done", "")));
        await ActionLog.Run("Pull", docs, static () => Task.FromResult(new ActionLog.Outcome(false, "Failed", "No route to host")));
        await ActionLog.Run("Push", docs, static () => Task.FromResult(new ActionLog.Outcome(false, "Failed", "No route to host")));

        window.Hover("Pull – docs");
        window.Click("xmark");
        var removed = window.Svg();
        window.Click("Clear");

        await Assert.That(removed).DoesNotContain("Pull – docs");
        await Assert.That(removed).Contains("Fetch – docs");
        await Assert.That(removed).Contains("Push – docs");
        await Assert.That(window.Svg()).DoesNotContain(">Actions<");
    }

    // The panel shows five at once, and the wheel over it brings up the rest.
    [Test]
    public async Task MoreActionsThanThePanelShowsAreScrolledTo()
    {
        using var window = TestWindow.Open();
        foreach (var number in Enumerable.Range(1, 8))
        {
            window.Actions.Add(Done(window, $"Fetch {number}", "docs"));
        }

        var before = window.Svg();
        var newest = window.Find("Fetch 8 – docs");
        window.Browser.Handle(new(InputKind.Wheel, X: newest.X, Y: newest.Y, Amount: 3));
        var after = window.Svg();

        await Assert.That(before).Contains("Fetch 8 – docs");
        await Assert.That(before).DoesNotContain("Fetch 1 – docs");
        await Assert.That(after).DoesNotContain("Fetch 8 – docs");
        await Assert.That(after).Contains("Fetch 1 – docs");
        await Assert.That(after).Contains("data-scroller=\"2\"");
    }

    // Scrolled down, the lines go back to the top as an action is started, to show it, and stay
    // where they are as one finishes.
    [Test]
    public async Task AnActionStartedIsScrolledTo()
    {
        using var window = TestWindow.Open();
        foreach (var number in Enumerable.Range(1, 7))
        {
            window.Actions.Add(Done(window, $"Fetch {number}", "docs"));
        }

        var running = Running(window, "Fetch 8", "docs");
        window.Actions.Add(running);
        window.Browser.Tick();
        var newest = window.Find("Fetch 8 – docs");
        window.Browser.Handle(new(InputKind.Wheel, X: newest.X, Y: newest.Y, Amount: 3));

        running.State = ActionLog.State.Succeeded;
        window.Browser.Tick();
        var finished = window.Svg();

        window.Actions.Add(Running(window, "Pull", "docs"));
        window.Browser.Tick();
        var started = window.Svg();

        await Assert.That(finished).DoesNotContain("Fetch 8 – docs");
        await Assert.That(finished).Contains("Fetch 1 – docs");
        await Assert.That(started).Contains("Pull – docs");
        await Assert.That(started).DoesNotContain("Fetch 1 – docs");
    }

    // The folder's rows end where the panel begins: a click on the panel is not for a row that
    // would be under it.
    [Test]
    public async Task TheRowsEndAboveThePanel()
    {
        using var window = TestWindow.Open();
        window.Browser.Size = new(700, 330);
        var last = window.Find("photo 10.png");
        window.Actions.Add(Running(window, "Pull", "repo"));
        window.Actions.Add(Running(window, "Fetch", "docs"));
        window.Browser.Draw();

        window.ClickAt(last);

        await Assert.That(window.Selected).IsEqualTo("");
    }

    // Nothing tells the window an action has ended: it looks at the log each turn of its loop,
    // and reads again the folder one that has ended was run on.
    [Test]
    public async Task AnActionThatHasEndedHasItsFolderReadAgain()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);
        var entry = Running(window, "Pull", "docs");
        window.Actions.Add(entry);
        window.Browser.Tick();
        window.File("docs/pulled.md", 10);
        window.Browser.Tick();
        var during = window.Names;

        entry.State = ActionLog.State.Succeeded;
        window.Browser.Tick();

        await Assert.That(during).IsEqualTo("guide.md");
        await Assert.That(window.Names).IsEqualTo("guide.md, pulled.md");
    }

    // The window is drawn again when the log says something else, and not until it does.
    [Test]
    public async Task TheWindowIsDrawnAgainAsAnActionGetsFurther()
    {
        using var window = TestWindow.Open();
        var entry = Running(window, "Pull", "repo");
        window.Actions.Add(entry);
        window.Browser.Tick();
        window.Browser.Draw();
        window.Browser.Tick();
        var unchanged = window.Browser.Dirty;

        entry.Summary = "1 of 12 done";
        window.Browser.Tick();

        await Assert.That(unchanged).IsFalse();
        await Assert.That(window.Browser.Dirty).IsTrue();
    }

    // Closing the window ends Lode, which stops what is under way part way. Cancel is the first
    // button, which is what the head presses with none queued.
    [Test]
    public async Task QuittingAsksFirstWhileAnythingIsUnderWay()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Running(window, "Pull", "repo"));
        window.Actions.Add(Running(window, "Fetch", "docs"));
        window.Actions.Add(Done(window, "Push", "docs"));

        window.Browser.Handle(new(InputKind.Quit));
        var left = window.Browser.Closed;
        window.Head.AskAnswers.Enqueue(1);
        window.Browser.Handle(new(InputKind.Close));

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Quit Lode with these 2 still under way?",
            "ask: Quit Lode with these 2 still under way?"
        ]);
        await Assert.That(window.Head.Messages[0]).StartsWith("Pull – repo\nFetch – docs\n\n");
        await Assert.That(left).IsFalse();
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    // The last tab's close is the window's.
    [Test]
    public async Task ClosingTheLastTabAsksTheSame()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Running(window, "Pull", "repo"));

        window.Run(Browser.Command.CloseTab);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Quit Lode with this still under way?"]);
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task WithNothingUnderWayTheWindowClosesUnasked()
    {
        using var window = TestWindow.Open();
        window.Actions.Add(Done(window, "Push", "docs"));

        window.Browser.Handle(new(InputKind.Quit));

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Browser.Closed).IsTrue();
    }
}
