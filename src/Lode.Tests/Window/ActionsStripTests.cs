[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class ActionsStripTests
{
    const int rightButtonDown = 0x0204;
    const int rightButtonUp = 0x0205;

    // A greyed out button has no mouse events, so its right-click is still the strip's to say,
    // at the point it was right-clicked, over that button. Nor does it click the button.
    [Test]
    public async Task RightClickOverAGreyedOutButton()
    {
        using var form = new QuietForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            ClientSize = new(400, 100)
        };
        var strip = new ActionsStrip();
        var enabled = new ToolStripButton("Copy");
        var greyed = new ToolStripButton("Rename")
        {
            Enabled = false
        };
        strip.Items.AddRange(enabled, greyed);
        form.Controls.Add(strip);
        form.Show();
        var clicked = new List<string>();
        enabled.Click += (_, _) => clicked.Add("Copy");
        var requested = new List<string>();
        strip.MenuRequested += screen => requested.Add(strip.GetItemAt(strip.PointToClient(screen))?.Text ?? "nothing");

        RightClick(strip, greyed);
        RightClick(strip, enabled);

        await Assert.That(requested).IsEquivalentTo(["Rename", "Copy"], CollectionOrdering.Matching);
        await Assert.That(clicked).IsEmpty();
    }

    // In a drop-down that takes right-clicks, as a parent's on the bar does, an entry given one
    // of its own runs it, greyed out or not, and closes the drop-down, rather than clicking the
    // entry. One without is left as it was.
    [Test]
    public async Task RightClickInADropDown()
    {
        using var form = new QuietForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            ClientSize = new(400, 100)
        };
        var strip = new ActionsStrip();
        using var list = new RightClickDropDown();
        var git = new ToolStripDropDownButton("Git")
        {
            DropDown = list
        };
        var pull = new ToolStripMenuItem("Pull");
        var push = new ToolStripMenuItem("Push")
        {
            Enabled = false
        };
        var help = new ToolStripMenuItem("Help");
        git.DropDownItems.AddRange(pull, push, help);
        strip.Items.Add(git);
        form.Controls.Add(strip);
        form.Show();
        var clicked = new List<string>();
        pull.Click += (_, _) => clicked.Add("Pull");
        help.Click += (_, _) => clicked.Add("Help");
        var rightClicked = new List<string>();
        RightClickDropDown.OnRightClick(pull, () => rightClicked.Add("Pull"));
        RightClickDropDown.OnRightClick(push, () => rightClicked.Add("Push"));
        var closed = new List<bool>();

        foreach (var item in new[]
                 {
                     push,
                     pull,
                     help
                 })
        {
            git.ShowDropDown();
            RightClick(list, item);
            closed.Add(!list.Visible);
        }

        git.HideDropDown();

        await Assert.That(rightClicked).IsEquivalentTo(["Push", "Pull"], CollectionOrdering.Matching);
        await Assert.That(clicked).IsEmpty();
        await Assert.That(closed).IsEquivalentTo([true, true, false], CollectionOrdering.Matching);
    }

    static void RightClick(ToolStrip strip, ToolStripItem item)
    {
        var point = new Point(item.Bounds.Left + 5, item.Bounds.Top + 5);
        var packed = (point.Y << 16) | (point.X & 0xFFFF);
        NativeMethods.SendMessage(strip.Handle, rightButtonDown, 2, packed);
        NativeMethods.SendMessage(strip.Handle, rightButtonUp, 0, packed);
    }

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
