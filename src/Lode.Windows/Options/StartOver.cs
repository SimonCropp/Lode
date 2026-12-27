/// <summary>
/// How Options has Lode close and start again.
/// </summary>
enum StartOver
{
    /// <summary>
    /// Asking what a new install is asked, with the settings kept, and the windows opened again.
    /// </summary>
    AsFirstStart,

    /// <summary>
    /// As a new install, with every setting, window and tab gone. See <see cref="Settings.Purge"/>.
    /// </summary>
    Purge
}
