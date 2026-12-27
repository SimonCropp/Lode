/// <summary>
/// The windows Lode has open, each a <see cref="Browser"/>: what opens another, moves a tab from
/// one to another or to one of its own, and says what closing one, or quitting, leaves for the
/// next start. Nothing in it is AppKit's: the head opens a window when asked for one and says
/// where on the screen a point is, so all of this runs, and is tested, on any platform.
/// </summary>
sealed class BrowserWindows
{
    Settings settings;
    Func<Rectangle?, Browser> open;

    // The one in front last.
    List<Browser> windows = [];

    // How far down and to the right of the window it was asked for in a new one opens, so both
    // title bars show.
    const int beside = 30;

    /// <param name="open">
    /// Opens a window with no tabs yet, where the rectangle says, or in the middle of the screen
    /// at the size windows start at where it says nothing.
    /// </param>
    public BrowserWindows(Settings settings, Func<Rectangle?, Browser> open)
    {
        this.settings = settings;
        this.open = open;
    }

    /// <summary>
    /// The windows open, the one in front last.
    /// </summary>
    public IReadOnlyList<Browser> Open => windows;

    /// <summary>
    /// The window in front: the one a menu's command is for, and that takes the folders and
    /// links handed to Lode. Null once the last has closed.
    /// </summary>
    public Browser? Front
    {
        get
        {
            if (windows.Count == 0)
            {
                return null;
            }

            return windows[^1];
        }
    }

    /// <summary>
    /// Whether Lode is to end: it was quit, or its last window closed.
    /// </summary>
    public bool Ended { get; private set; }

    /// <summary>
    /// Where a point of a window's content is: on the screen, and in whichever of these windows
    /// is front-most there. The head's to say. With nothing to say it, a tab dragged off its
    /// row goes to a window of its own, beside the one it left.
    /// </summary>
    public Func<Browser, PointF, Spot>? SpotOf { get; set; }

    /// <summary>
    /// Called to bring a window in front of the others.
    /// </summary>
    public Action<Browser>? Raise { get; set; }

    /// <summary>
    /// Called with each window as it closes, for the head to take its own off the screen.
    /// </summary>
    public Action<Browser>? Shut { get; set; }

    /// <param name="Window">The window front-most there, or null where none of these is.</param>
    /// <param name="In">Where that is in that window's content.</param>
    /// <param name="Screen">Where it is on the screen, counted as a window's place is, or null
    /// where that isn't known.</param>
    public readonly record struct Spot(Browser? Window, PointF In, Point? Screen);

    /// <summary>
    /// The windows a start opens: one, with the folders and files the launch gave it, or, with
    /// none, the tabs of the window that closed last. Where Lode was quit, or closed for an
    /// update, with several open, and the launch gave nothing to open, every one of them, each
    /// in its place with its tabs, the one last in front last, so it opens in front. The
    /// settings then forget them, whichever this start was, so the start after opens one again.
    /// A first start then asks, over the window in front.
    /// </summary>
    public void Start(IReadOnlyList<string> paths)
    {
        OpenAll(paths);

        // A new install, or one Settings started over, asked once: what is answered is saved.
        if (settings.FirstStart)
        {
            settings.FirstStart = false;
            Front?.AskFirstSettings();
        }
    }

    void OpenAll(IReadOnlyList<string> paths)
    {
        var restart = settings.RestartWindows;
        if (restart.Count > 0)
        {
            settings.RestartWindows = [];
            settings.Save();
        }

        if (restart.Count == 0 ||
            paths.Any(Opens))
        {
            Rectangle? last = null;
            if (settings is {Width: > 0, Height: > 0})
            {
                last = new(settings.Left, settings.Top, settings.Width, settings.Height);
            }

            Add(last).Open(paths);
            return;
        }

        foreach (var saved in restart)
        {
            Rectangle? place = null;
            if (saved is {Width: > 0, Height: > 0})
            {
                place = new(saved.Left, saved.Top, saved.Width, saved.Height);
            }

            Add(place).Restore(saved.Tabs, saved.ActiveTab, saved.TabsLastShown);
        }
    }

    static bool Opens(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            return Directory.Exists(full) || File.Exists(full);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }
    }

    Browser Add(Rectangle? place)
    {
        var browser = open(place);
        browser.Windows = this;
        browser.OffersChanges = true;
        browser.Placement ??= place;
        windows.Add(browser);
        return browser;
    }

    /// <summary>
    /// Another window, on a folder, a little down and to the right of the one it was asked for
    /// in. In this process rather than a new one, so tabs can be dragged between the two.
    /// </summary>
    public Browser New(Browser from, string folder)
    {
        var browser = Add(Beside(from.Placement));
        browser.OpenFolder(folder);
        return browser;
    }

    static Rectangle? Beside(Rectangle? place)
    {
        if (place is not { } bounds)
        {
            return null;
        }

        return new(bounds.X + beside, bounds.Y + beside, bounds.Width, bounds.Height);
    }

    /// <summary>
    /// Told which window is now in front, as the head finds it to be.
    /// </summary>
    public void Fronted(Browser browser)
    {
        if (windows.Count == 0 ||
            windows[^1] == browser ||
            !windows.Remove(browser))
        {
            return;
        }

        windows.Add(browser);
    }

    /// <summary>
    /// Moves a tab, with its history and what is picked in it, to another window's tabs, at
    /// <paramref name="index"/> among them, and shows it there, in front. The window it left
    /// closes if that was its last.
    /// </summary>
    public void Move(Browser from, BrowserTab tab, Browser to, int index)
    {
        if (from == to ||
            !windows.Contains(to) ||
            !from.Release(tab))
        {
            return;
        }

        to.Adopt(tab, index);
        Fronted(to);
        Raise?.Invoke(to);
    }

    /// <summary>
    /// Moves a tab into a window of its own: where <paramref name="place"/> says, or beside the
    /// one it left. Not a window's only tab, which would only swap one window for another, nor
    /// Find Results, which stays with the window it was searched from. The window, or null
    /// where none was opened.
    /// </summary>
    public Browser? MoveToNew(Browser from, BrowserTab tab, Rectangle? place = null)
    {
        if (from.Tabs.Count < 2 ||
            tab.Found != null ||
            !from.Tabs.Contains(tab))
        {
            return null;
        }

        var browser = Add(place ?? Beside(from.Placement));
        from.Release(tab);
        browser.Adopt(tab, 0);
        Raise?.Invoke(browser);
        return browser;
    }

    /// <summary>
    /// A tab dragged off its row is at a point of the window it is from, or, with no point, is
    /// no longer being dragged: the window it is over, if it is another, shows where among its
    /// tabs letting go would put it.
    /// </summary>
    public void TabOver(Browser from, PointF? at)
    {
        Browser? over = null;
        var index = 0;
        if (at is { } point &&
            SpotOf?.Invoke(from, point) is { } spot)
        {
            over = Other(from, spot);
            if (over != null)
            {
                index = over.TabIndexAt(spot.In);
            }
        }

        foreach (var window in windows)
        {
            if (window == over)
            {
                window.TabComing = index;
            }
            else
            {
                window.TabComing = null;
            }
        }
    }

    /// <summary>
    /// A tab dragged off its row was let go at a point of the window it is from. Over another
    /// window it goes in there, between two of its tabs where it was let go on them and
    /// otherwise after them. Away from every other window, in this one or off them all, it gets
    /// a window of its own, with its tab under the pointer as if carried there: in this window
    /// counts too, as one that fills the screen leaves nowhere else to let go.
    /// </summary>
    public void Dropped(Browser from, BrowserTab tab, PointF at)
    {
        TabOver(from, null);
        Rectangle? place = null;
        if (SpotOf?.Invoke(from, at) is { } spot)
        {
            if (Other(from, spot) is { } over)
            {
                Move(from, tab, over, over.TabIndexAt(spot.In));
                return;
            }

            if (spot.Screen is { } screen)
            {
                place = from.PlacedUnder(screen);
            }
        }

        MoveToNew(from, tab, place);
    }

    // The window a spot is in, where that is one still open other than the one asked from.
    Browser? Other(Browser from, Spot spot)
    {
        if (spot.Window is { } over &&
            over != from &&
            !over.Closed &&
            windows.Contains(over))
        {
            return over;
        }

        return null;
    }

    /// <summary>
    /// Called each turn of the loop, after what the user did has been handed to the windows:
    /// those that closed are let go of, and a quit, from any, ends them all.
    /// </summary>
    public void Sweep()
    {
        if (Ended)
        {
            return;
        }

        if (windows.Any(_ => _.Quitting))
        {
            Save();
            Ended = true;
            return;
        }

        foreach (var closed in windows.Where(_ => _.Closed).ToList())
        {
            Close(closed);
        }
    }

    void Close(Browser browser)
    {
        windows.Remove(browser);

        // One left with no tabs, its last having been moved to another window, has nothing
        // to open on next time.
        if (browser.Tabs.Count > 0)
        {
            browser.Remember(browser.Placement);
            settings.Save();
        }

        if (windows.Count == 0)
        {
            Ended = true;
        }
        else
        {
            // Its tabs can be brought back in any window still open.
            browser.ForgetTabs();
            foreach (var window in windows)
            {
                window.Dirty = true;
            }
        }

        Shut?.Invoke(browser);
    }

    /// <summary>
    /// Puts every window, as it stands, in the settings and saves them: the tabs of the one in
    /// front, and where it is, as what a start opens, and with several open each of them, for
    /// the next start to open them all again. At a quit, as Lode closes for an update, as the
    /// session ends, and when the loop ends any other way.
    /// </summary>
    public void Save()
    {
        if (Front is not { } front)
        {
            return;
        }

        front.Remember(front.Placement);
        settings.RestartWindows = [];
        if (windows.Count > 1)
        {
            settings.RestartWindows = windows
                .Select(_ => _.Saved())
                .Where(_ => _.Tabs.Count > 0)
                .ToList();
        }

        settings.Save();
    }

    /// <summary>
    /// The folder showing in each window, which stand for the repositories they are in to the
    /// background fetch.
    /// </summary>
    public IReadOnlyList<string> Showing() =>
        windows
            .SelectMany(_ => _.Showing())
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Told that repositories were fetched in the background, on the main thread.
    /// </summary>
    public void Fetched(IReadOnlyList<string> repos)
    {
        foreach (var window in windows)
        {
            window.Fetched(repos);
        }
    }

    /// <summary>
    /// Has every window drawn again, for something they all show having changed.
    /// </summary>
    public void Redraw()
    {
        foreach (var window in windows)
        {
            window.Redraw();
        }
    }
}
