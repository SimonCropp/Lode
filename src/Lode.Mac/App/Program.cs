static class Program
{
    static int Main(string[] arguments)
    {
        if (arguments is ["--capture", var pngPath, .. var folders])
        {
            return MacApp.Capture(pngPath, folders);
        }

        // Everything that isn't opening a window, help, the MCP server and a switch that isn't
        // one, is answered as the launcher answers it, should this have been started without it.
        var commandLine = CommandLine.Parse(arguments);
        if (commandLine.Kind != CommandKind.Open)
        {
            return Launcher.Run(arguments);
        }

        return MacApp.Run(commandLine);
    }
}
