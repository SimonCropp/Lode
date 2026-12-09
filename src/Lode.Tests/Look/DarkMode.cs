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
        ForgetHowDisabledIconsAreGrayed();
    }

    public void Dispose()
    {
        SystemColors.UseAlternativeColorSet = alternative;
        Application.SetColorMode(mode);
        ExplorerStyle.IsDark = dark;
        ForgetHowDisabledIconsAreGrayed();
    }

    // Windows Forms works out how to gray a disabled menu item's icon the first time it draws
    // one, in the mode it is in then, and keeps that for the process. Drawn first in dark, every
    // light capture after had its disabled icons darker, and drawn first in light, every dark
    // one lighter, so which captures matched depended on which test drew one first. Lode sets
    // its mode once, before it draws anything. Forgotten as the mode changes, it is worked out
    // again in the new one.
    static void ForgetHowDisabledIconsAreGrayed() =>
        DisabledImageColorMatrix(null) = null;

    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "s_disabledImageColorMatrix")]
    static extern ref ColorMatrix? DisabledImageColorMatrix(ToolStripRenderer? renderer);
}
