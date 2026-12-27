/// <summary>
/// Lode as an app of macOS's: Lode.app in the user's Applications folder. A dotnet tool is a
/// bare program, which Finder, the Dock and Launch Services know nothing of: it can't be kept in
/// the Dock, has no icon there, and can be handed neither a folder nor a link. So Lode makes the
/// app itself: a copy of its head for this Mac, an Info.plist that says what it opens, an icon,
/// and a note of what it is a copy of, for the copy to be made again once the tool is updated.
/// </summary>
/// <remarks>
/// A copy, rather than a script that starts the tool's own head. macOS takes the program it
/// started to be the app, so a script that started another program would leave the app with
/// nothing running to hand a link to, and on Apple silicon an app whose program is a script is
/// taken for Intel's. Everything here is files, so it is made, and tested, on any system.
/// </remarks>
sealed class AppBundle(string path)
{
    /// <summary>
    /// What macOS knows the app by: what a default app is remembered as, whichever copy it is.
    /// </summary>
    public const string Identifier = "com.simoncropp.lode";

    public const string Name = "Lode.app";

    // The head's own program, which is the app's: CFBundleExecutable.
    public const string Program = "Lode";

    // What tells one build of the head from another.
    const string assembly = "Lode.dll";

    /// <summary>
    /// What an app is made with besides the head.
    /// </summary>
    /// <param name="Version">Lode's version, which Finder's Get Info shows.</param>
    /// <param name="Schemes">The schemes of the links the app says it opens. Only those Lode has
    /// been asked to take: an app that says it opens a link is handed it where nothing else
    /// does, asked or not.</param>
    /// <param name="Variables">What the app is started with, which the Dock has none of: the
    /// PATH git and dotnet are found on, where the .NET that runs Lode is, and the tool's
    /// command, which is what is updated.</param>
    public sealed record Setup(string Version, IReadOnlyList<string> Schemes, IReadOnlyDictionary<string, string> Variables)
    {
        /// <summary>
        /// As this process stands: its PATH, the .NET running it, and the tool it is of.
        /// </summary>
        public static Setup ForThisProcess(IEnumerable<string> schemes, string? shim)
        {
            var environment = new SortedDictionary<string, string>(StringComparer.Ordinal);
            if (Environment.GetEnvironmentVariable("PATH") is {Length: > 0} searched)
            {
                environment["PATH"] = searched;
            }

            // Where it isn't in the one place a program started by the Dock looks for it.
            var dotnet = DotnetMuxer.Running();
            if (Path.IsPathRooted(dotnet) &&
                Path.GetDirectoryName(dotnet) is { } root)
            {
                environment["DOTNET_ROOT"] = root;
            }

            if (shim != null)
            {
                environment[Updates.ShimVariable] = shim;
            }

            return new(
                RunningVersion(),
                schemes.Order(StringComparer.Ordinal).ToList(),
                environment);
        }

        static string RunningVersion()
        {
            var core = typeof(AppBundle).Assembly;
            var informational = core.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (informational is {Length: > 0})
            {
                // Without the commit a build adds after a plus.
                return informational.Split('+')[0];
            }

            return core.GetName().Version?.ToString(3) ?? "0.0.0";
        }
    }

    public string Location => path;

    string Contents => Path.Combine(path, "Contents");

    string PlistPath => Path.Combine(Contents, "Info.plist");

    string NotePath => Path.Combine(Contents, "Resources", "head.txt");

    /// <summary>
    /// The app in the user's own Applications folder, which needs no administrator to write to,
    /// and which Spotlight and Launchpad list as they do the one for everybody.
    /// </summary>
    public static AppBundle ForUser() =>
        new(Path.Combine(Locations.Home, "Applications", Name));

    /// <summary>
    /// The app this process is the program of, or null for one that is a tool's head, or a
    /// build's.
    /// </summary>
    public static AppBundle? Running() =>
        Containing(AppContext.BaseDirectory);

    /// <summary>
    /// The app whose programs <paramref name="directory"/> holds: Contents/MacOS of one.
    /// </summary>
    public static AppBundle? Containing(string directory)
    {
        var programs = Path.TrimEndingDirectorySeparator(directory);
        if (Path.GetFileName(programs) != "MacOS" ||
            Path.GetDirectoryName(programs) is not { } contents ||
            Path.GetFileName(contents) != "Contents" ||
            Path.GetDirectoryName(contents) is not { } bundle ||
            !bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return new(bundle);
    }

    /// <summary>
    /// Whether the app is there and is one Lode made, by its note. Another Lode.app, put there
    /// by hand say, is never written over nor removed.
    /// </summary>
    public bool IsLodes =>
        File.Exists(NotePath);

    /// <summary>
    /// The folder of the head the app is a copy of, or null where it says none.
    /// </summary>
    public string? SourceHead()
    {
        if (ReadOrNull(NotePath) is not { } note)
        {
            return null;
        }

        var head = note.Split('\n')[0];
        if (head.Length == 0)
        {
            return null;
        }

        return head;
    }

    /// <summary>
    /// Whether the app is a copy of <paramref name="head"/> as it now is, and says what
    /// <paramref name="setup"/> has it say.
    /// </summary>
    public bool IsCurrent(string head, Setup setup) =>
        IsCopyOf(head) &&
        ReadOrNull(PlistPath) == InfoPlist(setup);

    bool IsCopyOf(string head) =>
        ReadOrNull(NotePath) == Note(head);

    /// <summary>
    /// Makes the app current: the head copied again where it has changed, a tool updated say,
    /// and otherwise only what it says of itself written again, where that has. Null once it is,
    /// or why it couldn't be made so.
    /// </summary>
    public string? Refresh(string head, Setup setup)
    {
        if (!IsCopyOf(head))
        {
            return Make(head, setup);
        }

        return Describe(setup);
    }

    /// <summary>
    /// Writes what the app says of itself, where it says something else: the links it opens,
    /// once one is taken or given back. Null once written, or why it couldn't be.
    /// </summary>
    public string? Describe(Setup setup)
    {
        if (!IsLodes)
        {
            return $"There is no {Name} of Lode's at {path}.";
        }

        var plist = InfoPlist(setup);
        if (ReadOrNull(PlistPath) == plist)
        {
            return null;
        }

        try
        {
            File.WriteAllText(PlistPath, plist);
            Touch();
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    /// <summary>
    /// Makes the app, or makes it again, as a copy of <paramref name="head"/>. The new contents
    /// are put together beside the old and take their place in one move, so one that can't be
    /// made leaves the app as it was. Null once made, or why it couldn't be.
    /// </summary>
    public string? Make(string head, Setup setup)
    {
        if (Directory.Exists(path) &&
            !IsLodes &&
            Directory.EnumerateFileSystemEntries(path).Any())
        {
            return $"There is a {Name} at {path} already, which Lode didn’t make.";
        }

        if (!File.Exists(Path.Combine(head, Program)))
        {
            return $"Lode’s program for this Mac isn’t in {head}.";
        }

        var fresh = Path.Combine(path, "Contents.new");
        var old = Path.Combine(path, "Contents.old");
        try
        {
            Directory.CreateDirectory(path);
            Clear(fresh);
            Clear(old);
            CopyFolder(head, Path.Combine(fresh, "MacOS"));
            var resources = Path.Combine(fresh, "Resources");
            Directory.CreateDirectory(resources);
            File.WriteAllBytes(Path.Combine(resources, "Lode.icns"), Icns(IconPng()));
            File.WriteAllText(Path.Combine(resources, "head.txt"), Note(head));
            File.WriteAllText(Path.Combine(fresh, "PkgInfo"), "APPL????");
            File.WriteAllText(Path.Combine(fresh, "Info.plist"), InfoPlist(setup));

            if (Directory.Exists(Contents))
            {
                Directory.Move(Contents, old);
            }

            Directory.Move(fresh, Contents);
            Touch();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }

        // What it had before, which nothing is started from by now. Left where it can't be
        // deleted, and cleared by the next copy.
        try
        {
            Clear(old);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    /// <summary>
    /// Deletes the app, where it is one Lode made. Null once gone, or why it couldn't be.
    /// </summary>
    public string? Remove()
    {
        if (!IsLodes)
        {
            return null;
        }

        try
        {
            Directory.Delete(path, true);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return exception.Message;
        }
    }

    // macOS reads what an app says of itself again once the app's folder is newer than it knew.
    void Touch() =>
        Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow);

    static void Clear(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }
    }

    static string? ReadOrNull(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return null;
            }

            return File.ReadAllText(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The head's folder and all under it: its program, its assemblies, and the renderer, which
    // is found under runtimes as it is in the tool.
    static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source))
        {
            var copy = Path.Combine(target, Path.GetFileName(file));
            File.Copy(file, copy, true);

            // A copy keeps that the program can be run, on a Mac. Set again all the same: an app
            // whose program can't be is one that does nothing when opened, and says nothing.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(copy, File.GetUnixFileMode(file));
            }
        }

        foreach (var folder in Directory.EnumerateDirectories(source))
        {
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    /// <summary>
    /// What the app keeps of the head it is a copy of: its folder, which for a tool's names the
    /// version, and how big and how new its assembly is, which tells one build from the next in
    /// the same folder.
    /// </summary>
    internal static string Note(string head)
    {
        var built = new FileInfo(Path.Combine(head, assembly));
        var mark = "";
        if (built.Exists)
        {
            mark = $"{built.Length} {built.LastWriteTimeUtc.Ticks}";
        }

        return $"{head}\n{mark}\n";
    }

    /// <summary>
    /// What the app says of itself to macOS. It always says it can show a folder, as an
    /// alternative, so one can be dropped on it in the Dock, which changes nothing of what opens
    /// folders by default. It says it opens a kind of link only once asked to take those.
    /// </summary>
    internal static string InfoPlist(Setup setup)
    {
        var builder = new StringBuilder();
        builder.Append(
            """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>

            """);
        Pair(builder, "CFBundleIdentifier", Identifier);
        Pair(builder, "CFBundleName", "Lode");
        Pair(builder, "CFBundleDisplayName", "Lode");
        Pair(builder, "CFBundleExecutable", Program);
        Pair(builder, "CFBundleIconFile", "Lode");
        Pair(builder, "CFBundlePackageType", "APPL");
        Pair(builder, "CFBundleInfoDictionaryVersion", "6.0");
        Pair(builder, "CFBundleShortVersionString", setup.Version);

        // Numbers and dots only, which a prerelease's version isn't.
        Pair(builder, "CFBundleVersion", setup.Version.Split('-')[0]);
        Pair(builder, "LSMinimumSystemVersion", "12.0");
        Pair(builder, "LSApplicationCategoryType", "public.app-category.developer-tools");
        Pair(builder, "NSPrincipalClass", "NSApplication");

        // What macOS adds, in smaller print, when it asks whether Lode can read one of these: it
        // asks the first time each is gone to.
        Pair(builder, "NSDesktopFolderUsageDescription", Reason("Desktop folder"));
        Pair(builder, "NSDocumentsFolderUsageDescription", Reason("Documents folder"));
        Pair(builder, "NSDownloadsFolderUsageDescription", Reason("Downloads folder"));
        Pair(builder, "NSRemovableVolumesUsageDescription", Reason("removable volumes"));
        Pair(builder, "NSNetworkVolumesUsageDescription", Reason("network volumes"));
        builder.Append("    <key>NSHighResolutionCapable</key>\n    <true/>\n");
        builder.Append(
            """
                <key>CFBundleDocumentTypes</key>
                <array>
                    <dict>
                        <key>CFBundleTypeName</key>
                        <string>Folder</string>
                        <key>CFBundleTypeRole</key>
                        <string>Viewer</string>
                        <key>LSHandlerRank</key>
                        <string>Alternate</string>
                        <key>LSItemContentTypes</key>
                        <array>
                            <string>public.folder</string>
                        </array>
                    </dict>
                </array>

            """);
        if (setup.Schemes.Count > 0)
        {
            builder.Append(
                """
                    <key>CFBundleURLTypes</key>
                    <array>
                        <dict>
                            <key>CFBundleURLName</key>
                            <string>Repository link</string>
                            <key>CFBundleTypeRole</key>
                            <string>Viewer</string>
                            <key>CFBundleURLSchemes</key>
                            <array>

                """);
            foreach (var scheme in setup.Schemes)
            {
                builder.Append($"                <string>{Escaped(scheme)}</string>\n");
            }

            builder.Append(
                """
                            </array>
                        </dict>
                    </array>

                """);
        }

        if (setup.Variables.Count > 0)
        {
            builder.Append("    <key>LSEnvironment</key>\n    <dict>\n");
            foreach (var (name, value) in setup.Variables)
            {
                builder.Append($"        <key>{Escaped(name)}</key>\n        <string>{Escaped(value)}</string>\n");
            }

            builder.Append("    </dict>\n");
        }

        builder.Append("</dict>\n</plist>\n");
        return builder.ToString().ReplaceLineEndings("\n");
    }

    static string Reason(string place) =>
        $"Lode is a file manager. It needs this to show what is in your {place}, and to work on the files there as you ask it to.";

    static void Pair(StringBuilder builder, string key, string value) =>
        builder.Append($"    <key>{key}</key>\n    <string>{Escaped(value)}</string>\n");

    static string Escaped(string value) =>
        value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");

    /// <summary>
    /// An icon file of the one picture, which macOS scales for the Dock, Finder and Spotlight:
    /// the file's own header, then the picture under the name of its size.
    /// </summary>
    internal static byte[] Icns(byte[] png)
    {
        var icns = new byte[16 + png.Length];
        "icns"u8.CopyTo(icns);
        BinaryPrimitives.WriteUInt32BigEndian(icns.AsSpan(4), (uint) icns.Length);

        // A 512 by 512 picture, as a PNG.
        "ic09"u8.CopyTo(icns.AsSpan(8));
        BinaryPrimitives.WriteUInt32BigEndian(icns.AsSpan(12), (uint) (8 + png.Length));
        png.CopyTo(icns.AsSpan(16));
        return icns;
    }

    // Lode's icon, the package's, which is 512 by 512.
    static byte[] IconPng()
    {
        using var stream = typeof(AppBundle).Assembly.GetManifestResourceStream("Lode.icon.png")!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
