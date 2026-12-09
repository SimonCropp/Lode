/// <summary>
/// Lode in dark, for a capture, as <see cref="ExplorerStyle.Use"/> puts it in dark at its start:
/// Windows Forms' dark mode, the system colours it gives dark, and ExplorerStyle's. Puts back
/// what was there when disposed. The system colours are switched first, so
/// Application.SetColorMode finds them so already: otherwise it tells every window of the
/// process, and waits on each, those of tests run before on threads that have ended among them,
/// which hung the test host.
/// </summary>
sealed class DarkMode : IDisposable
{
    SystemColorMode mode = Application.ColorMode;
    bool alternative = SystemColors.UseAlternativeColorSet;
    bool dark = ExplorerStyle.IsDark;

    public DarkMode()
    {
        SystemColors.UseAlternativeColorSet = true;
        Application.SetColorMode(SystemColorMode.Dark);
        ExplorerStyle.IsDark = true;
    }

    public void Dispose()
    {
        SystemColors.UseAlternativeColorSet = alternative;
        Application.SetColorMode(mode);
        ExplorerStyle.IsDark = dark;
    }
}
