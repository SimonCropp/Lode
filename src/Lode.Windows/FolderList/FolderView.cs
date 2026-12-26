/// <summary>
/// One tab's worth of file browsing: the file list, its navigation history, and the file
/// operations that act on the selection.
/// </summary>
sealed class FolderView : UserControl
{
    internal const int nameColumn = 0;
    internal const int gitColumn = 1;
    internal const int tagColumn = 2;
    internal const int versionColumn = 3;
    internal const int folderColumn = 4;
    const int dateColumn = 5;
    const int ageColumn = 6;
    const int typeColumn = 7;
    const int sizeColumn = 8;

    // The list's columns, in order, by the index sorting and the cells use. Name is always
    // shown; the others can be hidden from the header's right-click menu, in every view at once.
    // On This PC, Date modified and Size show each drive's free space and total size. Folder,
    // where each item is, only a search has, whose items come from all through the folder. Git
    // only a folder in the code folder has, in a repository or listing some: beside the name, as
    // it says what has become of the file, or the repository, it names. Tag, each repository's
    // most recent tag, and Version, the nearest tag back that names a version, only a folder
    // listing repositories has, as a file has no tag of its own.
    // Age, how long ago Date modified was, is hidden until shown, and This PC, whose drives have
    // no date, hasn't it.
    sealed record ColumnDefinition(string Key, string Title, string ThisPCTitle, int Width, HorizontalAlignment Alignment);

    static ColumnDefinition[] columnDefinitions =
    [
        new("Name", "Name", "Name", 380, HorizontalAlignment.Left),
        new("Git", "Git", "Git", 220, HorizontalAlignment.Left),
        new("Tag", "Tag", "Tag", 120, HorizontalAlignment.Left),
        new("Version", "Version", "Version", 100, HorizontalAlignment.Left),
        new("Folder", "Folder", "Folder", 220, HorizontalAlignment.Left),
        new("Date", "Date modified", "Free space", 150, HorizontalAlignment.Left),
        new("Age", "Age", "Age", 100, HorizontalAlignment.Left),
        new("Type", "Type", "Type", 180, HorizontalAlignment.Left),
        new("Size", "Size", "Total size", 110, HorizontalAlignment.Right)
    ];

    // The columns the list has now, in the order shown. How wide the user sized each is in the
    // settings, shared by every view, so one shown again is as wide as it was.
    List<int> shownColumns = [];

    /// <summary>
    /// A column was hidden or shown. Every view shares the setting, so each should refresh.
    /// </summary>
    public event Action? ColumnsChanged;

    /// <summary>
    /// The user sized a column in this view. Every view shares the widths, so each of the others
    /// should take them up (<see cref="RefreshColumnWidths"/>).
    /// </summary>
    public event Action<FolderView>? ColumnWidthsChanged;

    Settings settings;
    Places places;
    ShellListView list = new();

    // Watcher events arrive on thread-pool threads and can come in bursts. This turns them into
    // at most one reload per interval, on the UI thread.
    ChangeSignal changes;
    List<string> history = [];
    int historyIndex = -1;

    IFolderWatch? watcher;

    // Watches the folder's parent for the folder itself: deleted, sent to the Recycle Bin,
    // renamed or moved. The folder's own watch only sees what is in it, and goes on watching one
    // moved, as one sent to the Recycle Bin is, where it now is.
    FolderWatcher? parentWatcher;
    ChangeSignal parentChanges;

    // Watches all through a repository's root that has files promoted to it, for changes to
    // those, which the folder's own watch, of only what is in it, misses. See WatchPromoted.
    FolderWatcher? promotedWatcher;
    string? promotedRoot;

    // The patterns the watch goes by, read on its thread: the latest read's, so the watch needn't
    // start again when they change.
    volatile PromotedFiles? promotedPatterns;

    // What the watch on the parent saw renamed, from where to where, still to be followed.
    ConcurrentQueue<(string From, string To)> renames = new();

    // Reaches the UI thread from the thread of a move or rename Lode did, to follow it.
    SynchronizationContext context = new WindowsFormsSynchronizationContext();
    bool loading;
    int loadVersion;

    // False while nobody can see the view. It then reads nothing: the folder is stale, and read
    // when the view shows again.
    bool showing = true;
    bool stale;

    List<FileEntry> entries = [];
    List<FileEntry> displayed = [];
    int sortColumn;
    bool sortAscending = true;

    // How the entries are ordered now, so they are only sorted again when that changes.
    (int Column, bool Ascending) entriesSort;
    string filter = "";
    string? error;

    // How long the filter is left as it is before the subfolders are searched for it, so that
    // typing a name searches once, for all of it, rather than once for each letter.
    internal static TimeSpan SearchDelay { get; set; } = TimeSpan.FromMilliseconds(300);

    // How often what the search has found so far is added to the list.
    static TimeSpan searchBatch = TimeSpan.FromMilliseconds(250);

    // What the search of the subfolders has found: everything beneath them whose name the filter
    // matches, ordered as the entries are. The folder's own matches are taken from its entries,
    // which are kept up to date as it changes; these are as they were when found. Never changed
    // where it is, only replaced, as a merge off the UI thread may be reading it.
    List<FileEntry> found = [];
    (int Column, bool Ascending) foundSort;
    CancelSource? search;
    bool searching;

    // What the search has sent and is yet to be merged into what it found, and the merge under
    // way, off the UI thread: one at a time, each of what the last made. The generation lets a
    // merge for a search let go of know it is no longer wanted.
    List<FoundBatch> unmerged = [];
    Task? merging;
    int mergeGeneration;

    // The search stopped at MostFound, rather than for having looked everywhere.
    bool foundCapped;

    /// <summary>
    /// The most a search of the subfolders finds before it stops: each item is a few hundred
    /// bytes, and a search for a letter on a drive would find millions. Replaced in tests.
    /// </summary>
    internal int MostFound = 100_000;

    // What the filter last made of the entries and what was found, and of what, so the list can
    // be given its rows again, the git states having arrived say, without merging them again.
    (List<FileEntry> Entries, List<FileEntry> Found, string Filter, int Column, bool Ascending, GitCells Cells, int Edits, List<FileEntry> Visible)? filtered;

    // Counts the changes made to the entries where they are, a rename say, which the lists'
    // being the same doesn't show.
    int entryEdits;

    // The search is to start again once the view shows: it was let go, or asked for again, while
    // nobody could see the view.
    bool searchStale;

    // Found while a name was being edited, which showing it would have ended.
    bool foundPending;

    /// <summary>
    /// Reads a repository's state, for the status bar and the Git column: in process, from the
    /// files git keeps, or by git where that can't (GitStateBenchmarks).
    /// </summary>
    internal static GitState.Reader ReadGit = InProcessState.FromFaster;

    // The folders listed that are repositories, found as the folder is read, and the repository
    // the folder is in, for the status bar. Only in the code folder, where the git actions are
    // too: a repository above it, a home folder kept in git say, would have everything in the
    // code folder changed.
    HashSet<string> repos = new(StringComparer.OrdinalIgnoreCase);
    string? containingRepo;

    // What each of those repositories was last read to be, by its path, and what the Git column
    // says of each item from that.
    Dictionary<string, GitState> gitStates = new(StringComparer.OrdinalIgnoreCase);

    // The sites the repositories' origins are on, read with their states.
    Dictionary<string, RemoteSite> gitSites = new(StringComparer.OrdinalIgnoreCase);

    // The folders the Actions panel was cloning into as the Git column was last made.
    HashSet<string> cloning = new(StringComparer.OrdinalIgnoreCase);

    GitCells gitCells = GitCells.None;

    // The reading of the states under way, one at a time: asked for again meanwhile, it reads
    // again once it is done. The version stops what is read for a folder left landing in the
    // folder gone to.
    CancelSource? gitCancel;
    bool gitPending;
    int gitVersion;
    bool gitStatesArriving;

    // When the states were last read, as a Stopwatch timestamp. Zero before they ever were.
    long gitReadAt;

    // How long after the states were read the window coming back to the front reads them again.
    // Going between windows a moment apart reads them once: a code folder is dozens of reads.
    static TimeSpan gitFresh = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The reading of the repositories' states under way. Completes once they are all shown.
    /// </summary>
    internal Task GitReading { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// The repository the folder is in, up to the code folder, as of the folder last read: the
    /// Changes and History panes are about it. Unlike the repository the Git column reads, kept
    /// while the next folder is read, so going between folders of one repository leaves it be.
    /// </summary>
    internal string? Repo { get; private set; }

    /// <summary>
    /// The repository the status bar is about, whose branch it shows and switches, and whose
    /// changes, commits ahead and behind it acts on: one selected on its own, in a folder that
    /// lists repositories, the code folder say, otherwise the one the folder is in. Only one whose
    /// state has been read: nothing outside the code folder, or outside a repository.
    /// </summary>
    internal string? GitRepo
    {
        get
        {
            // The selection read as the list holds it, by index into what is displayed, not made
            // into a list: this is asked of at every change of selection, a thousand rows say.
            if (list.SelectedIndices is [var index] &&
                index < displayed.Count &&
                gitStates.ContainsKey(displayed[index].FullPath))
            {
                return displayed[index].FullPath;
            }

            if (containingRepo != null &&
                gitStates.ContainsKey(containingRepo))
            {
                return containingRepo;
            }

            return null;
        }
    }

    /// <summary>
    /// What <see cref="GitRepo"/> was last read to be: its branch, what is uncommitted, and the
    /// commits ahead and behind.
    /// </summary>
    internal GitState? GitRepoState
    {
        get
        {
            if (GitRepo is { } repo)
            {
                return gitStates[repo];
            }

            return null;
        }
    }

    /// <summary>
    /// The state of <see cref="GitRepo"/>, as the status bar says it. Nothing where there is none.
    /// </summary>
    public string GitText
    {
        get
        {
            if (GitRepoState is { } state)
            {
                return state.Describe();
            }

            return "";
        }
    }

    /// <summary>
    /// The site the origin of <see cref="GitRepo"/> is on, GitHub say, for the status bar to link
    /// to. Null where it shows no state, or for an origin on no site Lode knows.
    /// </summary>
    public RemoteSite? GitSite
    {
        get
        {
            if (GitRepo is { } repo)
            {
                return gitSites.GetValueOrDefault(repo);
            }

            return null;
        }
    }

    /// <summary>
    /// The search of the subfolders under way. Completes once the list shows all it found.
    /// </summary>
    public Task Searching { get; private set; } = Task.CompletedTask;

    // Whether the filter searches the subfolders too, as it does everywhere but This PC, a
    // machine on the network and a zip.
    bool IsSearch => filter.Length > 0 &&
                     !IsReadOnly;

    // What to select once the list shows the folder, the first focused.
    IReadOnlyList<string>? pendingSelection;
    GutterMarquee marquee;

    /// <summary>
    /// Pins a folder to Quick access, or unpins it. Replaced in tests, which must not change the
    /// real list.
    /// </summary>
    internal Action<string, bool> SetPinned;

    /// <summary>
    /// The apps Windows recommends for an extension, for Open with. Replaced in tests, which
    /// must not depend on what is installed.
    /// </summary>
    internal Func<string, IReadOnlyList<OpenWith.App>> FindApps = OpenWith.Find;

    /// <summary>
    /// The selection rectangle dragged from the margin left of the list. For tests.
    /// </summary>
    internal GutterMarquee Marquee => marquee;

    // The list's horizontal scrollbar, run across the margin too.
    GutterScrollBar scrollBar;

    /// <summary>
    /// The horizontal scrollbar. For tests.
    /// </summary>
    internal GutterScrollBar ScrollBar => scrollBar;

    // The list's vertical scrollbar, its arrows always showing.
    ListScrollBar rowScrollBar;

    /// <summary>
    /// The vertical scrollbar. For tests.
    /// </summary>
    internal ListScrollBar RowScrollBar => rowScrollBar;

    /// <summary>
    /// Where a row is, in the list's coordinates. For tests.
    /// </summary>
    internal Rectangle RowBounds(int index) =>
        list.GetItemRect(index);

    // The rows the list has asked for lately, by where they are in what is displayed. The list
    // holds none of its own: it asks for a row whenever it draws it, measures it or reports on
    // it, a cell at a time, so the ones it asks for are kept. It only wants a screenful or so at
    // once, so however big the folder, few are ever made.
    Dictionary<int, ListViewItem> rows = [];
    const int maximumRows = 512;

    // The padded icons' generation the rows kept were made in: once icons have been let go of,
    // a row kept may have the index of one given to another icon since.
    int rowsIconGeneration;

    // Stands in for a row that is asked for but not needed: one that has gone, or one of those
    // being selected again, which the list asks for only to say that it changed. A cell for every
    // column there could be, so whichever it is asked for is there.
    ListViewItem blankRow = new(["", "", "", "", "", ""]);
    bool restoring;

    // The rows are to be made again even if the folder turns out not to have changed.
    bool rowsStale;

    /// <summary>
    /// How many rows are made at the moment. For tests.
    /// </summary>
    internal int RowsMade => rows.Count;

    /// <summary>
    /// What the list says while it has no rows, with the link to search inside the files, in
    /// brackets, when that is shown. For tests.
    /// </summary>
    internal string? EmptyText
    {
        get
        {
            if (nothingFoundShown)
            {
                return $"{nothingMatches} [Search inside the files]";
            }

            return list.EmptyText;
        }
    }

    /// <summary>
    /// The list the rows are in. For tests.
    /// </summary>
    internal ShellListView List => list;

    string? pendingRename;
    bool editing;

    // The item whose name is being edited. The list says only which row the edit was on, and
    // the rows can be shown again under it, a read of the folder landing say: the row is then
    // another item's, which is not the one to rename.
    FileEntry? edited;
    bool statusPending;

    public event Action? PathChanged;
    public event Action? StatusChanged;
    public event Action<string>? NewTabRequested;

    /// <summary>
    /// The command palette was picked in a right-click menu, for the window to show.
    /// </summary>
    public event Action? PaletteRequested;

    /// <summary>
    /// Commit… was picked for files, now ticked, for the window to show the Changes pane.
    /// </summary>
    public event Action? ChangesRequested;

    public string CurrentPath { get; private set; } = Locations.ThisPC;
    public string FreeSpaceText { get; private set; } = "";
    public bool CanGoBack => historyIndex > 0;
    public bool CanGoForward => historyIndex < history.Count - 1;
    public bool CanGoUp => Locations.Parent(CurrentPath) != null;

    /// <summary>
    /// The most recent listing of the folder. Completes once the list shows it.
    /// </summary>
    public Task Loading { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// What the list is showing, in display order: sorted, and narrowed by the filter.
    /// </summary>
    public IReadOnlyList<FileEntry> Entries => displayed;

    bool IsThisPC => Locations.IsThisPC(CurrentPath);

    /// <summary>
    /// This PC, listing drives, or a machine on the network, listing its shares: places to go,
    /// not a folder that holds anything, so nothing can be made, pasted or dropped there.
    /// </summary>
    public bool ListsPlaces => IsThisPC || Locations.IsServer(CurrentPath);

    // Where in a zip the view is, worked out once for each place it goes. See Zip.Split.
    (string Path, Zip.Location? Location) archive = ("", null);

    /// <summary>
    /// The zip the view is in, and where in it, or null when it shows anywhere else.
    /// </summary>
    internal Zip.Location? Archive
    {
        get
        {
            if (!string.Equals(archive.Path, CurrentPath, StringComparison.Ordinal))
            {
                archive = (CurrentPath, Zip.Split(CurrentPath));
            }

            return archive.Location;
        }
    }

    /// <summary>
    /// Inside a zip, which Lode shows but doesn't change.
    /// </summary>
    public bool InArchive => Archive != null;

    /// <summary>
    /// Somewhere nothing can be made, pasted or dropped: where <see cref="ListsPlaces"/>, or
    /// inside a zip.
    /// </summary>
    public bool IsReadOnly => ListsPlaces || InArchive;

    IntPtr Owner => FindForm()?.Handle ?? Handle;

    public FolderView(Settings settings, Places places)
    {
        this.settings = settings;
        this.places = places;
        SetPinned = (path, pin) => ShellContextMenu.SetPinned(Owner, path, pin);

        // Explorer's margin left of the list, which a selection rectangle can be dragged from.
        Padding = new(LogicalToDeviceUnits(12), 0, 0, 0);
        BackColor = ExplorerStyle.Window;
        marquee = new(this, list);
        list.Dock = DockStyle.Fill;
        list.View = View.Details;
        list.FullRowSelect = true;
        list.LabelEdit = true;
        list.AllowDrop = true;
        list.HideSelection = false;
        list.BorderStyle = BorderStyle.None;

        // The list holds no rows. It is told how many there are, and asks for each as it needs
        // it, so a folder of any size costs it only the rows on screen.
        list.VirtualMode = true;
        list.RetrieveVirtualItem += (_, args) =>
        {
            args.Item = Row(args.ItemIndex);

            // Asked for as it is drawn: what shows is looked at once the list is done.
            if (largeIcons)
            {
                WantThumbnails();
            }
        };
        list.ZoomRequested += OnZoom;
        list.HandleCreated += (_, _) => ThumbnailsAtScale();
        list.DpiChangedAfterParent += (_, _) => ThumbnailsAtScale();
        list.IsCut = index =>
            index < displayed.Count &&
            CutItems.Contains(displayed[index].FullPath);
        list.NameMarkOf = NameMark;
        CutItems.Changed += OnCutChanged;
        // After Control's constructor, which puts Windows Forms' in place on a new thread.
        madeOn = SynchronizationContext.Current;
        GitCache.Stale += OnGitStale;
        list.SearchForVirtualItem += OnSearchForVirtualItem;
        list.ColumnFitRequested += SizeColumnToFit;
        list.ColumnResized += KeepWidth;
        ageTimer.Tick += (_, _) => AgeTick();
        UpdateColumns();

        list.ItemActivate += (_, _) => OpenEntries(SelectedEntries());
        list.MiddleClicked += OnMiddleClicked;
        list.ColumnClick += OnColumnClick;
        list.KeyDown += OnListKeyDown;
        list.SelectedIndexChanged += (_, _) => QueueStatusChanged();

        // A range selected at once, with Shift say, is reported this way instead.
        list.VirtualItemsSelectionRangeChanged += (_, _) => QueueStatusChanged();
        list.BeforeLabelEdit += OnBeforeLabelEdit;
        list.AfterLabelEdit += OnAfterLabelEdit;
        list.ContextMenuRequested += OnContextMenuRequested;
        list.HeaderContextMenuRequested += ShowHeaderMenu;
        list.ItemDrag += OnItemDrag;
        list.DragEnter += OnDragOver;
        list.DragOver += OnDragOver;
        list.DragDrop += OnDragDrop;
        list.DragLeave += OnDragLeave;
        Controls.Add(list);

        scrollBar = new(list);
        rowScrollBar = new(list, Orientation.Vertical);
        ScrollCovers.Over(list, rowScrollBar, scrollBar);

        // In the list, over where its rows would be.
        italic = new(Font, FontStyle.Italic);
        nothingFound = BuildNothingFound();
        list.Controls.Add(nothingFound);
        list.Resize += (_, _) => PlaceNothingFound();

        changes = new(400, OnChanged);
        parentChanges = new(100, OnParentChanged);
        ShellFileOperation.Moved += OnMoved;
    }

    /// <summary>
    /// Whether anybody can see the view. A tab in the background, or in a window that is hidden
    /// or minimized, is told it is not showing, and then reads nothing: a folder opened in it, or
    /// changed, is read when it shows again.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Showing
    {
        get => showing;
        set
        {
            if (showing == value)
            {
                return;
            }

            showing = value;
            if (!value || IsDisposed)
            {
                return;
            }

            if (stale)
            {
                // The rows are still the folder's, a read behind, unless it was never read.
                var preserveState = entries.Count > 0;
                if (IsRemote(CurrentPath))
                {
                    Loading = FindThenRead(preserveState);
                }
                else
                {
                    ReadFolder(preserveState);
                }
            }
            else
            {
                if (searchStale)
                {
                    SearchAgain();
                }

                // The folder is as it was, but its repositories may not be: git changes only .git.
                ReadGitStateUnlessFresh();
            }
        }
    }

    /// <summary>
    /// When the view last stopped or started <see cref="Showing"/>, or was made, for closing tabs
    /// nobody looks at. Kept by the window it is in, see <see cref="MainForm.CloseUnusedTabs"/>,
    /// and carried with the tab to another.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal DateTimeOffset LastShown { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Filter
    {
        get => filter;
        set
        {
            var trimmed = value.Trim();
            if (trimmed == filter)
            {
                return;
            }

            var wasSearch = IsSearch;
            filter = trimmed;

            // A search starts sorted by Folder, nearest first, then by name, for the user to sort
            // otherwise. That isn't kept for the folder, which goes back to its own sort as the
            // search ends and Folder goes.
            if (!wasSearch &&
                IsSearch)
            {
                (sortColumn, sortAscending) = (folderColumn, true);
            }

            // What the folder itself has that matches shows at once; what is beneath its
            // subfolders, once they are searched.
            StopSearch();
            Populate(true);
            SearchAgain();
        }
    }

    public string StatusText => StatusFor(SelectedEntries());

    /// <summary>
    /// <see cref="StatusText"/> for a selection the caller has already read from the list, so it
    /// is read once for everything that follows a change of selection.
    /// </summary>
    public string StatusFor(IReadOnlyList<FileEntry> selection)
    {
        if (looking != null)
        {
            return $"Looking for {looking}...";
        }

        if (dragExtracted >= 0)
        {
            return $"Extracting what is dragged, {dragExtracted}% done. Let go, or press Esc, to stop.";
        }

        if (error != null)
        {
            return error;
        }

        var text = displayed.Count == 1 ? "1 item" : $"{displayed.Count:N0} items";
        if (IsSearch)
        {
            if (searching)
            {
                text += " found so far, searching subfolders";
            }
            else if (foundCapped)
            {
                text += $" found, only the first {MostFound:N0} in subfolders";
            }
            else
            {
                text += " found";
            }
        }
        else if (filter.Length > 0)
        {
            text += $" (filtered from {entries.Count:N0})";
        }

        if (selection.Count == 0)
        {
            return text;
        }

        text += selection.Count == 1 ? "    1 item selected" : $"    {selection.Count:N0} items selected";

        // The size of the files selected. Not with a folder among them, whose size isn't known.
        long size = 0;
        foreach (var entry in selection)
        {
            if (entry.IsDirectory)
            {
                return text;
            }

            size += entry.Size;
        }

        return $"{text}  {Formatting.Size(size)}";
    }

    public void FocusList() =>
        list.Focus();

    /// <summary>
    /// Whether somewhere is on the network, where asking if it is there can take a long time.
    /// Replaced in tests, to send a folder on this machine the way one on the network goes.
    /// </summary>
    internal Func<string, bool> IsRemote = Locations.IsRemote;

    /// <summary>
    /// What is at somewhere on the network, asked off the UI thread. Replaced in tests, to hold
    /// the answer back as a slow share would.
    /// </summary>
    internal Func<string, Found> FindAt = Find;

    // Somewhere on the network being asked after, off the UI thread, and which asking that is:
    // one overtaken, by going somewhere else meanwhile, is not acted on.
    string? looking;
    int finding;

    // The view was started at what may be a file, taken on trust. Found to be one, its folder is
    // shown with it selected.
    bool revealIfFile;

    internal enum Found
    {
        Folder,
        File,
        Nothing
    }

    static Found Find(string path)
    {
        if (Locations.IsServer(path))
        {
            if (Shares.Answers(path))
            {
                return Found.Folder;
            }

            return Found.Nothing;
        }

        if (Directory.Exists(path))
        {
            return Found.Folder;
        }

        // The zip itself is a file, to be revealed as one. Inside it, what it holds.
        if (Zip.Split(path) is {Inner.Length: > 0} inArchive)
        {
            var kind = Zip.Find(inArchive);
            if (kind == Zip.Kind.Folder)
            {
                return Found.Folder;
            }

            if (kind == Zip.Kind.File)
            {
                return Found.File;
            }

            return Found.Nothing;
        }

        if (File.Exists(path))
        {
            return Found.File;
        }

        return Found.Nothing;
    }

    public void Navigate(string target) =>
        Go(target, null, revealFile: false);

    /// <summary>
    /// What is typed in the address bar, as Explorer takes it: a shell name, "shell:downloads"
    /// say, goes to that folder; a path goes there, one that isn't full taken from the folder
    /// open; and anything else that isn't a path to something here, `cmd`, `powershell`, `wt` or
    /// `code .`, is run, in the folder open.
    /// </summary>
    public void GoToTyped(string typed)
    {
        var text = typed.Trim();
        if (text.StartsWith("shell:", StringComparison.OrdinalIgnoreCase))
        {
            if (ShellFileOperation.FileSystemPathOf(text) is { } path)
            {
                Navigate(path);
                return;
            }

            // One with no place on disk, the Recycle Bin say, which Lode can't show.
            Run(text, "", text);
            return;
        }

        var normalized = Locations.NormalizeTyped(text, CurrentPath);
        if (TypedCommand.Parse(text) is { } command &&
            (GivenOnlyDots(command) ||
             !IsSomewhere(normalized)))
        {
            Run(command.Program, command.Arguments, text);
            return;
        }

        Navigate(normalized ?? text);
    }

    // `code .` is code given the folder open, though as a path it is the folder named code,
    // where the folder open has one: Windows drops the dots and spaces a name ends with.
    static bool GivenOnlyDots(TypedCommand.Command command)
    {
        var arguments = command.Arguments;
        return arguments.Length > 0 &&
               arguments.AsSpan().Trim(". \t").IsEmpty;
    }

    // Whether what was typed is somewhere to go: This PC, or a folder or file here, which a
    // command never shadows. In a zip too, where what is there is nothing on disk, and is asked
    // of the zip.
    static bool IsSomewhere(string? normalized)
    {
        if (normalized == null)
        {
            return false;
        }

        if (Locations.IsThisPC(normalized) ||
            Directory.Exists(normalized) ||
            File.Exists(normalized))
        {
            return true;
        }

        return Zip.Split(normalized) is {Inner.Length: > 0} inArchive &&
               Zip.Find(inArchive) != Zip.Kind.Missing;
    }

    /// <summary>
    /// Starts what is typed in the address bar, as Run would, in the folder open. Tests swap it.
    /// </summary>
    internal static Action<ProcessStartInfo> StartTyped = startInfo => Process.Start(startInfo)?.Dispose();

    void Run(string program, string arguments, string typed)
    {
        // Somewhere a program can't start in, This PC or a zip, starts it in the home folder.
        var directory = CurrentPath;
        if (!Directory.Exists(directory))
        {
            directory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        try
        {
            StartTyped(
                new(program, arguments)
                {
                    UseShellExecute = true,
                    WorkingDirectory = directory
                });
        }
        catch (Win32Exception exception)
            when (exception.NativeErrorCode is fileNotFound or pathNotFound)
        {
            SayNotFound(typed);
        }
        catch (Win32Exception exception)
            when (exception.NativeErrorCode == cancelledByUser)
        {
            // The user dismissed an elevation prompt.
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    InvalidOperationException)
        {
            MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    const int fileNotFound = 2;
    const int pathNotFound = 3;
    const int cancelledByUser = 1223;

    /// <summary>
    /// Where a tab starts: a folder, or a file, which means "show me this file", so its folder
    /// with the file selected. A zip is such a file, unless <paramref name="intoZip"/>, for a tab
    /// that was inside it, restored say, which opens inside it again. Somewhere on the network is
    /// taken on trust until the view shows, and asked after then, off the UI thread.
    /// </summary>
    public void OpenAt(string path, bool intoZip = false)
    {
        var reveal = !intoZip || !Zip.IsArchive(path);
        if (IsRemote(path))
        {
            Go(path, null, revealFile: reveal);
            return;
        }

        if (reveal &&
            File.Exists(path))
        {
            Reveal(path);
            return;
        }

        Navigate(path);
    }

    /// <param name="position">Where in the history the target is, when going back or forward
    /// to it. Null for somewhere new, which is added to the history.</param>
    /// <param name="again">Open it even where the view is already, which clears the filter.
    /// Otherwise going there, by the breadcrumb or the address bar say, reads it again, as
    /// Explorer does, keeping what is forward in the history, the selection, how far down it
    /// is scrolled and the filter.</param>
    /// <param name="select">What to select once the folder is open, for a Reveal. Kept only
    /// if it is opened, so a Reveal that fails or is overtaken leaves nothing behind.</param>
    void Go(string target, int? position, bool revealFile, bool again = false, IReadOnlyList<string>? select = null)
    {
        var normalized = Locations.Normalize(target);
        if (normalized == null)
        {
            return;
        }

        if (position == null &&
            !again &&
            historyIndex >= 0 &&
            Locations.Same(normalized, CurrentPath))
        {
            // Overtakes anywhere being asked after, as going there would.
            finding++;
            if (looking != null)
            {
                looking = null;
                QueueStatusChanged();
            }

            Reload();
            return;
        }

        if (Locations.IsThisPC(normalized))
        {
            Open(normalized, position, select: select);
            return;
        }

        // Whether somewhere on the network is there can take a long time to hear when it is
        // not, and the window would wait all that time. So a view showing asks off the UI
        // thread, and goes there once it has heard. One nobody can see takes it on trust, and
        // asks when it shows. As does somewhere in a .tar.gz not yet read, a tab restored in
        // one say, which is decompressed whole to find what it holds.
        if (IsRemote(normalized) ||
            InSlowArchive(normalized))
        {
            if (showing)
            {
                Loading = FindThenOpen(target, normalized, position, revealFile, select);
                return;
            }

            Open(normalized, position, select: select);
            revealIfFile = revealFile;
            if (revealFile)
            {
                _ = FindWhetherFile(normalized);
            }

            return;
        }

        if (Directory.Exists(normalized))
        {
            Open(normalized, position, select: select);
            return;
        }

        // A zip opens as a folder, as in Explorer. A file inside one is shown in its folder.
        if (Zip.Split(normalized) is { } inArchive)
        {
            var kind = Zip.Find(inArchive);
            if (kind == Zip.Kind.Folder)
            {
                Open(normalized, position, select: select);
                return;
            }

            if (kind == Zip.Kind.File)
            {
                Reveal(normalized);
                return;
            }

            SayNotFound(target);
            return;
        }

        if (File.Exists(normalized))
        {
            FileOperations.Open(this, normalized);
            return;
        }

        SayNotFound(target);
    }

    static bool InSlowArchive(string path) =>
        Zip.Split(path) is {Inner.Length: > 0} inArchive &&
        Zip.IsSlowToRead(inArchive.Archive);

    void SayNotFound(string target) =>
        MessageBoxes.Show(
            this,
            $"Lode can't find '{target}'. Check the spelling and try again.",
            "Lode",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);

    // Asks after somewhere on the network, off the UI thread, then does what Go does at once
    // for somewhere on this machine.
    async Task FindThenOpen(string target, string normalized, int? position, bool revealFile, IReadOnlyList<string>? select)
    {
        var asking = ++finding;
        looking = normalized;
        QueueStatusChanged();
        var found = await Task.Run(() => FindAt(normalized));

        // Gone somewhere else meanwhile.
        if (asking != finding ||
            IsDisposed)
        {
            return;
        }

        looking = null;
        if (found == Found.Folder ||
            (found == Found.File &&
             !revealFile && Zip.IsArchive(normalized)))
        {
            await ListingStartedBy(() => Open(normalized, position, select: select));
            return;
        }

        QueueStatusChanged();
        if (found == Found.Nothing)
        {
            SayNotFound(target);
            return;
        }

        if (revealFile)
        {
            await ListingStartedBy(() => Reveal(normalized));
            return;
        }

        FileOperations.Open(this, normalized);
    }

    // Does what follows a find, and answers the listing that started, should one have, for the
    // find to complete only once that has. A find can be done by the time it is awaited, as a
    // folder on this machine can be, and then runs on to start the listing before it is given
    // back, finished, to be put in Loading in place of the listing it started: then nothing
    // awaiting Loading waited for the list to show the folder.
    Task ListingStartedBy(Action start)
    {
        var before = Loading;
        start();
        if (ReferenceEquals(Loading, before))
        {
            return Task.CompletedTask;
        }

        return Loading;
    }

    // A tab started somewhere on the network, and not yet shown, finds out behind the window
    // whether that is a file, so that it is named for the file's folder, and goes there with the
    // file to select, before it shows rather than once it does. Showing first, or going somewhere
    // else, overtakes it, as both ask again.
    async Task FindWhetherFile(string path)
    {
        var asking = finding;
        var found = await Task.Run(() => FindAt(path));
        if (asking != finding ||
            IsDisposed ||
            showing ||
            !revealIfFile ||
            found != Found.File)
        {
            return;
        }

        revealIfFile = false;
        history.Clear();
        historyIndex = -1;
        Reveal(path);
    }

    // A view that was taken somewhere on the network while nobody could see it, or left there,
    // has just shown. It is asked after first, off the UI thread: watching the folder and
    // reading its free space ask too, and would keep the window waiting if it has gone.
    async Task FindThenRead(bool preserveState)
    {
        var asking = ++finding;
        var path = CurrentPath;
        looking = path;
        QueueStatusChanged();
        var found = await Task.Run(() => FindAt(path));
        if (asking != finding ||
            IsDisposed)
        {
            return;
        }

        looking = null;
        QueueStatusChanged();

        // Out of sight again meanwhile. Still to be read, the next time it shows.
        if (!showing)
        {
            return;
        }

        // A zip, the view inside it.
        if (found == Found.Folder ||
            (found == Found.File &&
             !revealIfFile && Zip.IsArchive(path)))
        {
            await ListingStartedBy(() => ReadFolder(preserveState));
            return;
        }

        if (found == Found.File &&
            revealIfFile)
        {
            // Where the tab started is the file, which is nowhere to go back to.
            history.Clear();
            historyIndex = -1;
            await ListingStartedBy(() => Reveal(path));
            return;
        }

        // Not there. The tab stays where it was, and says so.
        stale = false;
        Unwatch();
        StopSearch();
        error = $"Lode can't find '{path}'.";
        Clear();
    }

    // Takes the view to a folder known to be there, or taken on trust. Only here does where it
    // is in the history change: going back to somewhere that has gone, or that the view is taken
    // away from while it is still being asked after, leaves the history as it was. For a folder
    // that moved, what to select once it has been read where it went is kept.
    void Open(string normalized, int? position, Kept? keep = null, IReadOnlyList<string>? select = null)
    {
        // Anywhere being asked after has been overtaken.
        finding++;
        looking = null;
        revealIfFile = false;
        if (position is { } index)
        {
            historyIndex = index;
        }
        else
        {
            history.RemoveRange(historyIndex + 1, history.Count - historyIndex - 1);
            history.Add(normalized);
            historyIndex = history.Count - 1;
        }

        // Gone to a folder above, by Up, the breadcrumb, the tree or Back, it lands with the
        // folder that leads back selected, as Explorer does. What was to be selected where the
        // view was is no more.
        pendingSelection = select;
        if (keep == null &&
            pendingSelection == null &&
            Locations.ChildToward(CurrentPath, normalized) is { } leadingBack)
        {
            pendingSelection = [leadingBack];
        }

        var sameDrive = Locations.SameRoot(CurrentPath, normalized);
        CurrentPath = normalized;
        filter = "";
        StopSearch();
        LetGoOfListed();
        StopGitState();
        error = null;

        // Each folder is sorted as it was last, as in Explorer. Following one moved or renamed,
        // the view keeps how it was sorted, and the folder is noted as sorted so where it is now.
        if (keep == null)
        {
            (sortColumn, sortAscending) = SortOfFolder();
        }
        else if (sortColumn != folderColumn)
        {
            settings.SetSort(normalized, columnDefinitions[sortColumn].Key, sortAscending);
        }

        LayOutFor(normalized, followed: keep != null);
        remembered = keep;
        if (!showing)
        {
            // Read when the view shows. Until then it lists nothing, rather than the folder left.
            stale = true;
            Unwatch();
            Clear();
            FreeSpaceText = "";
            PathChanged?.Invoke();
            return;
        }

        stale = false;
        Watch();
        if (!sameDrive)
        {
            // The drive left's, until the drive's own has been read with the folder.
            FreeSpaceText = "";
        }

        PathChanged?.Invoke();
        Loading = LoadAsync(false);
    }

    // Watches the folder and reads it, for a view that has just shown.
    void ReadFolder(bool preserveState)
    {
        stale = false;
        Watch();
        Loading = LoadAsync(preserveState);
        if (searchStale)
        {
            SearchAgain();
        }
    }

    // What was selected, which row had the focus and how far down the list was scrolled, when
    // the folder was let go, to put back once it has been read again.
    sealed record Kept(HashSet<string> Selected, string? Focused, int TopIndex);

    Kept? remembered;

    // The most selected items remembered for a folder let go. More than this is most of a big
    // folder, whose paths would be much of what letting it go saves.
    const int mostRemembered = 1000;

    /// <summary>
    /// Lets go of what the view holds of its folder: the entries, the rows and the watch on it.
    /// For a tab nobody will look at for a while, in a window gone to the tray. The folder is
    /// read again when the view next shows, and what was selected, and how far down it was
    /// scrolled, put back.
    /// </summary>
    public void Unload()
    {
        // Not while it is showing. And a folder not read yet, or with nothing in it, holds
        // nothing to let go.
        if (showing ||
            entries.Count == 0)
        {
            return;
        }

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var selection = SelectedEntries();
        if (selection.Count <= mostRemembered)
        {
            foreach (var entry in selection)
            {
                selected.Add(entry.FullPath);
            }
        }

        remembered = new(selected, (list.FocusedItem?.Tag as FileEntry)?.FullPath, FirstShown());
        stale = true;
        Unwatch();
        Clear();

        // And its repositories' states, with the cells drawn of every changed file, read again
        // once the folder is.
        StopGitState();

        // What a search found goes too, and is searched for again, and what it listed.
        if (IsSearch)
        {
            StopSearch();
            LetGoOfListed();
            searchStale = true;
        }
    }

    // Empties the list, for a folder that is not read until the view shows.
    void Clear()
    {
        // Whatever is being read is the folder left.
        loadVersion++;
        loading = false;
        entries = [];

        // What the filter made of them goes with them. Kept, a tab let go of in the tray held
        // all it had listed, and what its search found, in it.
        filtered = null;
        ShowRows([]);
        thumbnails?.Drop();
        QueueStatusChanged();
    }

    // Gives the list the rows to show. It holds none itself, so it is only told how many there
    // are. Emptied first, which drops the selection, the focus and how far down it was scrolled:
    // those were for the rows that were.
    void ShowRows(List<FileEntry> visible)
    {
        list.VirtualListSize = 0;
        rows.Clear();
        rowsStale = false;
        displayed = visible;
        ThumbnailsFor(CurrentPath);
        list.VirtualListSize = visible.Count;
        UpdateEmptyText();
    }

    const string nothingMatches = "No items match your search.";

    // In place of rows when the search box matched nothing where Find in Files can search, not
    // This PC nor a zip: that, and a link to search inside the files instead. Drawn here rather
    // than by the list, whose own links in that text look like the rest of it, and can't be
    // reached from the keyboard.
    TableLayoutPanel nothingFound;
    Font italic;
    bool nothingFoundShown;

    TableLayoutPanel BuildNothingFound()
    {
        var text = new Label
        {
            Text = nothingMatches,
            AutoSize = true,
            Anchor = AnchorStyles.None,
            Font = italic,
            ForeColor = ExplorerStyle.SecondaryText,
            Margin = new(0, 0, 0, LogicalToDeviceUnits(6))
        };
        var link = new LinkLabel
        {
            Name = "searchInside",
            Text = "Search inside the files",
            AutoSize = true,
            Anchor = AnchorStyles.None,
            // In the colour Windows gives links, as the status bar's are.
            LinkBehavior = LinkBehavior.HoverUnderline,
            Margin = Padding.Empty
        };
        link.LinkClicked += (_, _) => SearchInsideTheFiles();
        var panel = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            BackColor = ExplorerStyle.Window,
            Visible = false
        };
        panel.Controls.Add(text);
        panel.Controls.Add(link);
        return panel;
    }

    // In the middle of the list.
    void PlaceNothingFound()
    {
        if (!nothingFoundShown)
        {
            return;
        }

        var size = list.ClientSize;
        nothingFound.Location = new(
            Math.Max(0, (size.Width - nothingFound.Width) / 2),
            Math.Max(0, (size.Height - nothingFound.Height) / 2));
    }

    // What the list says while it has no rows: that the filter matches nothing, with a link to
    // search for it inside the files where Find in Files can, or that the subfolders are still
    // being searched for it.
    void UpdateEmptyText()
    {
        nothingFoundShown = filter.Length > 0 &&
                            error == null &&
                            !searching &&
                            IsSearch &&
                            displayed.Count == 0;
        nothingFound.Visible = nothingFoundShown;
        if (nothingFoundShown)
        {
            list.EmptyText = null;
            nothingFound.PerformLayout();
            PlaceNothingFound();
            return;
        }

        if (filter.Length == 0 ||
            error != null)
        {
            list.EmptyText = null;
            return;
        }

        if (searching)
        {
            list.EmptyText = "Searching subfolders...";
            return;
        }

        list.EmptyText = nothingMatches;
    }

    /// <summary>
    /// The search box's text is to be searched for inside the files, with what to search for
    /// and whether that is a regular expression.
    /// </summary>
    public event Action<string, bool>? FindInFilesRequested;

    /// <summary>
    /// Whether what the search box has can be searched for inside the files instead, with Find
    /// in Files: there is something in it, and it searches here, not This PC nor a zip.
    /// </summary>
    public bool CanSearchInsideTheFiles => IsSearch;

    /// <summary>
    /// Searches for what the search box has inside the files instead: from the link under "No
    /// items match your search.", the status bar's, or Ctrl+Enter in the box.
    /// </summary>
    public void SearchInsideTheFiles()
    {
        if (!CanSearchInsideTheFiles)
        {
            return;
        }

        var (find, regex) = TextFor(filter);
        FindInFilesRequested?.Invoke(find, regex);
    }

    /// <summary>
    /// What the filter, matched against names, searches for inside files: the same text, or for
    /// a wildcard, the text between the stars at either end, and where it has more, a regular
    /// expression, * any run of characters and ? any one.
    /// </summary>
    internal static (string Find, bool Regex) TextFor(string filter)
    {
        if (filter.AsSpan().IndexOfAny('*', '?') < 0)
        {
            return (filter, false);
        }

        var trimmed = filter.Trim('*');
        if (trimmed.AsSpan().IndexOfAny('*', '?') < 0)
        {
            return (trimmed, false);
        }

        var pattern = new StringBuilder();
        foreach (var character in trimmed)
        {
            switch (character)
            {
                case '*':
                    pattern.Append(".*");
                    break;
                case '?':
                    pattern.Append('.');
                    break;
                default:
                    pattern.Append(Regex.Escape(character.ToString()));
                    break;
            }
        }

        return (pattern.ToString(), true);
    }

    // The row the list asks for, made the first time and kept while it is likely to be asked for
    // again.
    ListViewItem Row(int index)
    {
        if (fitting != null)
        {
            return fitting;
        }

        if (restoring ||
            index >= displayed.Count)
        {
            return blankRow;
        }

        // Icons let go of since the rows were made, among them, perhaps, some of theirs: each is
        // made again as it is asked for, with its icon's place now.
        var iconGeneration = list.Icons.Generation;
        if (iconGeneration != rowsIconGeneration)
        {
            rowsIconGeneration = iconGeneration;
            rows.Clear();
        }

        if (rows.TryGetValue(index, out var row))
        {
            return row;
        }

        // Scrolled a long way. What is on screen now is made again as it is asked for.
        if (rows.Count >= maximumRows)
        {
            rows.Clear();
        }

        row = CreateItem(displayed[index]);
        rows[index] = row;
        return row;
    }

    // Large icons, as Explorer's: each item's thumbnail, or its icon, big, its name under it, in
    // rows across the list. Details, the columns, is the default. Each folder shows as it was
    // last shown, as each keeps its own sort. See Thumbnails.
    bool largeIcons;
    Thumbnails? thumbnails;

    // The folder whose rows the thumbnails are of: the one the list shows, which is the folder
    // left until the one gone to has been read.
    string? thumbnailsFolder;

    // What shows is to be looked at once the list is done drawing; and is being looked at.
    bool thumbnailsWanted;
    bool findingShown;

    // The items Large icons showed when last looked at, by where they are in what is displayed.
    (int First, int Last) iconsShown = (0, -1);

    // How far Ctrl and the wheel have turned toward another view, and how far is a notch.
    int zoom;
    const int wheelNotch = 120;

    const int listViewScroll = 0x1014;

    /// <summary>
    /// Whether the list shows Large icons, rather than Details.
    /// </summary>
    public bool LargeIcons => largeIcons;

    /// <summary>
    /// Reads an item's thumbnail, or its icon where it has none, no bigger than the size given,
    /// as <see cref="Thumbnails.FromShell"/> does. Called off the UI thread. Replaced in tests,
    /// which mustn't depend on what the shell's thumbnail cache has.
    /// </summary>
    internal Func<string, int, Bitmap?> ReadThumbnail = Thumbnails.FromShell;

    /// <summary>
    /// The items whose thumbnails have been read and are kept, by their paths. For tests.
    /// </summary>
    internal IReadOnlyList<string> ThumbnailsRead => thumbnails?.ReadItems ?? [];

    /// <summary>
    /// Whether any thumbnail is still to be read, or being read. For tests.
    /// </summary>
    internal bool ReadingThumbnails => thumbnails?.Busy ?? false;

    /// <summary>
    /// Shows the list in Large icons, or in Details: the folder from now on, in any tab, and the
    /// next time Lode starts, as Explorer keeps each folder's view.
    /// </summary>
    public void ShowLargeIcons(bool large)
    {
        settings.SetLargeIcons(CurrentPath, large);
        SetLargeIcons(large);
    }

    // A folder gone to shows as it was last shown. Followed where it was moved or renamed, it
    // shows as it did, noted so where it is now. Nothing more is read of the folder left.
    void LayOutFor(string folder, bool followed)
    {
        thumbnails?.Cancel();
        if (!followed)
        {
            SetLargeIcons(settings.ShowsLargeIcons(folder));
            return;
        }

        if (largeIcons)
        {
            settings.SetLargeIcons(folder, true);
        }
    }

    void SetLargeIcons(bool large)
    {
        if (largeIcons == large)
        {
            return;
        }

        largeIcons = large;
        zoom = 0;
        if (large)
        {
            ThumbnailsAtScale();
        }
        else
        {
            thumbnails?.Cancel();
        }

        // The rows' images are the other view's. A rectangle dragged from the margin selects
        // rows, which icons aren't in.
        rows.Clear();
        marquee.End();
        list.View = large ? View.LargeIcon : View.Details;
        list.FocusedItem?.EnsureVisible();
        list.Invalidate();
    }

    // The thumbnails at the list's scale: made the first time Large icons shows, and made again,
    // and so read again, on a monitor of another scale.
    void ThumbnailsAtScale()
    {
        if (!largeIcons)
        {
            return;
        }

        // An image list's are at most 256 pixels square.
        var size = Math.Min(list.LogicalToDeviceUnits(Thumbnails.UnscaledSize), 256);
        if (thumbnails?.Size == size)
        {
            return;
        }

        list.LargeImages = IntPtr.Zero;
        thumbnails?.Dispose();
        thumbnails = new(size, (path, pixels) => ReadThumbnail(path, pixels), context, ThumbnailArrived, ThumbnailsLetGo);
        list.LargeImages = thumbnails.Handle;
        rows.Clear();
        list.Invalidate();
    }

    // The rows given are of this folder: the thumbnails of another are let go.
    void ThumbnailsFor(string folder)
    {
        if (Locations.Same(thumbnailsFolder, folder))
        {
            return;
        }

        thumbnailsFolder = folder;
        thumbnails?.Drop();
    }

    // The image a row shows: in Details its icon, padded for the row, from the images every list
    // shares; in Large icons its own picture, its type's icon until its thumbnail is read.
    int RowImage(FileEntry entry, int icon, int overlay)
    {
        if (largeIcons &&
            thumbnails != null)
        {
            return thumbnails.Slot(entry, icon, overlay);
        }

        return list.Icons.Index(icon, overlay);
    }

    void WantThumbnails()
    {
        if (thumbnailsWanted ||
            findingShown ||
            !IsHandleCreated)
        {
            return;
        }

        thumbnailsWanted = true;
        BeginInvoke(ReadShownThumbnails);
    }

    // The items on screen have their thumbnails read, and no others: those scrolled past are
    // not, unless being read already. Nothing while the rows are still the folder left's.
    void ReadShownThumbnails()
    {
        thumbnailsWanted = false;
        if (IsDisposed ||
            !largeIcons ||
            thumbnails == null ||
            !Locations.Same(thumbnailsFolder, CurrentPath))
        {
            return;
        }

        iconsShown = ShownRange();
        var entriesShown = new List<FileEntry>();
        for (var index = iconsShown.First; index <= iconsShown.Last; index++)
        {
            entriesShown.Add(displayed[index]);
        }

        thumbnails.Want(entriesShown);
    }

    // The items Large icons shows, first to last, by where they are in what is displayed: those
    // whose icon is within the list. The list lays them out across in rows, in order, so the
    // first and last are found by halving, asking the list where a few of them are.
    (int First, int Last) ShownRange()
    {
        if (!list.IsHandleCreated)
        {
            return (0, -1);
        }

        var count = Math.Min(displayed.Count, list.VirtualListSize);
        var height = list.ClientSize.Height;
        findingShown = true;
        try
        {
            var low = 0;
            var high = count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (IconBounds(middle).Bottom > 0)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            var first = low;
            high = count;
            while (low < high)
            {
                var middle = (low + high) / 2;
                if (IconBounds(middle).Top >= height)
                {
                    high = middle;
                }
                else
                {
                    low = middle + 1;
                }
            }

            return (first, low - 1);
        }
        finally
        {
            findingShown = false;
        }
    }

    Rectangle IconBounds(int index) =>
        list.GetItemRect(index, ItemBoundsPortion.Icon);

    // The first row showing, by where it is in what is displayed, or -1 for none. In Large icons
    // the first icon showing: WinForms has no top item to give in a view of icons, and throws.
    int FirstShown()
    {
        if (!largeIcons)
        {
            return list.TopItem?.Index ?? -1;
        }

        var (first, last) = ShownRange();
        if (first > last)
        {
            return -1;
        }

        return first;
    }

    // Scrolls the list, just given its rows and so at the top, down to the row at an index: in
    // Large icons, to the row of icons it is in.
    void ShowFirst(int index)
    {
        if (!largeIcons)
        {
            list.TopItem = list.Items[index];
            return;
        }

        SendMessage(list.Handle, listViewScroll, IntPtr.Zero, IconBounds(index).Top - IconBounds(0).Top);
    }

    // A thumbnail read: its item drawn again, where it shows.
    void ThumbnailArrived(string path)
    {
        for (var index = iconsShown.First; index <= iconsShown.Last && index < displayed.Count; index++)
        {
            if (string.Equals(displayed[index].FullPath, path, StringComparison.OrdinalIgnoreCase))
            {
                list.RedrawItems(index, index, true);
                return;
            }
        }
    }

    // Every thumbnail let go, there being too many: the rows showing them are made again.
    void ThumbnailsLetGo()
    {
        rows.Clear();
        list.Invalidate();
    }

    // Ctrl and the wheel: a notch away, Large icons, a notch toward, Details, as Explorer goes
    // from one view to the next. A fine wheel's small turns add up to a notch, unless it turns
    // back.
    void OnZoom(int delta)
    {
        if (Math.Sign(delta) != Math.Sign(zoom))
        {
            zoom = 0;
        }

        zoom += delta;
        if (Math.Abs(zoom) < wheelNotch)
        {
            return;
        }

        var large = zoom > 0;
        zoom = 0;
        if (large != largeIcons)
        {
            ShowLargeIcons(large);
        }
    }

    // Typing the start of a name moves to the next item with it, as it does in a list that
    // holds its own rows, which this one can't look through for itself.
    void OnSearchForVirtualItem(object? sender, SearchForVirtualItemEventArgs args)
    {
        if (args.IsTextSearch)
        {
            args.Index = FindRow(args.Text ?? "", args.StartIndex);
        }
    }

    /// <summary>
    /// The first row at or after <paramref name="start"/> whose name starts with
    /// <paramref name="text"/>, going round to the top after the last. -1 when there is none.
    /// </summary>
    internal int FindRow(string text, int start)
    {
        if (text.Length == 0)
        {
            return -1;
        }

        var count = displayed.Count;
        for (var offset = 0; offset < count; offset++)
        {
            var index = (Math.Max(start, 0) + offset) % count;
            if (DisplayName(displayed[index]).StartsWith(text, StringComparison.CurrentCultureIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    // The filter, and the search, by its merge generation, the rows were last given for.
    string rowsFilter = "";
    int rowsSearch;

    // Selects the rows for these paths again, and gives one the focus. Given the entries they
    // were, the rows are found by the order they are in, rather than by going through all of
    // them, which is what a search that has found a hundred thousand would do for every batch.
    // The item focused gone, deleted or moved away, by Lode or anything else, the row where it
    // was, focusedWas, has the focus instead, within the list, as in Explorer, so Down or Delete
    // go on from there rather than from the top: selected too, when it was and nothing else
    // selected is left, rather than added to what is.
    void Restore(HashSet<string> selected, string? focused, IReadOnlyList<FileEntry>? probes = null, int focusedWas = -1, bool focusedSelected = false)
    {
        if (selected.Count == 0 &&
            focused == null)
        {
            return;
        }

        // The list keeps which rows are selected, which it can only do once it has a window.
        _ = list.Handle;
        var indexes = new List<int>();
        if (probes == null ||
            !TryFindRows(probes, selected, focused, indexes, out var focus))
        {
            indexes.Clear();
            focus = -1;
            for (var index = 0; index < displayed.Count; index++)
            {
                var path = displayed[index].FullPath;
                if (selected.Count > 0 &&
                    selected.Contains(path))
                {
                    indexes.Add(index);
                }

                if (string.Equals(path, focused, StringComparison.OrdinalIgnoreCase))
                {
                    focus = index;
                }
            }
        }

        if (focus < 0 &&
            focusedWas >= 0 &&
            displayed.Count > 0)
        {
            focus = Math.Min(focusedWas, displayed.Count - 1);
            if (focusedSelected &&
                indexes.Count == 0)
            {
                indexes.Add(focus);
            }
        }

        restoring = true;
        try
        {
            if (indexes.Count > 0 &&
                indexes.Count == displayed.Count)
            {
                list.SelectAll();
            }
            else
            {
                foreach (var index in indexes)
                {
                    list.SelectedIndices.Add(index);
                }
            }
        }
        finally
        {
            restoring = false;
        }

        // One row, and the real one: it is what a screen reader is told has the focus.
        if (focus >= 0)
        {
            list.Items[focus].Focused = true;
        }
    }

    // The rows the entries are now, found by a binary search of the rows, which are in the
    // list's order, then among those that order puts level with each, which is by name: the same
    // name in two folders, say. False when any is not found that way: gone, or the rows not in
    // order, a rename having put a new name where the old one was. They are then gone through.
    bool TryFindRows(IReadOnlyList<FileEntry> probes, HashSet<string> selected, string? focused, List<int> indexes, out int focus)
    {
        focus = -1;

        // With much of the list selected, everything say, a search for each costs more than
        // going through the rows once: each of its steps is a comparison, which is a call into
        // Windows, where going through is a lookup a row.
        if ((long) probes.Count * BitOperations.Log2((uint) Math.Max(displayed.Count, 2)) > displayed.Count)
        {
            return false;
        }

        var compare = Order(sortColumn, sortAscending, gitCells);
        foreach (var probe in probes)
        {
            var low = 0;
            var high = displayed.Count;
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                if (compare(displayed[middle], probe) < 0)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            var index = -1;
            for (var at = low; at < displayed.Count && compare(displayed[at], probe) == 0; at++)
            {
                if (string.Equals(displayed[at].FullPath, probe.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    index = at;
                    break;
                }
            }

            if (index < 0)
            {
                return false;
            }

            if (selected.Contains(probe.FullPath))
            {
                indexes.Add(index);
            }

            if (string.Equals(probe.FullPath, focused, StringComparison.OrdinalIgnoreCase))
            {
                focus = index;
            }
        }

        return true;
    }

    public void GoBack() =>
        GoThrough(-1);

    public void GoForward() =>
        GoThrough(1);

    // Back, or forward, to the nearest place that way that is still there. One that has gone,
    // a folder deleted since, is taken out of the history: gone to, it only said it couldn't be
    // found, every time, and nothing before it could be got back to.
    void GoThrough(int step)
    {
        var position = historyIndex + step;
        var forgot = false;
        while (position >= 0 &&
               position < history.Count &&
               HasGone(history[position]))
        {
            history.RemoveAt(position);
            forgot = true;
            if (step < 0)
            {
                // What is open is one further down now, and so is the one before it.
                historyIndex--;
                position--;
            }
        }

        if (position >= 0 &&
            position < history.Count)
        {
            GoTo(position);
            return;
        }

        if (forgot)
        {
            // Nowhere left that way, which the buttons are to show.
            QueueStatusChanged();
        }
    }

    // Whether a place in the history is known to be no longer there. Only a folder on this
    // machine: one on the network is not asked after here, where the window would wait on it,
    // and what is inside a zip is for going there to find out.
    bool HasGone(string path) =>
        !Locations.IsThisPC(path) &&
        !IsRemote(path) &&
        Zip.Split(path) == null &&
        !Directory.Exists(path);

    /// <summary>
    /// Where Back would go, the nearest first, each with where it is in the history, for
    /// <see cref="GoToHistory"/>: what the Back button lists.
    /// </summary>
    public IReadOnlyList<(string Path, int Position)> BackHistory =>
        Enumerable
            .Range(0, Math.Max(historyIndex, 0))
            .Reverse()
            .Select(_ => (history[_], _))
            .ToList();

    /// <summary>
    /// Where Forward would go, the nearest first.
    /// </summary>
    public IReadOnlyList<(string Path, int Position)> ForwardHistory =>
        Enumerable
            .Range(historyIndex + 1, Math.Max(history.Count - historyIndex - 1, 0))
            .Select(_ => (history[_], _))
            .ToList();

    /// <summary>
    /// Goes straight to somewhere in the history, however far back or forward, keeping the
    /// rest of it either side.
    /// </summary>
    public void GoToHistory(int position)
    {
        if (position < 0 ||
            position >= history.Count ||
            position == historyIndex)
        {
            return;
        }

        if (HasGone(history[position]))
        {
            // Out of the history, with what would be said of it had it been gone to.
            var gone = history[position];
            history.RemoveAt(position);
            if (position < historyIndex)
            {
                historyIndex--;
            }

            QueueStatusChanged();
            SayNotFound(gone);
            return;
        }

        GoTo(position);
    }

    // Back or forward, to somewhere in the history.
    void GoTo(int position) =>
        Go(history[position], position, revealFile: false);

    public void GoUp()
    {
        // Open selects the folder left.
        var parent = Locations.Parent(CurrentPath);
        if (parent != null)
        {
            Navigate(parent);
        }
    }

    /// <summary>
    /// Opens the folder containing <paramref name="path"/> with that item selected. Already in
    /// that folder, and not filtering it, the view reads it again to select the item, rather than
    /// going there a second time.
    /// </summary>
    public void Reveal(string path) =>
        Reveal([path]);

    /// <summary>
    /// As <see cref="Reveal(string)"/>, for items in one folder: all of them selected, and the
    /// first focused.
    /// </summary>
    public void Reveal(IReadOnlyList<string> paths)
    {
        var path = paths[0];
        var parent = Path.GetDirectoryName(path);
        if (parent == null)
        {
            Navigate(path);
            return;
        }

        if (filter.Length == 0 &&
            Locations.Same(parent, CurrentPath))
        {
            pendingSelection = paths;
            Reload();
            return;
        }

        // Again where it is already, to clear the filter, which may be hiding the file.
        Go(parent, null, revealFile: false, again: true, select: paths);
    }

    /// <summary>
    /// As <see cref="Reload"/>, and the rows showing are made again even when the folder has not
    /// changed, for Refresh: what a row shows beyond the folder's own listing, a shortcut's icon
    /// say, may have.
    /// </summary>
    public void ReloadRows()
    {
        rowsStale = true;

        // Refresh reads the repositories again too, whatever the watch has heard.
        var shown = repos.ToList();
        if (containingRepo != null)
        {
            shown.Add(containingRepo);
        }

        GitCache.MarkStale(shown);
        Reload();
    }

    /// <summary>
    /// Reads the folder again, and searches its subfolders again for the filter, if it has one.
    /// </summary>
    public void Reload()
    {
        ReadAgain();
        if (IsSearch)
        {
            SearchAgain();
        }
    }

    // Reads the folder again, leaving what a search found as it is: for a change seen in the
    // folder, which is all that is watched.
    void ReadAgain()
    {
        if (!showing)
        {
            stale = true;
            return;
        }

        Loading = LoadAsync(true);
    }

    async Task LoadAsync(bool preserveState)
    {
        var version = ++loadVersion;
        var path = CurrentPath;
        var showHidden = settings.ShowHidden;
        var hiddenSystem = settings.HiddenSystemItems();
        var column = sortColumn;
        var ascending = sortAscending;
        var started = Stopwatch.GetTimestamp();
        var freeSpace = places.FreeSpace;
        var watching = watcher;
        var watchingParent = parentWatcher;
        var watchingSoon = watchStarting;
        // A zip holds no repositories to show the state of.
        string? codeFolder = null;
        if (settings.IsCode(path) &&
            !InArchive)
        {
            codeFolder = settings.CodeDirectory;
        }

        // Not changed once made, so sorting by it there is safe.
        var cells = gitCells;

        // Neither a zip, nor This PC or a machine's shares, has a repository's root to promote
        // files to.
        PromotedFiles? promoted = null;
        if (!IsReadOnly &&
            settings.PromotedFiles.Count > 0 &&
            PromotedFiles.Parse(settings.PromotedFiles) is {IsEmpty: false} patterns)
        {
            promoted = patterns;
        }

        loading = true;

        // Sorted there too, which leaves the UI thread only the rows to make. The drive's free
        // space is read there as well, as asking a drive mapped to a share waits on the network.
        // So are which folders are repositories, and the files promoted to a repository's root.
        var (loaded, late, free, failure, nearest, foundRepos, containing, promotes) = await Task.Run(async () =>
        {
            var space = FreeSpaceOf(path, freeSpace);

            // A watch still starting on the network has started before the read, and a watch
            // that failed, the folder deleted and made again say, watches again, so nothing
            // after the read is missed. F5 mends one too.
            if (watchingSoon != null)
            {
                await watchingSoon;
            }

            watching?.Revive();
            watchingParent?.Revive();
            try
            {
                var found = Enumerate(path, showHidden, hiddenSystem, out var late);
                PromotedFiles? promotes = null;
                if (promoted != null &&
                    CodeCommands.IsRepo(path))
                {
                    promotes = promoted;
                    found.AddRange(promoted.Find(found, showHidden, hiddenSystem));
                }

                SortEntries(found, column, ascending, cells);
                var (foundRepos, containing) = FindRepos(found, path, codeFolder);
                return (found, late, space, null, null, foundRepos, containing, promotes);
            }
            catch (Exception exception)
            {
                // Not there to read. Gone, the view goes up to the nearest folder that is.
                var nearest = MeansGone(exception) ? NearestFolder(path) : null;
                return (new List<FileEntry>(), new List<Task<FileEntry>>(), space, (string?) exception.Message, nearest, new HashSet<string>(), (string?) null, (PromotedFiles?) null);
            }
        });

        if (version != loadVersion || IsDisposed)
        {
            return;
        }

        loading = false;
        if (nearest != null)
        {
            Open(nearest, null);
            return;
        }

        WatchPromoted(path, promotes);

        FreeSpaceText = free;
        entries = loaded;
        entriesSort = (column, ascending);
        error = failure;
        repos = foundRepos;
        containingRepo = containing;
        Repo = containing;

        // Sorted by Git, Tag or Version when last open: the column shows only now the repositories are
        // known.
        if (!preserveState &&
            settings.SortOf(path) is {Column: "Git" or "Tag" or "Version"} sort &&
            columnDefinitions[sortColumn].Key != sort.Column)
        {
            (sortColumn, sortAscending) = SortOfFolder();
        }

        Populate(preserveState);
        ReadTook(Stopwatch.GetElapsedTime(started));
        foreach (var drive in late)
        {
            _ = SizeLate(version, drive);
        }

        ReadGitState();
    }

    // The folders listed that are repositories, and the repository the folder is in, up to the
    // code folder. Without a code folder, none. A folder in a repository is not looked through
    // for more: one nested in another is rare, and the folder may hold thousands of folders.
    static (HashSet<string> Repos, string? Containing) FindRepos(List<FileEntry> entries, string path, string? codeFolder)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (codeFolder == null)
        {
            return (found, null);
        }

        var containing = CodeCommands.RepoContaining(path, codeFolder);
        if (containing != null)
        {
            return (found, containing);
        }

        foreach (var entry in entries)
        {
            if (entry.IsDirectory &&
                CodeCommands.IsRepo(entry.FullPath))
            {
                found.Add(entry.FullPath);
            }
        }

        return (found, null);
    }

    // Lets go of the repositories' states, and of reading them: the folder is another.
    void StopGitState()
    {
        gitVersion++;
        gitCancel?.Cancel();
        gitCancel = null;
        gitPending = false;
        gitStates.Clear();
        gitSites.Clear();
        cloning = new(StringComparer.OrdinalIgnoreCase);
        gitCells = GitCells.None;
        repos = new(StringComparer.OrdinalIgnoreCase);
        containingRepo = null;
        gitReadAt = 0;
        GitReading = Task.CompletedTask;
    }

    /// <summary>
    /// Reads the states again, as <see cref="ReadGitState"/> does, unless they were read only
    /// a moment ago: the window came back to the front.
    /// </summary>
    public void ReadGitStateUnlessFresh()
    {
        // Watched, only what has changed is read, which is nothing if nothing has.
        if (!GitCache.IsWatching(settings.CodeDirectory) &&
            gitReadAt != 0 &&
            Stopwatch.GetElapsedTime(gitReadAt) < gitFresh)
        {
            return;
        }

        ReadGitState();
    }

    // The thread the view was made on, its window's, for what is heard on others to go back to.
    SynchronizationContext? madeOn;

    // Repositories changed, somewhere, heard on a background thread: those this view shows are
    // read again, once it shows.
    void OnGitStale(IReadOnlyCollection<string> stale)
    {
        // Told of every repository changed, in every view: only one that shows one of them, and
        // can be seen, has its window's thread take it up. One that can't reads once it shows.
        if (!Shows(stale))
        {
            return;
        }

        if (madeOn != null &&
            SynchronizationContext.Current != madeOn)
        {
            madeOn.Post(_ => OnGitStale(stale), null);
            return;
        }

        ReadGitState();
    }

    // On any thread: the repositories are never changed once found, only others found in their
    // place, and whoever finds them or shows the view then reads what has gone stale.
    bool Shows(IReadOnlyCollection<string> stale)
    {
        if (!ShowsRepos())
        {
            return false;
        }

        var listed = repos;
        var containing = containingRepo;
        foreach (var repo in stale)
        {
            if (listed.Contains(repo) ||
                Locations.Same(repo, containing))
            {
                return true;
            }
        }

        return false;
    }

    // Whether the view shows a repository now.
    bool ShowsRepos() =>
        showing &&
        !IsDisposed &&
        (containingRepo != null || repos.Count > 0);

    // Whether a column that says something of the repositories listed shows: Git, Tag or
    // Version.
    bool ShowsRepoColumn =>
        IsColumnShown(gitColumn) ||
        IsColumnShown(tagColumn) ||
        IsColumnShown(versionColumn);

    /// <summary>
    /// Reads again the state of the repository the folder is in, and of those it lists while
    /// the Git, Tag or Version column shows: the folder was read, or the window came back to the front, where
    /// a commit made in a terminal meanwhile changed it, or a git action started or finished. A view nobody
    /// can see reads once it shows.
    /// </summary>
    public void ReadGitState()
    {
        if (!showing ||
            IsDisposed)
        {
            return;
        }

        // A clone started or done in the Actions panel, which has the Git column made again: its
        // folder says it is being cloned till it is done, then what is read of it.
        var nowCloning = GitClone.Cloning();
        if (!nowCloning.SetEquals(cloning))
        {
            cloning = nowCloning;
            GitStatesChanged();
        }

        var wanted = new List<string>();
        if (containingRepo != null)
        {
            wanted.Add(containingRepo);
        }

        // In the order they are listed, so those at the top are read first.
        if (ShowsRepoColumn)
        {
            wanted.AddRange(
                displayed
                    .Where(_ => repos.Contains(_.FullPath))
                    .Select(_ => _.FullPath));
        }

        if (wanted.Count == 0)
        {
            return;
        }

        if (settings.CodeDirectory is { } code)
        {
            GitCache.Watch(code);
        }

        // What was last read of each shows at once, and only those that have changed since, or
        // were never read, are read, as TortoiseGit does.
        var toRead = ShowCached(wanted);
        if (toRead.Count == 0)
        {
            return;
        }

        if (gitCancel != null)
        {
            gitPending = true;
            return;
        }

        var cancel = new CancelSource();
        gitCancel = cancel;
        GitReading = ReadGitStateAsync(toRead, gitVersion, cancel);
    }

    // Shows what was last read of each repository wanted, in any view, giving those to read: the
    // ones never read, and those changed since.
    List<string> ShowCached(List<string> wanted)
    {
        var toRead = new List<string>();
        var any = false;
        foreach (var repo in wanted)
        {
            if (GitCache.TryGet(repo, out var state, out var site, out var fresh))
            {
                if (!gitStates.TryGetValue(repo, out var shown) ||
                    shown != state ||
                    gitSites.GetValueOrDefault(repo) != site)
                {
                    gitStates[repo] = state;
                    if (site == null)
                    {
                        gitSites.Remove(repo);
                    }
                    else
                    {
                        gitSites[repo] = site;
                    }

                    any = true;
                }

                if (fresh)
                {
                    continue;
                }
            }

            toRead.Add(repo);
        }

        if (any)
        {
            GitStatesChanged();
        }

        return toRead;
    }

    // However the reading ends, failed too, it is no longer under way, and what was asked for
    // meanwhile is read. Kept as under way after it failed, each read asked for after it only
    // waited for it to end, Refresh's too, and none was made until the folder was another. Not
    // one let go of, for another folder, which another may be under way for by now.
    async Task ReadGitStateAsync(List<string> wanted, int version, CancelSource cancel)
    {
        try
        {
            await ReadAndShowGitStates(wanted, version, cancel);
        }
        finally
        {
            if (gitCancel == cancel)
            {
                gitCancel = null;
                if (gitPending)
                {
                    gitPending = false;
                    ReadGitState();
                }
            }
        }
    }

    // Shown as each is read, then all of them once they are, so none is missed when it is done.
    async Task ReadAndShowGitStates(List<string> wanted, int version, CancelSource cancel)
    {
        using (cancel)
        {
            IProgress<GitRead> progress = new Progress<GitRead>(_ => GitStateRead(version, _));
            var reader = ReadGit;
            var token = cancel.Token;
            List<GitRead> read;
            try
            {
                read = await Task.Run(
                    () => CodeCommands.InParallel(
                        wanted,
                        repo =>
                        {
                            // Read once between the views showing it, where there are several.
                            var found = GitCache.Read(repo, token, () => (reader(repo, token), RemoteSite.OfRepo(repo)));
                            var state = new GitRead(repo, found.State, found.Site, found.Changes);

                            // Let go of, the read may have stopped short, which is nothing to keep.
                            if (!token.IsCancellationRequested)
                            {
                                progress.Report(state);
                            }

                            return state;
                        },
                        cancel: token),
                    token);
            }
            catch (OperationCanceledException)
            {
                // Let go of before it started: the folder is another, or the view closed.
                return;
            }

            if (version != gitVersion ||
                IsDisposed)
            {
                return;
            }

            gitReadAt = Stopwatch.GetTimestamp();
            foreach (var state in read)
            {
                GitStateRead(version, state);
            }

            // Shown now, rather than once the list gets round to it, so that once this is done
            // the list shows them.
            if (gitStatesArriving)
            {
                gitStatesArriving = false;
                ShowGitStates();
            }
        }
    }

    // Changes is how many changes had been seen in the repository as it was read.
    sealed record GitRead(string Repo, GitState? State, RemoteSite? Site, int Changes);

    void GitStateRead(int version, GitRead read)
    {
        GitCache.Store(read.Repo, read.State, read.Site, read.Changes);

        if (version != gitVersion ||
            IsDisposed)
        {
            return;
        }

        var siteChanged = gitSites.GetValueOrDefault(read.Repo) != read.Site;
        if (read.Site == null)
        {
            gitSites.Remove(read.Repo);
        }
        else
        {
            gitSites[read.Repo] = read.Site;
        }

        if (read.State == null)
        {
            if (!gitStates.Remove(read.Repo) &&
                !siteChanged)
            {
                return;
            }
        }
        else
        {
            if (gitStates.TryGetValue(read.Repo, out var known) &&
                known == read.State &&
                !siteChanged)
            {
                return;
            }

            gitStates[read.Repo] = read.State;
        }

        GitStatesChanged();
    }

    // The states arrive one by one. The rows are made again for them once, after as many as have
    // come, and the list sorted again if it is sorted by them, unless a name is being edited,
    // which sorting would end.
    void GitStatesChanged()
    {
        if (!IsHandleCreated)
        {
            ShowGitStates();
            return;
        }

        if (gitStatesArriving)
        {
            return;
        }

        gitStatesArriving = true;
        BeginInvoke(() =>
        {
            // Shown already, as the reading finished first.
            if (!gitStatesArriving ||
                IsDisposed)
            {
                return;
            }

            gitStatesArriving = false;
            ShowGitStates();
        });
    }

    void ShowGitStates()
    {
        GitState? containing = null;
        if (containingRepo != null)
        {
            gitStates.TryGetValue(containingRepo, out containing);
        }

        gitCells = new(gitStates, containingRepo, containing)
        {
            Cloning = cloning
        };
        rowsStale = true;
        if (sortColumn is gitColumn or tagColumn or versionColumn &&
            !editing)
        {
            entriesSort = (-1, false);
            foundSort = (-1, false);

            // A large folder is sorted again off the UI thread, as it is when the column is
            // clicked, the rows showing what the column now says meanwhile, in the order they
            // were in. Sorted on it, every state that changed was a wait of seconds.
            if (entries.Count + found.Count >= SortOffThreadFrom)
            {
                _ = SortThenPopulate();
            }
        }

        Populate(true);
    }

    // A drive of This PC's that said how big it is only after it was listed without, put in the
    // list as it now is, unless the list has been read again, or left, meanwhile.
    async Task SizeLate(int version, Task<FileEntry> sizing)
    {
        var sized = await sizing;
        if (version != loadVersion ||
            IsDisposed)
        {
            return;
        }

        var index = entries.FindIndex(_ => Locations.Same(_.FullPath, sized.FullPath));
        if (index < 0)
        {
            return;
        }

        entries[index] = sized;
        entryEdits++;

        // Sorted again, as its size may move it.
        entriesSort = (-1, false);
        Populate(true);
    }

    // A folder that takes long to read is not read again the moment it changes, but only once
    // this many times as long as its last read took has gone by since. Otherwise a big folder
    // with a file being written in it is read over and over, each read starting as the last
    // ends. The first change after a quiet spell is still read at once, and so is a folder
    // quick to read, whose changes are already no more than an interval apart.
    const int readsApart = 10;

    // However long the read, a folder that keeps changing is read again this often.
    static TimeSpan longestWait = TimeSpan.FromSeconds(10);

    // When the folder may next be read for a change, by Environment.TickCount64.
    long readAgainAt;

    /// <summary>
    /// How long after a read that took <paramref name="read"/> the folder is left before a
    /// change has it read again.
    /// </summary>
    internal static TimeSpan WaitAfter(TimeSpan read)
    {
        var wait = read * readsApart;
        if (wait > longestWait)
        {
            return longestWait;
        }

        return wait;
    }

    /// <summary>
    /// Notes how long reading the folder took, which sets how soon a change may have it read
    /// again. Tests call it to stand in for a folder slow to read.
    /// </summary>
    internal void ReadTook(TimeSpan read) =>
        readAgainAt = Environment.TickCount64 + (long) WaitAfter(read).TotalMilliseconds;

    static FileEntry DriveEntry(DriveInfo drive) =>
        DriveEntry(
            drive.Name,
            () =>
            {
                if (!drive.IsReady)
                {
                    return (0, 0);
                }

                return (drive.TotalSize, drive.AvailableFreeSpace);
            });

    /// <summary>
    /// A drive's row in This PC. One that can't say how big it is, gone between listing and
    /// asking, or refusing access, is listed without its size, rather than failing the whole
    /// listing.
    /// </summary>
    internal static FileEntry DriveEntry(string name, Func<(long Total, long Free)> size)
    {
        long total = 0;
        long free = 0;
        try
        {
            (total, free) = size();
        }
        catch (Exception)
        {
            // Gone meanwhile, IOException, or refusing access, UnauthorizedAccessException.
        }

        return new(name, name, true, total, default, FileAttributes.Directory, IsDrive: true, FreeSpace: free);
    }

    // How long This PC's read waits for its drives' sizes. A drive that answers later, one mapped
    // to a share that is offline or a disk that has to spin up, is listed without its size, which
    // follows once it has answered.
    static TimeSpan drivesWait = TimeSpan.FromMilliseconds(250);

    /// <param name="late">This PC's drives that had not said how big they are in time, each as
    /// it will be listed once it has.</param>
    static List<FileEntry> Enumerate(string path, bool showHidden, SystemItems? hiddenSystem, out List<Task<FileEntry>> late)
    {
        var result = new List<FileEntry>();
        late = [];
        if (Locations.IsThisPC(path))
        {
            // Asked all at once, each on its own, so a slow drive holds up only itself.
            var drives = DriveInfo.GetDrives();
            var sizing = drives
                .Select(_ => Task.Run(() => DriveEntry(_)))
                .ToArray();
            Task.WaitAll(sizing, drivesWait);
            foreach (var (drive, sized) in drives.Zip(sizing))
            {
                if (sized.IsCompletedSuccessfully)
                {
                    result.Add(sized.Result);
                    continue;
                }

                result.Add(new(drive.Name, drive.Name, true, 0, default, FileAttributes.Directory, IsDrive: true));
                late.Add(sized);
            }

            return result;
        }

        if (Locations.IsServer(path))
        {
            foreach (var (name, hidden) in Shares.List(path))
            {
                if (hidden &&
                    !showHidden)
                {
                    continue;
                }

                var attributes = FileAttributes.Directory;
                if (hidden)
                {
                    attributes |= FileAttributes.Hidden;
                }

                result.Add(new(name, Path.Join(path, name), true, 0, default, attributes, IsShare: true));
            }

            return result;
        }

        if (Zip.Split(path) is { } inArchive)
        {
            return Zip.List(inArchive, path);
        }

        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = showHidden ? default : FileAttributes.Hidden
        };

        // Listing a folder we have no rights to yields nothing rather than throwing when
        // IgnoreInaccessible is set, so probe first to surface a real error message.
        _ = Directory.EnumerateFileSystemEntries(path).Any();

        foreach (var entry in new FileSystemEnumerable<FileEntry>(path, ToEntry, options))
        {
            if (hiddenSystem != null &&
                hiddenSystem.IsSystem(entry.FullPath, entry.Attributes))
            {
                continue;
            }

            result.Add(entry);
        }

        return result;
    }

    // Made straight from what the file system reports, without a FileInfo or DirectoryInfo for
    // each on the way.
    static FileEntry ToEntry(ref FileSystemEntry entry)
    {
        var isDirectory = (entry.Attributes & FileAttributes.Directory) != 0;
        long size = 0;
        if (!isDirectory)
        {
            size = entry.Length;
        }

        return new(entry.FileName.ToString(), entry.ToFullPath(), isDirectory, size, entry.LastWriteTimeUtc.LocalDateTime, entry.Attributes);
    }

    // What git doesn't ignore in each repository searched, as Find in Files lists it, kept while
    // the filter searches, as GitCache.KeepSearchable has it: a search starts again as each
    // letter is typed, and without it every repository it went through was listed by git again,
    // a path for every file, 30 MB of them for the code folder, each time.
    IDisposable? listedKept;

    void LetGoOfListed()
    {
        listedKept?.Dispose();
        listedKept = null;
    }

    // Lets go of the search of the subfolders, and of what it found.
    void StopSearch()
    {
        search?.Cancel();
        search = null;
        searching = false;
        searchStale = false;
        foundPending = false;
        foundCapped = false;
        found = [];
        unmerged = [];
        merging = null;
        mergeGeneration++;
        Searching = Task.CompletedTask;
    }

    // Searches the subfolders for what the filter matches, from the start. A view nobody can
    // see searches once it shows.
    void SearchAgain()
    {
        StopSearch();
        if (IsSearch)
        {
            if (showing)
            {
                listedKept ??= GitCache.KeepSearchable();
                var cancel = new CancelSource();
                search = cancel;
                searching = true;
                Searching = SearchAsync(cancel.Token);
            }
            else
            {
                searchStale = true;
            }
        }
        else
        {
            LetGoOfListed();
        }

        UpdateEmptyText();
        QueueStatusChanged();
    }

    async Task SearchAsync(Cancel cancel)
    {
        var root = CurrentPath;
        var pattern = filter;
        var showHidden = settings.ShowHidden;
        var includeIgnored = settings.SearchIgnored;
        var hiddenSystem = settings.HiddenSystemItems();
        var sort = (sortColumn, sortAscending);

        // Reported on the UI thread, each in turn, and all of them before the search ends here.
        // Each is merged into what was found off the UI thread, which then only gives the list
        // its rows. How long that took sets how long the search holds the next.
        var pace = new SearchPace();
        var progress = new Progress<FoundBatch>(batch => AddFound(batch, pace, cancel));
        var cells = gitCells;
        var most = MostFound;
        var capped = false;
        try
        {
            await Task.Delay(SearchDelay, cancel);
            var searched = Task.Run(() => SearchSubfolders(root, pattern, showHidden, includeIgnored, hiddenSystem, sort, cells, most, progress, pace, cancel), cancel);

            // After what it reported, which waits its turn on the UI thread, even if it is done by
            // now, which an await alone goes straight on from, ahead of all of it.
            capped = await searched.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    SecurityException)
        {
            // The folder went, or a subfolder could not be read part way through. What was
            // found before that stays.
        }
        catch (Exception exception)
        {
            // Not the folder: Lode's own. Reported here, as nothing awaits the search, and what
            // was found before it stays.
            IssueLauncher.LaunchForException("Search failed", exception);
        }

        if (cancel.IsCancellationRequested ||
            IsDisposed)
        {
            return;
        }

        // Everything the search sent is shown before it is said to be done.
        while (merging is { } pending)
        {
            await pending;
            if (cancel.IsCancellationRequested ||
                IsDisposed)
            {
                return;
            }
        }

        searching = false;
        foundCapped = capped;
        UpdateEmptyText();
        QueueStatusChanged();
    }

    /// <summary>
    /// Some of what the search found, and the order it was put in, which is the list's when the
    /// search started.
    /// </summary>
    sealed record FoundBatch(List<FileEntry> Entries, (int Column, bool Ascending) Sort);

    /// <summary>
    /// How long a search holds what it finds before handing it over: <see cref="searchBatch"/>,
    /// or, once showing what was found has come to take long, as a folder's reads go
    /// (<see cref="WaitAfter"/>), so the window spends no more than a tenth of its time on it.
    /// Set on the UI thread, read on the search's.
    /// </summary>
    internal sealed class SearchPace
    {
        long holdTicks = searchBatch.Ticks;

        public TimeSpan Hold =>
            TimeSpan.FromTicks(Interlocked.Read(ref holdTicks));

        public void Shown(TimeSpan took)
        {
            var hold = WaitAfter(took);
            if (hold < searchBatch)
            {
                hold = searchBatch;
            }

            Interlocked.Exchange(ref holdTicks, hold.Ticks);
        }
    }

    // On the UI thread. Merged with the others sent meanwhile, once the merge under way is done.
    void AddFound(FoundBatch batch, SearchPace pace, Cancel cancel)
    {
        if (cancel.IsCancellationRequested ||
            IsDisposed)
        {
            return;
        }

        unmerged.Add(batch);
        if (merging != null)
        {
            return;
        }

        // A merge of little may be done by the time it returns, and has then said so itself,
        // before this could keep it. Kept after that, it would never be let go of: nothing sent
        // later would be merged, and the search, waiting for a merge already over, never end.
        var merge = MergeFound(pace, mergeGeneration, cancel);
        if (!merge.IsCompleted)
        {
            merging = merge;
        }
    }

    /// <summary>
    /// What a merge off the UI thread made: everything found, and the list's rows, the folder's
    /// own matches among it.
    /// </summary>
    sealed record MergedFound(List<FileEntry> Found, List<FileEntry> Visible);

    // Merges what the search sent into what it found, and that with the folder's own matches,
    // off the UI thread, which then only gives the list its rows. What it merges is never changed
    // where it is, only replaced: replaced meanwhile, by a rename, a delete or a sort, the merge
    // is of what was, and is made again of what is.
    async Task MergeFound(SearchPace pace, int generation, Cancel cancel)
    {
        try
        {
            while (unmerged.Count > 0)
            {
                var batches = unmerged;
                unmerged = [];
                var column = sortColumn;
                var ascending = sortAscending;
                var cells = gitCells;
                var before = found;
                var beforeSort = foundSort;
                var beforeEntries = entries;
                var beforeEdits = entryEdits;
                var beforeFilter = filter;
                var own = OwnMatches(beforeFilter);
                var ownSorted = entriesSort == (column, ascending);
                var merged = await Task.Run(
                    () => MergeBatches(before, beforeSort == (column, ascending), batches, own, ownSorted, column, ascending, cells),
                    cancel);
                if (cancel.IsCancellationRequested ||
                    IsDisposed ||
                    generation != mergeGeneration)
                {
                    return;
                }

                if (!ReferenceEquals(found, before) ||
                    foundSort != beforeSort ||
                    !ReferenceEquals(entries, beforeEntries) ||
                    entryEdits != beforeEdits ||
                    !ReferenceEquals(gitCells, cells) ||
                    filter != beforeFilter ||
                    (sortColumn, sortAscending) != (column, ascending))
                {
                    unmerged.InsertRange(0, batches);
                    continue;
                }

                found = merged.Found;
                foundSort = (column, ascending);
                var started = Stopwatch.GetTimestamp();
                ShowFound(merged.Visible);
                pace.Shown(Stopwatch.GetElapsedTime(started));
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (generation == mergeGeneration)
            {
                merging = null;
            }
        }
    }

    // Off the UI thread: none of what it is given is changed, only read.
    static MergedFound MergeBatches(
        List<FileEntry> found,
        bool foundSorted,
        List<FoundBatch> batches,
        List<FileEntry> own,
        bool ownSorted,
        int column,
        bool ascending,
        GitCells cells)
    {
        var compare = Order(column, ascending, cells);
        var all = found;
        if (!foundSorted)
        {
            all = [.. all];
            SortEntries(all, column, ascending, cells);
        }

        var batch = batches[0].Entries;
        if (batches.Count > 1 ||
            batches[0].Sort != (column, ascending))
        {
            batch = [.. batches.SelectMany(_ => _.Entries)];
            SortEntries(batch, column, ascending, cells);
        }

        all = Merge(all, batch, compare);
        if (!ownSorted)
        {
            SortEntries(own, column, ascending, cells);
        }

        return new(all, Merge(own, all, compare));
    }

    // Shows what the search has found, unless a name is being edited, which a new set of rows
    // would end: then once the edit is over. Given the rows when they are merged already.
    void ShowFound(List<FileEntry>? visible = null)
    {
        if (editing)
        {
            foundPending = true;
            return;
        }

        foundPending = false;
        Populate(true, visible);
    }

    // Everything beneath the folder's subfolders whose name the filter matches, reported a batch
    // at a time, each sorted. Not the folder's own items, which its entries have. Leaves out what
    // the folder's own listing would: hidden items, unless they are shown, and system ones. In a
    // repository, what git ignores too, unless told not to, as Find in Files does: an ignored
    // folder, bin or node_modules say, isn't gone into at all. Never .git, nor what other version
    // control keeps for itself. Stops once it has found the most it may, and says whether it did.
    static bool SearchSubfolders(
        string root,
        string pattern,
        bool showHidden,
        bool includeIgnored,
        SystemItems? hiddenSystem,
        (int Column, bool Ascending) sort,
        GitCells cells,
        int most,
        IProgress<FoundBatch> progress,
        SearchPace pace,
        Cancel cancel)
    {
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true,
            AttributesToSkip = showHidden ? default : FileAttributes.Hidden
        };
        var batch = new List<FileEntry>();
        var sent = Stopwatch.GetTimestamp();
        var count = 0;

        void Send()
        {
            SortEntries(batch, sort.Column, sort.Ascending, cells);
            progress.Report(new(batch, sort));
            batch = [];
            sent = Stopwatch.GetTimestamp();
        }

        // Stopped once the most that may be found has been: the repositories the walk was yet to
        // come to were listed all the same, git running for each, for nothing. Not disposed, as a
        // listing still stopping may yet ask after it.
        var walking = CancelSource.CreateLinkedTokenSource(cancel);
        var listingCancel = walking.Token;

        // What git doesn't ignore in a repository, as Find in Files lists it, kept until the
        // repository changes. Null where git couldn't list it, which is searched whole.
        GitScope? ScopeOf(string top) =>
            GitCache.Searchable(top, () => GitScope.List(top, listingCancel));

        // A repository is listed from when the walk comes to it, several at once, not when it
        // is gone into: listing starts git, and one after another, a folder of repositories
        // was a wait on each in turn.
        var listers = new SemaphoreSlim(Math.Clamp(Environment.ProcessorCount, 2, 8));

        async Task<GitScope?> ListSoon(string top)
        {
            await listers.WaitAsync(listingCancel);
            try
            {
                return await Task.Run(() => ScopeOf(top), listingCancel);
            }
            finally
            {
                listers.Release();
            }
        }

        // A folder still to go through, and what git doesn't ignore where it is: null for all.
        // A repository of its own is being listed.
        var stack = new Stack<(string Folder, GitScope? Scope, Task<GitScope?>? Listing)>();
        GitScope? rootScope = null;
        if (!includeIgnored &&
            SearchWalk.RepoAbove(root) is { } top)
        {
            rootScope = ScopeOf(top);
        }

        // The folder's own items are its entries: only its subfolders are gone into. Each
        // folder's subfolders go on the stack last first, so they are gone into in the order
        // they are listed.
        PushAll(Read(root, onlyFolders: true).Select(_ => _.Subfolder).OfType<string>().ToList(), rootScope);
        while (stack.Count > 0)
        {
            var (folder, scope, listing) = stack.Pop();
            if (listing != null)
            {
                scope = listing.GetAwaiter().GetResult();
            }

            var subfolders = new List<string>();
            foreach (var (subfolder, match) in Read(folder, onlyFolders: false))
            {
                if (match != null &&
                    (scope == null || IsNotIgnored(scope, match)))
                {
                    batch.Add(match);
                    count++;
                    if (count >= most)
                    {
                        Send();
                        walking.Cancel();
                        return true;
                    }
                }

                if (subfolder != null)
                {
                    subfolders.Add(subfolder);
                }
            }

            PushAll(subfolders, scope);
        }

        if (batch.Count > 0)
        {
            Send();
        }

        return false;

        void PushAll(List<string> folders, GitScope? scope)
        {
            for (var index = folders.Count - 1; index >= 0; index--)
            {
                Push(folders[index], scope);
            }
        }

        // Gone into, unless git ignores it. A repository of its own is gone into by what it
        // doesn't ignore.
        void Push(string folder, GitScope? scope)
        {
            if (scope != null &&
                !scope.AllowsFolder(folder))
            {
                return;
            }

            Task<GitScope?>? listing = null;
            if (!includeIgnored &&
                SearchWalk.IsRepo(folder))
            {
                listing = ListSoon(folder);
            }

            stack.Push((folder, scope, listing));
        }

        // What a folder holds that is searched: its subfolders to go into, and what matches.
        IEnumerable<(string? Subfolder, FileEntry? Match)> Read(string folder, bool onlyFolders)
        {
            var items = new FileSystemEnumerable<(string? Subfolder, FileEntry? Match)>(
                folder,
                (ref entry) =>
                {
                    string? subfolder = null;
                    if (entry.IsDirectory &&
                        SearchWalk.CanSearch(ref entry, hiddenSystem))
                    {
                        subfolder = entry.ToFullPath();
                    }

                    FileEntry? match = null;
                    if (!onlyFolders &&
                        Matches(pattern, entry.FileName) &&
                        !SearchWalk.IsSystem(ref entry, hiddenSystem))
                    {
                        match = ToEntry(ref entry);
                    }

                    return (subfolder, match);
                },
                options)
            {
                // Asked of every item, matching or not, so it is where the search notices it has
                // been let go of, and sends what it has found once it has been holding it a while.
                ShouldIncludePredicate = (ref entry) =>
                {
                    cancel.ThrowIfCancellationRequested();
                    if (batch.Count > 0 &&
                        Stopwatch.GetElapsedTime(sent) >= pace.Hold)
                    {
                        Send();
                    }

                    if (entry.IsDirectory)
                    {
                        return !SearchWalk.IsVersionControl(entry.FileName);
                    }

                    return !onlyFolders &&
                           Matches(pattern, entry.FileName);
                }
            };
            try
            {
                return items.ToList();
            }
            catch (IOException)
            {
                // The folder went while it was being searched, or its drive did.
                return [];
            }
        }
    }

    // Whether git doesn't ignore what matched. A folder with nothing in it git lists, an empty
    // one say, isn't ignored for that.
    static bool IsNotIgnored(GitScope scope, FileEntry match)
    {
        if (match.IsDirectory)
        {
            return scope.AllowsFolder(match.FullPath);
        }

        return scope.HasFile(match.FullPath);
    }

    // Whether the filter matches a name: by its wildcards, where it has any, and otherwise by
    // being anywhere in the name.
    static bool Matches(string filter, CharSpan name)
    {
        if (filter.AsSpan().IndexOfAny('*', '?') >= 0)
        {
            return FileSystemName.MatchesSimpleExpression(filter, name);
        }

        return name.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    // Two lists in the same order, as one, still in it, what compare has as equal the first's
    // first. One much the shorter, as the folder's own matches are beside a hundred thousand
    // found, or a batch found beside all found before it, has each of its items placed by
    // halving the other: gone through side by side, every one found was compared, each a call
    // into Windows, on the UI thread at every reread of the folder.
    internal static List<FileEntry> Merge(List<FileEntry> first, List<FileEntry> second, Comparison<FileEntry> compare)
    {
        if (IsMuchShorter(first, second))
        {
            return PlaceEach(first, second, compare, placedFirst: true);
        }

        if (IsMuchShorter(second, first))
        {
            return PlaceEach(second, first, compare, placedFirst: false);
        }

        var merged = new List<FileEntry>(first.Count + second.Count);
        var firstIndex = 0;
        var secondIndex = 0;
        while (firstIndex < first.Count &&
               secondIndex < second.Count)
        {
            if (compare(second[secondIndex], first[firstIndex]) < 0)
            {
                merged.Add(second[secondIndex++]);
            }
            else
            {
                merged.Add(first[firstIndex++]);
            }
        }

        merged.AddRange(first.Skip(firstIndex));
        merged.AddRange(second.Skip(secondIndex));
        return merged;
    }

    // Whether each of shorter placed by halving longer takes fewer comparisons than going
    // through both side by side.
    static bool IsMuchShorter(List<FileEntry> shorter, List<FileEntry> longer) =>
        (long) shorter.Count * (BitOperations.Log2((uint) longer.Count) + 1) < longer.Count;

    // Each of placed put among the others where they are in order, found by halving from where
    // the one before it went: before those of the others equal to it where placed is the first
    // list, after them where it is the second, as Merge has the first's first.
    static List<FileEntry> PlaceEach(List<FileEntry> placed, List<FileEntry> others, Comparison<FileEntry> compare, bool placedFirst)
    {
        var merged = new List<FileEntry>(placed.Count + others.Count);
        var all = CollectionsMarshal.AsSpan(others);
        var from = 0;
        foreach (var entry in placed)
        {
            var at = AfterThoseBefore(others, from, entry, compare, placedFirst);
            merged.AddRange(all[from..at]);
            merged.Add(entry);
            from = at;
        }

        merged.AddRange(all[from..]);
        return merged;
    }

    // Where in others, from start on, entry goes: after each that compare puts before it, and
    // after each equal to it too, unless entry is of the first list.
    static int AfterThoseBefore(List<FileEntry> others, int start, FileEntry entry, Comparison<FileEntry> compare, bool entryFirst)
    {
        var low = start;
        var high = others.Count;
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            var order = compare(others[middle], entry);
            if (order < 0 ||
                (order == 0 && !entryFirst))
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // Sorted the other way by the same column is the same order backwards, the folders still
    // above the files: turned round, rather than sorted again, which for a folder of a hundred
    // thousand is over a million comparisons, each a call into Windows.
    static void TurnRound(List<FileEntry> sorted)
    {
        var files = sorted.FindIndex(_ => !_.IsDirectory);
        if (files < 0)
        {
            files = sorted.Count;
        }

        sorted.Reverse(0, files);
        sorted.Reverse(files, sorted.Count - files);
    }

    // Gives the list its rows: the entries the filter matches, with what the search found, unless
    // a merge off the UI thread has made them already.
    void Populate(bool preserveState, List<FileEntry>? merged = null)
    {
        // Before sorting: hiding the column the list is sorted by sorts it by name.
        var columnsChanged = UpdateColumns();

        // Being sorted this way off the UI thread, the rows are given in the order they are in
        // until that is done, rather than sorted here too: more typed in the filter, or git
        // states arriving, would otherwise sort a folder of a hundred thousand on the UI thread,
        // which sorting off it is there to spare it.
        var sortedElsewhere = sortingTo == (sortColumn, sortAscending);

        // A large folder in another order than the list's is sorted off the UI thread from
        // here too, whatever gave the list its rows: a search started sorts by Folder, and one
        // cleared as the folder is sorted, and sorted here, a folder of a hundred thousand had
        // the window not answering as the first letter was typed, and as the last was deleted.
        if (!sortedElsewhere &&
            SortsOffThread())
        {
            _ = SortThenPopulate();
            sortedElsewhere = true;
        }

        if (entriesSort == (sortColumn, !sortAscending) &&
            sortColumn != folderColumn)
        {
            TurnRound(entries);
            entriesSort = (sortColumn, sortAscending);
        }
        else if (entriesSort != (sortColumn, sortAscending) &&
                 !sortedElsewhere)
        {
            SortEntries(entries, sortColumn, sortAscending, gitCells);
            entriesSort = (sortColumn, sortAscending);
        }

        // By Folder, the levels stay in order the other way round, so it is sorted again.
        if (foundSort == (sortColumn, !sortAscending) &&
            sortColumn != folderColumn)
        {
            // A new list, not the one a merge may be reading.
            found = [.. found];
            TurnRound(found);
            foundSort = (sortColumn, sortAscending);
        }
        else if (foundSort != (sortColumn, sortAscending) &&
                 !sortedElsewhere)
        {
            found = [.. found];
            SortEntries(found, sortColumn, sortAscending, gitCells);
            foundSort = (sortColumn, sortAscending);
        }

        // In order already, as what it is taken from is.
        List<FileEntry> visible;
        if (merged != null &&
            !columnsChanged)
        {
            visible = merged;
            filtered = (entries, found, filter, sortColumn, sortAscending, gitCells, entryEdits, merged);
        }
        else
        {
            visible = ApplyFilter();
        }

        // Whatever is shown now is for the filter and the search as they are.
        var sameFilterAndSearch = filter == rowsFilter &&
                                  mergeGeneration == rowsSearch;
        rowsFilter = filter;
        rowsSearch = mergeGeneration;

        if (preserveState &&
            pendingRename == null &&
            pendingSelection == null &&
            !columnsChanged &&
            (ReferenceEquals(visible, displayed) ||
             visible.SequenceEqual(displayed)))
        {
            if (rowsStale)
            {
                rowsStale = false;
                rows.Clear();
                list.Invalidate();
            }

            list.SetSortArrow(SortArrowColumn, sortAscending);
            QueueStatusChanged();
            return;
        }

        var selected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? focused = null;
        var topIndex = -1;

        // Where the item focused was, should it have gone, and whether it was selected.
        var focusedWas = -1;
        var focusedSelected = false;

        // The entries selected and focused, to find in the new rows by their order.
        List<FileEntry>? probes = null;
        if (preserveState)
        {
            probes = SelectedEntries();
            foreach (var entry in probes)
            {
                selected.Add(entry.FullPath);
            }

            if (list.FocusedItem is {Tag: FileEntry focusedEntry} focusedItem)
            {
                focused = focusedEntry.FullPath;
                focusedSelected = selected.Contains(focused);
                if (!focusedSelected)
                {
                    probes.Add(focusedEntry);
                }

                // Missing from rows made again for another filter, or for a search started
                // again, as Refresh starts it, the item may well be there, left out or not
                // found again yet: then nothing takes its place.
                if (sameFilterAndSearch)
                {
                    focusedWas = focusedItem.Index;
                }
            }

            topIndex = FirstShown();
        }
        else if (remembered is { } kept)
        {
            // The folder was let go while nobody was looking, and has been read again.
            selected = kept.Selected;
            focused = kept.Focused;
            topIndex = kept.TopIndex;
        }

        remembered = null;

        var reveal = pendingSelection ?? (pendingRename == null ? null : [pendingRename]);
        if (reveal != null)
        {
            selected.Clear();
            selected.UnionWith(reveal);
            focused = reveal[0];
            topIndex = -1;
            probes = null;
            focusedWas = -1;
        }

        pendingSelection = null;

        using (list.SuspendPainting())
        {
            SetColumnText(dateColumn, IsThisPC ? "Free space" : "Date modified");
            SetColumnText(sizeColumn, IsThisPC ? "Total size" : "Size");
            ShowRows(visible);
            Restore(selected, focused, probes, focusedWas, focusedSelected);

            if (topIndex > 0 &&
                visible.Count > 0)
            {
                ShowFirst(Math.Min(topIndex, visible.Count - 1));
            }
        }

        list.SetSortArrow(SortArrowColumn, sortAscending);

        if (reveal != null)
        {
            list.FocusedItem?.EnsureVisible();
        }

        if (pendingRename != null)
        {
            var renameTarget = list.FocusedItem;
            var found = Locations.Same((renameTarget?.Tag as FileEntry)?.FullPath, pendingRename);
            pendingRename = null;
            if (found)
            {
                list.Focus();
                renameTarget!.BeginEdit();
            }
        }

        QueueStatusChanged();
    }

    void SetColumnText(int column, string text)
    {
        var shown = shownColumns.IndexOf(column);
        if (shown >= 0 &&
            list.Columns[shown].Text != text)
        {
            list.Columns[shown].Text = text;
        }
    }

    int SortArrowColumn => shownColumns.IndexOf(sortColumn);

    /// <summary>
    /// The column the list is sorted by, and which way. For tests.
    /// </summary>
    internal (int Column, bool Ascending) Sort => (sortColumn, sortAscending);

    string ColumnTitle(int column)
    {
        var definition = columnDefinitions[column];
        if (IsThisPC)
        {
            return definition.ThisPCTitle;
        }

        return definition.Title;
    }

    // Whether a column shows: one the folder has that isn't hidden, or the one the list is sorted
    // by, which shows while it is, hidden or not, so the order can be seen for what it is.
    bool IsColumnShown(int column)
    {
        if (!IsColumnOffered(column))
        {
            return false;
        }

        if (column == sortColumn)
        {
            return true;
        }

        return !IsColumnHidden(column);
    }

    // Whether the folder has the column to show or sort by: Folder for a search alone, Git and
    // Tag only where there are repositories to say them of, Age anywhere but This PC, whose
    // drives have no date.
    bool IsColumnOffered(int column)
    {
        if (column == ageColumn &&
            IsThisPC)
        {
            return false;
        }

        if (column == folderColumn &&
            !IsSearch)
        {
            return false;
        }

        if (column == gitColumn &&
            !HasGitColumn)
        {
            return false;
        }

        if (column is tagColumn or versionColumn &&
            !HasTagColumn)
        {
            return false;
        }

        return true;
    }

    // Hidden from the header's right-click menu, which Name never is. Git inside a repository is
    // hidden unless shown there, and Age unless shown.
    bool IsColumnHidden(int column)
    {
        if (column == nameColumn)
        {
            return false;
        }

        if (column == ageColumn)
        {
            return !settings.AgeColumn;
        }

        if (column == gitColumn &&
            GitColumnForChanges)
        {
            return !settings.GitColumnInRepository;
        }

        return settings.HiddenColumns.Contains(columnDefinitions[column].Key, StringComparer.OrdinalIgnoreCase);
    }

    // Inside a repository, where the Git column says only what has become of each item, which
    // the names' colours and the marks after them say too: shown only when asked for. Not in a
    // folder in one that lists repositories as well, whose states it says.
    bool GitColumnForChanges => containingRepo != null &&
                                (repos.Count == 0 || IsSearch);

    // Git is for a folder in a repository, its items' changes, a search's from all through it
    // included, and for one listing repositories, their states. A search of that one has it
    // while the filter matches a repository listed, for the branch each is on: what it finds
    // inside the repositories has no state of its own, so a search that matches none hasn't it.
    bool HasGitColumn => containingRepo != null ||
                         (repos.Count > 0 && (!IsSearch || FilterMatchesARepo));

    // Whether the filter matches the name of a repository the folder lists, as of the filter and
    // the repositories it was worked out for. Kept, as it is asked each time a row is drawn.
    (string Filter, HashSet<string> Repos, bool Matches) repoMatch = ("", [], false);

    bool FilterMatchesARepo
    {
        get
        {
            if (repoMatch.Filter != filter ||
                !ReferenceEquals(repoMatch.Repos, repos))
            {
                var matches = repos.Any(_ => Matches(filter, Path.GetFileName(_.AsSpan())));
                repoMatch = (filter, repos, matches);
            }

            return repoMatch.Matches;
        }
    }

    // Tag and Version are for a folder listing repositories alone: in a repository, the files and folders
    // have no tag of their own, and nor do the items a search finds inside the repositories.
    bool HasTagColumn => repos.Count > 0 &&
                         !IsSearch;

    // Brings the list's columns in line with the setting. True when they changed, in which case
    // every row needs building again, since a row holds a cell per column shown.
    bool UpdateColumns()
    {
        var wanted = Enumerable.Range(0, columnDefinitions.Length)
            .Where(IsColumnShown)
            .ToList();
        if (wanted.SequenceEqual(shownColumns))
        {
            return false;
        }

        // The list can ask for a row at any time, and a row must have a cell for every column the
        // list has. So the columns go first, then the rows made for them are forgotten and made
        // from here on for the columns wanted, and only then are those added.
        list.Columns.Clear();
        shownColumns = wanted;
        rows.Clear();
        ageTimer.Enabled = wanted.Contains(ageColumn);
        foreach (var column in wanted)
        {
            list.Columns.Add(ColumnTitle(column), WidthOf(column), columnDefinitions[column].Alignment);
        }

        // Sorted by a column taken away, Folder as a search ends say, the list goes back to how
        // its folder is sorted, or by Name if that is the column gone.
        if (!shownColumns.Contains(sortColumn))
        {
            (sortColumn, sortAscending) = SortOfFolder();
        }

        return true;
    }

    // While Age shows, its rows are made again each minute, so the ages go on being right, rather
    // than as they were when the rows were made. The order they are in doesn't change with time.
    Timer ageTimer = new()
    {
        Interval = 60_000
    };

    void AgeTick()
    {
        rows.Clear();
        list.Invalidate();
    }

    // How wide a column is, in pixels at the list's scale: as the user last sized it, in any
    // view, or as it is built.
    int WidthOf(int column)
    {
        var definition = columnDefinitions[column];
        if (!settings.ColumnWidths.TryGetValue(definition.Key, out var width))
        {
            width = definition.Width;
        }

        return LogicalToDeviceUnits(width);
    }

    /// <summary>
    /// Brings the columns' widths in line with the settings, as another view has sized one.
    /// </summary>
    public void RefreshColumnWidths()
    {
        for (var index = 0; index < shownColumns.Count; index++)
        {
            var width = WidthOf(shownColumns[index]);
            if (list.Columns[index].Width != width)
            {
                list.Columns[index].Width = width;
            }
        }
    }

    // On a monitor at another scale, the same widths, at that scale.
    protected override void OnDpiChangedAfterParent(EventArgs args)
    {
        base.OnDpiChangedAfterParent(args);
        RefreshColumnWidths();
    }

    // A column the user sized, by where it is among those shown: as wide in every view from now
    // on, and the next time Lode starts. Kept at 100% scale, so it is as wide on any monitor.
    void KeepWidth(int shown, int width)
    {
        if (shown < 0 ||
            shown >= shownColumns.Count)
        {
            return;
        }

        var key = columnDefinitions[shownColumns[shown]].Key;
        settings.ColumnWidths[key] = (int) Math.Round(width * 96.0 / DeviceDpi);
        ColumnWidthsChanged?.Invoke(this);
    }

    // How the folder open was last sorted, by a column it has, hidden or not, which then shows:
    // by Name, A to Z, unless it was sorted otherwise.
    (int Column, bool Ascending) SortOfFolder()
    {
        if (settings.SortOf(CurrentPath) is { } sort)
        {
            var column = Array.FindIndex(columnDefinitions, _ => _.Key == sort.Column);
            if (column >= 0 &&
                IsColumnOffered(column))
            {
                return (column, sort.Ascending);
            }
        }

        return (nameColumn, true);
    }

    /// <summary>
    /// The titles of the columns shown, in order. For tests.
    /// </summary>
    internal IEnumerable<string> ColumnTitles =>
        list.Columns.Cast<ColumnHeader>().Select(_ => _.Text);

    /// <summary>
    /// The first row's cells, one per column shown. For tests.
    /// </summary>
    internal IEnumerable<string> FirstRowCells
    {
        get
        {
            if (displayed.Count == 0)
            {
                return [];
            }

            return RowCells(0);
        }
    }

    /// <summary>
    /// A row's cells, by where it is in what is displayed, one per column shown. For tests.
    /// </summary>
    internal List<string> RowCells(int index) =>
        Row(index).SubItems
            .Cast<ListViewItem.ListViewSubItem>()
            .Select(_ => _.Text)
            .ToList();

    /// <summary>
    /// The colour of a row's cell, by where the row is in what is displayed and where the column
    /// is among those shown. For tests.
    /// </summary>
    internal Color CellColor(int index, int shown) =>
        Row(index).SubItems[shown].ForeColor;

    /// <summary>
    /// The mark after a row's name, by where the row is in what is displayed, or "" for none.
    /// For tests.
    /// </summary>
    internal string MarkOf(int index) =>
        NameMark(index)?.Text ?? "";

    /// <summary>
    /// The image a row shows, by where it is in what is displayed, as an index into the lists'
    /// shared images. For tests.
    /// </summary>
    internal int RowIcon(int index) =>
        Row(index).ImageIndex;

    // A row's cells for the columns shown, from one for every column.
    string[] ShownCells(string[] cells)
    {
        // Every column, which are in order: the cells as they are.
        if (shownColumns.Count == cells.Length)
        {
            return cells;
        }

        var shown = new string[shownColumns.Count];
        for (var index = 0; index < shown.Length; index++)
        {
            shown[index] = cells[shownColumns[index]];
        }

        return shown;
    }

    /// <summary>
    /// Shows or hides a column in every view. Name cannot be hidden. Hidden, the column still
    /// shows in a view sorted by it, for as long as it is.
    /// </summary>
    internal void SetColumnShown(int column, bool shown)
    {
        if (column == nameColumn ||
            IsColumnHidden(column) != shown)
        {
            return;
        }

        // Hidden while the list is sorted by it, which would keep it showing: sorted by Name
        // instead, as the folder is from then on.
        if (!shown &&
            column == sortColumn)
        {
            sortColumn = nameColumn;
            sortAscending = true;
            if (column != folderColumn)
            {
                settings.SetSort(CurrentPath, columnDefinitions[nameColumn].Key, true);
            }
        }

        if (column == gitColumn &&
            GitColumnForChanges)
        {
            settings.GitColumnInRepository = shown;
            RefreshColumns();
            ColumnsChanged?.Invoke();
            return;
        }

        if (column == ageColumn)
        {
            settings.AgeColumn = shown;
            RefreshColumns();
            ColumnsChanged?.Invoke();
            return;
        }

        var key = columnDefinitions[column].Key;
        settings.HiddenColumns.RemoveAll(_ => string.Equals(_, key, StringComparison.OrdinalIgnoreCase));
        if (!shown)
        {
            settings.HiddenColumns.Add(key);
        }

        RefreshColumns();
        ColumnsChanged?.Invoke();
    }

    /// <summary>
    /// Applies the hidden columns setting, rebuilding the rows from what is already listed.
    /// </summary>
    public void RefreshColumns()
    {
        // A folder not read yet has no rows to rebuild, and may have an item waiting to be
        // selected once it is. Its columns are brought in line when it is read.
        if (stale &&
            entries.Count == 0)
        {
            return;
        }

        Populate(true);

        // Git, Tag or Version shown again: the repositories' states weren't read while all were hidden.
        if (ShowsRepoColumn &&
            repos.Any(_ => !gitStates.ContainsKey(_)))
        {
            ReadGitState();
        }
    }

    /// <summary>
    /// The header's right-click menu, as Explorer's: size the column clicked, or all of them,
    /// to fit, then a tick for each column, to hide or show it. Name cannot be hidden.
    /// </summary>
    internal ContextMenuStrip HeaderMenu(int clickedColumn)
    {
        var menu = new ExplorerMenu();
        menu.Items.Add(
            new ToolStripMenuItem("Size column to fit", null, (_, _) => SizeColumnToFit(clickedColumn))
            {
                Enabled = clickedColumn >= 0
            });
        menu.Items.Add(
            "Size all columns to fit",
            null,
            (_, _) =>
            {
                for (var index = 0; index < shownColumns.Count; index++)
                {
                    SizeColumnToFit(index);
                }
            });
        menu.Items.Add(new ToolStripSeparator());
        for (var column = 0; column < columnDefinitions.Length; column++)
        {
            // Hidden or shown only while there is a search, or are repositories, to show it for.
            if (!IsColumnOffered(column))
            {
                continue;
            }

            // Ticked as hidden or not, whether or not it shows for now as the list is sorted by it.
            var current = column;
            var shown = !IsColumnHidden(column);
            menu.Items.Add(
                new ToolStripMenuItem(ColumnTitle(column), null, (_, _) => SetColumnShown(current, !shown))
                {
                    Checked = shown,
                    Enabled = column != nameColumn
                });
        }

        return menu;
    }

    void ShowHeaderMenu(Point screen)
    {
        var menu = HeaderMenu(list.HeaderColumnAt(screen));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(list, list.PointToClient(screen));
    }

    // While the list measures a column: the row it is given, whichever it asks for.
    ListViewItem? fitting;

    /// <summary>
    /// Sizes a column to fit its header and the widest of its cells in the whole folder, as
    /// Explorer's Size Column to Fit does. The list measures the rows it asks for, which are only
    /// those on screen. So the widest cell is found here, and for as long as the list is
    /// measuring, every row it asks for has that in the column. Every view then has it that wide.
    /// </summary>
    void SizeColumnToFit(int shown)
    {
        var cells = new string[shownColumns.Count];
        Array.Fill(cells, "");
        cells[shown] = WidestCell(shownColumns[shown]);
        fitting = new(cells);
        try
        {
            list.SizeColumnToFit(shown);
        }
        finally
        {
            fitting = null;

            // Anything drawn meanwhile showed the row being measured.
            list.Invalidate();
        }

        KeepWidth(shown, list.Columns[shown].Width);
    }

    // The text of the widest cell a column has, in any row.
    string WidestCell(int column)
    {
        var widest = "";
        var widestWidth = 0;

        // Dates, types and sizes repeat. Each is measured once.
        var measured = new HashSet<string>();
        var measure = new ShellListView.TextMeasure(list);
        foreach (var entry in displayed)
        {
            var text = entry.IsDrive ? DriveCell(entry, column) : Cell(entry, column);
            if (!measured.Add(text))
            {
                continue;
            }

            var width = measure.Width(text);
            if (width > widestWidth)
            {
                widestWidth = width;
                widest = text;
            }
        }

        return widest;
    }

    /// <summary>
    /// How wide a column is, by where it is among those shown. For tests.
    /// </summary>
    internal int ColumnWidth(int shown) =>
        list.Columns[shown].Width;

    // A drive's cells, one for every column, and its icon, as the shell describes it. A drive is
    // described off the UI thread, and its row made again once it has been.
    (string[] Cells, int Icon) DescribeDrive(FileEntry entry)
    {
        var (displayName, typeName, icon) = ShellIcons.DescribeDrive(entry.FullPath, DriveDescribed);
        string[] cells =
        [
            displayName,
            "",
            "",
            "",
            "",
            DriveSize(entry, entry.FreeSpace),
            "",
            typeName,
            DriveSize(entry, entry.Size)
        ];
        return (cells, icon);
    }

    // What a drive shows in a column, asking the shell only for the columns it names: sizing
    // the size columns to fit asks nothing of it.
    string DriveCell(FileEntry entry, int column)
    {
        switch (column)
        {
            case folderColumn:
            case gitColumn:
            case tagColumn:
            case versionColumn:
            case ageColumn:
                return "";
            case dateColumn:
                return DriveSize(entry, entry.FreeSpace);
            case sizeColumn:
                return DriveSize(entry, entry.Size);
        }

        return DescribeDrive(entry).Cells[column];
    }

    // Nothing for a drive that has not said how big it is.
    static string DriveSize(FileEntry entry, long size)
    {
        if (entry.Size > 0)
        {
            return Formatting.Size(size);
        }

        return "";
    }

    // An item's icon in the system image list, and the overlay drawn over it. A shortcut's icon
    // is what it points at, with the shell's arrow over it, as Explorer has it. A file promoted
    // to a repository's root is as good as a shortcut to it, so has the arrow too. In a zip there
    // is no file to read for one, so each has its type's. One whose own icon isn't read yet has
    // its type's until it is, when known is called.
    static (int Icon, int Overlay) IconOf(FileEntry entry, Action known)
    {
        if (entry.InArchive)
        {
            return (ShellIcons.GetTypeIcon(entry.Name, entry.IsDirectory), 0);
        }

        var overlay = ShellIcons.ShortcutOverlay;
        if (!entry.Promoted)
        {
            overlay = ShellIcons.GetOverlay(entry.FullPath, entry.IsDirectory);
        }

        return (ShellIcons.GetIcon(entry.FullPath, entry.IsDirectory, entry.Modified, known), overlay);
    }

    // Programs' and shortcuts' own icons arrive one by one, read off the UI thread as their
    // rows are first made. The rows are made again for them once, after as many as have come.
    bool fileIconsArriving;

    void FileIconKnown()
    {
        if (IsDisposed ||
            fileIconsArriving)
        {
            return;
        }

        // Without a window yet, nothing has been drawn: the rows are made with it as they are.
        if (!IsHandleCreated)
        {
            rows.Clear();
            return;
        }

        fileIconsArriving = true;
        BeginInvoke(() =>
        {
            fileIconsArriving = false;
            rows.Clear();
            list.Invalidate();
        });
    }

    // Something cut, or pasted, here or in Explorer: the rows are drawn again, as dimmed or not.
    void OnCutChanged()
    {
        if (IsDisposed ||
            !IsHandleCreated)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(OnCutChanged);
            return;
        }

        list.Invalidate();
    }

    void DriveDescribed()
    {
        if (IsDisposed ||
            !IsThisPC)
        {
            return;
        }

        rows.Clear();
        list.Invalidate();
    }

    // What a file or folder shows in a column.
    string Cell(FileEntry entry, int column)
    {
        switch (column)
        {
            case nameColumn:
                return DisplayName(entry);
            case folderColumn:
                return FolderCell(entry);
            case dateColumn:
                // A share has no date of its own.
                if (entry.Modified == default)
                {
                    return "";
                }

                return Formatting.Modified(entry.Modified);
            case ageColumn:
                if (entry.Modified == default)
                {
                    return "";
                }

                return Formatting.Age(entry.Modified);
            case typeColumn:
                return ShellIcons.GetTypeName(entry.FullPath, entry.IsDirectory);
            case gitColumn:
                return gitCells.Text(entry);
            case tagColumn:
                return gitCells.Tag(entry);
            case versionColumn:
                return gitCells.Version(entry);
        }

        if (entry.IsDirectory)
        {
            return "";
        }

        return Formatting.Kilobytes(entry.Size);
    }

    // Where a search found an item: its folder, from the one open. Nothing for an item in the
    // folder open itself.
    string FolderCell(FileEntry entry)
    {
        var folder = entry.Folder;
        if (folder.Length == 0 ||
            Locations.Same(folder, CurrentPath))
        {
            return "";
        }

        return Path.GetRelativePath(CurrentPath, folder);
    }

    ListViewItem CreateItem(FileEntry entry)
    {
        if (entry.IsDrive)
        {
            var (driveCells, driveIcon) = DescribeDrive(entry);
            var drive = new ListViewItem(ShownCells(driveCells), RowImage(entry, driveIcon, 0))
            {
                Tag = entry
            };
            ColorDetails(drive, ExplorerStyle.SecondaryText);
            return drive;
        }

        string[] cells =
        [
            Cell(entry, nameColumn),
            Cell(entry, gitColumn),
            Cell(entry, tagColumn),
            Cell(entry, versionColumn),
            Cell(entry, folderColumn),
            Cell(entry, dateColumn),
            Cell(entry, ageColumn),
            Cell(entry, typeColumn),
            Cell(entry, sizeColumn)
        ];
        var (shellIcon, overlay) = IconOf(entry, FileIconKnown);
        var item = new ListViewItem(ShownCells(cells), RowImage(entry, shellIcon, overlay))
        {
            Tag = entry
        };
        if (entry.IsHidden)
        {
            item.ForeColor = SystemColors.GrayText;
            ColorDetails(item, SystemColors.GrayText);
        }
        else
        {
            ColorDetails(item, ExplorerStyle.SecondaryText);
        }

        ColorChange(item, entry);
        return item;
    }

    // What has become of a file in a repository, in the colour for it, hidden or not: amber,
    // green or red stands out from the gray beside it, as the change is what to see first. On its
    // name, as an editor colours a changed file's, and in the Git column where that shows.
    void ColorChange(ListViewItem item, FileEntry entry)
    {
        if (gitCells.Change(entry) is not { } change)
        {
            return;
        }

        var color = ExplorerStyle.ChangeColor(change);
        item.ForeColor = color;
        var shown = shownColumns.IndexOf(gitColumn);
        if (shown >= 0)
        {
            item.SubItems[shown].ForeColor = color;
        }
    }

    // After a changed item's name, where the Git column doesn't show, its letter, or how many
    // changes a folder holds, in the name's colour: so the change is told by more than colour.
    // Large icons shows no columns, so has the mark always.
    ShellListView.NameMark? NameMark(int index)
    {
        if (fitting != null ||
            index >= displayed.Count ||
            (!largeIcons && IsColumnShown(gitColumn)))
        {
            return null;
        }

        var entry = displayed[index];
        if (gitCells.Mark(entry) is not { } mark ||
            gitCells.Change(entry) is not { } change)
        {
            return null;
        }

        return new(Row(index).Text, mark, ExplorerStyle.ChangeColor(change));
    }

    // Every column but the name, which is always the first, in gray, as Explorer has them: read
    // after the name, if at all.
    static void ColorDetails(ListViewItem item, Color color)
    {
        item.UseItemStyleForSubItems = false;
        for (var index = 1; index < item.SubItems.Count; index++)
        {
            item.SubItems[index].ForeColor = color;
        }
    }

    // What the list shows: the entries, or those the filter matches, with what the search of the
    // subfolders has found among them. A new list, in order.
    // Made again only when any of what it is made of has changed since it last was.
    List<FileEntry> ApplyFilter()
    {
        if (filtered is { } last &&
            ReferenceEquals(last.Entries, entries) &&
            ReferenceEquals(last.Found, found) &&
            last.Filter == filter &&
            last.Column == sortColumn &&
            last.Ascending == sortAscending &&
            ReferenceEquals(last.Cells, gitCells) &&
            last.Edits == entryEdits)
        {
            return last.Visible;
        }

        var visible = Filtered();
        filtered = (entries, found, filter, sortColumn, sortAscending, gitCells, entryEdits, visible);
        return visible;
    }

    List<FileEntry> Filtered()
    {
        if (filter.Length == 0)
        {
            return [.. entries];
        }

        var matches = OwnMatches(filter);
        if (found.Count == 0)
        {
            return matches;
        }

        return Merge(matches, found, Order(sortColumn, sortAscending, gitCells));
    }

    // The folder's own items the filter matches. Not those promoted to a repository's root: the
    // search of the subfolders finds them where they are, and shows them with their folder, so
    // they would otherwise show twice.
    List<FileEntry> OwnMatches(string filter) =>
        entries
            .Where(_ => !_.Promoted &&
                        Matches(filter, _.Name))
            .ToList();

    internal static Comparison<FileEntry> Order(int column, bool ascending, GitCells? cells = null) =>
        (first, second) => Compare(first, second, column, ascending, cells);

    /// <summary>
    /// Told of each sort of the entries, or of what was found, by which column and which way, on
    /// the thread it is done on. For tests.
    /// </summary>
    internal static Action<int, bool>? Sorting;

    /// <summary>
    /// Told of each item what the Git, Tag or Version column says of it is worked out for, to sort it by.
    /// For tests.
    /// </summary>
    internal static Action<FileEntry>? MakingSortKey;

    // Sorts the entries as Order has them. By Git, Tag or Version, what the column says of each is worked
    // out once, before, rather than for both items of every comparison: for a hundred thousand,
    // two million strings made, and as many lookups, where a hundred thousand do.
    static void SortEntries(List<FileEntry> entries, int column, bool ascending, GitCells cells)
    {
        Sorting?.Invoke(column, ascending);
        if (column is not (gitColumn or tagColumn or versionColumn))
        {
            entries.Sort(Order(column, ascending, cells));
            return;
        }

        var keyed = new (FileEntry Entry, string Key)[entries.Count];
        for (var index = 0; index < keyed.Length; index++)
        {
            keyed[index] = (entries[index], SortKey(entries[index], column, cells));
        }

        Array.Sort(keyed, (first, second) => CompareByKey(first.Entry, first.Key, second.Entry, second.Key, ascending));
        for (var index = 0; index < keyed.Length; index++)
        {
            entries[index] = keyed[index].Entry;
        }
    }

    // What an item is sorted by, by Git, Tag or Version: what the column says of it.
    static string SortKey(FileEntry entry, int column, GitCells cells)
    {
        MakingSortKey?.Invoke(entry);
        if (column == gitColumn)
        {
            return cells.Text(entry);
        }

        if (column == versionColumn)
        {
            return cells.Version(entry);
        }

        return cells.Tag(entry);
    }

    // Static, with the column and direction handed in, so a folder can be sorted off the UI
    // thread as it is read. By Git, Tag or Version, by what the column says, which is handed in too.
    static int Compare(FileEntry first, FileEntry second, int column, bool ascending, GitCells? cells = null)
    {
        if (column is gitColumn or tagColumn or versionColumn)
        {
            var known = cells ?? GitCells.None;
            return CompareByKey(first, SortKey(first, column, known), second, SortKey(second, column, known), ascending);
        }

        // By Folder, by how many levels down each is, what the folder holds itself first, then
        // the folders, files and names of each level.
        if (column == folderColumn &&
            Depth(first.Folder).CompareTo(Depth(second.Folder)) is not 0 and var deeper)
        {
            if (ascending)
            {
                return deeper;
            }

            return -deeper;
        }

        // Folders stay grouped above files whichever way the column is sorted.
        if (first.IsDirectory != second.IsDirectory)
        {
            if (first.IsDirectory)
            {
                return -1;
            }

            return 1;
        }

        var result = column switch
        {
            // The level each is on is the same by now: by name, then, and by folder for the same
            // name in two folders.
            folderColumn => 0,
            dateColumn => first.IsDrive
                ? first.FreeSpace.CompareTo(second.FreeSpace)
                : first.Modified.CompareTo(second.Modified),
            // Youngest first, ascending, as an age is counted.
            ageColumn => second.Modified.CompareTo(first.Modified),
            typeColumn => string.Compare(
                ShellIcons.GetTypeName(first.FullPath, first.IsDirectory),
                ShellIcons.GetTypeName(second.FullPath, second.IsDirectory),
                StringComparison.CurrentCultureIgnoreCase),
            sizeColumn => first.Size.CompareTo(second.Size),
            _ => 0
        };

        if (result == 0)
        {
            result = StrCmpLogicalW(first.Name, second.Name);
        }

        // Those promoted under one name by the folder shown after it.
        if (result == 0 &&
            (column == folderColumn || (first.Ambiguous && second.Ambiguous)))
        {
            result = StrCmpLogicalW(first.Folder, second.Folder);
        }

        if (ascending)
        {
            return result;
        }

        return -result;
    }

    // By Git, Tag or Version, given what the column says of each: folders above files whichever way, then
    // by what it says, then by name. Repositories by branch, so those on a branch other than the
    // one most are on stand together; files by what has become of them; tags with their numbers
    // as numbers, so v1.10 comes after v1.9.
    static int CompareByKey(FileEntry first, string firstKey, FileEntry second, string secondKey, bool ascending)
    {
        if (first.IsDirectory != second.IsDirectory)
        {
            if (first.IsDirectory)
            {
                return -1;
            }

            return 1;
        }

        var result = StrCmpLogicalW(firstKey, secondKey);
        if (result == 0)
        {
            result = StrCmpLogicalW(first.Name, second.Name);
        }

        if (result == 0 &&
            first.Ambiguous &&
            second.Ambiguous)
        {
            result = StrCmpLogicalW(first.Folder, second.Folder);
        }

        if (ascending)
        {
            return result;
        }

        return -result;
    }

    // How many folders down a folder is, by its separators: every item compared is beneath the
    // same folder, so this orders them by how far beneath it.
    static int Depth(string folder) =>
        folder.AsSpan().Count('\\') + folder.AsSpan().Count('/');

    // By index into what is displayed: the list holds which rows are selected, not the rows.
    public List<FileEntry> SelectedEntries()
    {
        var indexes = list.SelectedIndices;
        var selection = new List<FileEntry>(indexes.Count);
        foreach (int index in indexes)
        {
            if (index < displayed.Count)
            {
                selection.Add(displayed[index]);
            }
        }

        return selection;
    }

    // What is selected that can be cut, copied, deleted or dragged as it is: not a drive or a
    // share, nor what is in a zip, which is copied or dragged by extracting it first.
    string[] SelectedPaths() =>
        PathsOf(SelectedEntries());

    static string[] PathsOf(List<FileEntry> entries) =>
        entries
            .Where(_ => _ is {IsPlace: false, InArchive: false})
            .Select(_ => _.FullPath)
            .ToArray();

    // Ctrl+A and Enter would otherwise go into the first folder, open a tab for each of the
    // rest and start every file, however many there are. Explorer asks first when opening more
    // than this many at once, as its MultipleInvokePromptMinimum has it.
    const int openWithoutAsking = 15;

    /// <summary>
    /// Asks whether to open as many items as the question says. Tests answer for the user.
    /// </summary>
    internal static Func<Control, string, DialogResult> AskOpenMany { get; set; } = (owner, text) =>
        MessageBoxes.Show(owner, text, "Open", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);

    /// <summary>
    /// The folder a .lnk shortcut leads to, or null for one that leads anywhere else: read from
    /// the shortcut, and asked after, off the UI thread. Replaced in tests, which see where it is
    /// asked.
    /// </summary>
    internal Func<string, string?> ResolveShortcut = FileOperations.ResolveFolderShortcut;

    /// <summary>
    /// Opens a file with its app, a shortcut by starting what it leads to. Replaced in tests,
    /// which must not start anything.
    /// </summary>
    internal Action<IWin32Window, string> OpenFile = FileOperations.Open;

    // Counts what is opened: a selection with shortcuts in it is opened once they are resolved,
    // unless something else has been opened since.
    int opening;

    void OpenEntries(IReadOnlyList<FileEntry> selection)
    {
        if (selection.Count > openWithoutAsking &&
            AskOpenMany(this, $"Open all {selection.Count:N0} items?") != DialogResult.Yes)
        {
            return;
        }

        var asked = ++opening;
        var shortcuts = selection
            .Where(IsShortcut)
            .Select(_ => _.FullPath)
            .ToList();
        if (shortcuts.Count == 0)
        {
            OpenEntries(selection, null);
            return;
        }

        _ = ResolveThenOpen(selection, shortcuts, asked);
    }

    // Where each shortcut leads is read, and whether that is a folder asked, off the UI thread:
    // asking a share on a machine that is off waits as long as the network does, and the window
    // would wait with it. The selection is opened once they are resolved, unless the view has
    // gone somewhere else meanwhile, or something else been opened.
    async Task ResolveThenOpen(IReadOnlyList<FileEntry> selection, List<string> shortcuts, int asked)
    {
        var folder = CurrentPath;
        var resolve = ResolveShortcut;
        var folders = await Task.Run(() =>
        {
            var resolved = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var shortcut in shortcuts)
            {
                resolved[shortcut] = resolve(shortcut);
            }

            return resolved;
        });
        if (IsDisposed ||
            asked != opening ||
            !Locations.Same(folder, CurrentPath))
        {
            return;
        }

        OpenEntries(selection, folders);
    }

    // Opens each item: the first folder here, any more in tabs of their own, and each file with
    // its app. Where each shortcut to a folder leads is in shortcutFolders, resolved already.
    void OpenEntries(IReadOnlyList<FileEntry> selection, Dictionary<string, string?>? shortcutFolders)
    {
        var navigated = false;
        foreach (var entry in selection)
        {
            // In a zip, a file is opened from a copy extracted to the temp folder, and a zip in
            // one is gone into there.
            if (entry is {InArchive: true, IsDirectory: false})
            {
                _ = OpenFromArchive(entry, !navigated);
                navigated |= Zip.IsArchive(entry.Name);
                continue;
            }

            var folder = FolderToOpen(entry, shortcutFolders);
            if (folder == null)
            {
                OpenFile(this, entry.FullPath);
            }
            else if (navigated)
            {
                NewTabRequested?.Invoke(folder);
            }
            else
            {
                navigated = true;
                Navigate(folder);
            }
        }
    }

    // A .lnk shortcut, which is resolved before it is opened. Not one in a zip, which is opened
    // from a copy extracted.
    static bool IsShortcut(FileEntry entry) =>
        entry is {IsDirectory: false, InArchive: false} &&
        entry.FullPath.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase);

    // Where opening an item goes: a folder, a zip, as Explorer goes into one, or where a shortcut
    // to a folder leads. Null for a file to open.
    static string? FolderToOpen(FileEntry entry, Dictionary<string, string?>? shortcutFolders)
    {
        if (entry.IsDirectory ||
            Zip.IsArchive(entry.FullPath))
        {
            return entry.FullPath;
        }

        return shortcutFolders?.GetValueOrDefault(entry.FullPath);
    }

    /// <summary>
    /// Extracts a file in a zip to the temp folder, off the UI thread, and opens it from there:
    /// a zip in the zip by going into it, here or, unless <paramref name="here"/>, in a new tab;
    /// anything else with its app. What it has open is a copy, so changes to it stay out of the zip.
    /// </summary>
    internal async Task OpenFromArchive(FileEntry entry, bool here)
    {
        var folder = CurrentPath;
        string extracted;
        try
        {
            extracted = (await Task.Run(() => Zip.ExtractToTemp([entry.FullPath])))[0];
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
            {
                MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            return;
        }

        if (IsDisposed)
        {
            return;
        }

        if (!Zip.IsArchive(extracted))
        {
            FileOperations.Open(this, extracted);
            return;
        }

        if (here)
        {
            // Unless the view has gone somewhere else meanwhile, a large zip taking a while to
            // copy out: it isn't taken from there into a zip opened where it was.
            if (Locations.Same(folder, CurrentPath))
            {
                Navigate(extracted);
            }

            return;
        }

        NewTabRequested?.Invoke(extracted);
    }

    void OnColumnClick(object? sender, ColumnClickEventArgs args) =>
        SortBy(shownColumns[args.Column]);

    /// <summary>
    /// Sorts by a column, as clicking its header does: first the way the column starts, then
    /// toggling (see <see cref="StartsAscending"/>).
    /// </summary>
    public void SortBy(int column)
    {
        if (column == sortColumn)
        {
            SortTo(column, !sortAscending);
            return;
        }

        SortTo(column, StartsAscending(column));
    }

    /// <summary>
    /// Sorts by a column, whether it shows or not, the way given: hidden, it shows for as long
    /// as the list is sorted by it. The folder is sorted so from then on, in any tab, and the
    /// next time Lode starts, as Explorer keeps each folder's. Folder, which only a search has,
    /// is for the search alone.
    /// </summary>
    internal void SortTo(int column, bool ascending)
    {
        sortColumn = column;
        sortAscending = ascending;
        if (column != folderColumn)
        {
            settings.SetSort(CurrentPath, columnDefinitions[column].Key, sortAscending);
        }

        if (SortsOffThread())
        {
            scrollWhenSorted = true;
            _ = SortThenPopulate();
            return;
        }

        // Sorted here, a sort under way off the UI thread is no longer wanted.
        sortGeneration++;
        sortingTo = (-1, false);
        scrollWhenSorted = false;
        Populate(true);
        ScrollToSelection();
    }

    // Sorted, the list keeps its place by row, which then holds other items: the one focused, or
    // else the first selected, is scrolled to where it can be seen, as in Explorer. With nothing
    // selected the list stays where it is.
    void ScrollToSelection()
    {
        if (list.FocusedItem is {Selected: true} focused)
        {
            focused.EnsureVisible();
            return;
        }

        if (list.SelectedIndices.Count > 0)
        {
            list.EnsureVisible(list.SelectedIndices[0]);
        }
    }

    /// <summary>
    /// Sort by's entries, as Explorer's are: each column the folder has, shown or hidden, the one
    /// sorted by ticked, then which way.
    /// </summary>
    internal List<QuickMenu.Command?> SortCommands()
    {
        var commands = new List<QuickMenu.Command?>();
        for (var column = 0; column < columnDefinitions.Length; column++)
        {
            if (!IsColumnOffered(column))
            {
                continue;
            }

            var current = column;
            commands.Add(
                new(ColumnTitle(column), () => SortByColumn(current))
                {
                    Checked = column == sortColumn
                });
        }

        commands.Add(null);
        commands.Add(
            new("Ascending", () => SortTo(sortColumn, true))
            {
                Checked = sortAscending
            });
        commands.Add(
            new("Descending", () => SortTo(sortColumn, false))
            {
                Checked = !sortAscending
            });
        return commands;
    }

    // A column picked from Sort by: sorted the way it starts, or, sorted by it already, left as it
    // is, rather than turned round as a second click on its header does.
    void SortByColumn(int column)
    {
        if (column == sortColumn)
        {
            return;
        }

        SortTo(column, StartsAscending(column));
    }

    // Which way a column is first sorted: Date modified newest first, as Explorer sorts it, the
    // others ascending. On This PC that column is Free space, which starts ascending as the
    // others do.
    bool StartsAscending(int column) =>
        column != dateColumn ||
        IsThisPC;

    // From this many items a sort by another column is done off the UI thread, as is sorting
    // again by Git, Tag or Version as the states change, and by Folder as a search starts, or as
    // the folder is sorted as it ends: of a hundred thousand it is over a million
    // comparisons, each a call into Windows, and by Type two lookups besides, with the window
    // not answering for all of it. Fewer are sorted before anyone could tell, and the other way
    // by the same column is only turned round.
    internal static int SortOffThreadFrom { get; set; } = 20_000;

    // Whether the entries and what was found are sorted off the UI thread to be in the list's
    // order: either is to be sorted again, and of those that are there are that many.
    bool SortsOffThread()
    {
        var sortEntries = SortsAgain(entriesSort);
        var sortFound = SortsAgain(foundSort);
        var count = 0;
        if (sortEntries)
        {
            count += entries.Count;
        }

        if (sortFound)
        {
            count += found.Count;
        }

        return (sortEntries || sortFound) &&
               count >= SortOffThreadFrom;
    }

    // Whether what is in an order is sorted again to be in the list's: in neither that order
    // already nor, by a column other than Folder, the same backwards, which is only turned round.
    bool SortsAgain((int Column, bool Ascending) sorted) =>
        sorted != (sortColumn, sortAscending) &&
        (sortColumn == folderColumn ||
         sorted != (sortColumn, !sortAscending));

    // The order the list is being sorted to off the UI thread, by the sort asked for last, which
    // sortGeneration counts, or (-1, false) for none. Until it is done, the list is given its
    // rows in the order they are in.
    (int Column, bool Ascending) sortingTo = (-1, false);
    int sortGeneration;

    // That sort was asked for by a click, so the list scrolls to the selection once it is done,
    // as it does sorted at once. Not for git states, which sort it again without one.
    bool scrollWhenSorted;

    // Sorts copies of the entries and of what was found, by what the list is now to be sorted
    // by, and gives the list its rows once they are. Overtaken meanwhile by another sort, it
    // gives them nothing: that one will, sorted as it now is to be, where sorting here first
    // would sort on the UI thread what is about to be sorted off it. Should either list have
    // changed meanwhile, the folder read again or something found, that one is sorted again,
    // off the UI thread too.
    async Task SortThenPopulate()
    {
        var generation = ++sortGeneration;
        try
        {
            while (true)
            {
                var column = sortColumn;
                var ascending = sortAscending;
                sortingTo = (column, ascending);
                var sortEntries = entriesSort != (column, ascending);
                var sortFound = foundSort != (column, ascending);
                if (!sortEntries &&
                    !sortFound)
                {
                    break;
                }

                var cells = gitCells;
                var beforeEntries = entries;
                var beforeFound = found;
                var beforeEdits = entryEdits;
                var sortedEntries = sortEntries ? [.. entries] : entries;
                var sortedFound = sortFound ? [.. found] : found;

                // Gone on from later, even if the sort is done by now, which an await alone goes
                // straight on from: started as the list is given its rows, that gave it them
                // again, sorted, in the middle of the first giving.
                var sorting = Task.Run(() =>
                {
                    if (sortEntries)
                    {
                        SortEntries(sortedEntries, column, ascending, cells);
                    }

                    if (sortFound)
                    {
                        SortEntries(sortedFound, column, ascending, cells);
                    }
                });
                await sorting.ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
                if (IsDisposed ||
                    generation != sortGeneration)
                {
                    return;
                }

                var sameOrder = (sortColumn, sortAscending) == (column, ascending) &&
                                (column is not (gitColumn or tagColumn or versionColumn) ||
                                 ReferenceEquals(gitCells, cells));
                if (sameOrder &&
                    sortEntries &&
                    ReferenceEquals(entries, beforeEntries) &&
                    entryEdits == beforeEdits)
                {
                    entries = sortedEntries;
                    entriesSort = (column, ascending);
                }

                if (sameOrder &&
                    sortFound &&
                    ReferenceEquals(found, beforeFound))
                {
                    found = sortedFound;
                    foundSort = (column, ascending);
                }
            }
        }
        finally
        {
            if (generation == sortGeneration)
            {
                sortingTo = (-1, false);
            }
        }

        // What the filter made of them is of the order they were in before.
        filtered = null;
        Populate(true);
        if (scrollWhenSorted)
        {
            scrollWhenSorted = false;
            ScrollToSelection();
        }
    }

    void OnListKeyDown(object? sender, KeyEventArgs args)
    {
        if (!HandleKey(args.KeyData))
        {
            return;
        }

        args.Handled = true;
        args.SuppressKeyPress = true;
    }

    /// <summary>
    /// Does what a key pressed in the list does, giving whether it does anything. Tests press
    /// keys through it, as a message can't hold Ctrl or Shift down.
    /// </summary>
    internal bool HandleKey(Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Back:
                GoBack();
                break;
            case Keys.Delete:
                Delete(false);
                break;
            case Keys.Shift | Keys.Delete:
                Delete(true);
                break;
            case Keys.F2:
                BeginRename();
                break;
            case Keys.Control | Keys.A:
                list.SelectAll();
                break;
            case Keys.Control | Keys.C:
                Copy(false);
                break;
            case Keys.Control | Keys.X:
                Copy(true);
                break;
            case Keys.Control | Keys.V:
                Paste();
                break;
            case Keys.Control | Keys.Shift | Keys.C:
                // As in Windows 11's Explorer.
                var selected = SelectedEntries()
                    .Where(_ => !_.IsPlace)
                    .Select(_ => _.FullPath)
                    .ToList();
                if (selected.Count > 0)
                {
                    CopyAsPath(selected);
                }

                break;
            case Keys.Control | Keys.Shift | Keys.N:
                CreateFolder();
                break;
            case Keys.Alt | Keys.Enter:
                ShowProperties();
                break;
            default:
                return false;
        }

        return true;
    }

    public void Copy(bool cut) =>
        Copy(cut, SelectedEntries());

    // Those of selection: what the right-click menu was opened for, which is what it runs on,
    // whatever is selected by the time a command is picked, the selection having changed as
    // the folder was refreshed, say.
    void Copy(bool cut, List<FileEntry> selection)
    {
        if (selection.Any(_ => _.InArchive))
        {
            // Nothing can be taken out of a zip, only copied.
            if (!cut)
            {
                _ = CopyOutOfArchive(selection.Select(_ => _.FullPath).ToList());
            }

            return;
        }

        // Nor is a file promoted to a repository's root cut from there, only copied.
        if (cut &&
            selection.Any(_ => _.Promoted))
        {
            return;
        }

        FileOperations.CopyToClipboard(PathsOf(selection), cut);
    }

    /// <summary>
    /// What is in a zip, extracted to the temp folder for <see cref="Copy"/> and drags, saying
    /// how far it has got, as a percentage, and stopped when cancelled. Replaced in tests.
    /// </summary>
    internal Func<IReadOnlyList<string>, IProgress<int>?, Cancel, IReadOnlyList<string>> ExtractToTemp = Zip.ExtractToTemp;

    // Items in a zip are on the clipboard as copies extracted to the temp folder, off the UI
    // thread, so they paste anywhere as files do.
    async Task CopyOutOfArchive(List<string> paths)
    {
        IReadOnlyList<string> extracted;
        try
        {
            extracted = await Task.Run(() => ExtractToTemp(paths, null, Cancel.None));
        }
        catch (Exception exception)
        {
            if (!IsDisposed)
            {
                MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            return;
        }

        FileOperations.CopyToClipboard(extracted, false);
    }

    public void Paste()
    {
        if (IsReadOnly)
        {
            return;
        }

        var clipboard = FileOperations.ReadClipboard();
        if (clipboard == null)
        {
            return;
        }

        Paste(clipboard);
    }

    /// <summary>
    /// Pastes what the clipboard holds, <paramref name="clipboard"/>, selecting it once it is
    /// there. Tests call it, leaving the clipboard alone.
    /// </summary>
    internal void Paste(FileOperations.ClipboardFiles clipboard)
    {
        if (IsReadOnly)
        {
            return;
        }

        Loading = PasteAndSelect(clipboard);
    }

    // What was pasted is selected once it is there, as Explorer has it: the folder is read
    // again for it, unless the view has gone somewhere else meanwhile.
    async Task PasteAndSelect(FileOperations.ClipboardFiles clipboard)
    {
        var folder = CurrentPath;
        var placed = await FileOperations.Paste(Owner, clipboard, folder);
        if (IsDisposed ||
            placed.Count == 0 ||
            !Locations.Same(folder, CurrentPath))
        {
            return;
        }

        if (!ClearFilterHiding(placed))
        {
            pendingSelection = placed;
            Reload();
        }

        await Loading;
    }

    /// <summary>
    /// Deletes items: to the Recycle Bin, or outright when permanent. Replaced in tests, which
    /// must not have the shell delete anything.
    /// </summary>
    internal Func<IntPtr, IReadOnlyCollection<string>, bool, Task<bool>> DeleteItems = FileOperations.Delete;

    public void Delete(bool permanent) =>
        Delete(permanent, SelectedEntries());

    // Those of selection: what the right-click menu was opened for, which is what it deletes,
    // whatever is selected by the time Delete is picked.
    void Delete(bool permanent, List<FileEntry> selection)
    {
        // A file promoted to a repository's root is a shortcut to it there, which is not how to
        // delete it, as the right-click menu says by not offering to.
        if (selection.Any(_ => _.Promoted))
        {
            return;
        }

        var paths = PathsOf(selection);
        if (paths.Length == 0)
        {
            return;
        }

        var deleting = DeleteItems(Owner, paths, permanent);
        if (found.Count > 0)
        {
            _ = DropDeletedFound(deleting, paths);
        }
    }

    // What a search found is not watched, as the folder's own items are. So what is deleted from
    // the list leaves it once the deletion is done, with all that was found inside it. Whether
    // each is gone, and which of what was found were among them or inside one, are looked for
    // off the UI thread: on the network asking after a file is a wait, and thousands deleted
    // from what was found there had the window not answering for all of them.
    async Task DropDeletedFound(Task deleting, string[] paths)
    {
        await deleting;
        if (IsDisposed)
        {
            return;
        }

        var gone = await Task.Run(
            () => paths
                .Where(_ =>
                {
                    LookingForDeleted?.Invoke(_);
                    return !Path.Exists(_);
                })
                .ToHashSet(StringComparer.OrdinalIgnoreCase));
        if (gone.Count == 0)
        {
            return;
        }

        while (!IsDisposed)
        {
            // A new list, not the one a merge may be reading.
            var before = found;
            var kept = await Task.Run(() => before.Where(_ => !IsWithin(_.FullPath, gone)).ToList());

            // Replaced meanwhile, by more found, a sort, or another search: those are gone from
            // what was found as it now is.
            if (!ReferenceEquals(found, before))
            {
                continue;
            }

            if (!IsDisposed &&
                kept.Count < before.Count)
            {
                found = kept;
                ShowFound();
            }

            return;
        }
    }

    /// <summary>
    /// Told of each item deleted from what a search found as whether it is gone is looked for,
    /// on the thread that is done on. For tests.
    /// </summary>
    internal static Action<string>? LookingForDeleted;

    // Whether a path is one of these, or inside one.
    static bool IsWithin(string path, HashSet<string> paths)
    {
        for (var current = path; current != null; current = Path.GetDirectoryName(current))
        {
            if (paths.Contains(current))
            {
                return true;
            }
        }

        return false;
    }

    public void BeginRename()
    {
        if (list.FocusedItem is {Selected: true} item)
        {
            item.BeginEdit();
        }
    }

    public void CreateFolder() =>
        Create(FileOperations.CreateFolder);

    public void CreateFile(ShellNew.Entry entry) =>
        Create(_ => FileOperations.CreateFile(_, entry));

    // One shortcut beside each item, the last of them selected once the list shows it.
    void CreateShortcuts(List<FileEntry> selection)
    {
        try
        {
            foreach (var entry in selection)
            {
                pendingSelection = [FileOperations.CreateShortcut(entry.FullPath)];
            }
        }
        catch (Exception exception)
        {
            MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Loading = LoadAsync(true);
    }

    /// <summary>
    /// A zip of the selection beside it, named for the first item, shown with its name ready to
    /// edit once it is made, as Explorer has it. In what a search found, where the items can be in
    /// different folders, it goes in the first item's.
    /// </summary>
    internal void Compress(List<FileEntry> selection)
    {
        if (selection.Count == 0)
        {
            return;
        }

        Loading = CompressAndRename(selection.Select(_ => _.FullPath).ToList(), selection[0].Folder);
    }

    async Task CompressAndRename(List<string> paths, string folder)
    {
        var zip = await Zip.CompressInBackground(paths, folder);
        if (IsDisposed ||
            zip == null ||
            !Locations.Same(folder, CurrentPath))
        {
            return;
        }

        pendingRename = zip;
        Reload();
        await Loading;
    }

    /// <summary>
    /// Extracts each zip: to a new folder beside it named for it, or, <paramref name="here"/>, into
    /// the folder it is in, the shell asking what to do with each file there already. What it put
    /// there is selected once it is done.
    /// </summary>
    internal void Extract(List<string> zips, bool here) =>
        Loading = ExtractAndSelect(Zip.ExtractInBackground(zips, here, Owner));

    /// <summary>
    /// Extract to: extracts each zip into a folder picked, as Extract here does into the folder
    /// it is in. Nothing, when no folder is picked.
    /// </summary>
    internal void ExtractTo(List<string> zips)
    {
        if (PickFolder(this, Path.GetDirectoryName(zips[0])!) is not { } folder)
        {
            return;
        }

        Loading = ExtractAndSelect(Zip.ExtractToInBackground(zips, folder, Owner));
    }

    /// <summary>
    /// Asks for a folder, starting in the one given: where Extract to extracts to. Null when none
    /// is picked. Tests stand in for it, to pick one without the dialog.
    /// </summary>
    internal Func<IWin32Window, string, string?> PickFolder = (owner, start) =>
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Where to extract to",
            UseDescriptionForTitle = true,
            InitialDirectory = start
        };
        if (dialog.ShowDialog(owner) != DialogResult.OK)
        {
            return null;
        }

        return dialog.SelectedPath;
    };

    // What was extracted is selected once it is there, where it is in the folder shown, unless
    // the view has gone somewhere else meanwhile.
    async Task ExtractAndSelect(Task<IReadOnlyList<string>> extracting)
    {
        var folder = CurrentPath;
        var placed = await extracting;
        if (IsDisposed ||
            placed.Count == 0 ||
            !Locations.Same(folder, CurrentPath))
        {
            return;
        }

        if (!ClearFilterHiding(placed))
        {
            pendingSelection = placed;
            Reload();
        }

        await Loading;
    }

    // Makes the item, then shows it with its name ready to edit.
    void Create(Func<string, string> create)
    {
        if (IsReadOnly)
        {
            return;
        }

        string made;
        try
        {
            made = create(CurrentPath);
        }
        catch (Exception exception)
        {
            MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        pendingRename = made;
        if (!ClearFilterHiding([made]))
        {
            Loading = LoadAsync(true);
        }
    }

    // Whether the filter would hide any of what was just made in the folder, and with it the
    // selection, and a new item's name to edit, so that making it would seem to have done
    // nothing. Then it is cleared, as Reveal clears it, by opening the folder again, where it
    // is in the history, with what was made to select once it is read.
    bool ClearFilterHiding(IReadOnlyList<string> made)
    {
        if (filter.Length == 0 ||
            !made.Any(_ => Locations.IsChildOf(_, CurrentPath) &&
                           !Matches(filter, Path.GetFileName(_))))
        {
            return false;
        }

        Open(CurrentPath, historyIndex, select: made);
        return true;
    }

    public void ShowProperties()
    {
        var selection = SelectedEntries();
        if (selection.Count > 0)
        {
            if (!selection.Any(_ => _.InArchive))
            {
                ShellContextMenu.ShowProperties(Owner, selection.Select(_ => _.FullPath).ToArray());
            }
        }
        else if (!IsReadOnly)
        {
            ShellContextMenu.InvokeVerb(Owner, [CurrentPath], "properties");
        }
    }

    internal void OnBeforeLabelEdit(object? sender, LabelEditEventArgs args)
    {
        if (args.Item < displayed.Count &&
            displayed[args.Item] is {IsDrive: true} drive)
        {
            BeginDriveRename(args, drive);
            return;
        }

        if (args.Item >= displayed.Count ||
            displayed[args.Item] is {IsPlace: true} or {InArchive: true} ||
            // Renaming one renames every item selected, which a file promoted to a repository's
            // root is not to be renamed with.
            SelectedEntries().Any(_ => _.Promoted))
        {
            args.CancelEdit = true;
            return;
        }

        var entry = displayed[args.Item];

        editing = true;
        edited = entry;
        if (!entry.IsDirectory)
        {
            // Preselect the name but not the extension, so typing keeps the file type. A name
            // that is all extension, a dotfile's such as .gitignore, is selected whole, as
            // Explorer selects it: there is nothing before the extension, and typing over
            // nothing kept it, giving foo.gitignore.
            var name = DisplayName(entry);
            var stem = Path.GetFileNameWithoutExtension(name.AsSpan()).Length;
            list.SelectEditText(stem == 0 ? name.Length : stem);
        }
    }

    // A drive, selected on its own, has its label edited, as in Explorer, rather than the name
    // the list shows it by, which has its letter too.
    void BeginDriveRename(LabelEditEventArgs args, FileEntry drive)
    {
        if (SelectedEntries() is not [{ } selected] ||
            selected != drive ||
            !Drives.CanRename(drive.FullPath) ||
            Drives.Label(this, drive.FullPath) is not { } label)
        {
            args.CancelEdit = true;
            return;
        }

        editing = true;
        edited = drive;
        list.SetEditText(label);
    }

    /// <summary>
    /// What a drive's menu offers beyond a folder's, and how it asks Windows. Tests swap what is
    /// in it, so they never eject, disconnect or rename a real drive.
    /// </summary>
    internal DriveCommands Drives = new();

    // Shortcut extensions are hidden, matching Explorer's NeverShowExt behaviour.
    static string[] hiddenExtensions = [".lnk", ".url"];

    static string? HiddenExtension(FileEntry entry)
    {
        if (entry.IsDirectory)
        {
            return null;
        }

        // A loop rather than a query: this runs for every row, and a query would allocate for each.
        foreach (var extension in hiddenExtensions)
        {
            if (entry.Name.Length > extension.Length &&
                entry.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return extension;
            }
        }

        return null;
    }

    // With its folder after it, for one promoted to a repository's root that its name alone
    // doesn't tell from another there.
    internal static string DisplayName(FileEntry entry)
    {
        var name = entry.Name;
        if (HiddenExtension(entry) is { } extension)
        {
            name = name[..^extension.Length];
        }

        if (entry.Ambiguous)
        {
            return $"{name} ({Path.GetFileName(entry.Folder)})";
        }

        return name;
    }

    internal void OnAfterLabelEdit(object? sender, LabelEditEventArgs args)
    {
        editing = false;
        if (foundPending)
        {
            // Once the list is done with the edit, and with the name changed below, if it is.
            // Not the method itself: with a parameter left out it is no Action, and would be
            // called as a delegate given no arguments, which throws.
            BeginInvoke(() => ShowFound());
        }

        var index = args.Item;

        // The rows were shown again under the edit, and its row is now another item's, or
        // gone: the item is found where it is now.
        var begunOn = edited;
        edited = null;
        if (begunOn != null &&
            (index >= displayed.Count ||
             !Locations.Same(displayed[index].FullPath, begunOn.FullPath)))
        {
            index = RowOf(begunOn.FullPath);
        }

        // The folder was read again under the edit, and the item is no longer there.
        if (index < 0 ||
            index >= displayed.Count)
        {
            args.CancelEdit = true;
            return;
        }

        var entry = displayed[index];
        var newName = args.Label?.Trim();

        // Every window shows the drive by its new label once it has it: see DriveCommands.Renamed.
        if (entry.IsDrive)
        {
            args.CancelEdit = true;
            if (!string.IsNullOrEmpty(newName))
            {
                _ = Drives.Rename(this, entry.FullPath, newName);
            }

            return;
        }

        if (string.IsNullOrEmpty(newName) || newName == DisplayName(entry))
        {
            args.CancelEdit = true;
            return;
        }

        var hiddenExtension = HiddenExtension(entry);
        if (hiddenExtension != null)
        {
            newName += entry.Name[^hiddenExtension.Length..];
        }

        // Windows takes the dots and spaces off the end of a name, so the item is named
        // without them: the row would otherwise take the name typed, which nothing has.
        newName = newName.TrimEnd('.', ' ');
        if (newName.Length == 0 ||
            newName == entry.Name)
        {
            args.CancelEdit = true;
            return;
        }

        if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            args.CancelEdit = true;
            MessageBoxes.Show(
                this,
                "A file name can't contain any of these characters:  \\ / : * ? \" < > |",
                "Lode",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        // With others selected too, they are all renamed to it, numbered, as Explorer does:
        // the one whose name was typed first, then the rest as the list has them.
        var selection = SelectedEntries();
        if (selection.Count > 1 &&
            selection.Contains(entry))
        {
            args.CancelEdit = true;
            RenameSeveral(entry, selection, newName);
            return;
        }

        if (!FileOperations.Rename(Owner, entry.FullPath, newName))
        {
            args.CancelEdit = true;
            return;
        }

        // The list asks for the row again now the edit is over, so what is displayed takes the
        // new name, and the row made for the old one is forgotten, until the folder is read again.
        var renamed = entry with
        {
            Name = newName,
            FullPath = Path.Combine(Path.GetDirectoryName(entry.FullPath)!, newName)
        };

        // Found again: the shell may have asked something first, a name being taken say, and
        // the folder been read again while it waited for the answer.
        index = RowOf(entry.FullPath);
        if (index >= 0)
        {
            displayed[index] = renamed;
            rows.Remove(index);
        }

        entryEdits++;
        var position = entries.IndexOf(entry);
        if (position >= 0)
        {
            entries[position] = renamed;
        }

        var foundPosition = found.IndexOf(entry);
        if (foundPosition >= 0)
        {
            // By its new name it may belong elsewhere, or, the filter no longer matching it, not
            // among what was found at all. What was found inside a folder renamed is taken along
            // as the rename is heard (see Follow). A new list, not the one a merge may be reading.
            found = [.. found];
            if (!Matches(filter, newName))
            {
                found.RemoveAt(foundPosition);
            }
            else if (foundSort == (sortColumn, sortAscending))
            {
                // Put where it belongs now, rather than everything found sorted again for the
                // one of them.
                found.RemoveAt(foundPosition);
                var at = found.BinarySearch(renamed, Comparer<FileEntry>.Create(Order(sortColumn, sortAscending, gitCells)));
                if (at < 0)
                {
                    at = ~at;
                }

                found.Insert(at, renamed);
            }
            else
            {
                // Sorted when next shown, as it was to be anyway.
                found[foundPosition] = renamed;
            }
        }

        changes.Raise();
    }

    // Read again once they are renamed, and selected under their new names: there are as many
    // rows to change as were selected, and where each belongs now is for the sort to say.
    void RenameSeveral(FileEntry typedOn, List<FileEntry> selection, string newName)
    {
        List<string> paths =
        [
            typedOn.FullPath,
            .. selection
                .Where(_ => _ != typedOn &&
                            _ is {IsPlace: false, InArchive: false})
                .Select(_ => _.FullPath)
        ];
        var renamed = FileOperations.RenameSeveral(Owner, paths, newName);
        if (renamed.Count == 0)
        {
            return;
        }

        pendingSelection = renamed;
        Reload();
    }

    // The row showing the item at a path, or -1 when none does.
    int RowOf(string path) =>
        displayed.FindIndex(_ => Locations.Same(_.FullPath, path));

    void OnContextMenuRequested(Point location, bool fromKeyboard)
    {
        var selection = SelectedEntries();
        if (fromKeyboard)
        {
            var anchor = list.FocusedItem is {Selected: true} focused
                ? new Point(focused.Bounds.Left + 24, focused.Bounds.Bottom)
                : new Point(8, 8);
            location = list.PointToScreen(anchor);
        }

        if (selection.Count > 0)
        {
            ShowQuickItemMenu(selection, location);
        }
        else if (!ListsPlaces)
        {
            ShowQuickBackgroundMenu(location);
        }
    }

    void ShowQuickItemMenu(List<FileEntry> selection, Point location) =>
        QuickMenu.Show(
            list,
            location,
            LodeActions.ForMenu(ItemCommands(selection), settings),
            () =>
            {
                using var menu = new ShellContextMenu();
                ShowItemMenu(menu, selection, location);
            },
            settings.ShowsInMenu(LodeActions.More) &&
            !InArchive &&
            !selection.Any(_ => _.Promoted),
            ShowActionOptions);

    // Right-clicking an action in the right-click menu: whether it shows there, and as a button,
    // and nested under its parent in each, for every window.
    void ShowActionOptions(string id) =>
        ActionOptionsForm.Open(FindForm(), settings, id, MainForm.ApplySettingsToAllWindows);

    /// <summary>
    /// The fixed right-click menu for selected items. A null entry is a separator.
    /// </summary>
    internal List<QuickMenu.Command?> ItemCommands(List<FileEntry> selection)
    {
        if (selection.Any(_ => _.InArchive))
        {
            return ArchiveItemCommands(selection);
        }

        // Worked out in one pass: the actions bar asks for these each time the selection changes.
        var anyPlace = false;
        var anyPromoted = false;
        var allFolders = true;
        var allFiles = true;
        foreach (var entry in selection)
        {
            anyPlace |= entry.IsPlace;
            anyPromoted |= entry.Promoted;
            if (entry.IsDirectory)
            {
                allFiles = false;
            }
            else
            {
                allFolders = false;
            }
        }

        var commands = new List<QuickMenu.Command?>
        {
            LodeActions.Command("open", () => OpenEntries(selection))
        };

        // What a search found, as Explorer's results do: its folder, opened with it selected,
        // the search cleared.
        if (IsSearch &&
            selection is [{IsPlace: false} found])
        {
            commands.Add(LodeActions.Command(
                "openFileLocation",
                () => Reveal(found.FullPath),
                text: found.IsDirectory ? "Open folder location" : null));
        }

        // What applies to a folder applies to each of several: a terminal tab for each, git
        // across the repositories of them all.
        List<string> folders = [];
        if (allFolders)
        {
            folders = selection.Select(_ => _.FullPath).ToList();
            commands.Add(LodeActions.Command("openInNewTab", () => OpenInNewTabs(selection)));
            commands.Add(LodeActions.Command("terminal", () => FileOperations.OpenTerminal(folders)));
            commands.Add(LodeActions.Command("terminalAdmin", () => FileOperations.OpenTerminal(folders, admin: true)));
            commands.AddRange(ClaudeDesktop.Commands(this, folders));
            commands.AddRange(CodingAgents.Commands(folders));
            commands.Add(LodeActions.Pin(folders, places, SetPinned));
        }

        if (allFiles)
        {
            var paths = selection.Select(_ => _.FullPath).ToList();
            if (PowerShellScripts.AreScripts(paths))
            {
                commands.Add(LodeActions.Command("run", () => PowerShellScripts.Run(paths)));
            }

            if (paths.All(TextEditors.IsText))
            {
                commands.Add(LodeActions.Command("edit", () => TextEditors.Open(this, settings, paths)));
            }

            if (OpenWith.Extension(paths) is { } extension)
            {
                commands.Add(LodeActions.Submenu("openWith", QuickMenu.Deferred(() => OpenWithCommands(extension, paths))));
            }

            if (paths.All(Zip.IsArchive))
            {
                commands.Add(LodeActions.Command("extractAll", () => Extract(paths, false)));
                commands.Add(LodeActions.Command("extractHere", () => Extract(paths, true)));
                commands.Add(LodeActions.Command("extractTo", () => ExtractTo(paths)));
            }
        }

        // A file promoted to a repository's root is a shortcut to it there, so is not cut,
        // renamed or deleted from there. Nor is a shortcut made to it, or a zip of it, which
        // would go beside the file, out of sight of the root.
        var changeable = !anyPlace && !anyPromoted;

        // A drive, on its own, offers what Explorer's menu does for it: Eject, Disconnect, and
        // Rename, for its label.
        var drive = selection is [{IsDrive: true} only] ? only.FullPath : null;
        var renamesDrive = drive != null && Drives.CanRename(drive);
        commands.AddRange(
        [
            null,
            LodeActions.Command("cut", () => Copy(true, selection), changeable),
            LodeActions.Command("copy", () => Copy(false, selection), !anyPlace),
            LodeActions.Command("rename", BeginRename, selection.Count > 0 && (changeable || renamesDrive)),
            LodeActions.Command("delete", () => Delete(false, selection), changeable),
            null,
            LodeActions.Command("createShortcut", () => CreateShortcuts(selection), changeable),
            LodeActions.Command("compress", () => Compress(selection), changeable),
            LodeActions.Command("copyAsPath", () => CopyAsPath(selection.Select(_ => _.FullPath))),
            .. drive == null ? [] : Drives.Commands(Owner, drive),
            LodeActions.Command("properties", ShowProperties)
        ]);
        commands.AddRange(CodeMenu.Commands(this, settings, folders, KnownGitState));

        // Files have a Git submenu of their own, of what is for them rather than for a whole
        // repository.
        if (!allFolders &&
            changeable &&
            FileGitMenu.For(this, settings, selection.Select(_ => _.FullPath).ToList(), KnownGitState, ChangesRequested) is { } git)
        {
            commands.Add(null);
            commands.Add(git);
        }

        commands.AddRange(PaletteCommands());
        return commands;
    }

    /// <summary>
    /// What the command palette is called in the right-click menus, which it leaves out of itself.
    /// </summary>
    internal const string PaletteText = "Command palette";

    // The command palette, which has all there is, in a window, which is what shows one.
    List<QuickMenu.Command?> PaletteCommands()
    {
        if (PaletteRequested is not { } requested)
        {
            return [];
        }

        return
        [
            null,
            new(PaletteText, requested)
            {
                Glyph = Icons.CommandPalette,
                Shortcut = "Ctrl+Shift+P"
            }
        ];
    }

    // In a zip, what leaves it as it is: opening, copying, which extracts, and copying as path.
    List<QuickMenu.Command?> ArchiveItemCommands(List<FileEntry> selection)
    {
        var commands = new List<QuickMenu.Command?>
        {
            LodeActions.Command("open", () => OpenEntries(selection))
        };
        if (selection.All(_ => _.IsDirectory))
        {
            commands.Add(LodeActions.Command("openInNewTab", () => OpenInNewTabs(selection)));
        }

        commands.AddRange(
        [
            null,
            LodeActions.Command("copy", () => Copy(false, selection)),
            LodeActions.Command("copyAsPath", () => CopyAsPath(selection.Select(_ => _.FullPath)))
        ]);
        return commands;
    }

    // The apps Windows recommends for the files, each with its icon, then its dialog for
    // choosing another, which takes one file.
    List<QuickMenu.Command?> OpenWithCommands(string extension, List<string> paths)
    {
        var commands = new List<QuickMenu.Command?>();
        foreach (var app in FindApps(extension))
        {
            commands.Add(
                new(app.Name, () => OpenWith.Open(this, app, paths))
                {
                    ShellIcon = app.Icon
                });
        }

        if (paths is [var path])
        {
            commands.Add(new("Choose another app", () => OpenWith.Choose(Owner, path)));
        }

        return commands;
    }

    void ShowQuickBackgroundMenu(Point location) =>
        QuickMenu.Show(
            list,
            location,
            LodeActions.ForMenu(BackgroundCommands(FileOperations.ReadClipboard() != null), settings),
            () =>
            {
                using var menu = new ShellContextMenu();
                ShowBackgroundMenu(menu, location);
            },
            settings.ShowsInMenu(LodeActions.More) && !InArchive,
            ShowActionOptions);

    /// <summary>
    /// The full Windows menu, as Windows Explorer menu opens it, for the selection, or for the
    /// folder when nothing is selected, at a point on the screen.
    /// </summary>
    public void ShowShellMenu(Point location)
    {
        var selection = SelectedEntries();
        using var menu = new ShellContextMenu();
        if (selection.Count > 0)
        {
            ShowItemMenu(menu, selection, location);
            return;
        }

        if (!IsReadOnly)
        {
            ShowBackgroundMenu(menu, location);
        }
    }

    /// <summary>
    /// Whether there is anything for <see cref="ShowShellMenu"/> to show a menu for. Nothing in a
    /// zip: Windows' menu for it would change it.
    /// </summary>
    public bool CanShowShellMenu =>
        !InArchive &&
        (list.SelectedIndices.Count > 0 || !ListsPlaces);

    /// <summary>
    /// The fixed right-click menu for the empty part of the list. A null entry is a separator.
    /// </summary>
    internal List<QuickMenu.Command?> BackgroundCommands(bool canPaste, IReadOnlyList<ShellNew.Entry>? newTypes = null)
    {
        // In a zip nothing can be made or pasted, but all of it can be extracted, beside it or to
        // a folder picked.
        if (Archive is { } inArchive)
        {
            return
            [
                LodeActions.Submenu("sortBy", SortCommands()),
                null,
                .. UndoCommands(),
                null,
                LodeActions.Command("extractAll", () => Extract([inArchive.Archive], false)),
                LodeActions.Command("extractTo", () => ExtractTo([inArchive.Archive])),
                LodeActions.Command("copyAsPath", () => CopyAsPath([CurrentPath]))
            ];
        }

        return FolderCommands(canPaste, newTypes);
    }

    // Sort by first, as Explorer has it, then what makes or changes something.
    List<QuickMenu.Command?> FolderCommands(bool canPaste, IReadOnlyList<ShellNew.Entry>? newTypes) =>
    [
        LodeActions.Submenu("sortBy", SortCommands()),
        null,
        LodeActions.Submenu("new", NewCommands(newTypes ?? ShellNew.Current, CreateFolder, CreateFile)),
        LodeActions.Command("paste", Paste, canPaste),
        .. UndoCommands(),
        null,
        LodeActions.Command("terminal", () => FileOperations.OpenTerminal(CurrentPath)),
        LodeActions.Command("terminalAdmin", () => FileOperations.OpenTerminal(CurrentPath, admin: true)),
        .. ClaudeDesktop.Commands(this, [CurrentPath]),
        .. CodingAgents.Commands([CurrentPath]),
        LodeActions.Command("copyAsPath", () => CopyAsPath([CurrentPath])),
        LodeActions.Command("properties", ShowProperties),
        .. CodeMenu.Commands(this, settings, [CurrentPath], KnownGitState),
        .. PaletteCommands()
    ];

    // A repository's state, as the Git column and the status bar show it, once it has been read.
    GitState? KnownGitState(string repo) =>
        gitStates.GetValueOrDefault(repo);

    /// <summary>
    /// Undo and Redo, worded for what they would do ("Undo rename"), for the history every
    /// window shares.
    /// </summary>
    internal List<QuickMenu.Command?> UndoCommands()
    {
        var history = UndoHistory.Instance;
        return
        [
            LodeActions.Command("undo", Undo, history.CanUndo, history.UndoText),
            LodeActions.Command("redo", Redo, history.CanRedo, history.RedoText)
        ];
    }

    public void Undo() =>
        RunUndo(UndoHistory.Instance.Undo);

    public void Redo() =>
        RunUndo(UndoHistory.Instance.Redo);

    async void RunUndo(Func<IntPtr, Task<string?>> step)
    {
        var failure = await step(Owner);
        if (failure != null &&
            !IsDisposed)
        {
            MessageBoxes.Show(this, failure, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>
    /// New's entries: Folder, which runs <paramref name="createFolder"/>, then each type Windows
    /// offers under New, by label, which runs <paramref name="createFile"/> with the type. The
    /// list's own New, and the tree's for a folder in it.
    /// </summary>
    internal static List<QuickMenu.Command?> NewCommands(IReadOnlyList<ShellNew.Entry> types, Action createFolder, Action<ShellNew.Entry> createFile) =>
    [
        new("Folder", createFolder)
        {
            Glyph = Icons.Folder
        },
        null,
        .. NewItems(types)
            .Select(_ =>
                new QuickMenu.Command(_.Label, () => createFile(_.Type))
                {
                    ShellIcon = _.Icon
                })
    ];

    /// <summary>
    /// A type under New: its label, and the type's own icon, as Explorer's New menu shows.
    /// </summary>
    sealed record NewItem(ShellNew.Entry Type, string Label, int Icon);

    sealed record NewMenu(IReadOnlyList<ShellNew.Entry> Types, List<NewItem> Items);

    // The last types asked for, as the New menu lists them. The machine's own are read once, and
    // the actions bar asks for the menu each time the selection changes, so their labels, icons
    // and order are worked out once too.
    static NewMenu? newMenu;

    static List<NewItem> NewItems(IReadOnlyList<ShellNew.Entry> types)
    {
        if (newMenu is { } known &&
            ReferenceEquals(known.Types, types))
        {
            return known.Items;
        }

        var items = types
            .Select(_ => new NewItem(_, NewLabel(_.TypeName), ShellIcons.GetIcon($"x{_.Extension}", false)))
            .OrderBy(_ => _.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        newMenu = new(types, items);
        return items;
    }

    // "Microsoft Word Document" reads as "Word Document". Only the label: the file is still
    // named as Explorer names it.
    internal static string NewLabel(string typeName)
    {
        const string prefix = "Microsoft ";
        if (typeName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            typeName.Length > prefix.Length)
        {
            return typeName[prefix.Length..];
        }

        return typeName;
    }

    // A folder clicked with the middle button opens in a new tab behind the one showing, as one in
    // the tree does, and in Explorer's list. A file is left alone.
    void OnMiddleClicked(int index)
    {
        if (index < displayed.Count &&
            displayed[index] is {IsDirectory: true} folder)
        {
            NewTabRequested?.Invoke(folder.FullPath);
        }
    }

    void OpenInNewTabs(List<FileEntry> selection)
    {
        foreach (var entry in selection)
        {
            NewTabRequested?.Invoke(entry.FullPath);
        }
    }

    internal static void CopyAsPath(IEnumerable<string> paths) =>
        SetClipboardText(PathsText(paths));

    /// <summary>
    /// Puts text on the clipboard. Tests swap it, leaving the clipboard alone.
    /// </summary>
    internal static Action<string> SetClipboardText = Clipboard.SetText;

    // As Explorer's Copy as path puts them: quoted, one per line.
    internal static string PathsText(IEnumerable<string> paths) =>
        string.Join(Environment.NewLine, paths.Select(_ => $"\"{_}\""));

    // Windows' own menu. Not for what is in a zip, which it would change: Shift+right-click
    // there opens nothing. Nor for a file promoted to a repository's root, which it would cut,
    // rename or delete as it would the file itself, and which isn't in the folder open.
    void ShowItemMenu(ShellContextMenu menu, List<FileEntry> selection, Point location)
    {
        if (selection.Any(_ => _.InArchive || _.Promoted))
        {
            return;
        }

        var customCommands = new List<ShellContextMenu.CustomCommand>();
        if (selection.All(_ => _.IsDirectory))
        {
            customCommands.Add(
                new(
                    "Open in new tab",
                    () =>
                    {
                        foreach (var entry in selection)
                        {
                            NewTabRequested?.Invoke(entry.FullPath);
                        }
                    }));
        }

        var paths = selection.Select(_ => _.FullPath).ToArray();
        menu.ShowForItems(Owner, paths, location, customCommands, _ => HandleItemVerb(_, selection));
    }

    // The shell would run these in Explorer; keep them inside Lode instead. Delete and Create
    // shortcut are Lode's, so Ctrl+Z hears of them, as it does from Lode's own menu. Not for a
    // place, a drive say, which Lode's own menu doesn't delete or make a shortcut beside.
    internal bool HandleItemVerb(string verb, List<FileEntry> selection)
    {
        if (!selection.Any(_ => _.IsPlace))
        {
            if (verb.Equals("delete", StringComparison.OrdinalIgnoreCase))
            {
                Delete(ModifierKeys.HasFlag(Keys.Shift), selection);
                return true;
            }

            if (verb.Equals("link", StringComparison.OrdinalIgnoreCase))
            {
                CreateShortcuts(selection);
                return true;
            }
        }

        if (verb.Equals("open", StringComparison.OrdinalIgnoreCase) && selection.All(_ => _.IsDirectory))
        {
            OpenEntries(selection);
            return true;
        }

        if (verb.Equals("rename", StringComparison.OrdinalIgnoreCase))
        {
            BeginRename();
            return true;
        }

        return false;
    }

    void ShowBackgroundMenu(ShellContextMenu menu, Point location)
    {
        if (InArchive)
        {
            return;
        }

        ShellContextMenu.CustomCommand[] customCommands =
        [
            new("Refresh", Reload),
            new("New folder", CreateFolder)
        ];

        var shown = menu.ShowForFolder(Owner, CurrentPath, location, customCommands, _ => HandleBackgroundVerb(_));
        if (shown)
        {
            return;
        }

        // The shell has no background menu for this folder; offer the basics ourselves.
        var fallback = new ExplorerMenu();
        fallback.Items.Add("Refresh", null, (_, _) => Reload());
        fallback.Items.Add("New folder", null, (_, _) => CreateFolder());
        fallback.Items.Add("Paste", null, (_, _) => Paste());
        fallback.Items.Add("Properties", null, (_, _) => ShowProperties());
        fallback.Closed += (_, _) => BeginInvoke(fallback.Dispose);
        fallback.Show(location);
    }

    // New's entries come with verbs: NewFolder, and a file type's extension. Lode makes those,
    // as its own New does, so Ctrl+Z hears of them and the name is ready to edit. A type Lode
    // doesn't know, one made by a program of its own say, and Shortcut, which is a wizard, are
    // the shell's.
    internal bool HandleBackgroundVerb(string verb, IReadOnlyList<ShellNew.Entry>? newTypes = null)
    {
        if (verb.Equals("paste", StringComparison.OrdinalIgnoreCase))
        {
            Paste();
            return true;
        }

        if (verb.Equals("NewFolder", StringComparison.OrdinalIgnoreCase))
        {
            CreateFolder();
            return true;
        }

        if (verb.StartsWith('.') &&
            (newTypes ?? ShellNew.Current).FirstOrDefault(_ => _.Extension.Equals(verb, StringComparison.OrdinalIgnoreCase)) is { } type)
        {
            CreateFile(type);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Drags what is given from the list until it is dropped. Replaced in tests, which can't drag.
    /// </summary>
    internal Func<Control, DataObject, DragDropEffects, DragDropEffects> DragOut = DragImage.Drag;

    /// <summary>
    /// Whether a drag with the button given, not yet begun, is still wanted: the button held, and
    /// Escape not pressed. Replaced in tests, which hold no button.
    /// </summary>
    internal Func<MouseButtons, bool> StillDragging = IsStillDragging;

    /// <summary>
    /// The drag out of a zip under way: what it carries being extracted, then the drag. For tests.
    /// </summary>
    internal Task DraggingOutOfArchive { get; private set; } = Task.CompletedTask;

    internal void OnItemDrag(object? sender, ItemDragEventArgs args)
    {
        var selection = SelectedEntries();
        if (selection.Any(_ => _.InArchive))
        {
            DragOutOfArchive(selection, args.Button);
            return;
        }

        var paths = SelectedPaths();
        if (paths.Length == 0)
        {
            return;
        }

        // A file promoted to a repository's root is dragged as a copy, or a shortcut, never moved
        // from where it is by a drag from where it is only shown.
        var effects = DragDropEffects.Copy | DragDropEffects.Link;
        if (!selection.Any(_ => _.Promoted))
        {
            effects |= DragDropEffects.Move;
        }

        var data = new DataObject(DataFormats.FileDrop, paths);
        SetDragImage(data, selection);
        DragOut(list, data, effects);
    }

    // A picture of what is dragged, of the icons the list shows them with, as Explorer's drags
    // have. One not yet read, a program's own say, is its type's, so the drag doesn't wait on it.
    void SetDragImage(DataObject data, List<FileEntry> dragged)
    {
        var icons = dragged
            .Take(3)
            .Select(_ => IconOf(_, static () =>
            {
            }))
            .ToList();
        DragImage.Set(data, icons, dragged.Count, DeviceDpi);
    }

    // A drag out of a zip whose items are still being extracted, to stop should it be given up.
    CancelSource? draggingOut;

    // How far that extraction has got, as a percentage, said in the status bar once it has taken
    // long enough to be worth saying; -1 until then.
    int dragExtracted = -1;

    // How long an extraction for a drag goes before the status bar says how far it has got: one
    // done sooner says nothing, as there was nothing to wait for.
    static TimeSpan dragProgressAfter = TimeSpan.FromMilliseconds(250);

    // What is in a zip is dragged as copies extracted to the temp folder, and only copied: moving
    // one would take it out of the temp folder, not the zip. They are extracted off the UI thread,
    // the drag starting once they are, as it can't start without them, with the button still
    // held: a big folder takes a while, which the status bar counts, and every window waited for
    // it all, given up or not. Given up meanwhile, the button let go or Escape pressed, the
    // extraction stops, leaving nothing of itself, and no drag begins. Few and small, it is done
    // before anyone could tell, and the drag starts as it always did.
    void DragOutOfArchive(List<FileEntry> selection, MouseButtons button)
    {
        if (draggingOut != null)
        {
            return;
        }

        var cancel = new CancelSource();
        draggingOut = cancel;
        DraggingOutOfArchive = ExtractThenDrag(selection, button, cancel);
    }

    async Task ExtractThenDrag(List<FileEntry> selection, MouseButtons button, CancelSource cancel)
    {
        var paths = selection.Select(_ => _.FullPath).ToList();
        var extract = ExtractToTemp;
        var token = cancel.Token;
        var latest = 0;
        var progress = new Progress<int>(_ =>
        {
            latest = _;
            if (dragExtracted >= 0 &&
                draggingOut == cancel)
            {
                dragExtracted = _;
                QueueStatusChanged();
            }
        });
        var extracting = Task.Run(() => extract(paths, progress, token), token);
        var started = Stopwatch.GetTimestamp();
        var cursor = list.Cursor;
        list.Cursor = Cursors.AppStarting;
        IReadOnlyList<string> extracted;
        try
        {
            while (!extracting.IsCompleted)
            {
                if (IsDisposed ||
                    !StillDragging(button))
                {
                    await cancel.CancelAsync();
                    break;
                }

                if (dragExtracted < 0 &&
                    Stopwatch.GetElapsedTime(started) >= dragProgressAfter)
                {
                    dragExtracted = latest;
                    QueueStatusChanged();
                }

                // A pause between looks, not work to stop: cancelled, it would end at once, and
                // the loop spin till the extracting did.
                await Task.WhenAny(extracting, Task.Delay(30, Cancel.None));
            }

            try
            {
                extracted = await extracting;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception)
            {
                if (!IsDisposed)
                {
                    MessageBoxes.Show(this, exception.Message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }

                return;
            }
        }
        finally
        {
            draggingOut = null;
            cancel.Dispose();
            if (!IsDisposed)
            {
                list.Cursor = cursor;
                if (dragExtracted >= 0)
                {
                    QueueStatusChanged();
                }
            }

            dragExtracted = -1;
        }

        // Let go of just as it was done: nothing to drag. What was extracted is left, as it is
        // once dragged, for the temp folder's clearing.
        if (IsDisposed ||
            !StillDragging(button))
        {
            return;
        }

        var data = new DataObject(DataFormats.FileDrop, extracted.ToArray());
        SetDragImage(data, selection);
        DragOut(list, data, DragDropEffects.Copy);
    }

    // The virtual keys of the mouse's buttons, as they are on the mouse, and of Escape.
    const int leftButtonKey = 0x01;
    const int rightButtonKey = 0x02;
    const int middleButtonKey = 0x04;
    const int escapeKey = 0x1B;

    // Whether the button is down now, wherever the pointer is, as the drag has no window of its
    // own yet to be told: let go over another program's, the list would hear nothing of it.
    // Swapped, the left button is the one on the right of the mouse.
    static bool IsStillDragging(MouseButtons button)
    {
        if (IsDown(escapeKey))
        {
            return false;
        }

        var swapped = SystemInformation.MouseButtonsSwapped;
        var key = button switch
        {
            MouseButtons.Right => swapped ? leftButtonKey : rightButtonKey,
            MouseButtons.Middle => middleButtonKey,
            _ => swapped ? rightButtonKey : leftButtonKey
        };
        return IsDown(key);
    }

    static bool IsDown(int key) =>
        (GetAsyncKeyState(key) & 0x8000) != 0;

    string? DropDestination(DragEventArgs args)
    {
        var point = list.PointToClient(new(args.X, args.Y));
        if (list.GetItemAt(point.X, point.Y)?.Tag is FileEntry {IsDirectory: true, InArchive: false} target)
        {
            return target.FullPath;
        }

        if (IsReadOnly)
        {
            return null;
        }

        return CurrentPath;
    }

    // Whether what is being dragged over the list is dragged with the right button, which is up
    // by the drop.
    bool rightDrag;

    /// <summary>
    /// What a drag over the list would do, with the folder it would go into highlighted, as
    /// Explorer highlights it, and said beside the drag's picture, in Explorer's words. Not the
    /// folder open, which is the list as a whole.
    /// </summary>
    internal void OnDragOver(object? sender, DragEventArgs args)
    {
        rightDrag = FileOperations.RightButton(args);
        var point = list.PointToClient(new(args.X, args.Y));
        FollowDrag(point);
        args.Effect = FileOperations.GetDropEffect(args, DropDestination(args));
        var target = -1;
        string? into = null;
        if (args.Effect != DragDropEffects.None)
        {
            into = Locations.DisplayName(CurrentPath);
            if (list.GetItemAt(point.X, point.Y) is {Tag: FileEntry {IsDirectory: true, InArchive: false} folder} item)
            {
                target = item.Index;
                into = DisplayName(folder);
            }
        }

        list.DropTarget = target;
        DragImage.Describe(args, args.Effect, into);
    }

    void OnDragDrop(object? sender, DragEventArgs args)
    {
        list.DropTarget = -1;
        dragScroll = null;
        FileOperations.Drop(Owner, args, DropDestination(args), rightDrag);
    }

    void OnDragLeave(object? sender, EventArgs args)
    {
        list.DropTarget = -1;
        dragScroll = null;
    }

    // How often a drag near an edge of the list scrolls it a line, once held there that long.
    static TimeSpan dragScrollEvery = TimeSpan.FromMilliseconds(100);

    // How near an edge of the rows a drag scrolls, in pixels at 100% scale: a row of Details.
    const int dragScrollEdge = 30;

    // WM_VSCROLL and WM_HSCROLL, a line up or left, or down or right.
    const int verticalScroll = 0x115;
    const int horizontalScroll = 0x114;
    const int lineBack = 0;
    const int lineOn = 1;

    /// <summary>
    /// The time, which tests set.
    /// </summary>
    internal TimeProvider Time = TimeProvider.System;

    // The way a drag near an edge scrolls the list, and when it last did, or since when the drag
    // has been there.
    (int Message, int Line)? dragScroll;
    DateTimeOffset dragScrolledAt;

    /// <summary>
    /// Follows a drag at a point in the list, as the tree does, and Explorer's list: held near
    /// the top or bottom of the rows, it scrolls a line every so often, and near a side where the
    /// list scrolls sideways, sideways, so a folder out of sight can be dropped into. Not at once,
    /// so a drag started from the last row doesn't scroll the list from under it. Windows tells
    /// the list of the drag over and over while it is held still, so this needs no timer.
    /// </summary>
    internal void FollowDrag(Point location)
    {
        var scroll = DragScrollAt(location);
        var now = Time.GetUtcNow();
        if (scroll != dragScroll)
        {
            dragScroll = scroll;
            dragScrolledAt = now;
            return;
        }

        if (scroll is { } way &&
            now - dragScrolledAt >= dragScrollEvery)
        {
            dragScrolledAt = now;
            SendMessage(list.Handle, way.Message, way.Line, IntPtr.Zero);
        }
    }

    // Which way a drag at a point scrolls the list, if it is near an edge of the rows: in Details
    // they start under the column headers.
    (int Message, int Line)? DragScrollAt(Point location)
    {
        var edge = list.LogicalToDeviceUnits(dragScrollEdge);
        var top = 0;
        if (list is
            {
                View: View.Details,
                TopItem: { } first
            })
        {
            top = first.Bounds.Top;
        }

        var size = list.ClientSize;
        if (location.Y < top + edge)
        {
            return (verticalScroll, lineBack);
        }

        if (location.Y >= size.Height - edge)
        {
            return (verticalScroll, lineOn);
        }

        if (list.HorizontalScrollBar == null)
        {
            return null;
        }

        if (location.X < edge)
        {
            return (horizontalScroll, lineBack);
        }

        if (location.X >= size.Width - edge)
        {
            return (horizontalScroll, lineOn);
        }

        return null;
    }

    /// <summary>
    /// Starts the watch on the folder open, given what to call for a change. Replaced in tests,
    /// to watch somewhere taken to be on the network without a share. Attributes too, as an
    /// item hidden or unhidden elsewhere, by attrib say, changes neither its name, its size nor
    /// when it was written, and leaves the list or comes back to it while hidden items aren't
    /// shown.
    /// </summary>
    internal Func<string, Action, IFolderWatch> StartWatch = (path, changed) =>
        new FolderWatcher(
            path,
            NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes,
            changed);

    /// <summary>
    /// The watch on the folder open, once it has started. For tests.
    /// </summary>
    internal IFolderWatch? Watcher => watcher;

    // The watch on a folder on the network being started off the UI thread, which a read of the
    // folder waits for, so nothing after the read is missed, and which start that is: one
    // overtaken, the view gone somewhere else meanwhile, is let go of once it has started.
    Task<IFolderWatch?>? watchStarting;
    int watchGeneration;

    // The watch is on the network, where letting go of it waits on the network too.
    bool watchingRemotely;

    void Watch()
    {
        Unwatch();
        changes.Reset();
        parentChanges.Reset();
        renames.Clear();
        if (ListsPlaces)
        {
            return;
        }

        if (Archive is { } inArchive)
        {
            WatchArchive(inArchive.Archive);
            return;
        }

        // Starting a watch on the network waits on it, there and back to ask whether the folder
        // is there, to open it and to ask to hear of changes, with every window waiting, and for
        // as long as the network takes to give up on a server that has stopped answering. So it
        // is started off the UI thread. Nor is the folder above watched there: reading the
        // folder still finds that it has gone.
        if (IsRemote(CurrentPath))
        {
            WatchRemotely(CurrentPath);
            return;
        }

        try
        {
            watcher = StartWatch(CurrentPath, changes.Raise);
        }
        catch (Exception)
        {
            // Some locations can't be watched; F5 still works.
            watcher = null;
        }

        // A drive or a share has no folder above it to watch.
        var parent = Path.GetDirectoryName(CurrentPath);
        if (parent == null)
        {
            return;
        }

        try
        {
            parentWatcher = new(
                parent,
                NotifyFilters.DirectoryName,
                parentChanges.Raise,
                Path.GetFileName(CurrentPath),
                (from, to) => renames.Enqueue((from, to)));
        }
        catch (Exception)
        {
            // Not to be watched. Reading the folder still finds that it has gone.
            parentWatcher = null;
        }
    }

    // Inside a zip, at any depth, the zip itself is watched, in its folder. Written to, it is
    // read again. Renamed, the view follows it; gone, it leaves.
    void WatchArchive(string zip)
    {
        if (IsRemote(zip))
        {
            return;
        }

        try
        {
            parentWatcher = new(
                Path.GetDirectoryName(zip)!,
                NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                () =>
                {
                    changes.Raise();
                    parentChanges.Raise();
                },
                Path.GetFileName(zip),
                (from, to) => renames.Enqueue((from, to)));
        }
        catch (Exception)
        {
            // Not to be watched. F5 still reads it again.
            parentWatcher = null;
        }
    }

    // Starts the folder's watch off the UI thread, and keeps it once it has started, unless the
    // view has gone somewhere else meanwhile, or closed. What it hears before then, it doesn't
    // pass on once overtaken.
    void WatchRemotely(string path)
    {
        var generation = watchGeneration;
        var start = StartWatch;
        var changed = () =>
        {
            if (Volatile.Read(ref watchGeneration) == generation)
            {
                changes.Raise();
            }
        };
        var starting = Task.Run(() =>
        {
            try
            {
                return start(path, changed);
            }
            catch (Exception)
            {
                // Some locations can't be watched; F5 still works.
                return null;
            }
        });
        watchStarting = starting;
        _ = KeepWatch(starting, generation);
    }

    async Task KeepWatch(Task<IFolderWatch?> starting, int generation)
    {
        var started = await starting;
        if (started == null)
        {
            return;
        }

        if (generation != watchGeneration ||
            IsDisposed)
        {
            LetGoRemotely(started);
            return;
        }

        watcher = started;
        watchingRemotely = true;
    }

    static void LetGoRemotely(IFolderWatch watch) =>
        _ = Task.Run(watch.Dispose);

    void Unwatch()
    {
        StopWatchingFolder();
        parentWatcher?.Dispose();
        parentWatcher = null;
        StopWatchingPromoted();
    }

    // Lets go of the folder's own watch, and of one still starting once it has: one on the
    // network off the UI thread.
    void StopWatchingFolder()
    {
        Interlocked.Increment(ref watchGeneration);
        watchStarting = null;
        if (watcher != null &&
            watchingRemotely)
        {
            LetGoRemotely(watcher);
        }
        else
        {
            watcher?.Dispose();
        }

        watcher = null;
        watchingRemotely = false;
    }

    // A promoted file's date and size, or one made or deleted, is a change the folder's own watch
    // doesn't see, as the file is a folder down. So a root with files promoted to it is watched
    // all through, once a read has found it is one, and a change to a file a pattern names there
    // has it read again. Not on the network, where starting a watch waits on it.
    void WatchPromoted(string root, PromotedFiles? patterns)
    {
        if (patterns == null ||
            IsRemote(root))
        {
            StopWatchingPromoted();
            return;
        }

        if (promotedWatcher == null ||
            !Locations.Same(promotedRoot, root))
        {
            StopWatchingPromoted();
            StartWatchingPromoted(root);
        }

        promotedPatterns = patterns;
    }

    void StartWatchingPromoted(string root)
    {
        try
        {
            promotedWatcher = new(
                root,
                NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                changes.Raise,
                subfolders: true,
                changedAt: (path, _) =>
                {
                    if (promotedPatterns is { } current &&
                        current.Promotes(root, path))
                    {
                        changes.Raise();
                    }
                });
            promotedRoot = root;
        }
        catch (Exception)
        {
            // Not to be watched. F5 still reads the promoted files again.
            promotedWatcher = null;
        }
    }

    void StopWatchingPromoted()
    {
        promotedWatcher?.Dispose();
        promotedWatcher = null;
        promotedRoot = null;
        promotedPatterns = null;
    }

    // The folder's name came or went in its parent. Renamed, by anything, the view follows it to
    // its new name, as Explorer does. Gone, the view leaves it.
    bool OnParentChanged()
    {
        var renamed = new List<(string From, string To)>();
        while (renames.TryDequeue(out var rename))
        {
            renamed.Add(rename);
        }

        Follow(renamed);
        _ = LeaveIfGone();
        return true;
    }

    // A move or rename Lode did, heard on its thread, before what it let go of is watched again.
    // Posted, so it is followed ahead of anything those watches then report.
    void OnMoved(IReadOnlyList<(string From, string To)> moved)
    {
        try
        {
            context.Post(_ => Follow(moved), null);
        }
        catch (InvalidOperationException)
        {
            // Lode is exiting, and there is no longer a UI thread to tell.
        }
    }

    /// <summary>
    /// Follows folders moved or renamed, from where to where, as Explorer does: showing one, or
    /// a folder inside it, the view goes to where that is now, with what was selected still
    /// selected. Somewhere in the history inside one is where it went too, so Back goes there.
    /// </summary>
    internal void Follow(IReadOnlyList<(string From, string To)> moved)
    {
        if (IsDisposed ||
            moved.Count == 0)
        {
            return;
        }

        for (var index = 0; index < history.Count; index++)
        {
            history[index] = MovedTo(history[index], moved);
        }

        // A change of case alone is followed too, for the tab's name.
        var target = MovedTo(CurrentPath, moved);
        if (ListsPlaces ||
            string.Equals(target, CurrentPath, StringComparison.Ordinal))
        {
            // The view stays where it is, but what its search found may have moved.
            MoveFound(moved);
            return;
        }

        var kept = KeepMoved(moved);
        if (historyIndex < 0)
        {
            Open(target, null, kept);
            return;
        }

        history[historyIndex] = target;
        Open(target, historyIndex, kept);
    }

    // What a search found is not watched, as the folder's own items are. So what Lode moved or
    // renamed among it, or a folder it is in, is taken to where it is now, as what is deleted
    // is taken out (see DropDeletedFound). It leaves what was found where it no longer belongs
    // there: renamed to a name the filter doesn't match, or moved out from beneath the folder's
    // subfolders, into the folder itself, whose own items it is then among, or out of it.
    void MoveFound(IReadOnlyList<(string From, string To)> moved)
    {
        if (found.Count == 0)
        {
            return;
        }

        // A new list, not the one a merge may be reading.
        var kept = new List<FileEntry>(found.Count);
        var movedEntries = new List<FileEntry>();
        foreach (var entry in found)
        {
            var path = MovedTo(entry.FullPath, moved);
            if (string.Equals(path, entry.FullPath, StringComparison.Ordinal))
            {
                kept.Add(entry);
                continue;
            }

            var name = Path.GetFileName(path);
            if (Matches(filter, name) &&
                Path.GetDirectoryName(path) is { } folder &&
                !Locations.Same(folder, CurrentPath) &&
                Locations.IsWithin(folder, CurrentPath))
            {
                movedEntries.Add(entry with
                {
                    Name = name,
                    FullPath = path
                });
            }
        }

        if (kept.Count == found.Count)
        {
            return;
        }

        if (movedEntries.Count > 0 &&
            foundSort == (sortColumn, sortAscending))
        {
            // Put where they belong now, rather than everything found sorted again for them.
            SortEntries(movedEntries, sortColumn, sortAscending, gitCells);
            kept = Merge(kept, movedEntries, Order(sortColumn, sortAscending, gitCells));
        }
        else
        {
            // Sorted when next shown, as it was to be anyway.
            kept.AddRange(movedEntries);
        }

        found = kept;
        ShowFound();
    }

    // Where a path is now, after each move in turn.
    static string MovedTo(string path, IReadOnlyList<(string From, string To)> moved)
    {
        foreach (var (from, to) in moved)
        {
            path = Locations.Moved(path, from, to) ?? path;
        }

        return path;
    }

    // What is selected, and has the focus, by where each now is, to select again once the folder
    // has been read where it went.
    Kept KeepMoved(IReadOnlyList<(string From, string To)> moved)
    {
        HashSet<string> selected;
        string? focused;
        int topIndex;

        // Let go of while nobody was looking: what it held was remembered then.
        if (entries.Count == 0 &&
            remembered is { } kept)
        {
            selected = kept.Selected;
            focused = kept.Focused;
            topIndex = kept.TopIndex;
        }
        else
        {
            selected = SelectedEntries()
                .Select(_ => _.FullPath)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            focused = (list.FocusedItem?.Tag as FileEntry)?.FullPath;
            topIndex = FirstShown();
        }

        var movedFocus = focused == null ? null : MovedTo(focused, moved);
        return new(
            selected
                .Select(_ => MovedTo(_, moved))
                .ToHashSet(StringComparer.OrdinalIgnoreCase),
            movedFocus,
            topIndex);
    }

    /// <summary>
    /// Goes up to the nearest folder still there when the one the view shows has gone: deleted,
    /// sent to the Recycle Bin, renamed or moved, or on a drive that has been taken out. Explorer
    /// does the same. Asked off the UI thread. Nothing changes while the folder is there, or
    /// may be: one that can't be asked after, a share that doesn't answer say, hasn't gone.
    /// </summary>
    internal async Task LeaveIfGone()
    {
        if (ListsPlaces)
        {
            return;
        }

        var path = CurrentPath;
        var nearest = await Task.Run(() => NearestFolder(path));

        // Not gone, or gone somewhere else meanwhile.
        if (nearest == null ||
            IsDisposed ||
            !Locations.Same(CurrentPath, path))
        {
            return;
        }

        Open(nearest, null);
    }

    // For a folder that has gone, the nearest above it still there: a machine on the network,
    // or This PC, if nothing nearer. Null while the folder itself is there, or may be.
    /// <summary>
    /// The nearest folder above <paramref name="path"/> that is there, This PC at the last, or
    /// null when <paramref name="path"/> itself is not known to have gone.
    /// </summary>
    internal static string? NearestFolder(string path)
    {
        if (!IsGone(path))
        {
            return null;
        }

        var parent = Locations.Parent(path) ?? Locations.ThisPC;
        while (!Locations.IsThisPC(parent) &&
               !Locations.IsServer(parent) &&
               IsGone(parent))
        {
            parent = Locations.Parent(parent) ?? Locations.ThisPC;
        }

        return parent;
    }

    // Known not to be a folder there: nothing there, or a file in its place. Where it can't be
    // asked after, as when Lode is denied, or the network doesn't answer, it isn't known to
    // have gone.
    static bool IsGone(string path)
    {
        // In a zip that is there, a folder it no longer holds. A zip that can't be read, being
        // written say, as what writes it holds it, isn't known to have dropped it: it is read
        // again once written, as its folder is watched.
        if (Zip.Split(path) is { } inArchive)
        {
            return Zip.FindIfReadable(inArchive) is { } kind &&
                   kind != Zip.Kind.Folder;
        }

        try
        {
            return !File.GetAttributes(path).HasFlag(FileAttributes.Directory);
        }
        catch (Exception exception) when (MeansGone(exception))
        {
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    static bool MeansGone(Exception exception) =>
        exception is FileNotFoundException or DirectoryNotFoundException or DriveNotFoundException;

    // The folder changed. False while reading it again has to wait: for the read under way, for
    // the name being edited, or for somewhere on the network being asked after, which would go
    // there: read meanwhile, the folder being left would take Loading from the going, and
    // whoever awaits it would hear the view had loaded while it was still where it was.
    bool OnChanged()
    {
        if (loading || editing || looking != null)
        {
            return false;
        }

        if (!showing)
        {
            // Read when the view shows. Nothing more to learn by watching until then.
            stale = true;
            Unwatch();
            return true;
        }

        // Too soon after the last read, for how long that took. Looked at again next interval.
        if (Environment.TickCount64 < readAgainAt)
        {
            return false;
        }

        ReadAgain();
        return true;
    }

    static string FreeSpaceOf(string path, Func<string, string> freeSpace)
    {
        if (Locations.IsThisPC(path))
        {
            return "";
        }

        return freeSpace(path);
    }

    // Selecting a range raises one event per item; coalesce them into a single update.
    void QueueStatusChanged()
    {
        if (statusPending)
        {
            return;
        }

        if (!IsHandleCreated)
        {
            StatusChanged?.Invoke();
            return;
        }

        statusPending = true;
        BeginInvoke(() =>
        {
            statusPending = false;
            StatusChanged?.Invoke();
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ShellFileOperation.Moved -= OnMoved;
            CutItems.Changed -= OnCutChanged;
            GitCache.Stale -= OnGitStale;
            search?.Cancel();
            LetGoOfListed();
            gitCancel?.Cancel();
            changes.Dispose();
            parentChanges.Dispose();
            StopWatchingFolder();
            parentWatcher?.Dispose();
            promotedWatcher?.Dispose();
            marquee.Dispose();
            italic.Dispose();
            ageTimer.Dispose();

            // Taken from the list before it goes, as the list draws from it until it does.
            list.LargeImages = IntPtr.Zero;
            thumbnails?.Dispose();
        }

        base.Dispose(disposing);
    }
}
