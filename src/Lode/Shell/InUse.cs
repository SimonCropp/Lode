/// <summary>
/// Which programs have a folder open: one running from it, or with it or anything beneath it
/// open, as the folder a terminal is in, or the one a build's MSBuild was last in. Windows won't
/// move such a folder, rename it or send it to the Recycle Bin, and its "Folder In Use" dialog
/// seldom says what has it.
/// </summary>
static class InUse
{
    /// <param name="Name">What it is called: for MSBuild and the compiler server that, which
    /// <paramref name="Build"/> says it is, and otherwise its program's description, Windows
    /// Terminal say, or the program's name where it has none.</param>
    /// <param name="Build">Left running by a build for the next, so can be ended.</param>
    public sealed record Holder(int Id, DateTime Started, string Name, bool Build);

    /// <summary>
    /// The programs, Lode aside, that have any of <paramref name="folders"/> open. Not those of
    /// another user, or elevated where Lode is not, which Windows won't let Lode look into.
    /// Tests replace it, so they find none of this machine's.
    /// </summary>
    internal static Func<IReadOnlyCollection<string>, IReadOnlyList<Holder>> Find = FindHolders;

    // How long to look. A handle that is not a file on disk, a pipe being read say, can keep
    // whoever asks about it waiting, though asking what kind it is, which is all that is asked
    // of those, is not known to. Should one, what was found by then is given.
    static readonly TimeSpan patience = TimeSpan.FromSeconds(5);

    internal static IReadOnlyList<Holder> FindHolders(IReadOnlyCollection<string> folders)
    {
        // The handle table is read as 64 bit Windows lays it out.
        if (folders.Count == 0 ||
            IntPtr.Size != 8)
        {
            return [];
        }

        var found = new List<Holder>();
        var thread = new Thread(
            () =>
            {
                try
                {
                    Scan(folders.Select(RealPath).ToList(), found);
                }
                catch (Exception)
                {
                    // Not found out, the operation goes ahead, and Windows says what it can.
                }
            })
        {
            Name = "Lode in use",
            IsBackground = true
        };
        thread.Start();
        thread.Join(patience);
        lock (found)
        {
            return found.ToList();
        }
    }

    const int headerSize = 16;
    const int entrySize = 40;
    const int entryProcess = 8;
    const int entryHandle = 16;
    const int entryType = 30;

    static void Scan(List<string> folders, List<Holder> found)
    {
        // Which type of object a file is has a number that differs between versions of Windows,
        // so is read from a handle known to be one.
        using var known = File.OpenHandle(Environment.ProcessPath!, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var table = Handles();
        var count = (int) BinaryPrimitives.ReadInt64LittleEndian(table);
        var own = Environment.ProcessId;
        var fileType = FileType(table, count, own, known.DangerousGetHandle());
        if (fileType == null)
        {
            return;
        }

        var byProcess = new Dictionary<int, List<IntPtr>>();
        for (var index = 0; index < count; index++)
        {
            var entry = table.AsSpan(headerSize + index * entrySize, entrySize);
            var process = (int) BinaryPrimitives.ReadInt64LittleEndian(entry[entryProcess..]);

            // Lode's own are let go of for the operation, and the kernel's are not to be had.
            if (process == own ||
                process is 0 or 4)
            {
                continue;
            }

            if (!byProcess.TryGetValue(process, out var handles))
            {
                handles = [];
                byProcess[process] = handles;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(entry[entryType..]) == fileType)
            {
                handles.Add((IntPtr) BinaryPrimitives.ReadInt64LittleEndian(entry[entryHandle..]));
            }
        }

        foreach (var (process, handles) in byProcess)
        {
            if (Holds(process, handles, folders) &&
                Describe(process) is { } holder)
            {
                lock (found)
                {
                    found.Add(holder);
                }
            }
        }
    }

    static byte[] Handles()
    {
        var table = new byte[1 << 22];
        while (true)
        {
            var status = NtQuerySystemInformation(SystemExtendedHandleInformation, table, table.Length, out var needed);
            if (status == StatusInfoLengthMismatch)
            {
                // More may be open by the time it is asked again.
                table = new byte[Math.Max(needed, table.Length) + (1 << 20)];
                continue;
            }

            if (status < 0)
            {
                throw new Win32Exception($"The handles open could not be read: 0x{status:X8}.");
            }

            return table;
        }
    }

    static ushort? FileType(byte[] table, int count, int process, IntPtr handle)
    {
        for (var index = 0; index < count; index++)
        {
            var entry = table.AsSpan(headerSize + index * entrySize, entrySize);
            if (BinaryPrimitives.ReadInt64LittleEndian(entry[entryProcess..]) == process &&
                BinaryPrimitives.ReadInt64LittleEndian(entry[entryHandle..]) == handle)
            {
                return BinaryPrimitives.ReadUInt16LittleEndian(entry[entryType..]);
            }
        }

        return null;
    }

    static bool Holds(int processId, List<IntPtr> handles, List<string> folders)
    {
        using var process = OpenProcess(ProcessDuplicateHandle | ProcessQueryLimitedInformation, false, processId);
        if (process.IsInvalid)
        {
            return false;
        }

        // Running from it, its program can't be deleted, though no handle of its says so.
        if (ImagePath(process) is { } image &&
            Within(image, folders))
        {
            return true;
        }

        var current = GetCurrentProcess();
        foreach (var handle in handles)
        {
            if (!DuplicateHandle(process, handle, current, out var copy, 0, false, DuplicateSameAccess))
            {
                copy.Dispose();
                continue;
            }

            using (copy)
            {
                if (GetFileType(copy) == FileTypeDisk &&
                    FinalPath(copy) is { } path &&
                    Within(path, folders))
                {
                    return true;
                }
            }
        }

        return false;
    }

    static bool Within(string path, List<string> folders)
    {
        foreach (var folder in folders)
        {
            if (Locations.IsWithin(path, folder))
            {
                return true;
            }
        }

        return false;
    }

    static Holder? Describe(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            var started = process.StartTime;
            if (BuildProcesses.ServerOf(process.ProcessName, processId) is { } server)
            {
                return new(processId, started, server, true);
            }

            return new(processId, started, ProgramName(process), false);
        }
        catch (Exception exception)
            when (
                exception is
                    ArgumentException or
                    InvalidOperationException or
                    Win32Exception)
        {
            // Ended meanwhile, and so let go.
            return null;
        }
    }

    static string ProgramName(Process process)
    {
        try
        {
            if (process.MainModule?.FileVersionInfo.FileDescription is { } description &&
                !string.IsNullOrWhiteSpace(description))
            {
                return description.Trim();
            }
        }
        catch (Exception exception)
            when (
                exception is
                    InvalidOperationException or
                    Win32Exception or
                    IOException)
        {
            // Its program can't be read: its name will do.
        }

        return process.ProcessName;
    }

    const int pathCapacity = 1024;

    static unsafe string? ImagePath(SafeProcessHandle process)
    {
        var buffer = stackalloc char[pathCapacity];
        uint length = pathCapacity;
        if (!QueryFullProcessImageNameW(process, 0, buffer, ref length))
        {
            return null;
        }

        return new(buffer, 0, (int) length);
    }

    // Where the folder really is, as the paths of what is open are given: junctions and links
    // on the way followed.
    static string RealPath(string folder)
    {
        var full = Path.GetFullPath(folder);
        using var handle = CreateFile(full, 0, FileShareAll, IntPtr.Zero, OpenExisting, FlagBackupSemantics, IntPtr.Zero);
        if (handle.IsInvalid)
        {
            return full;
        }

        return FinalPath(handle) ?? full;
    }

    static unsafe string? FinalPath(SafeFileHandle handle)
    {
        var buffer = stackalloc char[pathCapacity];
        var length = GetFinalPathNameByHandleW(handle, buffer, pathCapacity, 0);
        if (length is 0 or >= pathCapacity)
        {
            return null;
        }

        var path = new CharSpan(buffer, (int) length);
        const string network = @"\\?\UNC\";
        if (path.StartsWith(network, StringComparison.Ordinal))
        {
            return string.Concat(@"\\", path[network.Length..]);
        }

        const string local = @"\\?\";
        if (path.StartsWith(local, StringComparison.Ordinal))
        {
            return new(path[local.Length..]);
        }

        return new(path);
    }

    /// <summary>
    /// What has it open, as the question about it names them: MSBuild (3), Windows Terminal.
    /// </summary>
    public static string Describe(IReadOnlyList<Holder> holders) =>
        BuildProcesses.Describe(holders.Select(Running).ToList());

    /// <summary>
    /// Those a build left running, for <see cref="BuildProcesses.End"/> to end.
    /// </summary>
    public static IReadOnlyList<BuildProcesses.Running> Endable(IReadOnlyList<Holder> holders) =>
        holders
            .Where(_ => _.Build)
            .Select(Running)
            .ToList();

    static BuildProcesses.Running Running(Holder holder) =>
        new(holder.Id, holder.Started, holder.Name);
}
