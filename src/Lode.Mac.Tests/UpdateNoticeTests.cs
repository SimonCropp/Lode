/// <summary>
/// The update notice and Check for Updates: what the status line says of a newer Lode, what the
/// check says it found, and that updating starts the update and closes the window. NuGet's
/// answer and the update itself are the test's own.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class UpdateNoticeTests
{
    static NuGetVersion current = NuGetVersion.Parse("1.8.0");

    [Test]
    public async Task ANewerLodeIsSaidInTheStatusLine()
    {
        using var window = TestWindow.Open();
        Installed(window, "1.9.0", known: true);

        await Assert.That(window.Svg()).Contains(">Update to Lode 1.9.0<");
    }

    [Test]
    public async Task WithNoneKnownTheStatusLineSaysNothingOfIt()
    {
        using var window = TestWindow.Open();
        Installed(window, null);

        await Assert.That(window.Svg()).DoesNotContain("Update to Lode");
    }

    [Test]
    public async Task TheNoticeClickedOffersTheUpdateWhichClosesTheWindow()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, "1.9.0", known: true);

        window.Click("Update to Lode 1.9.0");

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode 1.9.0 is available"]);
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Update and Reopen | Later"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("This is 1.8.0. Updating closes Lode, runs dotnet tool update, and opens Lode again with the tabs it has now.");
        await Assert.That(tool.Started).IsEqualTo(1);
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    [Test]
    public async Task LaterLeavesLodeRunning()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, "1.9.0", known: true);
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Update to Lode 1.9.0");

        await Assert.That(tool.Started).IsEqualTo(0);
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task NotWhileACommandIsUnderWay()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, "1.9.0", known: true);
        window.Actions.Add(
            new("Pull", [window.Root])
            {
                Cancellation = new()
            });

        window.Click("Update to Lode 1.9.0");

        await Assert.That(window.Head.Log[^1]).StartsWith("ask: Pull is still under way in “");
        await Assert.That(tool.Started).IsEqualTo(0);
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task CheckForUpdatesAsksNuGetAndOffersWhatItFinds()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, "1.9.0");
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.CheckForUpdates);
        await window.Browser.UpdateChecked;

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode 1.9.0 is available"]);
        await Assert.That(window.Settings.AvailableUpdate).IsEqualTo("1.9.0");
        await Assert.That(window.Svg()).Contains(">Update to Lode 1.9.0<");
        await Assert.That(tool.Started).IsEqualTo(0);
    }

    [Test]
    public async Task WithNoNewerVersionItSaysLodeIsUpToDate()
    {
        using var window = TestWindow.Open();
        Installed(window, "1.8.0");

        window.Run(Browser.Command.CheckForUpdates);
        await window.Browser.UpdateChecked;

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode is up to date"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("1.8.0 is the newest version.");
    }

    [Test]
    public async Task ACheckThatFailsSaysWhy()
    {
        using var window = TestWindow.Open();
        window.Browser.Updates = new(window.Settings, new FakeToolUpdate(), current, _ => throw new HttpRequestException("No such host is known."), TimeProvider.System);

        window.Run(Browser.Command.CheckForUpdates);
        await window.Browser.UpdateChecked;

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode couldn’t check for updates"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("No such host is known.");
    }

    [Test]
    public async Task ABuildsOutputHasNothingToUpdate()
    {
        using var window = TestWindow.Open();
        window.Browser.Updates = new(window.Settings, null, current, _ => Task.FromResult<NuGetVersion?>(NuGetVersion.Parse("1.9.0")), TimeProvider.System);

        window.Run(Browser.Command.CheckForUpdates);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: This copy of Lode isn’t updated from here"]);
        await Assert.That(window.Svg()).DoesNotContain("Update to Lode");
    }

    [Test]
    public async Task AnUpdateThatWorkedIsSaidInTheStatusLine()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, null);
        await File.WriteAllTextAsync(tool.Outcome, "ok\nTool 'lode' was successfully updated.\n");

        window.Browser.ReportUpdate();

        await Assert.That(window.Status).IsEqualTo("Lode updated: now running 1.8.0");
        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(File.Exists(tool.Outcome)).IsFalse();
    }

    [Test]
    public async Task AnUpdateThatFailedSaysWhatTheToolSaid()
    {
        using var window = TestWindow.Open();
        var tool = Installed(window, null);
        await File.WriteAllTextAsync(tool.Outcome, "failed\nerror NU1301: Unable to load the service index.\n");

        window.Browser.ReportUpdate();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Lode did not update"]);
        await Assert.That(window.Head.Messages[0]).IsEqualTo("error NU1301: Unable to load the service index.");
    }

    [Test]
    public async Task WithNoUpdateBehindItNothingIsSaid()
    {
        using var window = TestWindow.Open();
        Installed(window, null);

        window.Browser.ReportUpdate();

        await Assert.That(window.Status).IsEqualTo("");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task TheNoticeInTheStatusLine()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        Installed(window, "1.9.0", known: true);

        await Verify(window.Svg(), "svg");
    }

    // A copy installed as a tool, running 1.8.0, with what NuGet answers, which the settings
    // already have where it is known from an earlier check.
    internal static FakeToolUpdate Installed(TestWindow window, string? latest, bool known = false)
    {
        var tool = new FakeToolUpdate
        {
            Outcome = Path.Combine(Path.GetDirectoryName(window.Root)!, "update-outcome.log")
        };
        if (known)
        {
            window.Settings.AvailableUpdate = latest;
        }

        NuGetVersion? answer = null;
        if (latest != null)
        {
            answer = NuGetVersion.Parse(latest);
        }

        window.Browser.Updates = new(window.Settings, tool, current, _ => Task.FromResult(answer), TimeProvider.System);
        return tool;
    }
}

/// <summary>
/// An update that only counts how often it was started.
/// </summary>
sealed class FakeToolUpdate :
    IToolUpdate
{
    public string Outcome { get; init; } = "";

    public int Started { get; private set; }

    public void Start() =>
        Started++;
}
