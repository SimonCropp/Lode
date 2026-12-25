/// <summary>
/// What a folder holds, or why it can't be read.
/// </summary>
sealed record FolderListing(List<FileEntry> Entries, string? Problem)
{
    public static FolderListing Read(string folder)
    {
        var entries = new List<FileEntry>();
        try
        {
            foreach (var info in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                var directory = info is DirectoryInfo;
                entries.Add(new(info.Name, info.FullName, directory, directory ? 0 : Length(info), Modified(info), info.Attributes));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new([], exception.Message);
        }

        return new(entries, null);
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
    Kind
}
