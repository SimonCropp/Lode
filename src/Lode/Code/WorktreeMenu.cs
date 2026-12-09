/// <summary>
/// What is done with a repository's worktrees, as GitHub Desktop does it, from the status bar's
/// worktree and its drop-up: go to one, make one, rename one, copy its name or folder, and
/// delete one, or remove one whose folder has gone. Going to one opens its folder, in the tab
/// showing. Each change runs in the Actions panel.
/// </summary>
static class WorktreeMenu
{
    /// <summary>
    /// What the worktree at <paramref name="folder"/> has to commit, push and pull, for the
    /// drop-up and for Delete to say: as last read, where nothing has changed in it since, or
    /// read now, and kept for the views. Off the UI thread. Null where it can't be read.
    /// </summary>
    public static GitState? StateOf(string folder, Cancel cancel)
    {
        if (GitCache.TryGet(folder, out var state, out _, out var fresh) &&
            fresh)
        {
            return state;
        }

        var reader = FolderView.ReadGit;
        var found = GitCache.Read(folder, cancel, () => (reader(folder, cancel), RemoteSite.OfRepo(folder)));
        if (cancel.IsCancellationRequested)
        {
            return found.State;
        }

        GitCache.Store(folder, found.State, found.Site, found.Changes);
        return found.State;
    }

    /// <summary>
    /// The right-click entries of a worktree, in the drop-up or the status bar's own:
    /// Open in new tab, but for a missing one or the one shown, Copy worktree name and Copy worktree path, as
    /// GitHub Desktop's, then Rename… and Delete… for one added to the repository that isn't
    /// locked, or Remove… for one whose folder has gone. The main worktree is neither renamed
    /// nor deleted. <paramref name="shown"/> is the worktree the bar is about, which is gone
    /// from first, to the main one, <paramref name="main"/>, when it is deleted, and followed
    /// when it is renamed.
    /// </summary>
    public static List<QuickMenu.Command?> Commands(Control owner, string shown, string main, GitWorktrees.Worktree worktree, Action<string> goTo, Action<string> openTab)
    {
        var commands = new List<QuickMenu.Command?>();
        if (!worktree.Missing &&
            !GitWorktrees.SameFolder(worktree.Path, shown))
        {
            commands.Add(
                new("Open in new tab", () => openTab(worktree.Path))
                {
                    Glyph = Icons.OpenInNewTab
                });
        }

        commands.Add(
            new("Copy worktree name", () => FolderView.SetClipboardText(worktree.Name))
            {
                Glyph = Icons.Copy
            });
        commands.Add(
            new("Copy worktree path", () => FolderView.SetClipboardText(worktree.Path))
            {
                Glyph = Icons.CopyAsPath
            });
        if (worktree.Main)
        {
            return commands;
        }

        commands.Add(null);
        if (worktree.Missing)
        {
            commands.Add(
                new("Remove…", () => RemoveMissing(owner, main, worktree, null))
                {
                    Glyph = Icons.Delete
                });
            return commands;
        }

        var unlocked = !worktree.Locked;
        commands.Add(
            new("Rename…", () => Rename(owner, shown, main, worktree, goTo), Enabled: unlocked)
            {
                Glyph = Icons.Rename
            });
        commands.Add(
            new("Delete…", () => Delete(owner, shown, main, worktree, goTo), Enabled: unlocked)
            {
                Glyph = Icons.Delete
            });
        return commands;
    }

    /// <summary>
    /// A worktree picked in the drop-up: its folder, in the tab showing, as GitHub Desktop
    /// switches to it. A missing one has no folder to go to, so it asks to remove it instead,
    /// as GitHub Desktop does.
    /// </summary>
    public static void GoTo(Control owner, string main, GitWorktrees.Worktree worktree, Action<string> goTo)
    {
        if (worktree.Missing ||
            !Directory.Exists(worktree.Path))
        {
            RemoveMissing(owner, main, worktree, null);
            return;
        }

        goTo(worktree.Path);
    }

    /// <summary>
    /// A branch picked in the status bar's branches: switched to, as
    /// <see cref="CodeMenu.SwitchBranch"/> does, unless another worktree has it checked out,
    /// which git won't check out twice. Then that worktree is gone to instead, as GitHub Desktop
    /// does. One whose folder has gone still holds the branch, so it asks to remove that
    /// worktree first, then switches. <paramref name="fetching"/> is the fetch the branches
    /// started as they opened, which a switch waits for.
    /// </summary>
    public static void SwitchBranch(Control owner, string repo, GitState? state, GitBranches.Branch branch, Action<string> goTo, Task<GitBranches.RemoteFetch?>? fetching = null)
    {
        if (branch.Worktree is not { } folder)
        {
            CodeMenu.SwitchBranch(owner, repo, state, branch, fetching);
            return;
        }

        if (Directory.Exists(folder))
        {
            goTo(folder);
            return;
        }

        var missing = new GitWorktrees.Worktree(folder, null, branch.Name, Main: false, Missing: true);
        RemoveMissing(
            owner,
            GitWorktrees.MainFolder(repo),
            missing,
            () => CodeMenu.SwitchBranch(
                owner,
                repo,
                state,
                branch with
                {
                    Worktree = null
                },
                fetching));
    }

    /// <summary>
    /// Asks whether to remove a worktree whose folder has gone, which git counts, its branch as
    /// checked out, till it is removed. <paramref name="then"/>, once it has been, a switch to
    /// that branch say. Tests answer for the user.
    /// </summary>
    internal static Func<Control, GitWorktrees.Worktree, bool, bool> AskRemoveMissing = (owner, worktree, switching) =>
    {
        var remove = new TaskDialogButton("Remove");
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = "Remove missing worktree",
            Heading = $"Remove the missing worktree {worktree.Name}?",
            Text = RemoveMissingText(worktree, switching),
            Icon = TaskDialogIcon.Warning,
            Buttons =
            {
                remove,
                cancel
            },
            DefaultButton = remove,
            AllowCancel = true
        };
        return MessageBoxes.ShowDialog(owner, page) == remove;
    };

    /// <summary>
    /// What removing a missing worktree says: that its folder has gone, and what git still has
    /// checked out in it, which <paramref name="switching"/> is to then switch to.
    /// </summary>
    internal static string RemoveMissingText(GitWorktrees.Worktree worktree, bool switching)
    {
        var text = $"Its folder, {worktree.Path}, no longer exists.";
        if (worktree.Branch is { } branch)
        {
            text += $" Git counts {branch} as checked out in it till it is removed.";
            if (switching)
            {
                text += $" Once it is, {branch} is switched to here.";
            }
        }

        return text;
    }

    static async void RemoveMissing(Control owner, string main, GitWorktrees.Worktree worktree, Action? then)
    {
        if (!AskRemoveMissing(owner, worktree, then != null))
        {
            return;
        }

        var entry = await CodeMenu.RunOnBranch(
            $"Git remove worktree {worktree.Name}",
            main,
            cancel => GitWorktrees.Remove(main, worktree.Path, force: false, cancel));
        if (entry.State == ActionLog.State.Succeeded &&
            !owner.IsDisposed)
        {
            then?.Invoke();
        }
    }

    /// <summary>
    /// Asks whether to delete <paramref name="worktree"/>, saying what <paramref name="state"/>
    /// has of it not committed, which is lost with it. Tests answer for the user.
    /// </summary>
    internal static Func<Control, GitWorktrees.Worktree, GitState?, bool> AskDelete = (owner, worktree, state) =>
    {
        var delete = new TaskDialogButton("Delete");
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = "Delete worktree",
            Heading = $"Delete the worktree {worktree.Name}?",
            Text = DeleteText(worktree, state),
            Icon = TaskDialogIcon.Warning,
            Buttons =
            {
                delete,
                cancel
            },
            DefaultButton = cancel,
            AllowCancel = true
        };
        return MessageBoxes.ShowDialog(owner, page) == delete;
    };

    /// <summary>
    /// What Delete says of a worktree: its folder goes, and with it what isn't committed, files
    /// git doesn't track among them, which can't be undone. Its branch, and so what is
    /// committed, stays.
    /// </summary>
    internal static string DeleteText(GitWorktrees.Worktree worktree, GitState? state)
    {
        var text = $"Its folder, {worktree.Path}, is deleted.";
        if (state is { Changes: > 0 } changed)
        {
            text += $" It has {GitState.CountOf(changed.Changes, "change")} not committed, which are lost. This can't be undone.";
        }

        if (worktree.Branch is { } branch)
        {
            text += $" Its branch, {branch}, is kept, with what is committed on it.";
        }

        return text;
    }

    // Reads it first, for what it has not committed, which git won't delete without being made
    // to, and which the question says is lost. The worktree the bar is about is gone from first,
    // to the main one, as GitHub Desktop switches to that one first: the tab would otherwise
    // be left on a folder deleted from under it.
    static async void Delete(Control owner, string shown, string main, GitWorktrees.Worktree worktree, Action<string> goTo)
    {
        var state = await Task.Run(() => StateOf(worktree.Path, Cancel.None));
        if (owner.IsDisposed ||
            !AskDelete(owner, worktree, state))
        {
            return;
        }

        if (GitWorktrees.SameFolder(worktree.Path, shown))
        {
            goTo(main);
        }

        var force = state is { Changes: > 0 };
        _ = CodeMenu.RunOnBranch(
            $"Git delete worktree {worktree.Name}",
            main,
            cancel => GitWorktrees.Remove(main, worktree.Path, force, cancel));
    }

    // Asks for its new name, its folder's, which stays beside where it is, then moves it, as
    // GitHub Desktop's Rename does. The worktree the bar is about is gone from first, to the main
    // one, as Windows won't rename a folder something has open, then gone to where it is now, or
    // back to where it was, where git couldn't move it.
    static async void Rename(Control owner, string shown, string main, GitWorktrees.Worktree worktree, Action<string> goTo)
    {
        var description = $"Rename the folder of the worktree {worktree.Name}.";
        if (worktree.Branch is { } branch)
        {
            description += $" Its branch, {branch}, keeps its name.";
        }

        using var form = new CodeMenu.GitTextForm("Rename worktree", description, "Name:", worktree.Name, "Rename", []);
        if (await CodeMenu.ShowingForm(form, owner) != DialogResult.OK ||
            form.Value == worktree.Name)
        {
            return;
        }

        var name = form.Value;
        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            MessageBoxes.Show(owner, $"A folder's name can't have any of {string.Join(" ", @"\/:*?""<>|".ToCharArray())} in it.", "Rename worktree", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var to = Path.Combine(Path.GetDirectoryName(worktree.Path) ?? worktree.Path, name);
        var isShown = GitWorktrees.SameFolder(worktree.Path, shown);
        if (isShown)
        {
            goTo(main);
        }

        var entry = await CodeMenu.RunOnBranch(
            $"Git rename worktree {worktree.Name} to {name}",
            main,
            cancel => GitWorktrees.Move(main, worktree.Path, to, cancel));
        if (!isShown ||
            owner.IsDisposed)
        {
            return;
        }

        if (entry.State == ActionLog.State.Succeeded)
        {
            goTo(to);
            return;
        }

        goTo(worktree.Path);
    }

    /// <summary>
    /// New worktree…: asks for the branch, one there is or a new one, starting from
    /// <paramref name="name"/>, and the folder, beside the main worktree unless told otherwise,
    /// as GitHub Desktop's Add worktree does, then makes it and goes there.
    /// </summary>
    public static async void New(Control owner, string repo, string name, Action<string> goTo)
    {
        var listing = await Task.Run(() => GitBranches.Read(repo, Cancel.None));
        if (owner.IsDisposed)
        {
            return;
        }

        var main = GitWorktrees.MainFolder(repo);
        using var form = new NewForm(repo, main, listing, name);
        if (await CodeMenu.ShowingForm(form, owner) != DialogResult.OK ||
            form.Plan is not { CanCreate: true } plan ||
            form.Folder is not { } folder)
        {
            return;
        }

        var entry = await CodeMenu.RunOnBranch(
            $"Git worktree for {plan.Branch}",
            repo,
            cancel =>
            {
                if (plan.Existing is { } existing)
                {
                    return GitBranches.AddWorktree(repo, existing, folder, cancel);
                }

                return GitWorktrees.AddWithNewBranch(repo, plan.Branch, folder, cancel);
            });
        if (entry.State == ActionLog.State.Succeeded &&
            !owner.IsDisposed)
        {
            goTo(folder);
        }
    }

    /// <summary>
    /// What New worktree would do with what was typed for the branch: check out
    /// <paramref name="Existing"/>, a local branch, or a remote one as a local branch of its name
    /// tracking it, or, where that is null, make <paramref name="Branch"/> at the commit checked
    /// out. <paramref name="Note"/> says which, or why it can't: a branch checked out already,
    /// here or in another worktree, which git won't check out twice, or no name to be made of
    /// what was typed. <paramref name="Branch"/> is the local branch the worktree has, which the
    /// folder is named for.
    /// </summary>
    internal sealed record Plan(string Branch, GitBranches.Branch? Existing, string Note, bool CanCreate);

    internal static Plan PlanFor(GitBranches.Listing listing, string typed)
    {
        typed = typed.Trim();
        if (typed.Length == 0)
        {
            return new("", null, "", false);
        }

        var branches = CodeMenu.AllBranches(listing).ToList();
        var name = RefName.Sanitized(typed);
        var existing = branches.FirstOrDefault(_ => _.Name == typed) ??
                       branches.FirstOrDefault(_ => !_.Remote && _.Name == name);
        if (existing == null)
        {
            if (name.Length == 0)
            {
                return new("", null, $"{typed} is not a valid name.", false);
            }

            if (name == typed)
            {
                return new(name, null, $"Will make {name} at the commit checked out.", true);
            }

            return new(name, null, $"Will make {name} at the commit checked out, as a branch's name can't be {typed}.", true);
        }

        var local = GitBranches.LocalName(existing);
        if (existing.Remote)
        {
            return new(local, existing, $"Will check out {existing.Name}, as {local} tracking it.", true);
        }

        if (existing.Name == listing.Current)
        {
            return new(local, existing, $"{local} is checked out here, and git won't check a branch out in two worktrees.", false);
        }

        if (existing.Worktree is { } worktree)
        {
            return new(local, existing, $"{local} is checked out in {Path.GetFileName(worktree)} already.", false);
        }

        return new(local, existing, $"Will check out {local}.", true);
    }

    /// <summary>
    /// What New worktree says of <paramref name="folder"/>: that it has files in it, where git
    /// wouldn't make a worktree there. Nothing where it can be made there.
    /// </summary>
    internal static string FolderNote(string folder)
    {
        try
        {
            if (Directory.Exists(folder) &&
                Directory.EnumerateFileSystemEntries(folder).Any())
            {
                return $"{folder} has files in it already.";
            }

            if (File.Exists(folder))
            {
                return $"{folder} is a file.";
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            return $"{folder} can't be read.";
        }

        return "";
    }

    /// <summary>
    /// Asks for New worktree's branch and folder, as GitHub Desktop's Add worktree does: the
    /// branch, picked from those there are or typed, a new one's name made one git takes, then
    /// the folder, which follows the branch, beside the main worktree, till it is changed. A line
    /// under each says what will be done, or why it can't be.
    /// </summary>
    internal sealed class NewForm : Form
    {
        GitBranches.Listing listing;
        string main;
        ComboBox branchBox = new()
        {
            Name = "branch",
            Width = 380,
            DropDownStyle = ComboBoxStyle.DropDown
        };
        TextBox folderBox = new()
        {
            Name = "folder",
            Width = 380
        };
        Label branchNote = Note("branchNote");
        Label folderNote = Note("folderNote");
        Button create = new()
        {
            Name = "accept",
            Text = "Create worktree",
            DialogResult = DialogResult.OK,
            AutoSize = true
        };

        // Whether the folder was typed, so it no longer follows the branch.
        bool folderTyped;
        bool settingFolder;

        /// <summary>
        /// What would be done with the branch typed. Null with none typed.
        /// </summary>
        public Plan? Plan { get; private set; }

        /// <summary>
        /// The folder the worktree goes in, in full: a folder typed from beside the main
        /// worktree. Null where none is typed.
        /// </summary>
        public string? Folder
        {
            get
            {
                var typed = folderBox.Text.Trim();
                if (typed.Length == 0)
                {
                    return null;
                }

                try
                {
                    return Path.TrimEndingDirectorySeparator(Path.GetFullPath(typed, Path.GetDirectoryName(main) ?? main));
                }
                catch (Exception exception)
                    when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// The branch box, for tests to type in.
        /// </summary>
        internal ComboBox BranchBox => branchBox;

        /// <summary>
        /// The folder box, for tests to type in.
        /// </summary>
        internal TextBox FolderBox => folderBox;

        /// <summary>
        /// Whether Create worktree can be pressed. For tests.
        /// </summary>
        internal bool CanCreate => create.Enabled;

        /// <summary>
        /// What the line under the branch says. For tests.
        /// </summary>
        internal string BranchNote => branchNote.Text;

        /// <summary>
        /// What the line under the folder says. For tests.
        /// </summary>
        internal string FolderNoteText => folderNote.Text;

        public NewForm(string repo, string main, GitBranches.Listing listing, string name)
        {
            this.listing = listing;
            this.main = main;
            AutoScaleDimensions = new(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "New worktree";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new(9);

            // Those it can check out: not one checked out already, here or in another.
            branchBox.Items.AddRange(
            [
                .. CodeMenu.AllBranches(listing)
                    .Where(_ => _.Remote || (_.Name != listing.Current && _.Worktree == null))
                    .Select(_ => _.Name)
            ]);
            branchBox.Text = name;
            branchBox.TextChanged += (_, _) => Changed();
            folderBox.TextChanged += (_, _) =>
            {
                if (!settingFolder)
                {
                    folderTyped = true;
                }

                Changed();
            };

            var cancel = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                AutoSize = true
            };
            AcceptButton = create;
            CancelButton = cancel;
            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Anchor = AnchorStyles.Right,
                Margin = new(0, 9, 0, 0)
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(create);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Location = new(Padding.Left, Padding.Top)
            };
            layout.Controls.Add(
                new CodeMenu.SelectableText($"Check a branch out in a folder of its own, sharing {Path.GetFileName(repo)}'s commits and branches, and go there.", 380)
                {
                    Name = "question",
                    Margin = new(3, 3, 3, 6)
                });
            layout.Controls.Add(Prompt("Branch:"));
            layout.Controls.Add(branchBox);
            layout.Controls.Add(branchNote);
            layout.Controls.Add(Prompt("Folder:"));
            layout.Controls.Add(folderBox);
            layout.Controls.Add(folderNote);
            layout.Controls.Add(buttons);
            Controls.Add(layout);
            Changed();
        }

        static Label Prompt(string text) =>
            new()
            {
                AutoSize = true,
                Margin = new(3, 6, 3, 6),
                Text = text
            };

        static Label Note(string name) =>
            new()
            {
                Name = name,
                AutoSize = true,
                MaximumSize = new(380, 0),
                Margin = new(3, 6, 3, 0),
                Visible = false
            };

        // The folder follows the branch till it is typed, and each line says what is done, set
        // only when it says something else, as the form is laid out again for it.
        void Changed()
        {
            var plan = PlanFor(listing, branchBox.Text);
            Plan = plan.Branch.Length == 0 && plan.Note.Length == 0 ? null : plan;
            if (!folderTyped)
            {
                settingFolder = true;
                var folder = "";
                if (plan.Branch.Length > 0)
                {
                    folder = GitWorktrees.FolderFor(main, plan.Branch);
                }

                if (folderBox.Text != folder)
                {
                    folderBox.Text = folder;
                }

                settingFolder = false;
            }

            var at = Folder;
            var folderText = "";
            if (at != null)
            {
                folderText = FolderNote(at);
            }

            Show(branchNote, plan.Note);
            Show(folderNote, folderText);
            create.Enabled = plan.CanCreate &&
                             at != null &&
                             folderText.Length == 0;
        }

        static void Show(Label note, string text)
        {
            if (note.Text != text)
            {
                note.Text = text;
            }

            note.Visible = text.Length > 0;
        }
    }
}
