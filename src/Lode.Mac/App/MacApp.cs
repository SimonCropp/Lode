/// <summary>
/// Lode on a Mac: the window's model, the renderer it is drawn through, and the loop between
/// them. The loop is here rather than AppKit's own, so the model is only ever touched from it:
/// each turn runs what other threads posted, hands the model what the user did, draws it if it
/// changed, and lets AppKit have its events for what is left of a frame.
/// </summary>
sealed unsafe class MacApp
{
    // The one app of the process, for the renderer's callbacks, which are plain functions.
    static MacApp? current;

    Settings settings;
    MainQueue queue;
    NativeHead head = new();
    ScreenPayload payload = new();
    Browser browser;
    FolderWatches watches;

    // Where the window was when last asked, which is saved with the tabs.
    Rectangle? placement;

    // Whether the model is part way through answering something, when a resize isn't to draw
    // it: it is drawn then only where it asks to be.
    bool handling;

    MacApp(Settings settings, MainQueue queue)
    {
        this.settings = settings;
        this.queue = queue;
        var work = new Work(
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
        browser = new(head, work, settings);
        watches = new(browser, queue);
        browser.Went = watches.Watch;
        browser.Left = watches.Unwatch;
        browser.DrawNow = Draw;
    }

    public static int Run(CommandLine commandLine)
    {
        var paths = commandLine.FullPaths();
        using var instance = new SingleInstance();
        if (!instance.IsFirst &&
            instance.TryHandOff(paths))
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
        var app = new MacApp(settings, queue);
        current = app;
        app.Wire();
        app.browser.Open(paths);
        if (!app.Show())
        {
            Console.Error.WriteLine("Lode's window could not be opened.");
            return 2;
        }

        // From here a second launch's folders open as tabs of this window.
        instance.HandTo(app.Launched);
        try
        {
            app.Loop();
        }
        finally
        {
            // However the loop ends: an exception nothing caught ends Lode, and the tabs open
            // then, and where the window was, are still there at the next start.
            instance.StopTaking();
            app.Save();
        }

        app.watches.Dispose();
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
        HeadServices.Warn = _ => head.Ask("Lode", _, ["OK"], true);
        HeadServices.Tell = _ => head.Ask("Lode", _, ["OK"], false);
        HeadServices.CopyText = LodeUi.SetClipboard;
    }

    bool Show()
    {
        var known = settings is { Width: > 0, Height: > 0 };
        var width = known ? settings.Width : 1100;
        var height = known ? settings.Height : 700;
        var where = new LodePlacement
        {
            X = settings.Left,
            Y = settings.Top,
            Width = width,
            Height = height,
            Known = known ? 1 : 0
        };
        var menu = new MenuPayload(MenuBar.Build());
        fixed (LodeMenuItem* items = menu.Items)
        fixed (byte* strings = menu.Strings)
        {
            if (LodeUi.Init(width, height, browser.Tab.Title, &where, items, menu.Items.Length, strings, menu.Strings.Length) == 0)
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
        while (!browser.Closed)
        {
            queue.Drain();
            Poll();
            browser.Tick();
            if (browser.Dirty)
            {
                payload.Build(browser.Draw());
            }

            payload.Present();
        }
    }

    // The window drawn as the model stands, there and then, with no events handed to AppKit:
    // from inside something the loop is waiting on, a resize or a menu, where it draws nothing.
    void Draw()
    {
        payload.Build(browser.Draw());
        payload.Draw();
    }

    void Poll()
    {
        LodeInput input = default;
        LodeUi.PollInput(&input);
        browser.Size = new(input.Width, input.Height);
        browser.Pointer = input.PointerX < 0 ? null : new PointF(input.PointerX, input.PointerY);
        browser.SystemDark = input.SystemDark != 0;
        if (input.Placement.Known != 0)
        {
            placement = new(input.Placement.X, input.Placement.Y, input.Placement.Width, input.Placement.Height);
        }

        // Copied out before any is handled: they are the renderer's until the next poll, and
        // handling one can put up a menu or a question, which runs AppKit for as long as it is up.
        var events = new InputEvent[input.EventCount];
        for (var index = 0; index < events.Length; index++)
        {
            var source = input.Events[index];
            var text = source.Text.Length > 0
                ? Encoding.UTF8.GetString(input.Strings + source.Text.Offset, source.Text.Length)
                : "";
            events[index] = new(
                (InputKind) source.Kind,
                source.Id,
                source.X,
                source.Y,
                source.Clicks,
                (InputModifiers) source.Modifiers,
                source.Value,
                source.Amount,
                source.Precise != 0,
                text);
        }

        handling = true;
        try
        {
            foreach (var each in events)
            {
                browser.Handle(each);
            }
        }
        finally
        {
            handling = false;
        }
    }

    // Folders from a second launch, which that launch handed over and then exited.
    void Launched(string[] paths)
    {
        browser.Open(paths);
        LodeUi.Focus();
    }

    void Save()
    {
        browser.Remember(placement);
        settings.Save();
    }

    /// <summary>
    /// The window dragged to a new size. AppKit follows the drag in a loop of its own, inside
    /// Present, so this is the only place the model can be laid out for each size it passes
    /// through: without it the window showed its old layout, stretched over with background,
    /// until the drag was let go.
    /// </summary>
    [UnmanagedCallersOnly]
    static void Resized(float width, float height)
    {
        if (current is not { handling: false } app)
        {
            return;
        }

        app.browser.Size = new(width, height);
        app.Draw();
    }

    // A logout, restart or shutdown, after which macOS ends the process: the tabs are saved now.
    [UnmanagedCallersOnly]
    static void SessionEnded() =>
        current?.Save();
}
