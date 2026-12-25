/// <summary>
/// What the lode command is: the one program a dotnet tool can be, on every system, which draws
/// nothing. It runs the assistant's server itself, hands folders to a Lode already running, and
/// otherwise starts the head for this system, which has the windows.
/// </summary>
/// <remarks>
/// A tool is one program for every system it installs on, and Lode's windows are drawn by a
/// different one on each: Windows Forms needs a framework only Windows has, so a tool that was
/// that program would not start anywhere else. With Lode in Explorer's place most launches are a
/// folder another program opened, handed to the Lode in the tray, and those never start a head:
/// they are over before one would have loaded.
/// </remarks>
static class Launcher
{
    public static int Run(string[] arguments)
    {
        var commandLine = CommandLine.Parse(arguments);

        // An AI assistant's server, on stdin and stdout, needs no window, nor a Lode running,
        // whose single instance it never takes: it runs git itself. Nor is it put off by an
        // update, which stops it with anything else run from the store.
        if (commandLine.Kind == CommandKind.Mcp)
        {
            return McpHost.Run(Cancel.None).GetAwaiter().GetResult();
        }

        if (OperatingSystem.IsWindows())
        {
            if (Launch.PutOffForUpdate(commandLine, arguments, ToolUpdate.ForStore(AppContext.BaseDirectory), SingleInstance.Name()))
            {
                return 0;
            }
        }
        else if (commandLine.Kind != CommandKind.Open)
        {
            return Report(commandLine);
        }

        if (Launch.HandedOff(commandLine))
        {
            return 0;
        }

        var head = HeadLocator.Find();
        if (head == null)
        {
            Console.Error.WriteLine(NoHead(RuntimeInformation.RuntimeIdentifier, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()));
            return 2;
        }

        // On a Mac, by the app Lode has made of itself, where it has: the Lode running is
        // then the one macOS hands folders and links to. Not for a build's head, named to be
        // started in place of the tool's, which the app is no copy of.
        if (OperatingSystem.IsMacOS() &&
            !HeadLocator.IsOverridden &&
            AppStart.ThroughApp(head, commandLine))
        {
            return 0;
        }

        return HeadStart.Run(head, arguments, wait: commandLine.Kind != CommandKind.Open);
    }

    /// <summary>
    /// What is said where there is no head to start. On a system Lode has a window for, that is
    /// a package put together without it, as one is for macOS that was built before the window's
    /// renderer was: saying there is one for macOS would not help whoever is reading it on a Mac.
    /// </summary>
    internal static string NoHead(string runtimeIdentifier, bool supported) =>
        supported
            ? $"This build of Lode has no window for this system ({runtimeIdentifier}) in it. lode --mcp runs all the same."
            : $"Lode has no window for this system ({runtimeIdentifier}): it has one for Windows and one for macOS. lode --mcp runs here all the same.";

    // A switch off Windows, where the launch was typed in a terminal, which has the launcher's
    // output: said here, without a head. On Windows the head says it, in a box where there is
    // no terminal to say it in.
    static int Report(CommandLine commandLine)
    {
        if (commandLine.Kind is CommandKind.ReplaceExplorer or CommandKind.RestoreExplorer)
        {
            Console.Error.WriteLine("Lode takes File Explorer's place only on Windows.");
            return 1;
        }

        if (commandLine.Error != null)
        {
            Console.Error.WriteLine(commandLine.Error);
            Console.Error.WriteLine();
            Console.Error.WriteLine(CommandLine.UnixUsage);
            return 1;
        }

        Console.Out.WriteLine(CommandLine.UnixUsage);
        return 0;
    }
}
