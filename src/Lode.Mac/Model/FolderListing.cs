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
    Size
}
