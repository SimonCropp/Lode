/// <summary>
/// Shows the file picked in a window's Changes or History pane where Options says changes
/// show: in the Diff tab, beside the folders' tabs, the panes staying beside it; over the folder
/// list of the tab showing, till the file is no longer picked; or in the diff window, with the
/// files down its left. Shown in the text editor or git's diff tool, the panes open those
/// themselves, as before Lode drew diffs.
/// </summary>
sealed class DiffHost : IDisposable
{
    Form owner;
    Settings settings;
    ClosableTabControl tabs;
    Func<FolderView?> activeView;
    Action focusList;

    TabPage? page;
    DiffView? tabView;
    DiffView? overlay;
    DiffWindow? window;

    // The uncommitted files the Diff tab shows the diff of, or says are picked. Null for a
    // commit's files, and a preview of a replace, neither of which is ever discarded.
    (string Repo, HashSet<string> Paths)? uncommitted;

    // The tab showing when the Diff tab last came to show, to go back to once it is done with.
    TabPage? openedFrom;

    /// <param name="owner">The window whose panes ask, which the diff window opens over.</param>
    public DiffHost(Form owner, Settings settings, ClosableTabControl tabs, Func<FolderView?> activeView, Action focusList)
    {
        this.owner = owner;
        this.settings = settings;
        this.tabs = tabs;
        this.activeView = activeView;
        this.focusList = focusList;
    }

    /// <summary>
    /// The Diff tab, while there is one.
    /// </summary>
    public TabPage? Page => page;

    /// <summary>
    /// Whether the Diff tab is the tab showing.
    /// </summary>
    public bool TabShowing =>
        page != null &&
        tabs.SelectedTab == page;

    /// <summary>
    /// The repository of the diff in the Diff tab, for the panes to stay on while it shows.
    /// </summary>
    public string? TabRepo { get; private set; }

    /// <summary>
    /// <see cref="TabRepo"/> while the Diff tab is the tab showing, and null while it isn't.
    /// </summary>
    public string? ShowingRepo
    {
        get
        {
            if (TabShowing)
            {
                return TabRepo;
            }

            return null;
        }
    }

    /// <summary>
    /// What the address bar says while the Diff tab shows: the file and its repository, which
    /// the tab may cut short, or what a preview of a replace is of.
    /// </summary>
    public string? TabAddress { get; private set; }

    /// <summary>
    /// What the window's title says while the Diff tab shows a diff of a repository: the file
    /// and the repository, so the taskbar says which with the folders' tabs closed.
    /// </summary>
    public string? TabTitle { get; private set; }

    /// <summary>
    /// The Diff tab shows a file, and says which, for the address bar and the window's title to
    /// say too: the tab is already showing when another file is picked, so its showing isn't news.
    /// </summary>
    public event Action? TabRetitled;

    /// <summary>
    /// None of the uncommitted files the Diff tab is of, in the repository given, is any more,
    /// for the window to close the tab.
    /// </summary>
    public event Action<string>? TabDone;

    internal DiffView? TabView => tabView;

    internal DiffView? Overlay => overlay;

    internal DiffWindow? Window => window;

    /// <summary>
    /// Whether the diff shows over the folder list.
    /// </summary>
    public bool Overlaid => overlay is { Parent: not null };

    /// <summary>
    /// The diff window is back from being minimized, where it followed nothing, for what changed
    /// in its repository meanwhile to be read.
    /// </summary>
    public event Action? WindowRestored;

    // Whether the diff window was minimized when it was last resized.
    bool windowMinimized;

    /// <summary>
    /// Whether a diff of a file uncommitted in <paramref name="repo"/> can be seen, for the
    /// Changes pane to be read for it. In the Diff tab, while that is the tab showing, or over
    /// the folder list, only while the window they are in can be, as
    /// <paramref name="ownerShowing"/> says. The diff window is a window of its own, which stays
    /// when that one is minimized or goes to the tray, so it is seen unless minimized itself.
    /// </summary>
    public bool ShowsUncommitted(string repo, bool ownerShowing)
    {
        if (window is { IsDisposed: false, Visible: true, WindowState: not FormWindowState.Minimized } &&
            IsUncommitted(window.View, repo))
        {
            return true;
        }

        if (!ownerShowing)
        {
            return false;
        }

        if (TabShowing &&
            uncommitted is { } shown &&
            Locations.Same(shown.Repo, repo))
        {
            return true;
        }

        return Overlaid &&
               IsUncommitted(overlay, repo);
    }

    static bool IsUncommitted(DiffView? view, string repo) =>
        view?.Source is { IsUncommitted: true } source &&
        Locations.Same(source.Repo, repo);

    public void Request(DiffRequest request)
    {
        switch (settings.DiffPlacement)
        {
            case DiffPlacement.Tab:
                InTab(request);
                return;
            case DiffPlacement.Folder:
                OverFolder(request);
                return;
            case DiffPlacement.Window:
                InWindow(request);
                return;
        }
    }

    void InTab(DiffRequest request)
    {
        if (request.Source is { } source)
        {
            // Before the tab is picked, which has the window say what it is straight away.
            var name = Path.GetFileName(source.File.Path);
            var repoName = DiffWindow.RepoName(source.Repo);
            TabRepo = source.Repo;
            TabTitle = $"{name} – {repoName}";
            TabAddress = $"Diff: {TabTitle}";
            uncommitted = UncommittedOf(request);
            var view = ShowTab();
            view.Show(source);
            page!.Text = $"{repoName}: {name}";
            page.ToolTipText = Path.Combine(source.Repo, source.File.Path.Replace('/', '\\'));
            TabRetitled?.Invoke();
            return;
        }

        if (request.Picked.Count > 1 &&
            tabView != null)
        {
            uncommitted = UncommittedOf(request);
            tabView.ShowMessage($"{request.Picked.Count:N0} files picked");
        }
    }

    static (string Repo, HashSet<string> Paths)? UncommittedOf(DiffRequest request)
    {
        if (request is { Commit: null, Repo: { } repo })
        {
            return (repo, request.Picked.Select(_ => _.Path).ToHashSet(StringComparer.Ordinal));
        }

        return null;
    }

    /// <summary>
    /// Shows what Replace would make of a file, from Find Results: in the Diff tab, beside it,
    /// wherever Options says changes show, as Find Results is a tab itself, with no folder list
    /// to show over. Of no repository, it keeps the panes on none.
    /// </summary>
    public void Preview(DiffSource source)
    {
        TabRepo = null;
        TabTitle = null;
        TabAddress = $"Preview: {source.File.Path}";
        uncommitted = null;
        var view = ShowTab();
        view.Show(source);
        page!.Text = TabAddress;
        page.ToolTipText = Path.Combine(source.Repo, source.File.Path);
    }

    DiffView ShowTab()
    {
        if (tabView == null ||
            page == null)
        {
            tabView = new(settings)
            {
                Dock = DockStyle.Fill
            };
            page = new()
            {
                Padding = Padding.Empty,
                Text = "Diff"
            };
            page.Controls.Add(tabView);
        }

        // Beside the tab that asked, rather than after every tab, so a diff stays by the folder
        // it is of, moving there when another tab asks.
        var opener = tabs.SelectedTab;
        if (opener != page)
        {
            var index = opener == null ? tabs.TabCount : tabs.TabPages.IndexOf(opener) + 1;
            if (!tabs.TabPages.Contains(page))
            {
                if (index < tabs.TabCount)
                {
                    tabs.TabPages.Insert(index, page);
                }
                else
                {
                    tabs.TabPages.Add(page);
                }
            }
            else
            {
                if (tabs.TabPages.IndexOf(page) < index)
                {
                    index--;
                }

                tabs.MoveTab(page, index);
            }

            openedFrom = opener;
            tabs.SelectedTab = page;
        }

        return tabView;
    }

    void OverFolder(DiffRequest request)
    {
        if (request.Source is not { } source)
        {
            if (request.Picked.Count == 0)
            {
                CloseOverlay(focus: false);
            }
            else if (Overlaid)
            {
                overlay!.ShowMessage($"{request.Picked.Count:N0} files picked");
            }

            return;
        }

        if (activeView() is not { Parent: TabPage showing } folder)
        {
            return;
        }

        if (overlay == null)
        {
            overlay = new(settings)
            {
                Dock = DockStyle.Fill,
                ShowsClose = true
            };
            overlay.CloseRequested += () => CloseOverlay(focus: true);
        }

        if (overlay.Parent != showing)
        {
            CloseOverlay(focus: false);
            showing.Controls.Add(overlay);
        }

        // In the folder list's place, which is hidden rather than covered, so the focus can't
        // go into it unseen.
        hidden = folder;
        folder.Visible = false;
        overlay.BringToFront();
        overlay.Show(source);
    }

    // The folder list the diff is in place of.
    FolderView? hidden;

    /// <summary>
    /// Puts the diff over the folder list away, the focus going back to the list when
    /// <paramref name="focus"/>.
    /// </summary>
    public void CloseOverlay(bool focus)
    {
        if (overlay?.Parent is not { } parent)
        {
            return;
        }

        var hadFocus = overlay.ContainsFocus;
        parent.Controls.Remove(overlay);
        overlay.LetGo();
        hidden?.Visible = true;
        hidden = null;

        if (focus ||
            hadFocus)
        {
            focusList();
        }
    }

    void InWindow(DiffRequest request)
    {
        if (request.Source == null)
        {
            return;
        }

        if (!request.Open &&
            window is not { IsDisposed: false, Visible: true })
        {
            return;
        }

        if (window is not { IsDisposed: false })
        {
            window = new(settings);
            window.FormClosed += (_, _) => window = null;
            window.Resize += (_, _) => OnWindowResized();
            windowMinimized = false;
            window.Icon = owner.Icon;
            window.Location = new(
                owner.Left + Math.Max(0, (owner.Width - window.Width) / 2),
                owner.Top + Math.Max(0, (owner.Height - window.Height) / 2));
        }

        // Shown before it is filled: its list given rows before it has a window of its own asks
        // Windows for the first row's bounds while it is being made, before it has any.
        if (!window.Visible)
        {
            window.Show();
        }

        window.Show(request);

        if (request.Open)
        {
            if (window.WindowState == FormWindowState.Minimized)
            {
                window.WindowState = FormWindowState.Normal;
            }

            window.Activate();
        }
    }

    void OnWindowResized()
    {
        var minimized = window?.WindowState == FormWindowState.Minimized;
        if (minimized == windowMinimized)
        {
            return;
        }

        windowMinimized = minimized;
        if (!minimized)
        {
            WindowRestored?.Invoke();
        }
    }

    /// <summary>
    /// The files uncommitted in <paramref name="repo"/>, read again: the diff window's own
    /// list of them follows.
    /// </summary>
    public void FilesListed(string repo, IReadOnlyList<Change> files) =>
        window?.Listed(repo, files);

    /// <summary>
    /// What is uncommitted in <paramref name="repo"/> was read again: a diff of one of its files,
    /// wherever it shows, is read again too, and the Diff tab closes once nothing it shows is
    /// among <paramref name="files"/>, every file uncommitted there.
    /// </summary>
    public void ChangesRead(string repo, IReadOnlyList<Change> files)
    {
        CloseTabOfNone(repo, files);
        foreach (var view in (DiffView?[]) [tabView, overlay])
        {
            if (view?.Source is { IsUncommitted: true } source &&
                Locations.Same(source.Repo, repo))
            {
                view.Reload();
            }
        }

        window?.ChangesRead(repo);
    }

    // The files the Diff tab is of discarded, or committed or stashed, it has nothing left to
    // show, as the diff over the folder list goes once its file does. It said how many files were
    // picked, or that nothing in the file had changed, till it was closed by hand. Back to the tab
    // it was opened from, rather than the one after it, which may be of another repository, the
    // panes going there with it.
    void CloseTabOfNone(string repo, IReadOnlyList<Change> files)
    {
        if (tabView == null ||
            uncommitted is not { } shown ||
            !Locations.Same(shown.Repo, repo) ||
            files.SelectMany(_ => _.Paths()).Any(shown.Paths.Contains))
        {
            return;
        }

        var hadFocus = tabView.ContainsFocus;
        if (TabShowing &&
            openedFrom != null)
        {
            tabs.SelectedTab = openedFrom;
        }

        TabDone?.Invoke(shown.Repo);
        if (hadFocus)
        {
            focusList();
        }
    }

    /// <summary>
    /// Another tab was picked: the diff over the last tab's folder list goes.
    /// </summary>
    public void TabChanged()
    {
        if (overlay?.Parent is { } parent &&
            parent != tabs.SelectedTab)
        {
            CloseOverlay(focus: false);
        }
    }

    /// <summary>
    /// A tab's folder changed: the diff over its list goes.
    /// </summary>
    public void FolderChanged(FolderView view)
    {
        if (overlay?.Parent is { } parent &&
            parent == view.Parent)
        {
            CloseOverlay(focus: false);
        }
    }

    /// <summary>
    /// A tab is closing, or going to another window: the diff over its list goes, and the Diff
    /// tab is forgotten when it is that.
    /// </summary>
    public void Leaving(TabPage leaving)
    {
        if (overlay?.Parent == leaving)
        {
            CloseOverlay(focus: false);
        }

        if (leaving == openedFrom)
        {
            openedFrom = null;
        }

        if (leaving == page)
        {
            page = null;
            tabView = null;
            uncommitted = null;
            openedFrom = null;
            TabRepo = null;
            TabTitle = null;
            TabAddress = null;
        }
    }

    public void Dispose()
    {
        overlay?.Dispose();
        window?.Close();
        window?.Dispose();
    }
}
