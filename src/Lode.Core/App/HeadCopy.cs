/// <summary>
/// The copy of the Windows head that the launcher starts, at one path every version shares.
/// </summary>
/// <remarks>
/// Windows 11 remembers whether a tray icon sits on the taskbar or behind the chevron by the path
/// of the program showing it, and lists each path it has seen under Other system tray icons. The
/// installed head is in a folder of the tool store named for its version, so run from there every
/// update was a path Windows had not seen: the icon went back to wherever a new one goes, and the
/// list gained a Lode for each version there had been. Before there was a launcher Lode ran as
/// the tool's shim, whose path no update changes.
/// <para>
/// So the head runs from a copy, refreshed from the installed version before each start. Nothing
/// then runs from the store but the launcher, for as long as a launch takes, so an update is not
/// held up by the Lode it is updating.
/// </para>
/// <para>
/// As BuildMonitor's HeadCopy, which this is taken from.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
static class HeadCopy
{
    /// <summary>
    /// Where the copy of the head of the tool with this shim is: with what else is this user's
    /// and this machine's alone, in a folder named for the tool path, so that a Lode installed
    /// a second time, with --tool-path, to try a version say, is not copied over the first.
    /// Named as the update's signal is (see <see cref="ToolUpdate.SignalName"/>).
    /// </summary>
    public static string For(string shim)
    {
        var tools = Path.GetFullPath(Path.GetDirectoryName(shim) ?? "");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(tools.ToUpperInvariant()));
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Lode",
            "Head",
            Convert.ToHexString(hash)[..8]);
    }

    /// <summary>
    /// The head to start: the copy of it, or <paramref name="head"/> itself.
    /// A head outside a tool store is a build's, run from where it was built, which no update
    /// moves. A copy that cannot be refreshed is one a head still running from it holds open, a
    /// copy of Lode run as administrator beside this one say, and starting the installed head
    /// instead costs only the icon's place, where starting a copy half refreshed would mix two
    /// versions.
    /// </summary>
    public static string Prepare(string head)
    {
        if (ToolUpdate.ShimFor(head) is not { } shim)
        {
            return head;
        }

        return Prepare(head, For(shim));
    }

    internal static string Prepare(string head, string target)
    {
        var source = Path.GetDirectoryName(head)!;
        try
        {
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var destination = Path.Combine(target, Path.GetRelativePath(source, file));
                if (Unchanged(file, destination))
                {
                    continue;
                }

                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(file, destination, true);
                File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(file));
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            return head;
        }

        return Path.Combine(target, Path.GetFileName(head));
    }

    // Skipping what is there already lets a second launch, made while the first one's head runs
    // from the copy, get past the files that head holds open.
    static bool Unchanged(string source, string destination)
    {
        var existing = new FileInfo(destination);
        if (!existing.Exists)
        {
            return false;
        }

        var file = new FileInfo(source);
        return existing.Length == file.Length &&
               existing.LastWriteTimeUtc == file.LastWriteTimeUtc;
    }
}
