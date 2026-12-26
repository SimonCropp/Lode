/// <summary>
/// Lode on a Mac: the model of each window, the renderer they are drawn through, and the loop
/// between them. The loop is here rather than AppKit's own, so the models are only ever touched
/// from it: each turn runs what other threads posted, hands each window's model what the user
/// did in it, draws those that changed, and lets AppKit have its events for what is left of a
/// frame.
/// </summary>
sealed unsafe class MacApp
{
    // The one app of the process, for the renderer's callbacks, which are plain functions.
    static MacApp? current;

    Settings settings;
    MainQueue queue;
    Work work;

    // What Core's own questions are asked through, which are of no window.
    NativeHead services = new();

    // The windows as the model has them: which is in front, and what closing one leaves.
    BrowserWindows windows;

    // The renderer's window for each of those, with what is drawn in it.
    List<MacWindow> open = [];

    // Fetches the repository showing every so often, where it is in the code folder: the one
    // the Windows head has, told what each window is showing.
    BackgroundFetch backgroundFetch;

    // The Dock's menu as the renderer last had it, which it is handed again only once changed.
    string dockSent = "";

    // Whether a model is part way through answering something, when a resize isn't to draw
    // it: it is drawn then only where it asks to be.
    bool handling;

    MacApp(Settings settings, MainQueue queue)
    {
        this.settings = settings;
        this.queue = queue;
        work = new(
            _ => Task.Run(() =>
            {
                try
                {
                    _();
                }
                catch (Exception exception)
                {
                    queue.Post(() => HeadServices.Unexpected("Lode couldn't read a folder", exception));
                }
            }),
            queue.Post);
        windows = new(settings, Open)
        {
            SpotOf = SpotOf,
            Raise = Raise,
            Shut = Shut
        };
        backgroundFetch = new(settings, windows.Showing, windows.Fetched);
    }

    /// <summary>
    /// Opens a window of the renderer's, where the rectangle says, with a model drawn in it
    /// that has no tabs yet.
    /// </summary>
    Browser Open(Rectangle? place)
    {
        var bounds = new Rectangle(0, 0, 1100, 700);
        var known = false;
        if (place is {Width: > 0, Height: > 0} given)
        {
            bounds = given;
            known = true;
        }

        var where = new LodePlacement
        {
            X = bounds.X,
            Y = bounds.Y,
            Width = bounds.Width,
            Height = bounds.Height,
            Known = known ? 1 : 0
        };
        var id = LodeUi.OpenWindow(bounds.Width, bounds.Height, "Lode", &where);
        if (id == 0)
        {
            throw new InvalidOperationException("Lode's window could not be opened.");
        }

        var head = new NativeHead
        {
            Window = id
        };
        var browser = new Browser(head, work, settings)
        {
            Size = new(bounds.Width, bounds.Height),
            App = App(head)
        };
        var watches = new FolderWatches(browser, queue);
        var window = new MacWindow(id, browser, watches);
        browser.Went = watches.Watch;
        browser.Left = watches.Unwatch;
        browser.DrawNow = () => Draw(window);
        open.Add(window);
        return browser;
    }

    // A window the model has closed: the renderer's goes, and its folders are no longer watched.
    void Shut(Browser browser)
    {
        if (Find(browser) is not { } window)
        {
            return;
        }

        open.Remove(window);
        window.Watches.Dispose();
        LodeUi.CloseWindow(window.Id);
    }

    void Raise(Browser browser)
    {
        if (Find(browser) is { } window)
        {
            LodeUi.Focus(window.Id);
        }
    }

    // Where a point of a window's content is on the screen, and which window is there: what
    // says where a tab dragged out of one was let go.
    BrowserWindows.Spot SpotOf(Browser from, PointF at)
    {
        LodeSpot spot = default;
        if (Find(from) is not { } window ||
            LodeUi.Spot(window.Id, at.X, at.Y, &spot) == 0)
        {
            return new(null, default, null);
        }

        return new(Find(spot.Window)?.Browser, new(spot.X, spot.Y), new Point(spot.ScreenX, spot.ScreenY));
    }

    MacWindow? Find(int id) =>
        open.FirstOrDefault(_ => _.Id == id);

    MacWindow? Find(Browser browser) =>
        open.FirstOrDefault(_ => _.Browser == browser);

    // Lode's app in Applications: the one this is the program of, where it is one, and
    // otherwise the one that is made a copy of this head.
    static LodeApp App(NativeHead head)
    {
        var running = AppBundle.Running();
        string? source = null;
        if (running == null)
        {
            source = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        }

        return new(running ?? AppBundle.ForUser(), source, head)
        {
            Running = running != null,
            Shim = MacToolUpdate.ShimForThisCopy(),
            AfterExit = static command =>
            {
                using var shell = Process.Start(AppStart.AfterExit(Environment.ProcessId, command));
            }
        };
    }

    public static int Run(CommandLine commandLine)
    {
        var paths = commandLine.FullPaths();

        // Started from Lode's app, which is a copy of a head the tool no longer has: the tool
        // has been updated since, from a terminal. Its command starts Lode in this one's place,
        // first making the app a copy of the head it now has.
        if (AppBundle.Running() is { } own &&
            MacToolUpdate.ShimForThisCopy() is { } shim &&
            AppStart.IsSuperseded(own, shim))
        {
            using var started = Process.Start(HeadStart.UnixStart(shim, [.. paths, .. commandLine.Links]));
            started?.WaitForExit(5000);
            return 0;
        }

        // A link goes to the Lode running with the folders: it is the one that asks about it.
        using var instance = new SingleInstance();
        if (!instance.IsFirst &&
            instance.TryHandOff([.. paths, .. commandLine.Links]))
        {
            return 0;
        }

        instance.Listen();
        if (!Loaded())
        {
            return 2;
        }

        var queue = new MainQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        Settings.SeedFromInstalled();
        var settings = Settings.Load(Settings.DefaultPath);
        Updates.Instance = Updates.ForThisCopy(settings);
        var app = new MacApp(settings, queue);
        current = app;
        app.Wire();
        if (!Start())
        {
            Console.Error.WriteLine("Lode's window could not be opened.");
            return 2;
        }

        // One window, or each of those Lode had as it was last quit.
        app.windows.Start(paths);

        // Once a window is up: a link may ask, of a repository not in the code folder say.
        app.windows.Front?.Arrive(commandLine.Links);

        // From here a second launch's folders open as tabs of the window in front.
        instance.HandTo(app.Launched);

        // Started here, on the main thread, whose queue is what it ticks through.
        app.backgroundFetch.Start();

        // How the update that started this Lode went, where one did, then whether there is a
        // newer one yet, asked once a day: the status line says so as it finds one.
        app.windows.Front?.ReportUpdate();
        Updates.Instance.Changed += app.windows.Redraw;
        Updates.Instance.Start();
        try
        {
            app.Loop();
        }
        finally
        {
            // However the loop ends: an exception nothing caught ends Lode, and the windows open
            // then, with their tabs and where each was, are still there at the next start.
            instance.StopTaking();
            app.windows.Save();
        }

        app.backgroundFetch.Dispose();
        foreach (var window in app.open)
        {
            window.Watches.Dispose();
        }

        LodeUi.Shutdown();
        return 0;
    }

    /// <summary>
    /// Draws the window for a folder to a PNG file and exits, with no window opened: what a
    /// build with no screen has to show that the renderer draws what the model lays out.
    /// </summary>
    public static int Capture(string pngPath, IReadOnlyList<string> folders)
    {
        if (!Loaded())
        {
            return 2;
        }

        const int width = 1100;
        const int height = 700;
        var browser = new Browser(new NativeHead(), Work.Inline, new())
        {
            Size = new(width, height)
        };
        browser.Open(folders);
        var payload = new ScreenPayload();
        payload.Build(browser.Draw());
        return payload.Capture(width, height, Path.GetFullPath(pngPath)) != 0 ? 0 : 1;
    }

    // Whether liblode_ui is there, and is the one this was built against.
    static bool Loaded()
    {
        LodeUi.Resolve();
        try
        {
            var version = LodeUi.Version();
            if (version == LodeUi.ExpectedVersion)
            {
                return true;
            }

            Console.Error.WriteLine($"Lode's window for macOS is version {version} of its renderer, and this build needs version {LodeUi.ExpectedVersion}. Reinstalling Lode should put that right.");
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            // Without the loader's own account of it, which lists every place it looked.
            Console.Error.WriteLine($"Lode's window for macOS, lib{LodeUi.Library}.dylib, isn't in this build of Lode ({exception.GetType().Name}).");
        }

        return false;
    }

    // What Core asks of whichever head it is running under.
    void Wire()
    {
        HeadServices.Warn = _ => services.Ask("Lode", _, ["OK"], true);
        HeadServices.Tell = _ => services.Ask("Lode", _, ["OK"], false);
        HeadServices.CopyText = LodeUi.SetClipboard;
    }

    // The application and its menu bar, with no window yet.
    static bool Start()
    {
        var menu = new MenuPayload(MenuBar.Build());
        fixed (LodeMenuItem* items = menu.Items)
        fixed (byte* strings = menu.Strings)
        {
            if (LodeUi.Init(items, menu.Items.Length, strings, menu.Strings.Length) == 0)
            {
                return false;
            }
        }

        LodeUi.OnResize(&Resized);
        LodeUi.OnSessionEnd(&SessionEnded);
        return true;
    }

    void Loop()
    {
        while (!windows.Ended)
        {
            queue.Drain();
            Poll();

            // Those closed by what was just handled go now, and a quit ends the loop.
            windows.Sweep();
            if (windows.Ended)
            {
                return;
            }

            foreach (var window in open)
            {
                window.Browser.Tick();
            }

            if (open.Any(_ => _.Browser.Dirty))
            {
                Dock();
            }

            foreach (var window in open)
            {
                if (window.Browser.Dirty)
                {
                    window.Payload.Build(window.Browser.Draw());
                }

                window.Payload.Present(window.Id);
            }

            LodeUi.Pump();
        }
    }

    // A window drawn as its model stands, there and then, with no events handed to AppKit:
    // from inside something the loop is waiting on, a resize or a menu, where it draws nothing.
    static void Draw(MacWindow window)
    {
        window.Payload.Build(window.Browser.Draw());
        window.Payload.Draw(window.Id);
    }

    void Poll()
    {
        LodeInput input = default;
        LodeUi.PollInput(&input);

        // Copied out before any is handled: they are the renderer's until the next poll, and
        // handling one can put up a menu or a question, which runs AppKit for as long as it is up.
        var events = new (int Window, InputEvent Event)[input.EventCount];
        for (var index = 0; index < events.Length; index++)
        {
            var source = input.Events[index];
            var text = source.Text.Length > 0
                ? Encoding.UTF8.GetString(input.Strings + source.Text.Offset, source.Text.Length)
                : "";
            events[index] = (
                source.Window,
                new(
                    (InputKind) source.Kind,
                    source.Id,
                    source.X,
                    source.Y,
                    source.Clicks,
                    (InputModifiers) source.Modifiers,
                    source.Value,
                    source.Amount,
                    source.Precise != 0,
                    text));
        }

        if (Find(input.Front) is { } front)
        {
            windows.Fronted(front.Browser);
        }

        foreach (var window in open)
        {
            LodeWindowState state = default;
            if (LodeUi.WindowState(window.Id, &state) == 0)
            {
                continue;
            }

            var browser = window.Browser;
            browser.Size = new(state.Width, state.Height);
            browser.Pointer = state.PointerX < 0 ? null : new PointF(state.PointerX, state.PointerY);
            browser.SystemDark = input.SystemDark != 0;
            if (state.Placement.Known != 0)
            {
                browser.Placement = new(state.Placement.X, state.Placement.Y, state.Placement.Width, state.Placement.Height);
            }
        }

        handling = true;
        try
        {
            foreach (var (id, each) in events)
            {
                // One of no window, a menu's command, a quit, or what macOS handed over to
                // open, is for the window in front.
                var browser = id == 0 ? windows.Front : Find(id)?.Browser;

                // Nothing for a window closed since, by what was handled before this.
                if (browser is {Closed: false})
                {
                    browser.Handle(each);
                }
            }
        }
        finally
        {
            handling = false;
        }
    }

    // Folders, and links, from a second launch, which that launch handed over and then exited:
    // they open in the window in front, which is brought forward.
    void Launched(string[] handed)
    {
        if (windows.Front is not { } front)
        {
            return;
        }

        front.Open(handed.Where(_ => !LinkSchemes.IsLink(_)).ToList());
        front.Arrive(handed.Where(LinkSchemes.IsLink).ToList());
        Raise(front);
    }

    // The Dock's menu, handed to the renderer when what it lists has changed: the folders
    // pinned and lately gone to, which change as the windows are used. They are Lode's rather
    // than a window's, so every window lists the same, and each is asked: what is picked goes
    // to whichever is in front by then, which answers it by what it last listed.
    void Dock()
    {
        IReadOnlyList<MenuEntry> items = [];
        foreach (var window in open)
        {
            var listing = window.Browser.DockMenu();
            if (window.Browser == windows.Front)
            {
                items = listing;
            }
        }

        var listed = string.Join('\n', items.Select(_ => $"{_.Id}\t{_.Title}"));
        if (listed == dockSent)
        {
            return;
        }

        dockSent = listed;
        var menu = new MenuPayload(items);
        fixed (LodeMenuItem* start = menu.Items)
        fixed (byte* strings = menu.Strings)
        {
            LodeUi.SetDockMenu(start, menu.Items.Length, strings, menu.Strings.Length);
        }
    }

    /// <summary>
    /// A window dragged to a new size. AppKit follows the drag in a loop of its own, inside
    /// Pump, so this is the only place the model can be laid out for each size it passes
    /// through: without it the window showed its old layout, stretched over with background,
    /// until the drag was let go.
    /// </summary>
    [UnmanagedCallersOnly]
    static void Resized(int id, float width, float height)
    {
        if (current is not {handling: false} app ||
            app.Find(id) is not {Browser.Closed: false} window)
        {
            return;
        }

        window.Browser.Size = new(width, height);
        Draw(window);
    }

    // A logout, restart or shutdown, after which macOS ends the process: every window's tabs
    // are saved now.
    [UnmanagedCallersOnly]
    static void SessionEnded() =>
        current?.windows.Save();
}
