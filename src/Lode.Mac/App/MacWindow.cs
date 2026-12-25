/// <summary>
/// One of Lode's windows on a Mac: its model, the renderer's window it is drawn in, by the
/// number the renderer gave it, what is handed to the renderer to draw, and what watches the
/// folders its tabs show.
/// </summary>
sealed class MacWindow(int id, Browser browser, FolderWatches watches)
{
    public int Id => id;

    public Browser Browser => browser;

    public FolderWatches Watches => watches;

    public ScreenPayload Payload { get; } = new();
}
