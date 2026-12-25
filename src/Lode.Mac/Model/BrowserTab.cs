/// <summary>
/// One tab: a folder, what it lists, and what is picked out of it.
/// </summary>
sealed class BrowserTab(string folder)
{
    public string Folder { get; set; } = folder;

    /// <summary>
    /// When the tab was last looked at: now, for the one showing, and for another when it last
    /// was. What closing the tabs unused for a time goes by.
    /// </summary>
    public DateTimeOffset LastShown { get; set; }

    // Whether the folder is a zip, or a folder in one, worked out once for each place gone to.
    (string Folder, bool In)? inZip;

    /// <summary>
    /// Whether the folder shown is a zip, or a folder in one: shown as a folder, and not
    /// changed.
    /// </summary>
    public bool InZip
    {
        get
        {
            if (inZip?.Folder != Folder)
            {
                inZip = (Folder, Found == null && Zip.IsArchivePath(Folder));
            }

            return inZip.Value.In;
        }
    }

    public List<string> Back { get; } = [];

    public List<string> Forward { get; } = [];

    /// <summary>
    /// Everything the folder holds, as it was read.
    /// </summary>
    public List<FileEntry> Listed { get; set; } = [];

    /// <summary>
    /// What of <see cref="Listed"/> is shown, in the order shown.
    /// </summary>
    public List<FileEntry> Entries { get; set; } = [];

    /// <summary>
    /// The paths picked out. By path rather than by row, so they stay picked through a sort and
    /// through the folder being read again.
    /// </summary>
    public HashSet<string> Selected { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// The path the keyboard is on, which the arrows move from.
    /// </summary>
    public string? Focus { get; set; }

    /// <summary>
    /// The path Shift and a click or an arrow picks a run from.
    /// </summary>
    public string? Anchor { get; set; }

    /// <summary>
    /// How far down the rows are scrolled, in points.
    /// </summary>
    public float Scroll { get; set; }

    public GitReading Git { get; set; } = GitReading.None;

    /// <summary>
    /// Why the folder couldn't be read, shown in place of its rows.
    /// </summary>
    public string? Problem { get; set; }

    /// <summary>
    /// Whether the folder has been read since it was gone to, so one still being read isn't
    /// called empty.
    /// </summary>
    public bool IsRead { get; set; }

    /// <summary>
    /// Counts the reads asked for, so what one found is dropped where another was asked for
    /// since: the folder was left, or something was done in it, while it was being read.
    /// </summary>
    public int Asked { get; set; }

    /// <summary>
    /// A path to pick out once the folder is read: the file Lode was opened on, the folder just
    /// made, the folder come up out of.
    /// </summary>
    public string? SelectWhenRead { get; set; }

    /// <summary>
    /// How much of the last read asked for is still to come in: the rows, and what git says of
    /// them, are read apart. A folder that changes meanwhile is read again once both are in.
    /// </summary>
    public int Reading { get; set; }

    /// <summary>
    /// When something in the folder last changed with the rows not yet read again, so a burst of
    /// changes, a build's or a clone's, is read once it settles rather than at every file.
    /// </summary>
    public DateTime? ChangedAt { get; set; }

    /// <summary>
    /// When the first of those changes was, so a folder that never settles is still read every
    /// so often.
    /// </summary>
    public DateTime? ChangedSince { get; set; }

    /// <summary>
    /// What the search box says, which the rows are then those that match, of the folder and
    /// of every folder beneath it.
    /// </summary>
    public string Filter { get; set; } = "";

    /// <summary>
    /// What matched beneath the folder, once the search of it is in.
    /// </summary>
    public List<FileEntry> Beneath { get; set; } = [];

    /// <summary>
    /// Whether the folders beneath are still being searched.
    /// </summary>
    public bool Searching { get; set; }

    /// <summary>
    /// Whether the search stopped at the most it finds, with more there to find.
    /// </summary>
    public bool FoundMost { get; set; }

    /// <summary>
    /// Counts the searches asked for, so what one found is dropped where another was asked for
    /// since, and what stops the one running.
    /// </summary>
    public int Searched { get; set; }

    public CancelSource? Search { get; set; }

    /// <summary>
    /// What Find in Files found, for the tab that shows that in place of a folder's rows.
    /// </summary>
    public Found? Found { get; set; }

    public string Title
    {
        get
        {
            if (Found is { } found)
            {
                if (found.Results.Done)
                {
                    return "Find Results";
                }

                return "Find Results…";
            }

            return NameOf(Folder);
        }
    }

    /// <summary>
    /// What a folder is called: its name, or for the top of a volume, which has none, its path.
    /// </summary>
    public static string NameOf(string folder) =>
        Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } name ? name : folder;

    public int IndexOf(string? path) =>
        path == null ? -1 : Entries.FindIndex(_ => _.FullPath == path);
}
