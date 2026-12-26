using System.Security.Cryptography;
using System.Text;

/// <summary>
/// A folder for a test with a link to it beside it: a symbolic link, or on Windows a junction,
/// which needs no privilege. A window opened under <see cref="Link"/> has its folder reached
/// through a link, as a code folder kept on another drive is, where git has every path of it
/// with the link followed.
/// </summary>
sealed class LinkedFolder : IDisposable
{
    readonly string holder;

    /// <summary>
    /// The link, which leads to a folder beside it.
    /// </summary>
    public string Link { get; }

    LinkedFolder(string holder)
    {
        this.holder = holder;
        Link = Path.Combine(holder, "link");
    }

    // Named by a few letters that are the test's own on every run: its name is in the path of
    // the window's folder already, and twice is a longer path than Windows has for git.
    public static LinkedFolder Make([CallerFilePath] string file = "", [CallerMemberName] string member = "")
    {
        var test = SHA256.HashData(Encoding.UTF8.GetBytes($"{Path.GetFileNameWithoutExtension(file)}.{member}"));
        var linked = new LinkedFolder(Path.Combine(Path.GetTempPath(), "LodeMacLinks", Convert.ToHexString(test)[..8]));
        linked.Remove();
        var target = Directory.CreateDirectory(Path.Combine(linked.holder, "real")).FullName;
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(linked.Link, target);
            return linked;
        }

        using var mklink = Process.Start(
            new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linked.Link}\" \"{target}\"")
            {
                CreateNoWindow = true,
                RedirectStandardOutput = true
            })!;
        mklink.StandardOutput.ReadToEnd();
        mklink.WaitForExit();
        return linked;
    }

    public void Dispose() =>
        Remove();

    // The link first, and as a link: deleted with what is in it, what it leads to would be
    // emptied through it.
    void Remove()
    {
        if (Directory.Exists(Link))
        {
            Directory.Delete(Link);
        }

        if (!Directory.Exists(holder))
        {
            return;
        }

        // Git's objects are read only, which on Windows is enough to stop a folder being deleted.
        if (OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.EnumerateFiles(holder, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        Directory.Delete(holder, true);
    }
}
