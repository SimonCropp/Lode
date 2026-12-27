/// <summary>
/// What a folder holds, or why it can't be read.
/// </summary>
/// <param name="Refused">Whether it can't be for macOS not letting Lode, which the user can
/// change: see <see cref="FolderRefusal"/>.</param>
sealed record FolderListing(List<FileEntry> Entries, string? Problem, bool Refused = false)
{
    /// <summary>
    /// Everything in a folder, as it is listed for the rows and for the sidebar.
    /// </summary>
    public static IEnumerable<FileSystemInfo> Everything(string folder) =>
        new DirectoryInfo(folder).EnumerateFileSystemInfos();

    /// <param name="list">
    /// What lists the folder: <see cref="Everything"/>, but for a test of one macOS keeps from
    /// Lode, which a test can't make.
    /// </param>
    /// <param name="promoted">
    /// The files to list at a repository's root too, from the folders just below it, as
    /// Settings names them. Null for none.
    /// </param>
    public static FolderListing Read(string folder, Func<string, IEnumerable<FileSystemInfo>> list, PromotedFiles? promoted = null)
    {
        // A zip, or a folder in one, as the zip lists it.
        if (Zip.Split(folder) is { } inZip)
        {
            try
            {
                return new(Zip.List(inZip, folder), null);
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
            {
                return new([], exception.Message);
            }
        }

        var entries = new List<FileEntry>();
        try
        {
            foreach (var info in list(folder))
            {
                var directory = info is DirectoryInfo;
                entries.Add(new(info.Name, info.FullName, directory, directory ? 0 : Length(info), Modified(info), info.Attributes));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new([], exception.Message, FolderRefusal.Is(exception));
        }

        // The hidden ones too: the rows leave those out, or not, as they do the root's own.
        if (promoted != null &&
            CodeCommands.IsRepo(folder))
        {
            entries.AddRange(promoted.Find(entries, true, null));
        }

        return new(entries, null);
    }

    /// <summary>
    /// An item's name as the rows have it: with its folder after it, for one promoted to a
    /// repository's root that its name alone doesn't tell from another there.
    /// </summary>
    public static string NameOf(FileEntry entry)
    {
        if (entry.Ambiguous)
        {
            return $"{entry.Name} ({Path.GetFileName(entry.Folder)})";
        }

        return entry.Name;
    }

    // A link to a file that has gone is still listed, and has no length to ask for: asking threw,
    // and one dangling link in a folder left the whole folder unreadable.
    static long Length(FileSystemInfo info)
    {
        try
        {
            return ((FileInfo) info).Length;
        }
        catch (IOException)
        {
            return 0;
        }
    }

    static DateTime Modified(FileSystemInfo info)
    {
        try
        {
            return info.LastWriteTime;
        }
        catch (IOException)
        {
            return default;
        }
    }

    /// <summary>
    /// Folders first, then by the column, as the Windows head orders a folder: a name by its
    /// numbers as numbers, and a tie by name, so a sort by size or date is still in an order.
    /// </summary>
    /// <summary>
    /// What kind of thing an item is, told from its name alone: a folder, an app, a link, or a
    /// file of its extension.
    /// </summary>
    public static string Kind(FileEntry entry)
    {
        if (entry.IsDirectory)
        {
            if (Browser.IsBundle(entry.Name))
            {
                return "Application";
            }

            return "Folder";
        }

        if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
        {
            return "Alias";
        }

        // A name that is all extension, .gitignore say, has none to tell a kind from.
        var extension = Path.GetExtension(entry.Name);
        if (extension.Length < 2 ||
            extension.Length == entry.Name.Length)
        {
            return "Document";
        }

        return $"{extension[1..].ToUpperInvariant()} file";
    }

    public static Comparison<FileEntry> Order(SortColumn column, bool ascending, GitCells cells) =>
        (first, second) =>
        {
            if (first.IsDirectory != second.IsDirectory)
            {
                return first.IsDirectory ? -1 : 1;
            }

            var compared = column switch
            {
                SortColumn.Git => string.Compare(cells.Text(first), cells.Text(second), StringComparison.OrdinalIgnoreCase),
                // By their numbers as numbers: 1.10 after 1.9.
                SortColumn.Tag => NaturalOrder.Compare(cells.Tag(first), cells.Tag(second)),
                SortColumn.Version => NaturalOrder.Compare(cells.Version(first), cells.Version(second)),
                SortColumn.Modified => first.Modified.CompareTo(second.Modified),
                SortColumn.Size => first.Size.CompareTo(second.Size),
                SortColumn.Folder => NaturalOrder.Compare(first.Folder, second.Folder),
                // The youngest first: the other way round from the date it is told from.
                SortColumn.Age => second.Modified.CompareTo(first.Modified),
                SortColumn.Kind => string.Compare(Kind(first), Kind(second), StringComparison.OrdinalIgnoreCase),
                _ => 0
            };
            if (compared == 0)
            {
                compared = NaturalOrder.Compare(first.Name, second.Name);
            }

            // Two of one name, as a file promoted to a repository's root and one of the root's
            // own are, and as a search finds them: by the folder each is in, the root's first.
            if (compared == 0)
            {
                compared = NaturalOrder.Compare(first.Folder, second.Folder);
            }

            return ascending ? compared : -compared;
        };
}

enum SortColumn
{
    Name,
    Git,
    Modified,
    Size,
    Folder,
    Age,
    Kind,
    Tag,
    Version
}
