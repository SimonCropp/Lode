[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class FirstStartFormTests
{
    // Start applies each choice, Lode replacing File Explorer among them, and closes.
    [Test]
    public async Task StartAppliesChoices()
    {
        using var scratch = new RegistryScratch();
        var replacement = scratch.Replacement();
        var settings = new Settings();
        using var form = Show(settings, replacement);
        Choose(form);

        Click(form, "start");

        await Verify(
                new
                {
                    settings.CodeDirectory,
                    settings.DefaultDirectory,
                    settings.Theme,
                    replaced = replacement.IsComplete,
                    closed = form.IsDisposed
                })
            .Snapshot(
                """
                {
                  CodeDirectory: D:\Code,
                  DefaultDirectory: D:\Documents,
                  Theme: Dark,
                  replaced: true,
                  closed: true
                }
                """);
    }

    // Skip leaves the defaults, whatever was chosen, and File Explorer as it was.
    [Test]
    public async Task SkipAppliesNothing()
    {
        using var scratch = new RegistryScratch();
        var replacement = scratch.Replacement();
        var settings = new Settings();
        using var form = Show(settings, replacement);
        Choose(form);

        Click(form, "skip");

        await Verify(
                new
                {
                    settings.CodeDirectory,
                    settings.DefaultDirectory,
                    settings.Theme,
                    replaced = replacement.RegisteredCommand != null,
                    closed = form.IsDisposed
                })
            .Snapshot(
                """
                {
                  replaced: false,
                  closed: true
                }
                """);
    }

    // Asked again once Options has started Lode over, each is as it was set, Lode in File
    // Explorer's place too. Start with nothing changed changes nothing, and unticked, File
    // Explorer opens folders again.
    [Test]
    public async Task AskedAgainEachIsAsItWasSet()
    {
        using var scratch = new RegistryScratch();
        var replacement = scratch.Replacement();
        replacement.Replace();
        var settings = new Settings
        {
            CodeDirectory = @"D:\Code",
            DefaultDirectory = @"D:\Documents",
            Theme = Theme.Dark
        };
        using var form = Show(settings, replacement);
        var folders = DescribeFolders(form);
        var theme = ((ComboBox) form.Controls.Find("theme", true)[0]).SelectedItem;
        var ticked = ((CheckBox) form.Controls.Find("replaceExplorer", true)[0]).Checked;
        Click(form, "start");
        var stillReplaced = replacement.IsComplete;

        using var again = Show(settings, replacement);
        ((CheckBox) again.Controls.Find("replaceExplorer", true)[0]).Checked = false;
        Click(again, "start");

        await Verify(
                new
                {
                    folders,
                    theme,
                    ticked,
                    stillReplaced,
                    settings.CodeDirectory,
                    settings.DefaultDirectory,
                    settings.Theme,
                    replacedOnceUnticked = replacement.RegisteredCommand != null
                })
            .Snapshot(
                """
                {
                  folders: {
                    code: D:\Code,
                    clearEnabled: true,
                    defaultFolder: D:\Documents,
                    resetEnabled: true
                  },
                  theme: Dark,
                  ticked: true,
                  stillReplaced: true,
                  CodeDirectory: D:\Code,
                  DefaultDirectory: D:\Documents,
                  Theme: Dark,
                  replacedOnceUnticked: false
                }
                """);
    }

    // Clear and Reset take back what Browse chose, and are off with nothing to take back.
    [Test]
    public async Task ClearAndReset()
    {
        using var scratch = new RegistryScratch();
        using var form = Show(new(), scratch.Replacement());
        var before = DescribeFolders(form);
        Choose(form);
        var chosen = DescribeFolders(form);

        Click(form, "clearCodeDirectory");
        Click(form, "resetDefaultDirectory");

        await Verify(
                new
                {
                    before,
                    chosen,
                    cleared = DescribeFolders(form)
                })
            .Snapshot(
                """
                {
                  before: {
                    code: ,
                    clearEnabled: false,
                    defaultFolder: ,
                    resetEnabled: false
                  },
                  chosen: {
                    code: D:\Code,
                    clearEnabled: true,
                    defaultFolder: D:\Documents,
                    resetEnabled: true
                  },
                  cleared: {
                    code: ,
                    clearEnabled: false,
                    defaultFolder: ,
                    resetEnabled: false
                  }
                }
                """);
    }

    // A Browse cancelled keeps what was chosen before.
    [Test]
    public async Task BrowseCancelledKeepsTheFolder()
    {
        using var scratch = new RegistryScratch();
        using var form = Show(new(), scratch.Replacement());
        Choose(form);
        form.BrowseForCodeDirectory = () => null;

        Click(form, "browseCodeDirectory");

        await Assert.That(form.Controls.Find("codeDirectory", true)[0].Text).IsEqualTo(@"D:\Code");
    }

    // However its text wraps, every part shows, with the buttons under them, rather than the
    // last cut off or the dialog left with room to spare.
    [Test]
    public async Task FitsItsParts()
    {
        using var scratch = new RegistryScratch();
        using var form = Show(new(), scratch.Replacement());
        var content = (Panel) form.Controls.Find("replaceExplorer", true)[0].Parent!.Parent!;
        var spare = content.ClientSize.Height - content.Controls.Cast<Control>().Max(_ => _.Bottom);

        await Assert.That(content.VerticalScroll.Visible).IsFalse();
        await Assert.That(spare).IsGreaterThanOrEqualTo(0);
        await Assert.That(spare).IsLessThan(10);
    }

#if DEBUG
    // Pixels depend on the Windows version, theme and fonts of the machine that captured them,
    // so, like MainFormTests, this only runs in Debug builds.
    [Test]
    public async Task Default()
    {
        using var scratch = new RegistryScratch();
        using var form = Show(new(), scratch.Replacement());
        form.ActiveControl = null;
        form.Refresh();
        Application.DoEvents();

        await Verify(form);
    }
#endif

    // D:\Code and D:\Documents browsed to, Dark picked and the File Explorer tick ticked.
    static void Choose(FirstStartForm form)
    {
        form.BrowseForCodeDirectory = () => @"D:\Code";
        form.BrowseForDefaultDirectory = () => @"D:\Documents";
        Click(form, "browseCodeDirectory");
        Click(form, "browseDefaultDirectory");
        ((ComboBox) form.Controls.Find("theme", true)[0]).SelectedIndex = (int) Theme.Dark;
        ((CheckBox) form.Controls.Find("replaceExplorer", true)[0]).Checked = true;
        Application.DoEvents();
    }

    static object DescribeFolders(Form form) =>
        new
        {
            code = form.Controls.Find("codeDirectory", true)[0].Text,
            clearEnabled = form.Controls.Find("clearCodeDirectory", true)[0].Enabled,
            defaultFolder = form.Controls.Find("defaultDirectory", true)[0].Text,
            resetEnabled = form.Controls.Find("resetDefaultDirectory", true)[0].Enabled
        };

    // Shown, off screen: buttons only click, and forms only draw, once shown.
    static FirstStartForm Show(Settings settings, ExplorerReplacement replacement)
    {
        var form = new FirstStartForm(settings, replacement)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        Application.DoEvents();
        form.PerformLayout();
        form.Refresh();
        Application.DoEvents();
        return form;
    }

    static void Click(Form form, string name)
    {
        ((Button) form.Controls.Find(name, true)[0]).PerformClick();
        Application.DoEvents();
    }
}
