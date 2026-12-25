// The tabs' own commands: the ones closed and brought back, a tab's menu, and dragging one along
// the row.

sealed partial class Browser
{
    // The tabs closed since Lode started, to bring back, in whichever window each was closed,
    // a window's own among them once it has closed: kept while Lode runs, not from one start
    // to the next.
    ClosedTabs ClosedTabs => settings.ClosedTabs;

    // The tab pressed on, which a drag along the row moves, where the press was, and whether
    // the pointer has gone far enough from there to be dragging it rather than clicking it.
    BrowserTab? pressedTab;
    PointF pressedAt;
    bool draggingTab;

    // Menu ids past a tab menu's own, for the tabs of Recently Closed.
    const int closedBase = 100;

    // As wide as fits them all beside the button for another, and no wider than reads well.
    float TabWidth =>
        Math.Min(220, (Size.Width - button - 16) / Tabs.Count);

    void Pressed(BrowserTab tab, InputEvent input)
    {
        pressedTab = tab;
        pressedAt = new(input.X, input.Y);
        draggingTab = false;
        tabOff = null;
    }

    // The tab pressed on goes where the pointer is, once it has been dragged a little: a click
    // with a hand that isn't still moves nothing. Along the row it is moved among the tabs.
    // Off the row it is on its way to another window, or to one of its own, when let go.
    void DragTab(InputEvent input)
    {
        if (pressedTab is not { } tab)
        {
            return;
        }

        var from = Tabs.IndexOf(tab);
        if (from < 0)
        {
            pressedTab = null;
            tabOff = null;
            return;
        }

        if (!draggingTab &&
            Math.Abs(input.X - pressedAt.X) < 5 &&
            Math.Abs(input.Y - pressedAt.Y) < 5)
        {
            return;
        }

        draggingTab = true;
        if (CanLeave(tab) &&
            OffRow(input.X, input.Y))
        {
            tabOff = new(input.X, input.Y);
            Windows?.TabOver(this, tabOff);
            return;
        }

        if (tabOff != null)
        {
            tabOff = null;
            Windows?.TabOver(this, null);
        }

        var to = Math.Clamp((int) (input.X / TabWidth), 0, Tabs.Count - 1);
        if (to != from)
        {
            MoveTab(from, to);
        }
    }

    // The tab in front stays in front, wherever it or another is moved to.
    void MoveTab(int from, int to)
    {
        if (from == to ||
            to < 0 ||
            to >= Tabs.Count)
        {
            return;
        }

        var front = Tab;
        var tab = Tabs[from];
        Tabs.RemoveAt(from);
        Tabs.Insert(to, tab);
        Active = Tabs.IndexOf(front);
        Dirty = true;
    }

    void ReopenClosedTab()
    {
        if (ClosedTabs.TakeLast() is { } closed)
        {
            Reopen(closed);
        }
    }

    void Reopen(ClosedTab closed)
    {
        ClosedTabs.Take(closed);
        if (!Directory.Exists(closed.Folder))
        {
            head.Ask($"“{BrowserTab.NameOf(closed.Folder)}” is no longer there", closed.Folder, ["OK"], true);
            return;
        }

        Show(AddTab(closed.Folder));
    }

    // Another tab on the same folder, beside the one it is of.
    void DuplicateTab(BrowserTab tab)
    {
        var at = Tabs.IndexOf(tab);
        if (at < 0)
        {
            return;
        }

        var added = AddTab(tab.Folder);
        MoveTab(added, at + 1);
        Show(at + 1);
    }

    void CloseOthers(BrowserTab keep)
    {
        foreach (var tab in Tabs.Where(_ => _ != keep).ToList())
        {
            Forget(tab);
        }

        Tabs.RemoveAll(_ => _ != keep);
        Active = 0;
        Show(0);
    }

    void CloseToTheRight(BrowserTab tab)
    {
        var at = Tabs.IndexOf(tab);
        if (at < 0)
        {
            return;
        }

        foreach (var closed in Tabs.Skip(at + 1).ToList())
        {
            Forget(closed);
        }

        Tabs.RemoveRange(at + 1, Tabs.Count - at - 1);
        if (Active > at)
        {
            Show(at);
        }

        Dirty = true;
    }

    // A tab on its way out: no longer watched, nothing searched for it, and kept to bring back,
    // unless it is Find Results, which the next search makes again.
    void Forget(BrowserTab tab)
    {
        tab.Search?.Cancel();
        if (tab.Found is { } found)
        {
            found.Cancel.Cancel();
            return;
        }

        Left?.Invoke(tab);
        ClosedTabs.Add(tab.Folder);
    }

    bool IsPinned(string folder) =>
        settings.PinnedFolders.Any(_ => Locations.Same(_, folder));

    // Pinned, a folder is in the sidebar's Pinned, under the favourites, until it is unpinned.
    void TogglePin(string folder)
    {
        if (settings.PinnedFolders.RemoveAll(_ => Locations.Same(_, folder)) == 0)
        {
            settings.PinnedFolders.Add(folder);
        }

        settings.Save();
        Dirty = true;
    }

    static string PinTitle(bool pinned)
    {
        if (pinned)
        {
            return "Unpin from Sidebar";
        }

        return "Pin to Sidebar";
    }

    void TabMenu(Hit hit, InputEvent input)
    {
        if (hit.Tab is not { } tab)
        {
            return;
        }

        var at = Tabs.IndexOf(tab);
        if (at < 0)
        {
            return;
        }

        var closed = ClosedTabs.NewestFirst();
        var items = new List<MenuEntry>();
        if (tab.Found == null)
        {
            items.Add(new(1, "Duplicate Tab"));
            items.Add(new(2, PinTitle(IsPinned(tab.Folder))));
            // A window's only tab would only swap one window for another.
            items.Add(new(7, "Move to New Window", Disabled: Windows == null || Tabs.Count == 1));
            items.Add(MenuEntry.Line());
        }

        items.Add(new(3, "Close Tab"));
        items.Add(new(4, "Close Other Tabs", Disabled: Tabs.Count == 1));
        items.Add(new(5, "Close Tabs to the Right", Disabled: at == Tabs.Count - 1));
        items.Add(MenuEntry.Line());
        items.Add(new(6, "Reopen Closed Tab", Disabled: closed.Count == 0));
        if (closed.Count > 0)
        {
            var parent = items.Count;
            items.Add(new(0, "Recently Closed"));
            for (var index = 0; index < closed.Count; index++)
            {
                items.Add(new(closedBase + index, BrowserTab.NameOf(closed[index].Folder), parent));
            }
        }

        var chosen = head.Menu(items, input.X, input.Y);

        // The tab may have gone while the menu was up: nothing then, as the one now where it
        // was is another.
        if (Tabs.IndexOf(tab) < 0)
        {
            return;
        }

        switch (chosen)
        {
            case 1:
                DuplicateTab(tab);
                break;
            case 2:
                TogglePin(tab.Folder);
                break;
            case 3:
                CloseTab(Tabs.IndexOf(tab));
                break;
            case 4:
                CloseOthers(tab);
                break;
            case 5:
                CloseToTheRight(tab);
                break;
            case 6:
                ReopenClosedTab();
                break;
            case 7:
                Windows?.MoveToNew(this, tab);
                break;
            case >= closedBase when chosen - closedBase < closed.Count:
                Reopen(closed[chosen - closedBase]);
                break;
        }
    }
}
