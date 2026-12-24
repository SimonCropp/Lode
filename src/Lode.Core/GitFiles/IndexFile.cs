/// <summary>
/// The index, as git writes it, version 2, 3 or 4: a header, then an entry for each path staged,
/// in order of their paths' bytes, each with what its file was last seen to be and the blob
/// staged, then extensions, of which the cache tree is read: the tree each folder's entries
/// make, where still known. An extension git would need to understand, a split or sparse
/// index's, isn't read here.
/// </summary>
sealed class IndexFile
{
    public const ushort AssumeValid = 0x8000;
    const ushort extendedFlag = 0x4000;
    public const ushort SkipWorktree = 0x4000;
    public const ushort IntentToAdd = 0x2000;

    public struct Entry
    {
        public int PathStart;
        public int PathLength;
        public uint CtimeSeconds;
        public uint CtimeNanoseconds;
        public uint MtimeSeconds;
        public uint MtimeNanoseconds;
        public uint Mode;
        public uint Size;
        public ObjectId Id;
        public ushort Flags;
        public ushort Extended;

        public int Stage => (Flags >> 12) & 3;
    }

    public sealed class CacheTree
    {
        // -1 where git has let go of what the folder's tree is, since a file in it was staged.
        public int EntryCount { get; init; }
        public ObjectId Id { get; init; }
        public List<(byte[] Name, CacheTree Tree)> Children { get; } = [];

        public CacheTree? Child(ByteSpan name)
        {
            foreach (var (childName, tree) in Children)
            {
                if (name.SequenceEqual(childName))
                {
                    return tree;
                }
            }

            return null;
        }
    }

    public byte[] Paths { get; }
    public Entry[] Entries { get; }
    public CacheTree? Tree { get; }

    /// <summary>
    /// When the index was written, by its file: an entry for a file changed in that second or
    /// later may look unchanged when it isn't, so its content is looked at.
    /// </summary>
    public (long Seconds, long Nanoseconds) Timestamp { get; }

    /// <summary>
    /// How long the index's file is, which with <see cref="Timestamp"/> tells one written since
    /// from this one, as git writes it anew whatever it changes. 0 where there is none.
    /// </summary>
    public long Length { get; }

    /// <summary>
    /// What git writes at the end of the index, a hash of all before it, so it is another for any
    /// other index. All zeros where git was told to write none, with index.skipHash.
    /// </summary>
    ObjectId Checksum { get; }

    IndexFile(byte[] paths, Entry[] entries, CacheTree? tree, (long, long) timestamp, long length, ObjectId checksum = default)
    {
        Paths = paths;
        Entries = entries;
        Tree = tree;
        Timestamp = timestamp;
        Length = length;
        Checksum = checksum;
    }

    // The index last read of each git folder, for as long as something holds it, as a read of
    // the repository does, or the garbage collector is yet to let go of it: held weakly, so no
    // longer than it would be anyway. Read again, as it is on every read of the repository, and
    // nearly always as it was, as a file saved changes nothing in it, every path in it was read
    // anew, and an entry made for each, 2 MB or more for a repository of 15,000 files, on the
    // large object heap.
    static ConcurrentDictionary<string, WeakReference<IndexFile>> lastRead = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Lets go of the index last read of each git folder within <paramref name="path"/>, deleted
    /// or moved.
    /// </summary>
    public static void Gone(string path)
    {
        foreach (var (gitDir, _) in lastRead)
        {
            if (Locations.IsWithin(gitDir, path))
            {
                lastRead.TryRemove(gitDir, out _);
            }
        }
    }

    public ByteSpan PathOf(int index) =>
        Paths.AsSpan(Entries[index].PathStart, Entries[index].PathLength);

    public string PathText(int index) =>
        Encoding.UTF8.GetString(PathOf(index));

    /// <summary>
    /// The index of the git folder, or an empty one where there is none yet. Read whole, shared
    /// for writing and deleting, as git replaces the index by renaming another over it, which it
    /// couldn't while the file was mapped.
    /// </summary>
    public static IndexFile Read(string gitDir)
    {
        var path = Path.Combine(gitDir, "index");
        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var timestamp = UnixTime(File.GetLastWriteTimeUtc(handle));
            var length = RandomAccess.GetLength(handle);
            if (Unchanged(gitDir, handle, length, timestamp) is { } kept)
            {
                return kept;
            }

            var index = Read(handle, length, timestamp);
            lastRead.GetOrAdd(gitDir, static (_, read) => new(read), index).SetTarget(index);
            return index;
        }
        catch (Exception exception)
            when (
                exception is
                    FileNotFoundException or
                    DirectoryNotFoundException)
        {
            return new([], [], null, (0, 0), 0);
        }
    }

    /// <summary>
    /// The file read into memory of its own, let go of as soon as it is parsed, with only the
    /// paths kept from it: read as an array, it was OfficeIMO's 10.7 MB, of which its paths are
    /// 6, on the large object heap, which only a full collection gives back.
    /// </summary>
    // ReSharper disable once RedundantUnsafeContext
    static unsafe IndexFile Read(SafeFileHandle handle, long length, (long, long) timestamp)
    {
        if (length > Array.MaxLength)
        {
            throw new GitFilesException("The index is corrupt");
        }

        var buffer = (byte*)NativeMemory.Alloc((nuint)length);
        try
        {
            var bytes = new Span<byte>(buffer, (int)length);
            if (ReadAt(handle, bytes, 0) < bytes.Length)
            {
                throw new EndOfStreamException("The index was cut short as it was read");
            }

            return Parse(bytes, timestamp);
        }
        finally
        {
            NativeMemory.Free(buffer);
        }
    }

    // As much of the file as fills the buffer, from where it is told, or as there is.
    static int ReadAt(SafeFileHandle handle, Span<byte> buffer, long offset)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var got = RandomAccess.Read(handle, buffer[read..], offset + read);
            if (got == 0)
            {
                break;
            }

            read += got;
        }

        return read;
    }

    // The index last read of the git folder, where it is still held and git hasn't written
    // another since: one as long, written at the same time, and with the same checksum. Not one
    // git wrote no checksum for: two written in one tick of the clock file times come from, as
    // long as each other, as staging a file again leaves it, would be taken for the same.
    static IndexFile? Unchanged(string gitDir, SafeFileHandle handle, long length, (long, long) timestamp)
    {
        if (!lastRead.TryGetValue(gitDir, out var weak) ||
            !weak.TryGetTarget(out var kept) ||
            kept.Length != length ||
            kept.Timestamp != timestamp ||
            length < ObjectId.Length)
        {
            return null;
        }

        Span<byte> checksum = stackalloc byte[ObjectId.Length];
        if (ReadAt(handle, checksum, length - ObjectId.Length) < checksum.Length ||
            !checksum.ContainsAnyExcept((byte) 0) ||
            new ObjectId(checksum) != kept.Checksum)
        {
            return null;
        }

        return kept;
    }

    /// <summary>
    /// A time as git for Windows has a file's: seconds and nanoseconds since 1970.
    /// </summary>
    public static (long Seconds, long Nanoseconds) UnixTime(DateTime time)
    {
        var ticks = time.Ticks - DateTime.UnixEpoch.Ticks;
        return (Math.DivRem(ticks, TimeSpan.TicksPerSecond, out var remainder), remainder * 100);
    }

    static IndexFile Parse(ByteSpan span, (long, long) timestamp)
    {
        if (span.Length < 12 + ObjectId.Length ||
            !span[..4].SequenceEqual("DIRC"u8))
        {
            throw new GitFilesException("The index is corrupt");
        }

        var version = BinaryPrimitives.ReadUInt32BigEndian(span[4..]);
        if (version is < 2 or > 4)
        {
            throw new GitFilesException($"Index version {version} isn't read here");
        }

        // Each entry is 62 bytes before its path at least, so a count the file hasn't room for
        // is corrupt. Taken as it was, it sized the entries before any was read, and one past
        // what an array can hold ran out of memory, which isn't taken as a reason to leave the
        // repository to git, so the read failed.
        var given = BinaryPrimitives.ReadUInt32BigEndian(span[8..]);
        if (given > (uint)(span.Length - 12 - ObjectId.Length) / 62)
        {
            throw new GitFilesException("The index is corrupt");
        }

        var count = (int)given;
        var entries = new Entry[count];
        var end = span.Length - ObjectId.Length;
        var position = 12;
        var pathBytes = 0;
        byte[]? previous = null;
        var compressed = version == 4;
        List<byte>? built = null;
        if (compressed)
        {
            built = new(count * 32);
        }

        for (var index = 0; index < count; index++)
        {
            if (position + 62 > end)
            {
                throw new GitFilesException("The index is corrupt");
            }

            var entry = span[position..];
            ref var e = ref entries[index];
            e.CtimeSeconds = BinaryPrimitives.ReadUInt32BigEndian(entry);
            e.CtimeNanoseconds = BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            e.MtimeSeconds = BinaryPrimitives.ReadUInt32BigEndian(entry[8..]);
            e.MtimeNanoseconds = BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            e.Mode = BinaryPrimitives.ReadUInt32BigEndian(entry[24..]);
            e.Size = BinaryPrimitives.ReadUInt32BigEndian(entry[36..]);
            e.Id = new(entry.Slice(40, ObjectId.Length));
            e.Flags = BinaryPrimitives.ReadUInt16BigEndian(entry[60..]);
            var header = 62;
            if ((e.Flags & extendedFlag) != 0)
            {
                if (version < 3)
                {
                    throw new GitFilesException("The index is corrupt");
                }

                e.Extended = BinaryPrimitives.ReadUInt16BigEndian(entry[62..]);
                header = 64;
            }

            var nameStart = position + header;
            if (!compressed)
            {
                var nul = span[nameStart..end].IndexOf((byte)0);
                if (nul < 0)
                {
                    throw new GitFilesException("The index is corrupt");
                }

                // Where it is in the file, until the paths are copied out of it.
                e.PathStart = nameStart;
                e.PathLength = nul;
                pathBytes += nul;

                // Padded with one to eight NULs, to a multiple of eight.
                var length = header + nul;
                position += (length + 8) & ~7;
                continue;
            }

            // Version 4: how many bytes of the path before to drop, then the rest of this one.
            var at = nameStart;
            var drop = DecodeVarint(span, ref at);
            var suffixEnd = span[at..end].IndexOf((byte)0);
            if (suffixEnd < 0)
            {
                throw new GitFilesException("The index is corrupt");
            }

            // Of the first, there is no path before to drop any of.
            var kept = (previous?.Length ?? 0) - drop;
            if (kept < 0)
            {
                throw new GitFilesException("The index is corrupt");
            }

            var keep = (int)kept;

            var full = new byte[keep + suffixEnd];
            previous?.AsSpan(0, keep).CopyTo(full);
            span.Slice(at, suffixEnd).CopyTo(full.AsSpan(keep));
            e.PathStart = built!.Count;
            e.PathLength = full.Length;
            built.AddRange(full);
            previous = full;
            position = at + suffixEnd + 1;
        }

        byte[] paths;
        if (compressed)
        {
            paths = built!.ToArray();
        }
        else
        {
            // Each path end to end, as the index is read into memory let go of once it is parsed.
            paths = new byte[pathBytes];
            var at = 0;
            for (var index = 0; index < count; index++)
            {
                ref var e = ref entries[index];
                span.Slice(e.PathStart, e.PathLength).CopyTo(paths.AsSpan(at));
                e.PathStart = at;
                at += e.PathLength;
            }
        }

        CacheTree? tree = null;
        while (position + 8 <= end)
        {
            var signature = span.Slice(position, 4);
            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(span[(position + 4)..]);
            var data = span.Slice(position + 8, Math.Min(size, end - position - 8));
            if (signature.SequenceEqual("TREE"u8))
            {
                var at = 0;
                (_, tree) = ReadCacheTree(data, ref at);
            }
            else if (signature[0] is < (byte)'A' or > (byte)'Z')
            {
                // Lower case: one git must understand to read the index right, a split index's
                // link or a sparse index's sdir.
                throw new GitFilesException($"The index has a {Encoding.ASCII.GetString(signature)} extension, which isn't read here");
            }

            position += 8 + size;
        }

        return new(paths, entries, tree, timestamp, span.Length, new(span[end..]));
    }

    static long DecodeVarint(ByteSpan span, ref int position)
    {
        var c = span[position++];
        long value = c & 0x7f;
        while ((c & 0x80) != 0)
        {
            value++;
            c = span[position++];
            value = (value << 7) + (c & 0x7f);
        }

        return value;
    }

    // Each folder's: its name, NUL, how many entries it covers, -1 where let go of, a space, how
    // many folders in it, a line break, then its tree's id where known, then each folder's in it.
    static (byte[] Name, CacheTree Tree) ReadCacheTree(ByteSpan data, ref int position)
    {
        var nul = data[position..].IndexOf((byte)0);
        var name = data.Slice(position, nul).ToArray();
        position += nul + 1;
        var space = data[position..].IndexOf((byte)' ');
        var entryCount = int.Parse(data.Slice(position, space), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        position += space + 1;
        var newline = data[position..].IndexOf((byte)'\n');
        var subtrees = int.Parse(data.Slice(position, newline), NumberStyles.None, CultureInfo.InvariantCulture);
        position += newline + 1;
        ObjectId id = default;
        if (entryCount >= 0)
        {
            id = new(data.Slice(position, ObjectId.Length));
            position += ObjectId.Length;
        }

        var tree = new CacheTree
        {
            EntryCount = entryCount,
            Id = id
        };
        for (var index = 0; index < subtrees; index++)
        {
            tree.Children.Add(ReadCacheTree(data, ref position));
        }

        return (name, tree);
    }
}
