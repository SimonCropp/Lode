/// <summary>
/// A right-click menu drawn as Explorer's are: see <see cref="ExplorerRenderer"/>. An entry given
/// a right-click of its own runs that when right-clicked, as in <see cref="RightClickDropDown"/>.
/// </summary>
sealed class ExplorerMenu : ContextMenuStrip
{
    public ExplorerMenu() =>
        ExplorerRenderer.Style(this);

    protected override void WndProc(ref Message message)
    {
        if (RightClickDropDown.Handled(this, message))
        {
            return;
        }

        base.WndProc(ref message);
    }
}
