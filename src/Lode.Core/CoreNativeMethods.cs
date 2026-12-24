/// <summary>
/// What Core asks of Windows itself, of its files, handles and processes, where .NET has no call
/// for it. Windows only: each is called behind <see cref="OperatingSystem.IsWindows()"/>, which
/// CA1416 holds Core to, with what macOS and Linux have instead beside it. What a window asks of
/// Windows is the Windows head's, in its NativeMethods.
/// </summary>
[SupportedOSPlatform("windows")]
static partial class CoreNativeMethods
{
    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int StrCmpLogicalW(string first, string second);

    // The code page of programs that know no Unicode, as the machine has it set.
    [LibraryImport("kernel32.dll")]
    public static partial uint GetOEMCP();

    public const int AttachParentProcess = -1;
    public const int StandardInputHandle = -10;
    public const int StandardOutputHandle = -11;

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AttachConsole(int processId);

    [LibraryImport("kernel32.dll")]
    public static partial IntPtr GetStdHandle(int handle);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetStdHandle(int which, IntPtr handle);

    public const uint HandleFlagInherit = 0x0001;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetHandleInformation(IntPtr handle, uint mask, uint flags);

    // A file opened as itself, not what a link of it points at, to ask only its attributes.
    public const uint FileReadAttributes = 0x0080;
    public const uint FileShareAll = 0x0007;
    public const uint OpenExisting = 3;
    public const uint FlagOpenReparsePoint = 0x0020_0000;
    public const uint FlagBackupSemantics = 0x0200_0000;
    public const int FileAttributeTagInfo = 9;
    public const uint ReparseTagSymlink = 0xA000_000C;

    [StructLayout(LayoutKind.Sequential)]
    public struct FileAttributeTag
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    public static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass, out FileAttributeTag info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static unsafe partial uint GetFinalPathNameByHandleW(SafeFileHandle file, char* path, uint length, uint flags);

    public const int FileIdInfo = 18;

    // FILE_ID_INFO: the volume a file is on, and which of its files it is, the 16 bytes of its
    // id as two numbers. The same under each name the file has.
    [StructLayout(LayoutKind.Sequential)]
    public struct FileId
    {
        public ulong Volume;
        public ulong Low;
        public ulong High;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetFileId(SafeFileHandle file, int infoClass, out FileId info, uint size);

    // What CreateDirectory fails with where something is there already. .NET's
    // Directory.CreateDirectory takes that as done, so can't say whether it made the folder.
    public const int ErrorAlreadyExists = 183;

    [LibraryImport("kernel32.dll", EntryPoint = "CreateDirectoryW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CreateDirectory(string path, IntPtr security);

    // The room on the drive a folder is on: what this user may write, which a quota can make
    // less than the drive has free, then the drive's size and what it has free. Any folder will
    // do, on a share, or a drive mounted in a folder, as DriveInfo, which takes a drive's
    // letter, can't. A share's must end in a backslash.
    [LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetDiskFreeSpaceEx(string folder, out ulong freeToCaller, out ulong total, out ulong free);

    public const uint ProcessQueryLimitedInformation = 0x1000;

    // PROCESSINFOCLASS's ProcessCommandLineInformation: a UNICODE_STRING, its characters straight
    // after it.
    public const int ProcessCommandLineInformation = 60;

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [LibraryImport("ntdll.dll")]
    public static partial int NtQueryInformationProcess(SafeProcessHandle process, int informationClass, [Out] byte[] information, int length, out int returnLength);
}
