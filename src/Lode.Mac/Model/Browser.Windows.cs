// The window as one of several: what closing it means while others stay open, a tab given to
// another window or taken from one, and one dragged off the row to get there.

sealed partial class Browser
{
    /// <summary>
    /// The windows this is one of, which is what opens another and moves a tab between them.
    /// Null for a window on its own, as a test of one is: nothing can leave it then.
    /// </summary>
    public BrowserWindows? Windows { get; set; }

    /// <summary>
    /// Where the window is on the screen, as the head last said: what another opened from it is
    /// put beside, and what is saved with its tabs. Null while that isn't known.
    /// </summary>
    public Rectangle? Placement { get; set; }

    /// <summary>
    /// Whether Lode is to end, every window with it: it was quit, or is closing to be updated or
    /// started another way.
    /// </summary>
    public bool Quitting { get; private set; }

    /// <summary>
    /// Where among the tabs one dragged over from another window would go if let go, which is
    /// marked there, or null while none is.
    /// </summary>
    public int? TabComing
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

    // Where the pointer is while the tab dragged is off the row: far enough above or below it,
    // or past the window's sides, that letting go is for another window, or for one of its own.
    // Null while it is along the row.
    PointF? tabOff;

    // Whether the tab dragged is over the sidebar, where letting go pins its folder.
    bool tabPins;

    // How far from the row the pointer goes before the tab is off it.
    const float offRow = 24;

    // The window's close. One of several goes alone, and whatever is under way goes on, with
    // the other windows to show it. The last takes Lode with it: not while a command is under
    // way, unless the user says so, as it would be stopped part way.
    void Close()
    {
        if (Windows is {Open.Count: > 1} ||
            MayClose())
        {
            Closed = true;
        }
    }

    // Quit, which ends Lode, every window with it: asked first while anything is under way.
    void Quit()
    {
        if (MayClose())
        {
            End();
        }
    }

    // Lode goes, with nothing asked.
    void End()
    {
        Quitting = true;
        Closed = true;
    }

    // Another window, on the folder shown: the home folder from what Find in Files found, which
    // is of no folder.
    void NewWindow(BrowserTab tab)
    {
        var folder = tab.Folder;
        if (tab.Found != null)
        {
            folder = home;
        }

        Windows?.New(this, folder);
    }

    /// <summary>
    /// Shows a folder in a tab of its own, in front.
    /// </summary>
    public void OpenFolder(string folder) =>
        Show(AddTab(folder));

    /// <summary>
    /// Opens the tabs a window had, those whose folders are still there, with the one that
    /// showed in front, or the home folder where none is.
    /// </summary>
    public void Restore(IReadOnlyList<string> folders, int active, IReadOnlyList<DateTimeOffset> lastShown)
    {
        // The tab that was in front is as many along as there are tabs before it still to open:
        // one whose folder has gone since leaves those after it a place earlier.
        var time = Now;
        var front = 0;
        var saved = lastShown.Count == folders.Count;
        var shown = new List<DateTimeOffset>();
        for (var index = 0; index < folders.Count; index++)
        {
            if (!IsFolder(folders[index]))
            {
                continue;
            }

            if (index < active)
            {
                front++;
            }

            AddTab(folders[index]);

            // Not after now, which a clock put back would leave: the tab would stay until the
            // clock caught up.
            if (saved &&
                lastShown[index] < time)
            {
                shown.Add(lastShown[index]);
            }
            else
            {
                shown.Add(time);
            }
        }

        if (Tabs.Count == 0)
        {
            AddTab(home);
        }

        Show(Math.Clamp(front, 0, Tabs.Count - 1));

        // Once the tab that was in front is: before, each was looked at as it was added.
        foreach (var (tab, when) in Tabs.Zip(shown))
        {
            if (tab != Tab)
            {
                tab.LastShown = when;
            }
        }
    }

    // When each tab was last looked at, to save: the one showing until now.
    List<DateTimeOffset> LastShown(IReadOnlyList<BrowserTab> tabs)
    {
        Tab.LastShown = Now;
        return tabs
            .Select(_ => _.LastShown)
            .ToList();
    }

    /// <summary>
    /// The window's tabs and where it is, as it is to open again.
    /// </summary>
    public SavedWindow Saved()
    {
        // What Find in Files found is not a folder to open on next time.
        var folders = Tabs
            .Where(_ => _.Found == null)
            .ToList();
        var saved = new SavedWindow
        {
            Tabs = folders.Select(_ => _.Folder).ToList(),
            TabsLastShown = LastShown(folders),
            ActiveTab = Math.Max(0, folders.IndexOf(Tab)),
            TreeWidth = settings.TreeWidth
        };
        if (Placement is { } bounds)
        {
            saved.Left = bounds.X;
            saved.Top = bounds.Y;
            saved.Width = bounds.Width;
            saved.Height = bounds.Height;
        }

        return saved;
    }

    /// <summary>
    /// Takes a tab out of the window for another to have, with its history and what is picked
    /// in it. Not kept to bring back: it has not closed. The window closes if that was its last.
    /// False for one that stays: Find Results, which is of the window it was searched from.
    /// </summary>
    public bool Release(BrowserTab tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0 ||
            tab.Found != null)
        {
            return false;
        }

        // What was being searched for beneath its folder is searched for again where it goes.
        tab.Search?.Cancel();
        Left?.Invoke(tab);
        Tabs.RemoveAt(index);
        pressedTab = null;
        draggingTab = false;
        tabOff = null;
        if (Tabs.Count == 0)
        {
            Active = 0;
            Closed = true;
            return true;
        }

        if (Active > index ||
            Active == Tabs.Count)
        {
            Active--;
        }

        Show(Active);
        return true;
    }

    /// <summary>
    /// Takes a tab another window gave up, at <paramref name="index"/> among this one's, and
    /// shows it.
    /// </summary>
    public void Adopt(BrowserTab tab, int index)
    {
        index = Math.Clamp(index, 0, Tabs.Count);
        Tabs.Insert(index, tab);
        TabComing = null;
        Went?.Invoke(tab);
        Show(index);

        // Read again here: a read under way as it left answers to the window it left.
        Load(tab);
        if (tab.Filter.Length > 0)
        {
            SetFilter(tab, tab.Filter);
        }
    }

    /// <summary>
    /// Lets go of every tab, as the window closes with others still open: each is kept to
    /// bring back, in whichever of those it is asked for.
    /// </summary>
    public void ForgetTabs()
    {
        foreach (var tab in Tabs)
        {
            Forget(tab);
        }
    }

    /// <summary>
    /// Where among the tabs one let go at a point of the content would go: between the two it
    /// was let go on, and after them all anywhere else.
    /// </summary>
    public int TabIndexAt(PointF at)
    {
        if (at.Y < 0 ||
            at.Y > tabsHeight ||
            at.X < 0)
        {
            return Tabs.Count;
        }

        return Math.Clamp((int) Math.Round(at.X / TabWidth), 0, Tabs.Count);
    }

    /// <summary>
    /// Where a window the size of this one goes for its one tab to be under a point of the
    /// screen, as if the tab had been carried there. Null while where this one is isn't known.
    /// </summary>
    public Rectangle? PlacedUnder(Point screen)
    {
        if (Placement is not { } place)
        {
            return null;
        }

        // What a window has above its content: the title bar.
        var above = Math.Max(0, place.Height - (int) Size.Height);
        var tab = Math.Min(220, Size.Width - button - 16);
        return new(
            screen.X - (int) (tab / 2),
            screen.Y - above - (int) (tabsHeight / 2),
            place.Width,
            place.Height);
    }

    // A tab can leave the window where there are others for it to go to, or one can be opened
    // for it. Find Results stays with the window it was searched from.
    bool CanLeave(BrowserTab tab) =>
        Windows != null &&
        tab.Found == null;

    bool OffRow(float x, float y) =>
        y < -offRow ||
        y > tabsHeight + offRow ||
        x < -offRow ||
        x > Size.Width + offRow;

    // The button let go. A tab dragged off the row goes to the window it is over, or to one of
    // its own. Let go over the sidebar, its folder is pinned there, and the tab stays where it
    // was.
    void DropTab()
    {
        var at = tabOff;
        var pins = tabPins;
        tabOff = null;
        tabPins = false;
        if (at is not { } point)
        {
            return;
        }

        if (pressedTab is { } tab &&
            draggingTab &&
            Tabs.Contains(tab))
        {
            if (pins)
            {
                if (!IsPinned(tab.Folder))
                {
                    TogglePin(tab.Folder);
                }

                Dirty = true;
                return;
            }

            Windows?.Dropped(this, tab, point);
            return;
        }

        Windows?.TabOver(this, null);
    }

    // The tab being dragged off the row, under the pointer for as far as the window goes: past
    // its edge there is nothing of this window's to draw it on.
    void DrawTabOff(Canvas canvas)
    {
        if (tabOff is not { } at ||
            pressedTab is not { } tab)
        {
            return;
        }

        var palette = Palette;

        // Over the sidebar, which is edged to say that letting go pins the folder there.
        if (tabPins)
        {
            canvas.Stroke(RectangleF.Inflate(SidebarBounds, -3, -3), palette.Accent, 6);
        }

        var width = Math.Min(TabWidth, 180);
        var bounds = new RectangleF(at.X - width / 2, at.Y - (tabsHeight - 8) / 2, width, tabsHeight - 8);
        canvas.Fill(bounds, palette.Background, 6);
        canvas.Stroke(bounds, palette.Accent, 6);
        canvas.Text(new(bounds.X + 12, bounds.Y, width - 24, bounds.Height), tab.Title, palette.Text);
    }
}
