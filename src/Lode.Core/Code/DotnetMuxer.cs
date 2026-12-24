/// <summary>
/// The dotnet that runs this process, for what Lode starts dotnet to do: an update of itself, or
/// clearing NuGet's caches.
/// </summary>
static class DotnetMuxer
{
    /// <summary>
    /// Its path, rather than whichever dotnet is first on the PATH, which for a Lode started at
    /// login, or by the file manager, may have none. Plain dotnet where it isn't beside the
    /// runtime, as for an app that carries its own.
    /// </summary>
    public static string Running()
    {
        // The runtime is {root}/shared/Microsoft.NETCore.App/{version}/, and the muxer is in {root}.
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var name = "dotnet";
        if (OperatingSystem.IsWindows())
        {
            name = "dotnet.exe";
        }

        var muxer = Path.Combine(root, name);
        if (File.Exists(muxer))
        {
            return muxer;
        }

        return "dotnet";
    }
}
