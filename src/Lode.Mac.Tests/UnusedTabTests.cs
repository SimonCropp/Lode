/// <summary>
/// Tabs closed once nobody has looked at them for the hours Settings gives, and when each was
/// last looked at kept from one start to the next.
/// </summary>
public class UnusedTabTests
{
    static readonly TimeSpan hour = TimeSpan.FromHours(1);

    // Home, docs and repo, each in a tab, the last in front, with closing unused tabs on.
    static void Three(TestWindow window)
    {
        window.Settings.CloseUnusedTabs = true;
        window.Settings.UnusedTabHours = 2;
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);
    }

    [Test]
    public async Task TabsNotLookedAtForTheHoursGivenAreClosed()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);

        window.Clock += 3 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("repo");
        await Assert.That(window.Where).IsEqualTo("repo");
    }

    [Test]
    public async Task BeforeTheHoursAreUpNoneIsClosed()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);

        window.Clock += 1.5 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
    }

    [Test]
    public async Task SwitchedOffNoneIsClosed()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Settings.CloseUnusedTabs = false;

        window.Clock += 300 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
    }

    // The tab showing is looked at for as long as it shows, so the last tab is never closed.
    [Test]
    public async Task TheTabShowingStaysHoweverLongItHasShown()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.CloseUnusedTabs = true;
        window.Settings.UnusedTabHours = 2;

        window.Clock += 300 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("Home");
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task ATabLookedAtSinceStays()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Clock += hour;
        window.Run(Browser.Command.PreviousTab);
        window.Run(Browser.Command.NextTab);

        window.Clock += 1.5 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("docs, repo");
    }

    // A tab that stopped showing was looked at until then, not only when it came to the front.
    [Test]
    public async Task ATabIsLookedAtUntilAnotherTakesItsPlace()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Clock += 3 * hour;
        window.Run(Browser.Command.PreviousTab);

        window.Clock += 1.5 * hour;
        window.Browser.Tick();

        // Home went unlooked at all that time. repo showed until docs took its place.
        await Assert.That(window.Titles).IsEqualTo("docs, repo");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task TheOneLookedAtLongestAgoClosesFirstSoTheLatestComesBackFirst()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.CloseUnusedTabs = true;
        window.Settings.UnusedTabHours = 2;
        window.Clock += TimeSpan.FromMinutes(10);
        window.Browser.Open([Path.Combine(window.Root, "docs")]);
        window.Clock += TimeSpan.FromMinutes(10);
        window.Browser.Open([Path.Combine(window.Root, "repo")]);

        // docs is left before Home is, so not in the order they are along the row.
        window.Run(Browser.Command.PreviousTab);
        window.Clock += TimeSpan.FromMinutes(10);
        window.Run(Browser.Command.PreviousTab);
        window.Clock += TimeSpan.FromMinutes(10);
        window.Click("repo", last: true);
        window.Clock += 3 * hour;
        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("repo");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("repo, Home");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("repo, Home, docs");
    }

    // A tab closing moves those after it along, out from under the pointer.
    [Test]
    public async Task NoneIsClosedWhileTheWindowIsBeingUsed()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Clock += 3 * hour;
        window.Key(KeyCodes.Down);

        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");

        window.Clock += TimeSpan.FromMinutes(2);
        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("repo");
    }

    // Find Results is of no folder: left showing, it would otherwise outlast every tab that is.
    [Test]
    public async Task WithFindResultsShowingTheFoldersTabLookedAtLastStays()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("repo/one.txt", "alpha one\n");
        Three(window);
        window.Clock += TimeSpan.FromMinutes(10);
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        await window.Searched();
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo, Find Results");

        window.Clock += 3 * hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("repo, Find Results");
    }

    [Test]
    public async Task WhenEachWasLookedAtIsKeptForTheNextStart()
    {
        using var window = TestWindow.Open(name: "Home");
        var opened = new DateTimeOffset(window.Clock);
        Three(window);
        window.Clock += hour;
        window.Run(Browser.Command.PreviousTab);
        window.Clock += hour;

        window.Browser.Remember(null);

        // Home when docs took its place, docs until now, as it shows, and repo when docs came
        // back to the front.
        await Assert.That(window.Settings.TabsLastShown).IsEquivalentTo([opened, opened + 2 * hour, opened + hour]);
        await Assert.That(window.Browser.Saved().TabsLastShown).IsEquivalentTo([opened, opened + 2 * hour, opened + hour]);
    }

    [Test]
    public async Task AStartTakesUpWhenEachWasLookedAt()
    {
        using var first = TestWindow.Open(name: "Home");
        var now = new DateTimeOffset(first.Clock);
        first.Settings.CloseUnusedTabs = true;
        first.Settings.UnusedTabHours = 2;
        first.Settings.RestartWindows =
        [
            new()
            {
                // The last is from a clock since put back: looked at now, not kept until the
                // clock catches up with it.
                Tabs = [first.Root, Path.Combine(first.Root, "gone"), Path.Combine(first.Root, "docs"), Path.Combine(first.Root, "repo")],
                TabsLastShown = [now - 5 * hour, now - 9 * hour, now - hour, now + 30 * hour],
                ActiveTab = 2
            }
        ];
        var several = new TestWindows(first, started: false);
        several.Windows.Start([]);
        var window = several.Opened[0];
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
        await Assert.That(window.Where).IsEqualTo("docs");

        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("docs, repo");

        first.Clock += 1.5 * hour;
        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("docs, repo");

        first.Clock += hour;
        window.Browser.Tick();
        await Assert.That(window.Titles).IsEqualTo("docs");
    }

    // Saved by a Lode that kept no times, every tab is looked at as it opens.
    [Test]
    public async Task WithNoTimesKeptEachIsLookedAtAsItOpens()
    {
        using var first = TestWindow.Open(name: "Home");
        first.Settings.CloseUnusedTabs = true;
        first.Settings.UnusedTabHours = 2;
        first.Settings.RestartWindows =
        [
            new()
            {
                Tabs = [first.Root, Path.Combine(first.Root, "docs")]
            }
        ];
        var several = new TestWindows(first, started: false);
        several.Windows.Start([]);
        var window = several.Opened[0];

        first.Clock += hour;
        window.Browser.Tick();

        await Assert.That(window.Titles).IsEqualTo("Home, docs");
    }
}
