public static class ModuleInitializer
{
    [ModuleInitializer]
    public static void Initialize()
    {
        // A date and a size read the same on every machine the tests run on, whatever its
        // region: the snapshots are shared by Windows, Linux and macOS.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Formatting.DateCulture = static () => CultureInfo.InvariantCulture;

        // Settings a test could not save fail it, rather than being written to the console.
        Settings.Unsaved = static (path, exception) => throw new InvalidOperationException($"Could not save settings to {path}", exception);
    }
}
