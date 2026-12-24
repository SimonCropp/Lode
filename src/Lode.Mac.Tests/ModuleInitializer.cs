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

        // A picture drawn by the renderer is the same to the eye from one build of a runner's
        // image to the next, and not always to the byte: text is antialiased by the system.
        VerifierSettings.UseSsimForPng(0.9995);

        // Settings a test could not save fail it, rather than being written to the console.
        Settings.Unsaved = static (path, exception) => throw new InvalidOperationException($"Could not save settings to {path}", exception);
    }
}
