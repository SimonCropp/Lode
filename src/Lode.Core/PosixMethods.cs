/// <summary>
/// What Core asks of macOS and Linux themselves, where .NET has no call for it, each beside the
/// call Windows has for the same in <see cref="CoreNativeMethods"/>.
/// </summary>
[UnsupportedOSPlatform("windows")]
static partial class PosixMethods
{
    // With no buffer given, realpath allocates the answer, which the caller frees.
    [LibraryImport("libc", EntryPoint = "realpath", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial IntPtr ResolvePath(string path, IntPtr resolved);

    [LibraryImport("libc", EntryPoint = "free")]
    private static partial void Free(IntPtr memory);

    /// <summary>
    /// Makes one descriptor a copy of another, dup2(2): what was open as <c>to</c> is closed,
    /// and a process started from then on is given the copy, whatever the original was opened
    /// to keep from them.
    /// </summary>
    [LibraryImport("libc", EntryPoint = "dup2", SetLastError = true)]
    public static partial int Duplicate(int from, int to);

    [LibraryImport("libc", EntryPoint = "dup", SetLastError = true)]
    private static partial int Copy(int descriptor);

    // Declared with the two arguments it is called with. ioctl takes more, as fcntl does, and a
    // call that passes any of those is laid out another way on an Apple Silicon Mac than these
    // imports lay one out: this one passes none, so it is the same call everywhere.
    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int Control(int descriptor, nuint request);

    // FIOCLEX, which closes a descriptor in a process started from this one: Linux's number
    // for it, and the one macOS and the BSDs share.
    static nuint closeOnStart = OperatingSystem.IsLinux() ? 0x5451u : 0x20006601u;

    /// <summary>
    /// A copy of a descriptor that is this process's alone, dup(2): it goes on naming what the
    /// original named, whatever is later put over the original, and no process started is
    /// given it.
    /// </summary>
    public static SafeFileHandle OwnCopy(int descriptor)
    {
        var copy = Copy(descriptor);
        if (copy < 0)
        {
            throw new IOException($"Descriptor {descriptor} could not be copied: error {Marshal.GetLastPInvokeError()}.");
        }

        var handle = new SafeFileHandle(copy, true);
        if (Control(copy, closeOnStart) < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            handle.Dispose();
            throw new IOException($"The copy of descriptor {descriptor} could not be kept from processes started: error {error}.");
        }

        return handle;
    }

    /// <summary>
    /// Where a path really is, every link on the way followed, as realpath(3) has it. Null where
    /// it can't be resolved: nothing is there, or a folder on the way can't be gone into.
    /// </summary>
    public static string? RealPath(string path)
    {
        var resolved = ResolvePath(path, IntPtr.Zero);
        if (resolved == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(resolved);
        }
        finally
        {
            Free(resolved);
        }
    }
}
