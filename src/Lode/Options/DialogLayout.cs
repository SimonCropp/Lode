/// <summary>
/// The parts Options' pages are laid out from, and the first start's dialog, which asks for some
/// of the same settings and so looks as they do there: a section's heading and what it is for,
/// rows of controls, and grey notes under check boxes.
/// </summary>
static class DialogLayout
{
    // A part of a page: a heading, what it is for, then its controls, the last with the room
    // under it before the next part.
    public static Control[] Section(Font headingFont, string heading, string description, params Control[] controls)
    {
        var last = controls[^1];
        last.Padding = last.Padding with
        {
            Bottom = last.Padding.Bottom + 15
        };
        return
        [
            new Label
            {
                Text = heading,
                AutoSize = true,
                Font = headingFont,
                Padding = new(3, 0, 3, 3)
            },
            Description(description, new(3, 0, 3, 6)),
            .. controls
        ];
    }

    public static Label Description(string text, Padding padding) =>
        new WrappingLabel
        {
            Text = text,
            Padding = padding
        };

    // How far in from its padding a label draws its text: the room Windows leaves either side of
    // text, a sixth of the font's height rounded up, which for Lode's 10.5pt Segoe UI is 4 at
    // 100%, scaled up with the rest of the dialog. A row starts its controls this far in, so a
    // check box, a text box or a button lines up with the text above it rather than standing out
    // to its left.
    public const int TextInset = 4;

    // Grey text under a check box, lined up with the box's text, as far in as its row puts it.
    public static Label Note(string text) =>
        new WrappingLabel
        {
            Text = text,
            Padding = new(TextInset + 21, 0, 3, 9),
            ForeColor = SystemColors.GrayText
        };

    // A row of what goes with the check box above it, lined up with the box's text, as a note
    // under it is.
    public static TableLayoutPanel UnderTick(TableLayoutPanel row)
    {
        row.Padding = row.Padding with
        {
            Left = TextInset + 21
        };
        return row;
    }

    // A table row rather than a flow, so each control is centred on the row's middle and a text
    // box lines up with the taller buttons beside it. Docked across a page, it keeps its
    // controls their own size, at its left, where docked themselves they would be as wide as the
    // page. Their margins count in it.
    public static TableLayoutPanel Row(params Control[] controls)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = controls.Length,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new(TextInset, 0, 0, 0)
        };
        for (var column = 0; column < controls.Length; column++)
        {
            var control = controls[column];
            if (control is Button button)
            {
                SizeToText(button);
            }

            control.Anchor = AnchorStyles.Left;
            row.Controls.Add(control, column, 0);
        }

        return row;
    }

    // A button that sizes itself only ever grows, by default. By the time the dialog scales up for
    // a screen above 100%, one in a row has sized itself to its text, and scaling makes that size
    // larger again, around text already measured at the screen's scale: a quarter too wide and
    // tall at 125%, where the last of a row ran past the page and was cut short. So it sizes
    // itself to its text both ways, no smaller than a button starts out, which the dialog scales.
    public static void SizeToText(Button button)
    {
        button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        button.MinimumSize = new(75, 23);
    }

    // Rows with check boxes set in from the heading of the group they are under. Left alone,
    // Windows starts a group's heading further in than the check boxes of its rows, as though it
    // were under them. A row is set in by so many of the list's small icons, so it is given ones
    // as good as no width, which leave next to no room between a check box and its text, and
    // which are what is scaled for the screen, however many rows there are.
    public static void IndentUnderGroups(ListView list, IEnumerable<ListViewItem> rows)
    {
        var icons = new ImageList();
        Scale();
        list.SmallImageList = icons;
        list.HandleCreated += (_, _) => Scale();
        list.DpiChangedAfterParent += (_, _) => Scale();
        list.Disposed += (_, _) => icons.Dispose();
        foreach (var row in rows)
        {
            row.IndentCount = 8;
        }

        void Scale()
        {
            var size = new Size(list.LogicalToDeviceUnits(2), 1);
            if (icons.ImageSize != size)
            {
                icons.ImageSize = size;
            }
        }
    }

    // A list's columns as wide as what is in them, but no narrower than their headings, once the
    // list has been scaled for the screen, as a dialog listing what it found loads.
    public static void FitColumns(ListView list)
    {
        for (var index = 0; index < list.Columns.Count; index++)
        {
            list.AutoResizeColumn(index, ColumnHeaderAutoResizeStyle.ColumnContent);
            var content = list.Columns[index].Width;
            list.AutoResizeColumn(index, ColumnHeaderAutoResizeStyle.HeaderSize);
            list.Columns[index].Width = Math.Max(content, list.Columns[index].Width);
        }
    }

    // The dialog widened, where the list's columns are wider than it, until they fit beside room
    // for its scroll bar, so none is cut short, but no wider than area, and kept centred where it
    // was, within it. Never made narrower.
    public static void WidenToColumns(Form form, ListView list, Rectangle area)
    {
        var columns = list.Columns.Cast<ColumnHeader>().Sum(_ => _.Width);
        var room = list.ClientSize.Width;

        // Room for the scroll bar where the list doesn't scroll yet, as all it takes is more
        // rows than this or a shorter dialog
        var scrollBar = SystemInformation.GetVerticalScrollBarWidthForDpi(form.DeviceDpi);
        if (list.Width - room < scrollBar)
        {
            room -= scrollBar;
        }

        var grow = Math.Min(columns - room, area.Width - form.Width);
        if (grow <= 0)
        {
            return;
        }

        form.Width += grow;

        // Not one placed off every screen on purpose, as the tests place theirs.
        if (area.IntersectsWith(form.Bounds))
        {
            form.Left = Math.Max(area.Left, Math.Min(form.Left - grow / 2, area.Right - form.Width));
        }
    }
}
