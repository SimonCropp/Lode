/// <summary>
/// The fixed right-click menus, and pinning folders to Quick access from the main menu and by
/// dropping on the tree's Pinned header. Pinning itself is swapped out, so the real Quick
/// access list is never changed.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class QuickMenuTests
{
    static readonly Places noPlaces = new([], [], ShowComputer: false, _ => "");

    // In place of this machine's New types, which depend on what is installed.
    static readonly ShellNew.Entry[] newTypes =
    [
        new(".bmp", "Bitmap image"),
        new(".docx", "Microsoft Word Document"),
        new(".txt", "Text Document")
    ];

    // An app or folder with an ampersand in its name shows it, rather than taking it to mark
    // the next letter as the access key: "Snip & Sketch", not "Snip  Sketch".
    [Test]
    public async Task AnAmpersandInANameShows()
    {
        using var menu = new ContextMenuStrip();
        QuickMenu.AddItems(
            menu.Items,
            [
                new("Snip & Sketch", () =>
                {
                })
                {
                    Children =
                    [
                        new("R&D", () =>
                        {
                        })
                    ]
                }
            ],
            _ =>
            {
            },
            16,
            []);
        var item = (ToolStripMenuItem) menu.Items[0];

        await Assert.That(item.Text).IsEqualTo("Snip && Sketch");
        await Assert.That(item.DropDownItems[0].Text).IsEqualTo("R&&D");
    }

    // Given options, a right-click menu's actions, greyed out or not, nested in a submenu or not,
    // and Windows Explorer menu, right-clicked, hand their id to the options and close the
    // menu, rather than running, as a right-click on a menu's entry otherwise does, which an
    // entry that is no action still does.
    [Test]
    public async Task RightClickingAnActionHandsItToTheOptions()
    {
        using var owner = new QuietOwner
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        owner.Show();
        var ran = new List<string>();
        var options = new List<string>();
        using var menu = QuickMenu.Build(
            [
                LodeActions.Command("cut", () => ran.Add("cut")),
                LodeActions.Command("rename", () => ran.Add("rename"), enabled: false),
                new("Refresh", () => ran.Add("refresh")),
                QuickMenu.Submenu("Git", [LodeActions.Nested(LodeActions.Command("gitPull", () => ran.Add("gitPull")))])
            ],
            () => ran.Add("more"),
            _ => _(),
            options.Add);
        var closed = new List<bool>();

        foreach (var text in new[]
                 {
                     "Cut",
                     "Rename",
                     "Windows Explorer menu",
                     "Refresh"
                 })
        {
            menu.Show(owner, Point.Empty);
            RightClick(menu, menu.Items.Cast<ToolStripItem>().Single(_ => _.Text == text));
            closed.Add(!menu.Visible);
        }

        menu.Show(owner, Point.Empty);
        var git = (ToolStripMenuItem) menu.Items.Cast<ToolStripItem>().Single(_ => _.Text == "Git");
        git.ShowDropDown();
        RightClick(git.DropDown, git.DropDownItems[0]);
        closed.Add(!menu.Visible && !git.DropDown.Visible);

        await Verify(
                new
                {
                    options,
                    ran,
                    closed
                })
            .Snapshot(
                """
                {
                  options: [
                    cut,
                    rename,
                    more,
                    gitPull
                  ],
                  ran: [
                    refresh
                  ],
                  closed: [
                    true,
                    true,
                    true,
                    true,
                    true
                  ]
                }
                """);
    }

    static void RightClick(ToolStrip strip, ToolStripItem item)
    {
        const int mouseMove = 0x0200;
        const int rightButtonDown = 0x0204;
        const int rightButtonUp = 0x0205;
        var point = new Point(item.Bounds.Left + 10, item.Bounds.Top + 5);
        var packed = (point.Y << 16) | (point.X & 0xFFFF);
        NativeMethods.SendMessage(strip.Handle, mouseMove, 0, packed);
        NativeMethods.SendMessage(strip.Handle, rightButtonDown, 2, packed);
        NativeMethods.SendMessage(strip.Handle, rightButtonUp, 0, packed);
        Application.DoEvents();
    }

    sealed class QuietOwner : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    [Test]
    public async Task FileMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.ItemCommands([Entry(view, "notes.aleph")])))
            .Snapshot(
                """
                [
                  Open,
                  Open with,
                    Choose another app,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // A file promoted to a repository's root is a shortcut to it there: it opens and copies as
    // the file, but isn't cut, renamed or deleted from there, nor has a shortcut or zip made
    // beside it, out of sight. Nor is it, with another item.
    [Test]
    public async Task PromotedFileMenu()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At(".git"));
        File.SetAttributes(fixture.At(".git"), FileAttributes.Directory | FileAttributes.Hidden);
        using var view = await Open(fixture.Root, new()
        {
            ShowHidden = false,
            PromotedFiles = ["main.aleph"]
        });
        var promoted = view.Entries.Single(_ => _.Promoted);

        await Verify(
                new
                {
                    alone = Describe(view.ItemCommands([promoted])),
                    withAnother = Describe(view.ItemCommands([promoted, Entry(view, "notes.aleph")]))
                })
            .Snapshot(
                """
                {
                  alone: [
                    Open,
                    Open with,
                      Choose another app,
                    ----,
                    Cut (disabled),
                    Copy,
                    Rename (disabled),
                    Delete (disabled),
                    ----,
                    Create shortcut (disabled),
                    Compress to ZIP file (disabled),
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ],
                  withAnother: [
                    Open,
                    Open with,
                      None (disabled),
                    ----,
                    Cut (disabled),
                    Copy,
                    Rename (disabled),
                    Delete (disabled),
                    ----,
                    Create shortcut (disabled),
                    Compress to ZIP file (disabled),
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    // Text files offer Edit, after Open.
    [Test]
    public async Task TextFileMenu()
    {
        using var fixture = Fixture.Create();
        await File.WriteAllTextAsync(fixture.At("todo.txt"), "todo");
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.ItemCommands([Entry(view, "todo.txt")])))
            .Snapshot(
                """
                [
                  Open,
                  Edit,
                  Open with,
                    Choose another app,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // PowerShell scripts offer Run, after Open, and so do several; a script selected with
    // another file doesn't.
    [Test]
    public async Task ScriptMenu()
    {
        using var fixture = Fixture.Create();
        foreach (var name in new[]
                 {
                     "build.ps1",
                     "clean.PS1"
                 })
        {
            await File.WriteAllTextAsync(fixture.At(name), "");
        }

        using var view = await Open(fixture.Root);

        await Verify(
                new
                {
                    script = Describe(view.ItemCommands([Entry(view, "build.ps1")])),
                    scripts = Describe(view.ItemCommands([Entry(view, "build.ps1"), Entry(view, "clean.PS1")])),
                    scriptAndFile = Describe(view.ItemCommands([Entry(view, "build.ps1"), Entry(view, "notes.aleph")]))
                })
            .Snapshot(
                """
                {
                  script: [
                    Open,
                    Run,
                    Edit,
                    Open with,
                      Choose another app,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ],
                  scripts: [
                    Open,
                    Run,
                    Edit,
                    Open with,
                      None (disabled),
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ],
                  scriptAndFile: [
                    Open,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    // Open with's apps are found as it opens, not as the right-click menu is built: building it
    // asks the shell for nothing, opening Open with asks once.
    [Test]
    public async Task OpenWithIsFoundAsItOpens()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);
        var asked = 0;
        view.FindApps = _ =>
        {
            asked++;
            return [new("Firefox", @"C:\Firefox\firefox.exe", 0)];
        };

        using var strip = QuickMenu.Build(view.ItemCommands([Entry(view, "report2.beta")]), null, _ =>
        {
        });
        var built = asked;
        var openWith = strip.Items.OfType<ToolStripMenuItem>().Single(_ => _.Text == "Open with");
        openWith.ShowDropDown();
        openWith.HideDropDown();
        openWith.ShowDropDown();
        openWith.HideDropDown();

        await Assert.That(built).IsEqualTo(0);
        await Assert.That(asked).IsEqualTo(1);
        await Assert.That(openWith.DropDownItems[0].Text).IsEqualTo("Firefox");
    }

    // The apps Windows recommends, then Choose another app, which takes one file. Nothing for
    // files of different types, programs or shortcuts.
    [Test]
    public async Task OpenWithMenu()
    {
        using var fixture = Fixture.Create();
        foreach (var name in new[]
                 {
                     "todo.aleph",
                     "setup.exe",
                     "Notepad.lnk"
                 })
        {
            await File.WriteAllTextAsync(fixture.At(name), "");
        }

        using var view = await Open(fixture.Root);
        view.FindApps = extension =>
        {
            if (extension == ".beta")
            {
                return [new("Firefox", @"C:\Firefox\firefox.exe", 0), new("GIMP 3.2.6", @"C:\GIMP\gimp.exe", 0)];
            }

            return [];
        };

        List<string> OpenWithEntries(params string[] names)
        {
            var lines = Describe(view.ItemCommands(names.Select(_ => Entry(view, _)).ToList()))
                .SkipWhile(_ => !_.StartsWith("Open with"))
                .TakeWhile(_ => _.StartsWith("Open with") || _.StartsWith("  "))
                .ToList();
            if (lines.Count == 0)
            {
                return ["none"];
            }

            return lines;
        }

        await Verify(
                new
                {
                    oneFile = OpenWithEntries("report2.beta"),
                    twoFiles = OpenWithEntries("report2.beta", "report10.beta"),
                    twoFilesNoApps = OpenWithEntries("notes.aleph", "todo.aleph"),
                    oneFileNoApps = OpenWithEntries("notes.aleph"),
                    differentTypes = OpenWithEntries("notes.aleph", "report2.beta"),
                    program = OpenWithEntries("setup.exe"),
                    shortcut = OpenWithEntries("Notepad.lnk")
                })
            .Snapshot(
                """
                {
                  oneFile: [
                    Open with,
                      Firefox,
                      GIMP 3.2.6,
                      Choose another app
                  ],
                  twoFiles: [
                    Open with,
                      Firefox,
                      GIMP 3.2.6
                  ],
                  twoFilesNoApps: [
                    Open with,
                      None (disabled)
                  ],
                  oneFileNoApps: [
                    Open with,
                      Choose another app
                  ],
                  differentTypes: [
                    none
                  ],
                  program: [
                    none
                  ],
                  shortcut: [
                    none
                  ]
                }
                """);
    }

    [Test]
    public async Task FolderMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.ItemCommands([Entry(view, "Docs")])))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  Pin to Quick access,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // In a window, which has a palette to show, every menu ends with it, a file's and the
    // background's. A view with nothing to show it, as the other tests here have, leaves it off.
    [Test]
    public async Task ThePaletteIsInEveryMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);
        var asked = 0;
        view.PaletteRequested += () => asked++;

        List<QuickMenu.Command?>[] menus =
        [
            [.. view.ItemCommands([Entry(view, "notes.aleph")])],
            [.. view.ItemCommands([Entry(view, "Docs")])],
            [.. view.BackgroundCommands(canPaste: false, newTypes)]
        ];
        foreach (var menu in menus)
        {
            await Assert.That((menu[^2], menu[^1]!.Text, menu[^1]!.Shortcut)).IsEqualTo((null, "Command palette", "Ctrl+Shift+P"));
            menu[^1]!.Action();
        }

        await Assert.That(asked).IsEqualTo(menus.Length);
    }

    // A file in a repository in the code folder has git's commands for it, and so has a folder
    // picked with one; a folder alone has those for its whole repository.
    [Test]
    public async Task FilesInARepositoryHaveAGitMenu()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At(".git"));
        File.SetAttributes(fixture.At(".git"), FileAttributes.Directory | FileAttributes.Hidden);
        using var view = await Open(fixture.Root, new()
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root
        });
        view.ChangesRequested += () =>
        {
        };

        string? Git(params string[] names) =>
            view.ItemCommands(names.Select(_ => Entry(view, _)).ToList())
                .SingleOrDefault(_ => _?.Text == "Git") is { } git
                ? string.Join(", ", git.Children!.Select(_ => _?.Text ?? "----"))
                : null;

        const string all = "Stage, Unstage, Commit…, ----, Discard changes…, Ignore";
        await Assert.That(Git("notes.aleph")).IsEqualTo(all);
        await Assert.That(Git("Docs", "notes.aleph")).IsEqualTo(all);
        await Assert.That(Git("Docs")).IsNull();
    }

    // A folder under the code folder gets the git and NuGet commands, and so do several; a
    // file there doesn't, nor does a folder selected with one.
    [Test]
    public async Task FolderUnderTheCodeFolderMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root, new()
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root
        });

        await Verify(
                new
                {
                    folder = Describe(view.ItemCommands([Entry(view, "Docs")])),
                    folders = Describe(view.ItemCommands([Entry(view, "Archive"), Entry(view, "Docs")])),
                    file = Describe(view.ItemCommands([Entry(view, "notes.aleph")])),
                    folderAndFile = Describe(view.ItemCommands([Entry(view, "Docs"), Entry(view, "notes.aleph")])),
                    background = Describe(view.BackgroundCommands(canPaste: false, newTypes))
                })
            .Snapshot(
                """
                {
                  folder: [
                    Open,
                    Open in new tab,
                    Terminal,
                    Terminal (admin),
                    Open in Claude,
                    Coding agent,
                      Claude Code,
                      Codex CLI,
                    Pin to Quick access,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch…,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge current branch into…,
                    Git clean up branches…,
                    Git push…,
                    Git discard…,
                    Git purge…,
                    Update NuGets,
                    Update NuGets and build,
                    Preview NuGet updates…,
                    Update npm packages,
                    Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ],
                  folders: [
                    Open,
                    Open in new tab,
                    Terminal,
                    Terminal (admin),
                    Open in Claude (disabled),
                    Coding agent,
                      Claude Code,
                      Codex CLI,
                    Pin to Quick access,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch…,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge current branch into…,
                    Git clean up branches…,
                    Git push…,
                    Git discard…,
                    Git purge…,
                    Update NuGets,
                    Update NuGets and build,
                    Preview NuGet updates…,
                    Update npm packages,
                    Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ],
                  file: [
                    Open,
                    Open with,
                      Choose another app,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ],
                  folderAndFile: [
                    Open,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Windows Explorer menu
                  ],
                  background: [
                    Sort by,
                      Name,
                      Date modified,
                      Age,
                      Type,
                      Size,
                      ----,
                      Ascending,
                      Descending,
                    ----,
                    New,
                      Folder,
                      ----,
                      Bitmap image,
                      Text Document,
                      Word Document,
                    Paste (disabled),
                    Undo (disabled),
                    Redo (disabled),
                    ----,
                    Terminal,
                    Terminal (admin),
                    Open in Claude,
                    Coding agent,
                      Claude Code,
                      Codex CLI,
                    Copy as path,
                    Properties,
                    ----,
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch…,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge current branch into…,
                    Git clean up branches…,
                    Git push…,
                    Git discard…,
                    Git purge…,
                    Update NuGets,
                    Update NuGets and build,
                    Preview NuGet updates…,
                    Update npm packages,
                    Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    // Outside the code folder, several folders still get a terminal, a tab for each.
    [Test]
    public async Task FoldersMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.ItemCommands([Entry(view, "Archive"), Entry(view, "Docs")])))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                  Terminal (admin),
                  Open in Claude (disabled),
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  Pin to Quick access,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // No Open in new tab once a file is in the mix, and Rename needs a single item.
    [Test]
    public async Task MixedSelectionMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.ItemCommands([Entry(view, "Docs"), Entry(view, "notes.aleph")])))
            .Snapshot(
                """
                [
                  Open,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    [Test]
    public async Task BackgroundMenu()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.BackgroundCommands(canPaste: true, newTypes)))
            .Snapshot(
                """
                [
                  Sort by,
                    Name,
                    Date modified,
                    Age,
                    Type,
                    Size,
                    ----,
                    Ascending,
                    Descending,
                  ----,
                  New,
                    Folder,
                    ----,
                    Bitmap image,
                    Text Document,
                    Word Document,
                  Paste,
                  Undo (disabled),
                  Redo (disabled),
                  ----,
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    [Test]
    public async Task BackgroundMenuWithNothingToPaste()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);

        await Verify(Describe(view.BackgroundCommands(canPaste: false, newTypes)))
            .Snapshot(
                """
                [
                  Sort by,
                    Name,
                    Date modified,
                    Age,
                    Type,
                    Size,
                    ----,
                    Ascending,
                    Descending,
                  ----,
                  New,
                    Folder,
                    ----,
                    Bitmap image,
                    Text Document,
                    Word Document,
                  Paste (disabled),
                  Undo (disabled),
                  Redo (disabled),
                  ----,
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // What Options keeps off the menu is left out, with the separators that would leave
    // doubled or at the end; Windows Explorer menu too.
    [Test]
    public async Task MenuLeavesOutWhatOptionsHides()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false
        };
        foreach (var id in new[]
                 {
                     "cut",
                     "copy",
                     "rename",
                     "delete",
                     "properties",
                     "createShortcut",
                     "compress",
                     "copyAsPath"
                 })
        {
            settings.SetPlacement(id, button: false, menu: false);
        }

        using var view = await Open(fixture.Root, settings);

        await Verify(Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "notes.aleph")]), settings)))
            .Snapshot(
                """
                [
                  Open,
                  Open with,
                    Choose another app,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // The menus start with the terminals, the AI actions and the code folder's nested under
    // their parents, each submenu where its first member was.
    [Test]
    public async Task NestedByDefault()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root
        };
        using var view = await Open(fixture.Root, settings);

        await Verify(
                new
                {
                    folder = Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "Docs")]), settings)),
                    background = Describe(LodeActions.ForMenu(view.BackgroundCommands(canPaste: false, newTypes), settings))
                })
            .Snapshot(
                """
                {
                  folder: [
                    Open,
                    Open in new tab,
                    Terminal,
                      Terminal,
                      Terminal (admin),
                    AI,
                      Open in Claude,
                      Coding agent,
                        Claude Code,
                        Codex CLI,
                    Pin to Quick access,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git,
                      Fetch,
                      Pull,
                      Sync fork,
                      Switch branch…,
                      Switch to default branch,
                      Update from default branch,
                      Merge current branch into…,
                      Clean up branches…,
                      Push…,
                      Discard…,
                      Purge…,
                    Packages,
                      Update NuGets,
                      Update NuGets and build,
                      Preview NuGet updates…,
                      Update npm packages,
                      Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ],
                  background: [
                    Sort by,
                      Name,
                      Date modified,
                      Age,
                      Type,
                      Size,
                      ----,
                      Ascending,
                      Descending,
                    ----,
                    New,
                      Folder,
                      ----,
                      Bitmap image,
                      Text Document,
                      Word Document,
                    Paste (disabled),
                    Undo (disabled),
                    Redo (disabled),
                    ----,
                    Terminal,
                      Terminal,
                      Terminal (admin),
                    AI,
                      Open in Claude,
                      Coding agent,
                        Claude Code,
                        Codex CLI,
                    Copy as path,
                    Properties,
                    ----,
                    Git,
                      Fetch,
                      Pull,
                      Sync fork,
                      Switch branch…,
                      Switch to default branch,
                      Update from default branch,
                      Merge current branch into…,
                      Clean up branches…,
                      Push…,
                      Discard…,
                      Purge…,
                    Packages,
                      Update NuGets,
                      Update NuGets and build,
                      Preview NuGet updates…,
                      Update npm packages,
                      Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    // Nesting follows Options. With Clipboard's and File's actions nested and the terminals not,
    // File's submenu stands where Pin was, the first of them in this menu, and Rename and Delete
    // join it from further down.
    [Test]
    public async Task NestingFollowsOptions()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false
        };
        foreach (var id in new[]
                 {
                     "cut",
                     "copy",
                     "copyAsPath",
                     "rename",
                     "delete",
                     "pin",
                     "createShortcut"
                 })
        {
            settings.SetPlacement(id, settings.ShowsAsButton(id), menu: true, menuNested: true);
        }

        foreach (var id in new[]
                 {
                     "terminal",
                     "terminalAdmin"
                 })
        {
            settings.SetPlacement(id, settings.ShowsAsButton(id), menu: true, menuNested: false);
        }

        using var view = await Open(fixture.Root, settings);

        await Verify(Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "Docs")]), settings)))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                  Terminal (admin),
                  AI,
                    Open in Claude,
                    Coding agent,
                      Claude Code,
                      Codex CLI,
                  File,
                    Pin to Quick access,
                    Rename,
                    Delete,
                    Create shortcut,
                  ----,
                  Clipboard,
                    Cut,
                    Copy,
                    Copy as path,
                  ----,
                  Compress to ZIP file,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // The git actions, un-nested, are entries of their own, named for git, as the Git submenu's
    // name no longer says it.
    [Test]
    public async Task GitActionsUnnested()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root
        };
        foreach (var id in LodeActions.GitIds)
        {
            settings.SetPlacement(id, settings.ShowsAsButton(id), menu: true, menuNested: false);
        }

        using var view = await Open(fixture.Root, settings);

        await Verify(Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "Docs")]), settings)))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                    Terminal,
                    Terminal (admin),
                  AI,
                    Open in Claude,
                    Coding agent,
                      Claude Code,
                      Codex CLI,
                  Pin to Quick access,
                  ----,
                  Cut,
                  Copy,
                  Rename,
                  Delete,
                  ----,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Git fetch,
                  Git pull,
                  Git sync fork,
                  Git switch branch…,
                  Git switch to default branch,
                  Git update from default branch,
                  Git merge current branch into…,
                  Git clean up branches…,
                  Git push…,
                  Git discard…,
                  Git purge…,
                  Packages,
                    Update NuGets,
                    Update NuGets and build,
                    Preview NuGet updates…,
                    Update npm packages,
                    Update npm packages and build,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // With NuGet integration off in Options, the Packages submenu holds only npm's updates, and
    // with npm's off too, there is no Packages submenu.
    [Test]
    public async Task PackagesFollowIntegration()
    {
        using var fixture = Fixture.Create();
        var settings = new Settings
        {
            ShowHidden = false,
            CodeDirectory = fixture.Root,
            NuGetIntegration = false
        };
        foreach (var id in LodeActions.GitIds)
        {
            settings.SetPlacement(id, settings.ShowsAsButton(id), menu: true, menuNested: false);
        }

        using var view = await Open(fixture.Root, settings);
        var withoutNuGet = Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "Docs")]), settings));
        settings.NpmIntegration = false;
        var withoutEither = Describe(LodeActions.ForMenu(view.ItemCommands([Entry(view, "Docs")]), settings));

        await Verify(
                new
                {
                    withoutNuGet,
                    withoutEither
                })
            .Snapshot(
                """
                {
                  withoutNuGet: [
                    Open,
                    Open in new tab,
                    Terminal,
                      Terminal,
                      Terminal (admin),
                    AI,
                      Open in Claude,
                      Coding agent,
                        Claude Code,
                        Codex CLI,
                    Pin to Quick access,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch…,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge current branch into…,
                    Git clean up branches…,
                    Git push…,
                    Git discard…,
                    Git purge…,
                    Packages,
                      Update npm packages,
                      Update npm packages and build,
                    ----,
                    Windows Explorer menu
                  ],
                  withoutEither: [
                    Open,
                    Open in new tab,
                    Terminal,
                      Terminal,
                      Terminal (admin),
                    AI,
                      Open in Claude,
                      Coding agent,
                        Claude Code,
                        Codex CLI,
                    Pin to Quick access,
                    ----,
                    Cut,
                    Copy,
                    Rename,
                    Delete,
                    ----,
                    Create shortcut,
                    Compress to ZIP file,
                    Copy as path,
                    Properties,
                    ----,
                    Git fetch,
                    Git pull,
                    Git sync fork,
                    Git switch branch…,
                    Git switch to default branch,
                    Git update from default branch,
                    Git merge current branch into…,
                    Git clean up branches…,
                    Git push…,
                    Git discard…,
                    Git purge…,
                    ----,
                    Windows Explorer menu
                  ]
                }
                """);
    }

    [Test]
    public async Task TreeMenu()
    {
        using var fixture = Fixture.Create();
        using var tree = CreateTree([fixture.Root], []);

        await Verify(Describe(tree.NodeCommands(fixture.At("Docs"), newTypes: newTypes)))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  ----,
                  New,
                    Folder,
                    ----,
                    Bitmap image,
                    Text Document,
                    Word Document,
                  Cut,
                  Copy,
                  Paste (disabled),
                  Rename (disabled),
                  Delete,
                  ----,
                  Pin to Quick access,
                  Create shortcut,
                  Compress to ZIP file,
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // Without the Claude desktop app or a coding agent, no menu offers Open in Claude or Coding
    // agent, nor does Options.
    [Test]
    public async Task NothingForAppsThatAreNotInstalled()
    {
        using var fixture = Fixture.Create();
        using var view = await Open(fixture.Root);
        using var tree = CreateTree([fixture.Root], []);
        var claude = ClaudeDesktop.IsInstalled;
        var agents = CodingAgents.Installed;
        ClaudeDesktop.IsInstalled = () => false;
        CodingAgents.Installed = () => [];
        try
        {
            List<string> offered =
            [
                .. Describe(view.ItemCommands([Entry(view, "Docs")])),
                .. Describe(view.BackgroundCommands(canPaste: false, newTypes)),
                .. Describe(tree.NodeCommands(fixture.At("Docs"), newTypes: newTypes)),
                .. LodeActions.Offered().Select(_ => _.Text)
            ];

            await Assert.That(offered.Where(_ => _.Contains("Claude") || _.Contains("Coding agent"))).IsEmpty();
        }
        finally
        {
            ClaudeDesktop.IsInstalled = claude;
            CodingAgents.Installed = agents;
        }
    }

    // A drive can't be cut, deleted or given a shortcut. One of the machine's own disks can have
    // its label renamed, but only in place, which needs its row in the tree.
    [Test]
    public async Task TreeMenuOnADrive()
    {
        using var fixture = Fixture.Create();
        using var tree = CreateTree([fixture.Root], []);
        tree.Drives.TypeOf = _ => DriveType.Fixed;

        await Verify(Describe(tree.NodeCommands(Path.GetPathRoot(fixture.Root)!, canPaste: true, newTypes: newTypes)))
            .Snapshot(
                """
                [
                  Open,
                  Open in new tab,
                  Terminal,
                  Terminal (admin),
                  Open in Claude,
                  Coding agent,
                    Claude Code,
                    Codex CLI,
                  ----,
                  New,
                    Folder,
                    ----,
                    Bitmap image,
                    Text Document,
                    Word Document,
                  Cut (disabled),
                  Copy,
                  Paste,
                  Rename (disabled),
                  Delete (disabled),
                  ----,
                  Pin to Quick access,
                  Create shortcut (disabled),
                  Compress to ZIP file (disabled),
                  Copy as path,
                  Properties,
                  ----,
                  Windows Explorer menu
                ]
                """);
    }

    // A machine on the network has shares rather than folders, so nothing can be made in it.
    [Test]
    public async Task NothingNewOnAMachineOnTheNetwork()
    {
        using var tree = CreateTree([], []);

        var menu = Describe(tree.NodeCommands(@"\\server", newTypes: newTypes));

        await Assert.That(menu).Contains("New (disabled)");
    }

    // New on a folder's right-click menu in the tree opens the folder in the tab, then makes
    // what was chosen there, selected for its name to be edited, as New in the list does.
    [Test]
    public async Task NewInTheTreeMakesItInTheFolder()
    {
        using var fixture = Fixture.Create();
        using var form = await ShowForm(fixture, fixture.Root);
        var view = form.ActiveView!;

        await form.CreateFromTree(fixture.At("Docs"), null);
        await Pump.Loaded(view);
        var folderTab = view.CurrentPath;
        var folderSelected = view.SelectedEntries().Select(_ => _.Name).ToList();
        await form.CreateFromTree(fixture.At("Archive"), new(".txt", "Text Document"));
        await Pump.Loaded(view);

        await Assert.That(folderTab).IsEqualTo(fixture.At("Docs"));
        await Assert.That(folderSelected).IsEquivalentTo(["New folder"]);
        await Assert.That(Directory.Exists(fixture.At("Docs", "New folder"))).IsTrue();
        await Assert.That(view.CurrentPath).IsEqualTo(fixture.At("Archive"));
        await Assert.That(view.SelectedEntries().Select(_ => _.Name)).IsEquivalentTo(["New Text Document.txt"]);
        await Assert.That(File.Exists(fixture.At("Archive", "New Text Document.txt"))).IsTrue();
    }

    // Clicking a submenu's own entry only opens it; clicking an entry inside it chooses that.
    [Test]
    public async Task ClickingInASubmenuHandsOverTheChoice()
    {
        var chosen = new List<string>();
        void Pull() => chosen.Add("pull");
        Action? handed = null;
        using var strip = QuickMenu.Build(
            [QuickMenu.Submenu("Git", [new("Pull", Pull)])],
            () =>
            {
            },
            _ => handed = _);
        var git = (ToolStripMenuItem) strip.Items[0];

        git.PerformClick();
        var handedByParent = handed != null;
        git.DropDownItems[0].PerformClick();
        handed!();

        await Assert.That(handedByParent).IsFalse();
        await Assert.That(chosen).IsEquivalentTo(["pull"]);
    }

    [Test]
    public async Task ClickingHandsOverTheChoice()
    {
        var chosen = new List<string>();
        void Action() => chosen.Add("open");
        void ShowMore() => chosen.Add("show more");
        Action? handed = null;
        using var strip = QuickMenu.Build([new("Open", Action)], ShowMore, _ => handed = _);

        strip.Items[0].PerformClick();
        handed!();
        strip.Items[^1].PerformClick();
        handed!();

        await Assert.That(chosen).IsEquivalentTo(["open", "show more"]);
    }

    [Test]
    public async Task CopyAsPathQuotesEachPathOnItsOwnLine()
    {
        var text = FolderView.PathsText([@"C:\One", @"C:\Two Words"]);

        await Assert.That(text).IsEqualTo($"\"C:\\One\"{Environment.NewLine}\"C:\\Two Words\"");
    }

    [Test]
    public async Task OnlyExistingUnpinnedFoldersArePinnable()
    {
        using var fixture = Fixture.Create();
        using var tree = CreateTree([fixture.At("Docs")], []);

        var pinnable = tree.Pinnable(
        [
            fixture.At("Docs"),
            fixture.At("Source"),
            fixture.At("notes.aleph"),
            fixture.At("Missing")
        ]);

        await Assert.That(pinnable.Select(fixture.Relative)).IsEquivalentTo(["Projects/Source"]);
    }

    [Test]
    public async Task DroppingOnThePinnedHeaderPins()
    {
        using var fixture = Fixture.Create();
        var pinned = new List<string>();
        using var tree = CreateTree([fixture.At("Docs")], [fixture.At("Archive")]);
        tree.Pin = pinned.Add;

        var handled = tree.PinIfOverPinned(Over(tree, tree.Nodes[0]), fixture.At("Source"));

        await Assert.That(handled).IsTrue();
        await Assert.That(pinned.Select(fixture.Relative)).IsEquivalentTo(["Projects/Source"]);
    }

    [Test]
    public async Task DroppingAPinnedFolderOnThePinnedHeaderDoesNothing()
    {
        using var fixture = Fixture.Create();
        var pinned = new List<string>();
        using var tree = CreateTree([fixture.At("Docs")], []);
        tree.Pin = pinned.Add;

        var handled = tree.PinIfOverPinned(Over(tree, tree.Nodes[0]), fixture.At("Docs"));

        await Assert.That(handled).IsTrue();
        await Assert.That(pinned).IsEmpty();
    }

    // Dropped at the top or bottom of a pinned folder, a folder is pinned before or after it, as
    // in Explorer: pinned, it goes at the end, so those after where it was dropped are moved
    // after it. Dropped on the middle of one, it goes into it, which is left to the caller.
    [Test]
    public async Task DroppingAmongThePinnedPinsThere()
    {
        using var fixture = Fixture.Create();
        var pinned = new List<string>();
        var moved = new List<string>();
        using var tree = CreateTree([fixture.At("Docs"), fixture.At("Archive")], []);
        tree.Pin = pinned.Add;
        tree.MovePinnedToEnd = folders =>
        {
            moved.AddRange(folders);
            return Task.CompletedTask;
        };
        var archive = tree.Nodes[0].Nodes[1];

        Point At(int y) =>
            tree.PointToScreen(new(archive.Bounds.Left + 10, y));

        var before = tree.PinIfOverPinned(At(archive.Bounds.Top + 1), fixture.At("Source"));
        var movedBefore = moved.ToList();
        tree.RebuildPlaces();
        archive = tree.Nodes[0].Nodes[1];
        moved.Clear();
        var after = tree.PinIfOverPinned(At(archive.Bounds.Bottom - 1), fixture.At("Cache"));
        var into = tree.PinIfOverPinned(At(archive.Bounds.Top + archive.Bounds.Height / 2), fixture.At("Source"));

        await Assert.That((before, after, into)).IsEqualTo((true, true, false));
        await Assert.That(pinned.Select(fixture.Relative)).IsEquivalentTo(["Projects/Source", "Projects/Cache"], CollectionOrdering.Matching);
        await Assert.That(movedBefore.Select(fixture.Relative)).IsEquivalentTo(["Projects/Archive"]);
        await Assert.That(moved).IsEmpty();
    }

    // A folder dragged over the tree has the folder it would go into highlighted, as Explorer
    // has it, and none where it would be pinned instead.
    [Test]
    public async Task TheFolderADragWouldGoIntoIsHighlighted()
    {
        using var fixture = Fixture.Create();
        using var tree = CreateTree([fixture.At("Docs"), fixture.At("Archive")], []);
        var archive = tree.Nodes[0].Nodes[1];

        DragEventArgs Drag(Point screen) =>
            new(new DataObject(DataFormats.FileDrop, new[]
            {
                fixture.At("Source")
            }), 0, screen.X, screen.Y, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, DragDropEffects.None);

        var intoEffect = tree.DropEffect(Drag(Over(tree, archive)));
        var into = tree.DropHighlighted;
        var pinEffect = tree.DropEffect(Drag(tree.PointToScreen(new(archive.Bounds.Left + 10, archive.Bounds.Top + 1))));
        var pinning = tree.DropHighlighted;

        await Assert.That(intoEffect).IsEqualTo(DragDropEffects.Move);
        await Assert.That(into).IsEqualTo(archive);
        await Assert.That(pinEffect).IsEqualTo(DragDropEffects.Link);
        await Assert.That(pinning).IsNull();
    }

    // Beside a drag's picture is what a drop would do, in Explorer's words: move into the folder
    // under it, pin to Quick access, whose pins Pinned is, or, for a pinned folder dragged up or
    // down Pinned, move there.
    [Test]
    public async Task WhatADropWouldDoIsSaidBesideThePicture()
    {
        using var fixture = Fixture.Create();
        using var tree = CreateTree([fixture.At("Docs"), fixture.At("Archive")], []);
        var archive = tree.Nodes[0].Nodes[1];
        var aboveArchive = tree.PointToScreen(new(archive.Bounds.Left + 10, archive.Bounds.Top + 1));
        DataObject? pinnedFolder = null;
        tree.StartDrag = (data, _) => pinnedFolder = data;
        tree.DragNode(tree.Nodes[0].Nodes[0], MouseButtons.Left);

        string Said(DataObject data, Point screen)
        {
            var args = new DragEventArgs(data, 0, screen.X, screen.Y, DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link, DragDropEffects.None);
            tree.DropEffect(args);
            return $"{args.DropImageType}: {args.Message?.Replace("%1", args.MessageReplacementToken)}";
        }

        var folder = new DataObject(DataFormats.FileDrop, new[]
        {
            fixture.At("Source")
        });

        await Assert.That(Said(folder, Over(tree, archive))).IsEqualTo("Move: Move to Archive");
        await Assert.That(Said(folder, aboveArchive)).IsEqualTo("Link: Pin to Quick access");
        await Assert.That(Said(pinnedFolder!, aboveArchive)).IsEqualTo("Move: Move here");
    }

    // A Recent folder, which Explorer put in Quick access for being used often, can be taken out
    // of it, as Explorer's Remove from Quick access does, beside Pin, which would keep it there.
    // A pinned folder is unpinned instead, and a folder under This PC is not in Quick access.
    // Removing goes through the tree's hook, never the real Quick access.
    [Test]
    public async Task ARecentFolderCanBeRemovedFromQuickAccess()
    {
        using var fixture = Fixture.Create();
        var removed = new List<string>();
        using var tree = CreateTree([fixture.At("Docs")], [fixture.At("Archive")]);
        tree.RemoveFromQuickAccess = removed.Add;
        tree.SetPinned = (_, _) => throw new("Removing does not pin or unpin");
        var recentNode = tree.Nodes[1].Nodes[0];
        var pinnedNode = tree.Nodes[0].Nodes[0];

        List<string> Offered(string path, TreeNode? node) =>
            tree.NodeCommands(path, node: node)
                .Where(_ => _?.Id == "pin")
                .Select(_ => _!.Text)
                .ToList();

        var onRecent = Offered(fixture.At("Archive"), recentNode);
        var onPinned = Offered(fixture.At("Docs"), pinnedNode);
        var underThisPC = Offered(fixture.At("Source"), new());
        tree.NodeCommands(fixture.At("Archive"), node: recentNode)
            .Single(_ => _?.Text == "Remove from Quick access")!
            .Action();

        await Assert.That(onRecent).IsEquivalentTo(["Pin to Quick access", "Remove from Quick access"], CollectionOrdering.Matching);
        await Assert.That(onPinned).IsEquivalentTo(["Unpin from Quick access"]);
        await Assert.That(underThisPC).IsEquivalentTo(["Pin to Quick access"]);
        await Assert.That(removed.Select(fixture.Relative)).IsEquivalentTo(["Projects/Archive"]);
    }

    // Recent's header is not a place to pin to; the drop is left to the caller.
    [Test]
    public async Task DroppingElsewhereIsNotHandled()
    {
        using var fixture = Fixture.Create();
        var pinned = new List<string>();
        using var tree = CreateTree([fixture.At("Docs")], [fixture.At("Archive")]);
        tree.Pin = pinned.Add;

        var handled = tree.PinIfOverPinned(Over(tree, tree.Nodes[1]), fixture.At("Source"));

        await Assert.That(handled).IsFalse();
        await Assert.That(pinned).IsEmpty();
    }

    [Test]
    public async Task MainMenuOffersUnpinForAPinnedFolder()
    {
        using var fixture = Fixture.Create();
        using var form = await ShowForm(fixture, fixture.Root);

        await Assert.That(form.Commands.PinMenuText()).IsEqualTo("Unpin this folder from Quick access");
    }

    [Test]
    public async Task MainMenuOffersPinForAnUnpinnedFolder()
    {
        using var fixture = Fixture.Create();
        using var form = await ShowForm(fixture, fixture.At("Docs"));

        await Assert.That(form.Commands.PinMenuText()).IsEqualTo("Pin this folder to Quick access");
    }

    static async Task<FolderView> Open(string path, Settings? settings = null)
    {
        var view = new FolderView(settings ?? new()
        {
            ShowHidden = false
        }, noPlaces)
        {
            // What Open with lists depends on what is installed.
            FindApps = _ => []
        };
        view.Navigate(path);
        await Pump.Loaded(view);
        return view;
    }

    static FileEntry Entry(FolderView view, string name) =>
        view.Entries.Single(_ => _.Name == name);

    // Moving a pinned folder moves the others after it to the end, through the tree's hook,
    // never the real Quick access list, and all in one go.
    [Test]
    public async Task MovePinnedFolder()
    {
        using var fixture = Fixture.Create();
        string[] pinned = [fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source")];
        using var tree = CreateTree(pinned, []);
        var moves = new List<List<string>>();
        tree.MovePinnedToEnd = _ =>
        {
            moves.Add(_.Select(fixture.Relative).ToList());
            return Task.CompletedTask;
        };
        tree.SetPinned = (_, _) => throw new("Moving does not pin or unpin one at a time");

        tree.MovePinned(fixture.At("Source"), 0);

        await Verify(moves)
            .Snapshot(
                """
                [
                  [
                    Projects/Archive,
                    Projects/Docs
                  ]
                ]
                """);
    }

    // The tree shows the folder in its new place, selected, without waiting for the shell.
    [Test]
    public async Task MovePinnedFolderShownAtOnce()
    {
        using var fixture = Fixture.Create();
        string[] pinned = [fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source")];
        using var tree = CreateTree(pinned, []);
        tree.MovePinnedToEnd = _ => Task.CompletedTask;

        tree.MovePinned(fixture.At("Source"), 0);

        var section = tree.Nodes.Cast<TreeNode>().Single(_ => _.Text == "Pinned");
        var order = section.Nodes.Cast<TreeNode>().Select(_ => (string) _.Tag!).ToList();
        await Assert.That(order).IsEquivalentTo([pinned[2], pinned[0], pinned[1]], CollectionOrdering.Matching);
        await Assert.That(tree.SelectedNode?.Tag).IsEqualTo(fixture.At("Source"));
    }

    // A move the shell can't finish, among pins one on a drive since unplugged say, leaves Quick
    // access in another order than the one asked for, for good. The folder moved is still
    // selected once Quick access has been read again after the move, so moving it again with
    // the keyboard carries on from it, but from then on the tree follows the open folder again,
    // rather than selecting the pin each time it is made again. The move goes through the
    // tree's hook, and what Quick access is read as is made up: the order it had before. Not in
    // the temp folder, which the tree would list on its way down from the drive, and which can
    // hold tens of thousands of folders, ten seconds of them and more.
    [Test]
    public async Task AMoveThatDoesntComeOutLeavesTheTreeFollowingTheOpenFolder()
    {
        using var fixture = Fixture.CreateAtFixedPath();
        string[] pinned = [fixture.At("Archive"), fixture.At("Docs"), fixture.At("Source")];
        var places = Places.Remembering(
            new()
            {
                PinnedFolders = [.. pinned]
            },
            () => ([.. pinned], []),
            drives: [Path.GetPathRoot(fixture.Root)!]);
        var open = fixture.At("Source", "Deep");
        using var form = new QuietForm([open], new(), places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        await Pump.Loaded(form.ActiveView!);
        var tree = form.Tree;
        await Pump.Until(() => tree.SelectedNode?.Tag as string == open);
        // After the window's own, so the tree has been made again by then.
        var rebuilt = 0;
        places.Changed += () => rebuilt++;
        tree.MovePinnedToEnd = _ =>
        {
            places.Reread();
            return Task.CompletedTask;
        };

        tree.MovePinned(fixture.At("Source"), 0);
        await Pump.Until(() => rebuilt == 1);
        var afterTheMove = (tree.SelectedNode?.Tag, tree.SelectedNode?.Parent?.Text);
        places.Reread();
        await Pump.Until(() => rebuilt == 2);
        await Pump.For(TimeSpan.FromMilliseconds(200));
        var afterThat = (tree.SelectedNode?.Tag, tree.SelectedNode?.Parent?.Text);

        await Assert.That(afterTheMove).IsEqualTo((fixture.At("Source"), "Pinned"));
        await Assert.That(afterThat).IsEqualTo((open, "Source"));
    }

    static FolderTree CreateTree(string[] pinned, string[] recent)
    {
        var tree = new FolderTree(
            new()
            {
                ShowHidden = false
            },
            new(pinned, recent, ShowComputer: false, _ => ""))
        {
            Size = new(300, 400)
        };
        _ = tree.Handle;
        return tree;
    }

    static Point Over(FolderTree tree, TreeNode node)
    {
        var bounds = node.Bounds;
        return tree.PointToScreen(new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2));
    }

    // The fixture's root is the one pinned folder.
    static async Task<MainForm> ShowForm(Fixture fixture, string path)
    {
        var places = new Places([fixture.Root], [], ShowComputer: false, _ => "");
        var form = new QuietForm([path], new(), places)
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000)
        };
        form.Show();
        await Pump.Loaded(form.ActiveView!);
        return form;
    }

    // What the menu reads as: one line per item, disabled ones marked, separators as dashes.
    static List<string> Describe(IReadOnlyList<QuickMenu.Command?> commands)
    {
        using var strip = QuickMenu.Build(commands, () =>
        {
        }, _ =>
        {
        });
        var lines = new List<string>();
        Describe(strip.Items, "", lines);
        return lines;
    }

    // A submenu's entries follow it, indented.
    static void Describe(ToolStripItemCollection items, string indent, List<string> lines)
    {
        foreach (ToolStripItem item in items)
        {
            // Opened, as what some hold, Open with's apps say, is found only then.
            if (item is ToolStripMenuItem {HasDropDownItems: true} parent)
            {
                parent.ShowDropDown();
                parent.HideDropDown();
            }

            lines.Add(indent + Describe(item));
            if (item is ToolStripMenuItem {HasDropDownItems: true} opened)
            {
                Describe(opened.DropDownItems, indent + "  ", lines);
            }
        }
    }

    static string Describe(ToolStripItem item)
    {
        if (item is ToolStripSeparator)
        {
            return "----";
        }

        if (item.Enabled)
        {
            return item.Text!;
        }

        return $"{item.Text} (disabled)";
    }

    sealed class QuietForm(string[] arguments, Settings settings, Places places) :
        MainForm(arguments, settings, places)
    {
        protected override bool ShowWithoutActivation => true;
    }
}
