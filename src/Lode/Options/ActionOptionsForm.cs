/// <summary>
/// One action's options, which right-clicking it opens, as a button on the actions bar, an entry
/// in a drop-down there or in See more, or an entry in a right-click menu: whether it shows as a
/// button, and nested in its parent's drop-down there, then whether it shows in the right-click
/// menus, and nested in its parent's submenu there. An action without a parent has no Nested.
/// OK saves them, in every window, as the ticks on the Button actions and Menu actions pages of
/// Options do.
/// </summary>
class ActionOptionsForm : Form
{
    LodeActions.Definition action;
    CheckBox button;
    CheckBox? buttonNested;
    CheckBox menu;
    CheckBox? menuNested;
    Font sectionFont;

    /// <summary>
    /// Shows the dialog over its owner, and says how it was closed. Replaced in tests, which can't
    /// answer a dialog.
    /// </summary>
    internal static Func<ActionOptionsForm, IWin32Window?, DialogResult> Showing { get; set; } =
        static (form, owner) => form.ShowDialog(owner);

    /// <summary>
    /// Opens the options of the action <paramref name="id"/>, and saves what OK leaves ticked,
    /// which <paramref name="applyToAllWindows"/> shows in every window.
    /// </summary>
    public static void Open(IWin32Window? owner, Settings settings, string id, Action<SettingsChange> applyToAllWindows)
    {
        if (LodeActions.Find(id) is not { } action)
        {
            return;
        }

        using var form = new ActionOptionsForm(settings, action);
        if (Showing(form, owner) != DialogResult.OK ||
            !form.Place(settings))
        {
            return;
        }

        settings.Save();
        applyToAllWindows(SettingsChange.Actions);
    }

    internal ActionOptionsForm(Settings settings, LodeActions.Definition action)
    {
        this.action = action;
        var id = action.Id;
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = action.Text;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new(9);
        sectionFont = new(Font, FontStyle.Bold);

        button = Box("button", "Show", $"{action.Text} on the bar", settings.ShowsAsButton(id));
        menu = Box("menu", "Show", $"{action.Text} in the right-click menu", settings.ShowsInMenu(id));
        // Nesting means something even where the action doesn't show, as it is still among its
        // parent's when that is expanded, so is never greyed out, as on the pages of Options.
        if (action.Parent is { } parent)
        {
            buttonNested = Box("buttonNested", $"Nested under {parent.Text}", $"{action.Text} under {parent.Text} on the bar", settings.NestsButton(id));
            menuNested = Box("menuNested", $"Nested under {parent.Text}", $"{action.Text} under {parent.Text} in the right-click menu", settings.NestsInMenu(id));
        }

        var accept = new Button
        {
            Name = "accept",
            Text = "OK",
            DialogResult = DialogResult.OK,
            AutoSize = true
        };
        var cancel = new Button
        {
            Text = "Cancel",
            DialogResult = DialogResult.Cancel,
            AutoSize = true
        };
        DialogLayout.SizeToText(accept);
        DialogLayout.SizeToText(cancel);
        AcceptButton = accept;
        CancelButton = cancel;

        var layout = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Location = new(Padding.Left, Padding.Top),
            // Wide enough for the title bar to have room for most actions' names.
            MinimumSize = new(280, 0)
        };
        layout.Controls.Add(Heading("Button options", top: 0));
        layout.Controls.Add(button);
        if (buttonNested != null)
        {
            layout.Controls.Add(buttonNested);
        }

        layout.Controls.Add(Heading("Menu options", top: 12));
        layout.Controls.Add(menu);
        if (menuNested != null)
        {
            layout.Controls.Add(menuNested);
        }

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false,
            Anchor = AnchorStyles.Right,
            Margin = new(0, 15, 0, 0)
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(accept);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
    }

    Label Heading(string text, int top) =>
        new()
        {
            Text = text,
            AutoSize = true,
            Font = sectionFont,
            Margin = new(3, top, 3, 3)
        };

    // Under its section's heading, a little in from it.
    static CheckBox Box(string name, string text, string accessibleName, bool ticked) =>
        new()
        {
            Name = name,
            Text = text,
            AccessibleName = accessibleName,
            AutoSize = true,
            Margin = new(15, 1, 3, 1),
            Checked = ticked
        };

    /// <summary>
    /// The dialog's headings and ticks, in order, for tests: a heading as its text, a tick as
    /// [x] or [ ] then its text.
    /// </summary>
    internal IEnumerable<string> Describe()
    {
        foreach (Control control in Controls[0].Controls)
        {
            switch (control)
            {
                case CheckBox box:
                    var mark = " ";
                    if (box.Checked)
                    {
                        mark = "x";
                    }

                    yield return $"[{mark}] {box.Text}";
                    break;
                case Label label:
                    yield return label.Text;
                    break;
            }
        }
    }

    /// <summary>
    /// The tick named <paramref name="name"/>: button, buttonNested, menu or menuNested, for tests.
    /// </summary>
    internal CheckBox Tick(string name) =>
        (CheckBox) Controls.Find(name, true)[0];

    // Each place changed to what is ticked, where it differs from what the settings have, so one
    // left as it was isn't written down as a change. Whether any was.
    bool Place(Settings settings)
    {
        var id = action.Id;
        var changed = false;
        if (button.Checked != settings.ShowsAsButton(id) ||
            (buttonNested != null &&
             buttonNested.Checked != settings.NestsButton(id)))
        {
            settings.SetButtonPlacement(id, button.Checked, buttonNested?.Checked ?? false);
            changed = true;
        }

        if (menu.Checked != settings.ShowsInMenu(id) ||
            (menuNested != null &&
             menuNested.Checked != settings.NestsInMenu(id)))
        {
            settings.SetMenuPlacement(id, menu.Checked, menuNested?.Checked ?? false);
            changed = true;
        }

        return changed;
    }

    // Once the headings using it are gone.
    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            sectionFont.Dispose();
        }
    }
}
