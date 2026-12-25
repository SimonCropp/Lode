/// <summary>
/// The shell's IFileOperation: the copy engine Explorer uses, with its progress dialog,
/// conflict prompts, Recycle Bin and undo. Unlike SHFileOperation it copes with paths longer
/// than 260 characters. It reports what each item became, which Lode's undo history needs: a
/// copy's or a move's new path (a "name - Copy" included), a renamed item's new path, and where
/// in the Recycle Bin a deleted item went.
/// </summary>
static class ShellFileOperation
{
    public const uint AllowUndo = 0x40;
    public const uint RenameOnCollision = 0x8;
    public const uint RecycleOnDelete = 0x80000;
    public const uint AddUndoRecord = 0x20000000;
    public const uint NoConfirmation = 0x10;
    // Asks before deleting outright what is too big for the Recycle Bin, even with NoConfirmation.
    public const uint WantNukeWarning = 0x4000;

    public enum Kind
    {
        Copy,
        Move,
        Delete,
        Rename
    }

    /// <summary>
    /// One item for <see cref="Run(IntPtr, Kind, IReadOnlyList{Item}, uint)"/>:
    /// <paramref name="Destination"/> is the folder a copy or move goes into, and
    /// <paramref name="NewName"/> the name it gets there, or the new name for a rename.
    /// </summary>
    public sealed record Item(string Source, string? Destination = null, string? NewName = null);

    /// <summary>
    /// An item done: what it became, as a path. For a delete, its path in the Recycle Bin, or
    /// null when it was deleted outright.
    /// </summary>
    public sealed record Change(string Source, string? Result);

    /// <summary>
    /// What happened. <paramref name="Succeeded"/> is false when the operation failed, was
    /// cancelled, or the user skipped something; <paramref name="Changes"/> lists the items done
    /// either way. <paramref name="Merged"/> lists the folders that went into one of the same
    /// name already there, each with the folder there: what was in it is in
    /// <paramref name="Changes"/> item by item, as the folder there is not new.
    /// <paramref name="Missing"/> lists the items that were not there, and were left out, so
    /// that the rest were done: <paramref name="Succeeded"/> is about those.
    /// </summary>
    public sealed record Outcome(bool Succeeded, IReadOnlyList<Change> Changes, IReadOnlyList<Change> Merged, IReadOnlyList<string> Missing)
    {
        public Outcome(bool succeeded, IReadOnlyList<Change> changes) :
            this(succeeded, changes, [], [])
        {
        }

        /// <summary>
        /// As an extract takes what moved it into place: where each item moved now is, and
        /// each folder there that was merged into.
        /// </summary>
        public Zip.Placed Placed() =>
            new(
                Changes.Where(_ => _.Result != null).Select(_ => _.Result!).ToList(),
                Merged.Where(_ => _.Result != null).Select(_ => _.Result!).ToList());

        /// <summary>
        /// Whether it was not all done because the user stopped it, with nothing in its way:
        /// No to Windows asking whether to delete, or its progress cancelled. Not so where what
        /// was cancelled is Windows' dialog about an item it could not take, a folder in use
        /// say: that item was refused, which is a failure (see <see cref="IsCancelled"/>).
        /// </summary>
        public bool Cancelled { get; init; }
    }

    // What PerformOperations fails with once the user has stopped it: ERROR_CANCELLED from its
    // progress, and COPYENGINE_E_USER_CANCELLED at a question or a dialog of Windows' own.
    const int progressCancelled = unchecked((int)0x800704C7);
    const int userCancelled = unchecked((int)0x80270000);

    // What Windows reports of an item, as no failure, that it nonetheless didn't do:
    // COPYENGINE_S_USER_IGNORED, Skip answered to its asking about one already there, and
    // COPYENGINE_S_PENDING, one put off, to be done later if at all.
    const int userIgnored = 0x00270005;
    const int pending = 0x0027000B;

    /// <summary>
    /// Whether what Windows reports of an item, <paramref name="result"/>, is its having done
    /// it. Not where it failed, nor where it was skipped or put off, each of which it reports
    /// as no failure: kept as a change all the same, a file skipped was among what an undo of
    /// the copy was of, though no copy of it was made.
    /// </summary>
    internal static bool IsDone(int result) =>
        result >= 0 &&
        result != userIgnored &&
        result != pending;

    /// <summary>
    /// Whether PerformOperations failing with <paramref name="result"/> is the user having
    /// stopped it with nothing in its way, rather than its having failed. Windows fails with
    /// the one result for No to its asking whether to delete, before it has started on any
    /// item, and for Cancel on its dialog about an item it could not take, Folder In Use say.
    /// They are told apart by <paramref name="refused"/>, whether it reported an item as not
    /// done, as it does that one.
    /// </summary>
    internal static bool IsCancelled(int result, bool refused) =>
        result == progressCancelled ||
        (result == userCancelled && !refused);

    /// <summary>
    /// What a move or a rename took from where to where, for a tab showing a folder that went,
    /// or one inside it, to follow. Raised on the operation's thread, before the folders it
    /// let go of are watched again.
    /// </summary>
    public static event Action<IReadOnlyList<(string From, string To)>>? Moved;

    /// <summary>
    /// Where what a move, a rename or a delete took away was, for Quick access, which keeps
    /// folders by their paths, to be read again. Raised on the operation's thread once it is
    /// done, as far as it got.
    /// </summary>
    public static event Action<IReadOnlyList<string>>? Gone;

    /// <summary>
    /// Runs one operation over <paramref name="sources"/>. <paramref name="destination"/> is the
    /// folder to copy or move into, or the new name for a rename.
    /// </summary>
    public static Outcome Run(IntPtr owner, Kind kind, IReadOnlyCollection<string> sources, string? destination, uint flags)
    {
        List<Item> items;
        if (kind == Kind.Rename)
        {
            items = sources.Select(_ => new Item(_, NewName: destination)).ToList();
        }
        else
        {
            items = sources.Select(_ => new Item(_, destination)).ToList();
        }

        return Run(owner, kind, items, flags);
    }

    public static Outcome Run(IntPtr owner, Kind kind, IReadOnlyList<Item> items, uint flags)
    {
        // Windows won't move a folder, rename it or send it to the Recycle Bin while anything
        // beneath it is watched, Lode's own watches included, so those let go until it is done.
        // A copy leaves what it copies where it is.
        using var letGo = kind == Kind.Copy ? null : FolderWatcher.LetGo(items.Select(_ => _.Source).ToList());
        var operation = (IFileOperation)new FileOperationObject();
        var created = new List<IShellItem>();
        var folders = new Dictionary<string, IShellItem>(StringComparer.OrdinalIgnoreCase);
        var sink = new ProgressSink(Merging(kind, items));
        var missing = new List<string>();
        uint cookie = 0;
        try
        {
            operation.SetOwnerWindow(owner);
            operation.SetOperationFlags(flags);
            operation.Advise(sink, out cookie);
            foreach (var item in items)
            {
                // Asked for something that is not there, Windows does none of it. One deleted or
                // moved since it was picked, from a search, a cut or a drag, is left out instead.
                if (TryCreateItem(item.Source) is not { } shellItem)
                {
                    missing.Add(item.Source);
                    continue;
                }

                created.Add(shellItem);
                switch (kind)
                {
                    case Kind.Copy:
                        operation.CopyItem(shellItem, Folder(item.Destination!), item.NewName, IntPtr.Zero);
                        break;
                    case Kind.Move:
                        operation.MoveItem(shellItem, Folder(item.Destination!), item.NewName, IntPtr.Zero);
                        break;
                    case Kind.Delete:
                        operation.DeleteItem(shellItem, IntPtr.Zero);
                        break;
                    case Kind.Rename:
                        operation.RenameItem(shellItem, item.NewName!, IntPtr.Zero);
                        break;
                }
            }

            if (created.Count == 0)
            {
                return new(true, [], [], missing);
            }

            // Fails when the user cancels, which is not an error worth an exception. What was
            // done before then still went where it went.
            var result = operation.PerformOperations();
            if (kind is Kind.Move or Kind.Rename)
            {
                // A folder merged went too, for a tab showing it to follow.
                TellMoved([.. sink.Merged, .. sink.Changes]);
            }

            if (kind != Kind.Copy)
            {
                TellGone([.. sink.Merged, .. sink.Changes]);
            }

            if (result < 0)
            {
                return new(false, sink.Changes, sink.Merged, missing)
                {
                    Cancelled = IsCancelled(result, sink.Refused)
                };
            }

            operation.GetAnyOperationsAborted(out var aborted);
            return new(!aborted, sink.Changes, sink.Merged, missing);
        }
        finally
        {
            if (cookie != 0)
            {
                operation.Unadvise(cookie);
            }

            foreach (var item in created.Concat(folders.Values))
            {
                Marshal.FinalReleaseComObject(item);
            }

            Marshal.FinalReleaseComObject(operation);
        }

        IShellItem Folder(string path)
        {
            if (!folders.TryGetValue(path, out var folder))
            {
                // Nothing can go into a folder that has gone, dropped on in the tree say, so none
                // of it is done.
                folder = TryCreateItem(path) ?? throw new DirectoryNotFoundException($"Lode can't find the folder '{path}'.");
                folders[path] = folder;
            }

            return folder;
        }
    }

    // The folders a copy, move or rename merges into one of the same name, each as where it
    // is: one that is already where it is put, or that an earlier item of the operation is put
    // first, two folders of one name from different folders, as a search finds them. Windows
    // reports such a folder done, as if it were made there, whatever was there. Looked for
    // before the operation, since by the time it is reported the folder would be there either
    // way. Each folder inside one merged is merged in its turn where one there has its name.
    static HashSet<string> Merging(Kind kind, IReadOnlyList<Item> items)
    {
        var merging = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The folders put at each place so far, by the items before
        var put = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            // A copy into the folder it came from makes "name - Copy", and a rename that only
            // changes case is the folder itself.
            if (Target(kind, item) is not { } target ||
                Locations.Same(item.Source, target) ||
                !Directory.Exists(item.Source))
            {
                continue;
            }

            target = Path.TrimEndingDirectorySeparator(target);
            List<string> there = [];
            if (Directory.Exists(target))
            {
                there.Add(target);
            }

            if (put.TryGetValue(target, out var before))
            {
                there.AddRange(before);
            }
            else
            {
                before = [];
                put[target] = before;
            }

            Add(item.Source, there);
            before.Add(item.Source);
        }

        return merging;

        // there: the folders that are, or by then have gone, where the source is put
        void Add(string source, List<string> there)
        {
            if (there.Count == 0)
            {
                return;
            }

            merging.Add(Path.TrimEndingDirectorySeparator(source));
            try
            {
                foreach (var folder in Directory.EnumerateDirectories(source))
                {
                    var name = Path.GetFileName(folder);
                    Add(
                        folder,
                        there
                            .Select(_ => Path.Combine(_, name))
                            .Where(Directory.Exists)
                            .ToList());
                }
            }
            catch (Exception exception)
                when (
                    exception is
                        IOException or
                        UnauthorizedAccessException)
            {
                // What can't be read here can't be copied either.
            }
        }
    }

    static string? Target(Kind kind, Item item)
    {
        var name = item.NewName ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Source));
        switch (kind)
        {
            case Kind.Copy or Kind.Move when item.Destination != null:
                return Path.Combine(item.Destination, name);
            case Kind.Rename when Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(item.Source)) is { } parent:
                return Path.Combine(parent, name);
        }

        return null;
    }

    static void TellMoved(IReadOnlyList<Change> changes)
    {
        var moved = changes
            // A change of case only is followed too, for the tab's name.
            .Where(_ => _.Result != null &&
                        !string.Equals(_.Source, _.Result, StringComparison.Ordinal))
            .Select(_ => (_.Source, _.Result!))
            .ToList();
        if (moved.Count > 0)
        {
            Moved?.Invoke(moved);
        }
    }

    static void TellGone(IReadOnlyList<Change> changes)
    {
        if (changes.Count > 0)
        {
            Gone?.Invoke(changes.Select(_ => _.Source).ToList());
        }
    }

    const int fileNotFound = unchecked((int)0x80070002);
    const int pathNotFound = unchecked((int)0x80070003);

    // Null for what is not there.
    static IShellItem? TryCreateItem(string path)
    {
        var result = SHCreateItemFromParsingName(path, IntPtr.Zero, typeof(IShellItem).GUID, out var item);
        if (result is fileNotFound or pathNotFound)
        {
            return null;
        }

        Marshal.ThrowExceptionForHR(result);
        return (IShellItem)item;
    }

    const uint fileSystemPath = 0x80058000;
    const uint desktopAbsoluteParsing = 0x80028000;

    /// <summary>
    /// Where on disk the shell's name for a folder is, "shell:downloads" say. Null for one it
    /// doesn't know, or one with no place on disk, such as the Recycle Bin.
    /// </summary>
    internal static string? FileSystemPathOf(string parsingName)
    {
        IShellItem? item;
        try
        {
            item = TryCreateItem(parsingName);
        }
        catch (Exception exception)
            when (
                exception is
                    COMException or
                    ArgumentException)
        {
            return null;
        }

        if (item == null)
        {
            return null;
        }

        try
        {
            if (item.GetDisplayName(fileSystemPath, out var name) < 0 ||
                name == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return Marshal.PtrToStringUni(name);
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(item);
        }
    }

    // A file system path where the item has one, otherwise the shell's own name for it.
    static string? PathOf(IShellItem? item)
    {
        if (item == null)
        {
            return null;
        }

        foreach (var form in new[] { fileSystemPath, desktopAbsoluteParsing })
        {
            if (item.GetDisplayName(form, out var name) < 0 ||
                name == IntPtr.Zero)
            {
                continue;
            }

            try
            {
                return Marshal.PtrToStringUni(name);
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
            }
        }

        return null;
    }

    // Hears each item finish, on the thread running the operation.
    [ComVisible(true)]
    internal sealed class ProgressSink(HashSet<string> merging) : IFileOperationProgressSink
    {
        List<Change> changes = [];

        /// <summary>
        /// The folders merged into one already there, each with the folder there.
        /// </summary>
        public List<Change> Merged { get; } = [];

        // Where each item done now is, or was, for one deleted outright.
        HashSet<string>.AlternateLookup<CharSpan> places =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                .GetAlternateLookup<CharSpan>();

        /// <summary>
        /// The items done, less what is inside a folder among them. Windows copies a folder by
        /// making it and then copying each thing in it, and reports every one. What was done is
        /// the folder: sent to the Recycle Bin to undo the copy, it takes what it holds with it,
        /// and those could not then be sent after it.
        /// </summary>
        public List<Change> Changes =>
            changes
                .Where(_ => IsOfMerged(_) || !IsInside(Place(_)))
                .ToList();

        // Whether it was in a folder merged, so went item by item, whatever it went into: the
        // folder another of the name, moved whole before it, made there say.
        bool IsOfMerged(Change change) =>
            Path.GetDirectoryName(change.Source) is { } folder &&
            merging.Contains(folder);

        /// <summary>
        /// Whether an item was reported as not done: one Windows could not take, whatever was
        /// then answered to its dialog about it.
        /// </summary>
        public bool Refused { get; private set; }

        void Record(IShellItem? item, int result, IShellItem? newlyCreated)
        {
            if (result < 0)
            {
                Refused = true;
                return;
            }

            if (!IsDone(result) ||
                PathOf(item) is not { } source)
            {
                return;
            }

            // Nearly all of a big copy is inside a folder reported before it, and is not kept.
            // A folder reported after what is in it is seen to when the changes are asked for.
            var change = new Change(source, PathOf(newlyCreated));
            // A folder merged into one already there is not new there, nor did it go there whole:
            // what was in it is reported, and kept, item by item.
            if (change.Result != null &&
                merging.Contains(change.Source))
            {
                Merged.Add(change);
                return;
            }

            var place = Place(change);
            if (!IsOfMerged(change) &&
                IsInside(place))
            {
                return;
            }

            places.Set.Add(place);
            changes.Add(change);
        }

        // By where it went rather than where it was: a file picked beside the folder it is in,
        // from a search say, is copied twice, once with the folder and once by itself.
        static string Place(Change change) =>
            change.Result ?? change.Source;

        bool IsInside(string place)
        {
            for (var folder = Path.GetDirectoryName(place.AsSpan()); !folder.IsEmpty; folder = Path.GetDirectoryName(folder))
            {
                if (places.Contains(folder))
                {
                    return true;
                }
            }

            return false;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, IShellItem? item, string? newName) => 0;

        public int PostRenameItem(uint flags, IShellItem? item, string? newName, int result, IShellItem? newlyCreated)
        {
            Record(item, result, newlyCreated);
            return 0;
        }

        public int PreMoveItem(uint flags, IShellItem? item, IShellItem? destination, string? newName) => 0;

        public int PostMoveItem(uint flags, IShellItem? item, IShellItem? destination, string? newName, int result, IShellItem? newlyCreated)
        {
            Record(item, result, newlyCreated);
            return 0;
        }

        public int PreCopyItem(uint flags, IShellItem? item, IShellItem? destination, string? newName) => 0;

        public int PostCopyItem(uint flags, IShellItem? item, IShellItem? destination, string? newName, int result, IShellItem? newlyCreated)
        {
            Record(item, result, newlyCreated);
            return 0;
        }

        public int PreDeleteItem(uint flags, IShellItem? item) => 0;

        public int PostDeleteItem(uint flags, IShellItem? item, int result, IShellItem? newlyCreated)
        {
            Record(item, result, newlyCreated);
            return 0;
        }

        public int PreNewItem(uint flags, IShellItem? destination, string? newName) => 0;
        public int PostNewItem(uint flags, IShellItem? destination, string? newName, string? template, uint attributes, int result, IShellItem? newItem) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        [MarshalAs(UnmanagedType.LPStruct)] Guid interfaceId,
        [MarshalAs(UnmanagedType.Interface)] out object item);

    [ComImport]
    [Guid("3ad05575-8857-4850-9277-11b85bdb8e09")]
    class FileOperationObject;

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe")]
    internal interface IShellItem
    {
        [PreserveSig]
        int BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid interfaceId, out IntPtr result);

        [PreserveSig]
        int GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint form, out IntPtr name);

        [PreserveSig]
        int GetAttributes(uint mask, out uint attributes);

        [PreserveSig]
        int Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
    interface IFileOperationProgressSink
    {
        [PreserveSig]
        int StartOperations();

        [PreserveSig]
        int FinishOperations(int result);

        [PreserveSig]
        int PreRenameItem(uint flags, IShellItem? item, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostRenameItem(uint flags, IShellItem? item, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? newlyCreated);

        [PreserveSig]
        int PreMoveItem(uint flags, IShellItem? item, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostMoveItem(uint flags, IShellItem? item, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? newlyCreated);

        [PreserveSig]
        int PreCopyItem(uint flags, IShellItem? item, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostCopyItem(uint flags, IShellItem? item, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int result, IShellItem? newlyCreated);

        [PreserveSig]
        int PreDeleteItem(uint flags, IShellItem? item);

        [PreserveSig]
        int PostDeleteItem(uint flags, IShellItem? item, int result, IShellItem? newlyCreated);

        [PreserveSig]
        int PreNewItem(uint flags, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostNewItem(uint flags, IShellItem? destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, [MarshalAs(UnmanagedType.LPWStr)] string? template, uint attributes, int result, IShellItem? newItem);

        [PreserveSig]
        int UpdateProgress(uint total, uint done);

        [PreserveSig]
        int ResetTimer();

        [PreserveSig]
        int PauseTimer();

        [PreserveSig]
        int ResumeTimer();
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8")]
    interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(IntPtr dialog);
        void SetProperties(IntPtr properties);
        void SetOwnerWindow(IntPtr owner);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IntPtr sink);
        void RenameItems([MarshalAs(UnmanagedType.IUnknown)] object items, [MarshalAs(UnmanagedType.LPWStr)] string newName);
        void MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IntPtr sink);
        void MoveItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem destination);
        void CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? copyName, IntPtr sink);
        void CopyItems([MarshalAs(UnmanagedType.IUnknown)] object items, IShellItem destination);
        void DeleteItem(IShellItem item, IntPtr sink);
        void DeleteItems([MarshalAs(UnmanagedType.IUnknown)] object items);
        void NewItem(IShellItem folder, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IntPtr sink);
        [PreserveSig]
        int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }
}
