/// <summary>
/// Finds the head for this machine, the program that draws Lode's windows, under heads/{rid}
/// beside the launcher: Windows Forms on Windows, AppKit on macOS. The exact runtime identifier
/// is tried first, then the plain os-arch one, as BuildMonitor finds its own.
/// </summary>
static class HeadLocator
{
    /// <summary>
    /// A head to start in place of the one beside the launcher: a build's, for a launcher run
    /// from its own build output, which has no heads beside it.
    /// </summary>
    public const string Variable = "Lode_Head";

    /// <summary>
    /// Whether a head is named to be started in place of the one beside the launcher.
    /// </summary>
    public static bool IsOverridden =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable));

    public static string? Find()
    {
        var overridden = Environment.GetEnvironmentVariable(Variable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return overridden;
        }

        return Find(AppContext.BaseDirectory, Rids(), OperatingSystem.IsWindows());
    }

    public static string? Find(string baseDirectory, IEnumerable<string> rids, bool windows)
    {
        var file = "Lode";
        if (windows)
        {
            file = "Lode.exe";
        }

        foreach (var rid in rids)
        {
            var candidate = Path.Combine(baseDirectory, "heads", rid, file);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    public static IEnumerable<string> Rids() =>
        Rids(RuntimeInformation.RuntimeIdentifier, RuntimeInformation.OSArchitecture, Platform());

    static string? Platform()
    {
        if (OperatingSystem.IsWindows())
        {
            return "win";
        }

        if (OperatingSystem.IsMacOS())
        {
            return "osx";
        }

        if (OperatingSystem.IsLinux())
        {
            return "linux";
        }

        return null;
    }

    /// <param name="platform">The first part of the plain identifier, win or osx, or null for a
    /// system there is none for.</param>
    public static IEnumerable<string> Rids(string runtimeIdentifier, Architecture architecture, string? platform)
    {
        yield return runtimeIdentifier;
        var name = architecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            _ => null
        };
        if (name == null ||
            platform == null)
        {
            yield break;
        }

        var plain = $"{platform}-{name}";
        if (plain != runtimeIdentifier)
        {
            yield return plain;
        }
    }
}
