using System.Reflection;

/// <summary>
/// Stashed changes under Changes' files, as the mouse and keys use them: the heading showing the
/// stashes or putting them away, a stash right-clicked for its menu, and Delete to discard one.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class StashListTests
{
    static readonly GitStashes.Stash[] stashes =
    [
        new("stash@{0}", "a1", "main", "On main: their own", PaneStubs.Now - TimeSpan.FromHours(3)),
        new("stash@{1}", "b2", "feature", "On feature: Lode:feature", PaneStubs.Now - TimeSpan.FromDays(2))
    ];

    // A click on the heading, or Space or Enter on it, shows the stashes, and again puts them
    // away. Another button, or key, does nothing.
    [Test]
    public async Task TheHeadingShowsTheStashesAndPutsThemAway()
    {
        using var form = Quiet();
        var list = Add(form);
        var heading = list.Controls.Cast<Control>().Single(_ => _ != list.Rows);
        var shown = new List<bool>();

        Raise(heading, "OnMouseClick", new MouseEventArgs(MouseButtons.Left, 1, 5, 5, 0));
        shown.Add(list.Expanded);
        Raise(heading, "OnMouseClick", new MouseEventArgs(MouseButtons.Right, 1, 5, 5, 0));
        shown.Add(list.Expanded);
        Raise(heading, "OnKeyDown", new KeyEventArgs(Keys.Space));
        shown.Add(list.Expanded);
        Raise(heading, "OnKeyDown", new KeyEventArgs(Keys.Enter));
        shown.Add(list.Expanded);
        Raise(heading, "OnKeyDown", new KeyEventArgs(Keys.A));
        shown.Add(list.Expanded);

        await Assert.That(shown).IsEquivalentTo([true, true, false, true, true], CollectionOrdering.Matching);
        await Assert.That(list.Rows.Visible).IsTrue();
        await Assert.That(heading.AccessibleDescription).IsEqualTo("Put the stashes away");
    }

    // A stash right-clicked is picked, and its menu asked for where it was clicked; a left click,
    // or one below the stashes, asks for none. Delete on the stash picked asks to discard it.
    [Test]
    public async Task AStashRightClickedOrDeleted()
    {
        using var form = Quiet();
        var list = Add(form);
        list.Toggle();
        await Pump.Until(() => list.Rows.IsHandleCreated);
        var menus = new List<(string Name, Point At)>();
        var discards = new List<string>();
        list.MenuRequested += (stash, at) => menus.Add((stash.Name, at));
        list.DiscardRequested += stash => discards.Add(stash.Name);
        var second = list.Rows.GetItemRect(1);
        var at = new Point(second.Left + 10, second.Top + second.Height / 2);

        Raise(list.Rows, "OnKeyDown", new KeyEventArgs(Keys.Delete));
        Raise(list.Rows, "OnMouseUp", new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0));
        Raise(list.Rows, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, at.X, list.Rows.Height + 50, 0));
        Raise(list.Rows, "OnMouseUp", new MouseEventArgs(MouseButtons.Right, 1, at.X, at.Y, 0));
        var picked = list.Rows.SelectedIndices.Cast<int>().ToList();
        Raise(list.Rows, "OnKeyDown", new KeyEventArgs(Keys.Delete));

        await Assert.That(menus).IsEquivalentTo([("stash@{1}", at)]);
        await Assert.That(picked).IsEquivalentTo([1]);
        await Assert.That(discards).IsEquivalentTo(["stash@{1}"]);
    }

    // Raises the event as Windows Forms does on input, through the control's own handler of it.
    static void Raise(Control control, string handler, EventArgs args) =>
        typeof(Control)
            .GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic, [args.GetType()])!
            .Invoke(control, [args]);

    static StashList Add(Form form)
    {
        var list = new StashList
        {
            Width = 400
        };
        form.Controls.Add(list);
        form.Show();
        list.SetStashes(stashes);
        Application.DoEvents();
        return list;
    }

    static QuietForm Quiet() =>
        new()
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            Size = new(500, 400)
        };

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
