using static DialogLayout;

/// <summary>
/// Asks a new install for what matters most before its first window opens: the code folder,
/// without which nothing gets a Git menu or state, the folder new tabs open in, the theme, and
/// whether Lode opens folders in File Explorer's place. Start applies them; Skip, or closing it,
/// leaves the defaults. Each is in Options too, where it says so. Asked again when Options starts
/// Lode over, each is as it was set, and Skip leaves it so.
/// </summary>
/// <remarks>
/// Laid out as a page of Options is, its parts docked one under another so their text wraps at
/// the dialog's width, and as tall as they then need.
/// </remarks>
sealed class FirstStartForm : Form
{
    Settings settings;
    ExplorerReplacement explorerReplacement;

    // What Start applies, chosen with Browse… and taken back with Clear or Reset.
    string? codeFolder;
    string? defaultFolder;

    TextBox codeDirectory = new()
    {
        Name = "codeDirectory",
        ReadOnly = true,
        PlaceholderText = "None",
        Width = 300
    };

    Button browseCodeDirectory = new()
    {
        Name = "browseCodeDirectory",
        Text = "Browse...",
        AutoSize = true
    };

    Button clearCodeDirectory = new()
    {
        Name = "clearCodeDirectory",
        Text = "Clear",
        AutoSize = true
    };

    TextBox defaultDirectory = new()
    {
        Name = "defaultDirectory",
        ReadOnly = true,
        PlaceholderText = "Your user folder",
        Width = 300
    };

    Button browseDefaultDirectory = new()
    {
        Name = "browseDefaultDirectory",
        Text = "Browse...",
        AutoSize = true
    };

    Button resetDefaultDirectory = new()
    {
        Name = "resetDefaultDirectory",
        Text = "Reset",
        AutoSize = true
    };

    // In the order of Theme's values, as the View page of Options has them.
    ComboBox theme = new()
    {
        Name = "theme",
        DropDownStyle = ComboBoxStyle.DropDownList,
        Width = 200,
        Items =
        {
            "Same as Windows",
            "Light",
            "Dark"
        }
    };

    CheckBox replaceExplorer = new()
    {
        Name = "replaceExplorer",
        Text = "Open folders, drives and Win+E in Lode, rather than File Explorer",
        AutoSize = true,
        Margin = new(3, 0, 3, 0)
    };

    Button start = new()
    {
        Name = "start",
        Text = "Start",
        AutoSize = true,
        Margin = new(3, 12, 3, 3)
    };

    Button skip = new()
    {
        Name = "skip",
        Text = "Skip",
        AutoSize = true,
        Margin = new(3, 12, 3, 3)
    };

    // The parts, one under another, scrolling should the screen be too short for them.
    Panel content = new()
    {
        Dock = DockStyle.Fill,
        AutoScroll = true
    };

    Font headingFont;
    Font sectionFont;

    /// <summary>
    /// Asks for the code folder. Replaced in tests, which can't answer a dialog.
    /// </summary>
    internal Func<string?> BrowseForCodeDirectory;

    /// <summary>
    /// Asks for the folder new tabs open in. Replaced in tests.
    /// </summary>
    internal Func<string?> BrowseForDefaultDirectory;

    public FirstStartForm(Settings settings, ExplorerReplacement explorerReplacement)
    {
        this.settings = settings;
        this.explorerReplacement = explorerReplacement;
        codeFolder = settings.CodeDirectory;
        defaultFolder = settings.DefaultDirectory;
        theme.SelectedIndex = (int) settings.Theme;
        replaceExplorer.Checked = explorerReplacement.IsComplete;
        BrowseForCodeDirectory = ShowCodeDirectoryDialog;
        BrowseForDefaultDirectory = ShowDefaultDirectoryDialog;
        browseCodeDirectory.Click += (_, _) =>
        {
            if (BrowseForCodeDirectory() is { } chosen)
            {
                codeFolder = chosen;
                UpdateFolders();
            }
        };
        clearCodeDirectory.Click += (_, _) =>
        {
            codeFolder = null;
            UpdateFolders();
        };
        browseDefaultDirectory.Click += (_, _) =>
        {
            if (BrowseForDefaultDirectory() is { } chosen)
            {
                defaultFolder = chosen;
                UpdateFolders();
            }
        };
        resetDefaultDirectory.Click += (_, _) =>
        {
            defaultFolder = null;
            UpdateFolders();
        };
        start.Click += (_, _) => Start();
        skip.Click += (_, _) => Close();
        UpdateFolders();

        SuspendLayout();
        AutoScaleDimensions = new(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Welcome to Lode";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        // No window of Lode's is open yet, so this is all there is of it on the taskbar.
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;
        // As tall as the parts need, once laid out at the scale the screen has. See FitToContent.
        ClientSize = new(600, 600);
        Padding = new(9);
        headingFont = new(Font.FontFamily, Font.SizeInPoints * 1.5f);
        sectionFont = new(Font, FontStyle.Bold);
        SizeToText(start);
        SizeToText(skip);
        AcceptButton = start;
        CancelButton = skip;

        // Start and Skip along the bottom, at its right.
        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        bottom.Controls.Add(skip);
        bottom.Controls.Add(start);

        Control[] parts =
        [
            new Label
            {
                Text = "Welcome to Lode",
                AutoSize = true,
                Font = headingFont,
                Padding = new(1, 0, 3, 12)
            },
            Description(
                "A few settings to start with. Each can be changed later in Options.",
                new(3, 0, 3, 15)),
            .. Section(
                sectionFont,
                "Code folder",
                "The folder your git repositories are in. Folders in it get a Git menu (pull, " +
                "switch to default branch, push, discard, purge), the Git column, and Update " +
                "NuGets on their right-click menu. Lode watches it while it runs, so Windows " +
                "won't let a folder it is in be renamed or moved until it is cleared in Options, " +
                "or Lode exits.",
                Row(codeDirectory, browseCodeDirectory, clearCodeDirectory)),
            .. Section(
                sectionFont,
                "Default folder",
                "The folder new tabs open in, and new windows given no folder to show. Reset goes " +
                "back to your user folder.",
                Row(defaultDirectory, browseDefaultDirectory, resetDefaultDirectory)),
            .. Section(
                sectionFont,
                "Theme",
                "Light or dark, or whichever Windows' apps are set to.",
                Row(theme)),
            .. Section(
                sectionFont,
                "File Explorer",
                "For your Windows account only. Explorer's own Open stays on every folder's " +
                "right-click menu, and the taskbar's File Explorer button still opens Explorer.",
                Row(replaceExplorer),
                Note(
                    "Restore File Explorer, on the File Explorer page of Options, or " +
                    "lode --restore-explorer, puts it back."))
        ];

        // Docking goes from the last added, so the top part goes in last.
        for (var index = parts.Length - 1; index >= 0; index--)
        {
            parts[index].Dock = DockStyle.Top;
            content.Controls.Add(parts[index]);
        }

        // Docking goes from the last added: the buttons' row along the bottom first, then the
        // parts fill what is above it.
        Controls.Add(content);
        Controls.Add(bottom);
        ResumeLayout(false);
        PerformLayout();
    }

    protected override void OnLoad(EventArgs args)
    {
        base.OnLoad(args);
        FitToContent(Screen.FromControl(this).WorkingArea);
    }

    /// <summary>
    /// Makes the dialog as tall as its parts are, once laid out at its width, which on a screen
    /// scaled up wraps their text at other places, but no taller than <paramref name="area"/>,
    /// where they scroll. Centred again on the screen, which it was before its height changed.
    /// </summary>
    internal void FitToContent(Rectangle area)
    {
        content.PerformLayout();
        var needed = content.Controls
                         .Cast<Control>()
                         .Max(_ => _.Bottom) -
                     content.AutoScrollPosition.Y +
                     content.Padding.Bottom;
        Height = Math.Min(Height - content.ClientSize.Height + needed, area.Height);
        if (StartPosition == FormStartPosition.CenterScreen)
        {
            CenterToScreen();
        }
    }

    void UpdateFolders()
    {
        codeDirectory.Text = codeFolder ?? "";
        clearCodeDirectory.Enabled = codeFolder != null;
        defaultDirectory.Text = defaultFolder ?? "";
        resetDefaultDirectory.Enabled = defaultFolder != null;
    }

    void Start()
    {
        settings.CodeDirectory = codeFolder;
        settings.DefaultDirectory = defaultFolder;
        settings.Theme = (Theme) theme.SelectedIndex;
        // Only where that is a change: it was ticked already with Lode in its place.
        if (replaceExplorer.Checked != explorerReplacement.IsComplete)
        {
            ChangeExplorer(replaceExplorer.Checked);
        }

        Close();
    }

    // As the File Explorer page of Options replaces and restores it: what stops it is said, and
    // the rest applies regardless.
    void ChangeExplorer(bool replace)
    {
        var doing = "restore";
        if (replace)
        {
            doing = "replace";
        }

        try
        {
            if (replace)
            {
                explorerReplacement.Replace();
            }
            else
            {
                explorerReplacement.Restore();
            }
        }
        catch (Exception exception)
            when (
                exception is
                    UnauthorizedAccessException or
                    SecurityException or
                    IOException)
        {
            MessageBoxes.Show(
                this,
                $"Lode couldn't {doing} File Explorer: {exception.Message}{Environment.NewLine}{Environment.NewLine}" +
                "Try again from the File Explorer page of Options.",
                "Lode",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }
    }

    string? ShowCodeDirectoryDialog()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder your git repositories are in",
            UseDescriptionForTitle = true,
            InitialDirectory = codeFolder ?? Locations.Home
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return null;
        }

        return dialog.SelectedPath;
    }

    string? ShowDefaultDirectoryDialog()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Choose the folder new windows open in",
            UseDescriptionForTitle = true,
            InitialDirectory = defaultFolder ?? Locations.Home
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return null;
        }

        return dialog.SelectedPath;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            headingFont.Dispose();
            sectionFont.Dispose();
        }
    }
}
