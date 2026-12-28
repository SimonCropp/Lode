/// <summary>
/// The window: its tabs, the folder each is in, what is picked, and what a click or a key does.
/// It draws itself to a <see cref="Canvas"/> and is told what happened as
/// <see cref="InputEvent"/>s, so nothing in it is AppKit's, and all of it runs, and is tested,
/// on any platform. The rest of this class is in Browser.Draw.cs and Browser.Input.cs.
/// </summary>
sealed partial class Browser
{
    IHead head;
    Work work;
    Settings settings;
    GitState.Reader reader;
    Func<DateTime> now;
    Func<IReadOnlyList<ActionLog.Entry>> actions;
    IReadOnlyList<Place> places;
    string home;

    // How long a folder is left, after the last change to it, before it is read again.
    static readonly TimeSpan settle = TimeSpan.FromMilliseconds(300);

    // How long changes that keep coming can put that off. A folder a build writes to for a
    // minute is read every couple of seconds, rather than not until the build is done.
    static readonly TimeSpan longestUnread = TimeSpan.FromSeconds(2);

    /// <param name="actions">
    /// The commands started from Lode, running or finished, which the status line reads: the
    /// log of them, unless a test has its own.
    /// </param>
    public Browser(
        IHead head,
        Work work,
        Settings settings,
        IReadOnlyList<Place>? places = null,
        string? home = null,
        GitState.Reader? reader = null,
        Func<DateTime>? now = null,
        Func<IReadOnlyList<ActionLog.Entry>>? actions = null)
    {
        this.head = head;
        this.work = work;
        this.settings = settings;
        this.places = places ?? Places.Read();
        this.home = home ?? Locations.Home;
        this.reader = reader ?? InProcessState.FromFaster;
        this.now = now ?? (static () => DateTime.UtcNow);
        this.actions = actions ?? (static () => ActionLog.Entries);
        files = new(head, work);
        history = new(files);
    }

    public List<BrowserTab> Tabs { get; } = [];

    public int Active { get; private set; }

    public BrowserTab Tab => Tabs[Active];

    /// <summary>
    /// Whether the window has been closed, or Lode quit, after which nothing more is drawn in
    /// it. Lode ends with the last one.
    /// </summary>
    public bool Closed { get; private set; }

    /// <summary>
    /// Whether anything shown has changed since it was last drawn.
    /// </summary>
    public bool Dirty { get; set; } = true;

    public SizeF Size
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Dirty = true;
            }
        }
    } = new(1100, 700);

    /// <summary>
    /// Where the pointer is, which what it rests on is lit for, or null while it is elsewhere.
    /// </summary>
    public PointF? Pointer
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            // Drawn again only where the move changes what the pointer is over, which is all
            // that is lit for it. Drawn again at every move, the whole window was laid out and
            // handed to the renderer for each point the pointer crossed.
            if (!SameUnder(field, value))
            {
                Dirty = true;
            }

            field = value;
        }
    }

    /// <summary>
    /// Whether macOS is in its dark appearance, which the window follows unless Options says
    /// which it is to be.
    /// </summary>
    public bool SystemDark
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                Dirty = true;
            }
        }
    }

    /// <summary>
    /// Called with each folder a tab goes to and each it leaves, for whatever watches a folder
    /// for changes to do so: nothing in a test, where the folder is read when the test says.
    /// </summary>
    public Action<BrowserTab>? Went { get; set; }

    public Action<BrowserTab>? Left { get; set; }

    /// <summary>
    /// What lists a folder, for the rows and the sidebar: the file system, unless a test has a
    /// folder that macOS keeps from Lode.
    /// </summary>
    public Func<string, IEnumerable<FileSystemInfo>> ListFolder { get; set; } = FolderListing.Everything;

    /// <summary>
    /// Called for the window to be drawn as it stands, there and then, before the model waits on
    /// a menu: the loop that draws it is waiting on the menu too. Nothing in a test, unless it
    /// is one that looks at what is behind a menu.
    /// </summary>
    public Action? DrawNow { get; set; }

    bool Dark =>
        settings.Theme switch
        {
            Theme.Dark => true,
            Theme.Light => false,
            _ => SystemDark
        };

    Palette Palette => Dark ? Palette.Dark : Palette.Light;

    /// <summary>
    /// Opens each path in a tab of its own, a file as its folder with the file picked. With
    /// none, the tabs of last time, or the home folder the first time.
    /// </summary>
    public void Open(IReadOnlyList<string> paths)
    {
        var opened = false;
        foreach (var path in paths)
        {
            opened |= OpenPath(path);
        }

        if (opened)
        {
            return;
        }

        if (Tabs.Count > 0)
        {
            return;
        }

        Restore(settings.Tabs, settings.ActiveTab, settings.TabsLastShown);
    }

    bool OpenPath(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return false;
        }

        if (Directory.Exists(full))
        {
            Show(AddTab(Path.TrimEndingDirectorySeparator(full) is { Length: > 0 } trimmed ? trimmed : full));
            return true;
        }

        if (File.Exists(full) &&
            Path.GetDirectoryName(full) is { } folder)
        {
            Show(AddTab(folder, select: full));
            return true;
        }

        return false;
    }

    int AddTab(string folder, string? select = null)
    {
        var tab = new BrowserTab(folder)
        {
            SelectWhenRead = select,
            LastShown = Now
        };
        Tabs.Add(tab);
        Went?.Invoke(tab);
        Load(tab);
        return Tabs.Count - 1;
    }

    // A tab come to the front is there for its folder: the settings give way to it. The one
    // it takes the place of was looked at until now.
    void Show(int index)
    {
        if (Active < Tabs.Count)
        {
            Tab.LastShown = Now;
        }

        Active = index;
        Tab.LastShown = Now;
        ShowingOptions = false;

        // The search box is the tab's: the keyboard goes back to the rows of the one shown.
        if (TypingIn == Typing.Search)
        {
            TypingIn = Typing.Rows;
        }

        paneKeys = false;
        ReadPane(Tab);
        Dirty = true;
    }

    void CloseTab(int index)
    {
        // The last tab's close is the window's.
        if (Tabs.Count == 1)
        {
            Close();
            return;
        }

        Forget(Tabs[index]);
        Tabs.RemoveAt(index);
        if (Active > index ||
            Active == Tabs.Count)
        {
            Active--;
        }

        ShowingOptions = false;
        Dirty = true;
    }

    /// <summary>
    /// Takes the tab to a folder, remembering where it was for Back.
    /// </summary>
    public void Navigate(string folder, string? select = null)
    {
        // Going anywhere is to see its rows, which the settings are shown in place of: also
        // where it is the folder already shown, clicked in the sidebar to get back to it.
        ShowingOptions = false;
        var tab = Tab;

        // What Find in Files found is of no folder, and stays as it is: somewhere gone to from
        // it is gone to in a tab of its own.
        if (tab.Found != null)
        {
            Show(AddTab(folder, select));
            return;
        }

        if (folder == tab.Folder)
        {
            if (select != null)
            {
                Select(tab, select);
            }

            return;
        }

        tab.Back.Add(tab.Folder);
        tab.Forward.Clear();
        Go(tab, folder, select);
    }

    void Go(BrowserTab tab, string folder, string? select)
    {
        ShowingOptions = false;
        Left?.Invoke(tab);
        tab.Folder = folder;
        tab.Listed = [];
        tab.Entries = [];
        tab.Selected.Clear();
        tab.Focus = null;
        tab.Anchor = null;
        tab.Scroll = 0;
        tab.Problem = null;
        tab.IsRead = false;
        tab.Git = GitReading.None;
        tab.SelectWhenRead = select;

        // What was searched for was searched for in the folder left.
        tab.Search?.Cancel();
        tab.Search = null;
        tab.Searched++;
        tab.Filter = "";
        tab.Beneath = [];
        tab.Searching = false;
        tab.FoundMost = false;
        if (TypingIn == Typing.Search)
        {
            TypingIn = Typing.Rows;
        }

        NoteRecent(folder);
        Went?.Invoke(tab);
        Load(tab);
        Dirty = true;
    }

    void GoBack()
    {
        var tab = Tab;
        if (tab.Back.Count == 0)
        {
            return;
        }

        var folder = tab.Back[^1];
        tab.Back.RemoveAt(tab.Back.Count - 1);
        tab.Forward.Add(tab.Folder);
        Go(tab, folder, tab.Folder);
    }

    void GoForward()
    {
        var tab = Tab;
        if (tab.Forward.Count == 0)
        {
            return;
        }

        var folder = tab.Forward[^1];
        tab.Forward.RemoveAt(tab.Forward.Count - 1);
        tab.Back.Add(tab.Folder);
        Go(tab, folder, null);
    }

    // Up, with the folder come out of picked, so going up then down again is two keys.
    void GoUp()
    {
        if (Path.GetDirectoryName(Tab.Folder) is { Length: > 0 } parent)
        {
            Navigate(parent, Tab.Folder);
        }
    }

    /// <summary>
    /// Reads the tab's folder, and what git says of it, off the main thread. What is picked
    /// stays picked where it is still there.
    /// </summary>
    void Load(BrowserTab tab)
    {
        var asked = ++tab.Asked;
        var folder = tab.Folder;
        tab.ChangedAt = null;
        tab.ChangedSince = null;
        tab.Reading = 2;
        var promoted = Promoted;
        work.Run(
            () => FolderListing.Read(folder, ListFolder, promoted),
            _ =>
            {
                if (tab.Asked == asked)
                {
                    Listed(tab, _);
                }
            },
            Ended);
        work.Run(
            () => GitReading.Read(folder, reader),
            _ =>
            {
                if (tab.Asked != asked)
                {
                    return;
                }

                tab.Git = _;
                ReadPane(tab);
                // What the Git, Tag and Version columns say is among what the rows are sorted by.
                if (SortOf(tab).Column is SortColumn.Git or SortColumn.Tag or SortColumn.Version)
                {
                    Arrange(tab);
                }

                Dirty = true;
            },
            Ended);

        // One of the two is over. Not counted where another read has been asked for since,
        // which has its own two to count.
        void Ended()
        {
            if (tab.Asked == asked)
            {
                tab.Reading--;
            }
        }
    }

    void Listed(BrowserTab tab, FolderListing listing)
    {
        tab.Listed = listing.Entries;
        tab.Problem = listing.Problem;
        if (listing.Refused)
        {
            tab.Problem = HowToAllow(tab.Folder);
        }

        tab.IsRead = true;
        if (listing.Problem == null)
        {
            TreeListed(tab.Folder, listing.Entries);
        }

        Arrange(tab);
        if (tab.SelectWhenRead is { } select)
        {
            tab.SelectWhenRead = null;
            Select(tab, select);
        }

        Dirty = true;
    }

    string HowToAllow(string folder) =>
        FolderRefusal.HowToAllow(folder, home, App is {Running: true});

    /// <summary>
    /// What is shown of what was read, in order: without the hidden files unless they are asked
    /// for, and with what was picked let go where it is no longer listed.
    /// </summary>
    void Arrange(BrowserTab tab)
    {
        var entries = tab.Listed
            .Where(_ => settings.ShowHidden || !_.IsHidden)
            .ToList();

        // A file promoted from a folder that is hidden goes with its folder.
        if (!settings.ShowHidden &&
            entries.Any(_ => _.Promoted))
        {
            var hidden = tab.Listed
                .Where(_ => _ is {IsDirectory: true, IsHidden: true})
                .Select(_ => _.FullPath)
                .ToHashSet(StringComparer.Ordinal);
            entries.RemoveAll(_ => _.Promoted && hidden.Contains(_.Folder));
        }

        // With the search box saying something, those of the folder that match, and what
        // matched in the folders beneath it. Not those promoted to a repository's root: the
        // search beneath finds them where they are, so they would otherwise show twice.
        if (tab.Filter.Length > 0)
        {
            entries.RemoveAll(_ => _.Promoted || !NameSearch.Matches(tab.Filter, _.Name));
            entries.AddRange(tab.Beneath);
        }

        var (column, ascending) = SortOf(tab);
        entries.Sort(FolderListing.Order(column, ascending, tab.Git.Cells));
        tab.Entries = entries;

        var paths = entries.Select(_ => _.FullPath).ToHashSet(StringComparer.Ordinal);
        tab.Selected.IntersectWith(paths);
        if (tab.Focus != null &&
            !paths.Contains(tab.Focus))
        {
            tab.Focus = null;
        }

        if (tab.Anchor != null &&
            !paths.Contains(tab.Anchor))
        {
            tab.Anchor = null;
        }

        ClampScroll(tab);
    }

    void Select(BrowserTab tab, string path)
    {
        if (tab.IndexOf(path) < 0)
        {
            return;
        }

        tab.Selected.Clear();
        tab.Selected.Add(path);
        tab.Focus = path;
        tab.Anchor = path;
        Reveal(tab, path);
        Dirty = true;
    }

    /// <summary>
    /// Told that something in a tab's folder changed, on the main thread. Read again by
    /// <see cref="Tick"/>, once the changes have settled.
    /// </summary>
    public void Changed(BrowserTab tab)
    {
        var time = now();
        tab.ChangedSince ??= time;
        tab.ChangedAt = time;
    }

    /// <summary>
    /// Called each turn of the loop, for what waits on the clock rather than on the user.
    /// </summary>
    public void Tick()
    {
        TickActions();
        TickFound();
        FollowDrag();
        var time = now();
        TickUnusedTabs(time);
        foreach (var tab in Tabs)
        {
            // Read again once nothing in the folder has changed for a while, or once it has
            // gone on changing for long enough: timed from the first change alone, a folder a
            // build was writing to was listed, and git asked about it, three times a second
            // until the build was done. And not while it is still being read. A read started
            // over one still running has that one's rows dropped as they come in, so a folder
            // slower to read than to change showed none of them. What changed meanwhile is
            // still waiting once the read is in, and is read then.
            if (tab is
                {
                    Reading: 0,
                    ChangedAt: { } last,
                    ChangedSince: { } first
                } &&
                (time - last >= settle ||
                 time - first >= longestUnread))
            {
                Load(tab);
            }
        }
    }

    // The folder read again, and the tree's folders with it. What Find in Files found is
    // searched for again, and what the search box found beneath the folder too.
    void Refresh()
    {
        var tab = Tab;
        if (tab.Found is { } found)
        {
            if (found.Where != null)
            {
                SearchAgain(tab, found);
            }

            return;
        }

        Load(tab);
        RereadTree();
        if (tab.Filter.Length > 0)
        {
            SetFilter(tab, tab.Filter);
        }

        Dirty = true;
    }

    /// <summary>
    /// Puts the tabs, and where the window is if that is known, in the settings, for next time.
    /// The caller saves them.
    /// </summary>
    public void Remember(Rectangle? placement)
    {
        // What Find in Files found is not a folder to open on next time.
        var folders = Tabs
            .Where(_ => _.Found == null)
            .ToList();
        settings.Tabs = folders.Select(_ => _.Folder).ToList();
        settings.TabsLastShown = LastShown(folders);
        settings.ActiveTab = Math.Max(0, folders.IndexOf(Tab));
        if (placement is { } bounds)
        {
            settings.Left = bounds.X;
            settings.Top = bounds.Y;
            settings.Width = bounds.Width;
            settings.Height = bounds.Height;
        }
    }
}
