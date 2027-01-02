# Changes and History

Two panes on the right edge of the window: **Changes**, for what is uncommitted, and **History**, for the branch's commits. A file picked in either shows its [diff](#diff).

Inside a repository, the two panes go where the window has room for them:

 * With room beside the list for both, they are side by side, Changes then History.
 * With room for one, they share it as tabs along its top. Click a tab to show its pane; the one showing, or the one used last, is kept for each repository.
 * With room for neither, a strip down the window's right edge has a tab for each, with its icon. Hover one and its pane slides out over the list, sliding back once the pointer leaves it and the focus isn't in it; click it to open it with the focus in it.

Right-click the strip to write the names down it (Vertical names), across under the icons (Horizontal names), or not at all (Icons only). Without the names down it, how many files have changed shows in a badge beside Changes' icon.

Ctrl+Shift+G (Changes) and Ctrl+Shift+H (History) put the focus in a pane, choosing its tab or sliding it out, and again give it back to the list.

Changes and History side by side, with room for both:

![Changes and History side by side](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.BothBeside.verified.png)

As tabs, with room for one, History chosen:

![Changes and History as tabs](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.HistoryTab.verified.png)

Changes slid out from the strip, with room for neither:

![Changes slid out](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.ChangesSlidOut.verified.png)


## Changes

**Changes** lists what is uncommitted, each file on its own, ticked to go in the commit. The funnel beside how many have changed shows a filter, to list only the files whose names match; Escape, or the funnel again, puts it away.

Type a summary, and a description if you like, from the button beside the summary, which stays shown while it holds something. Co-authors, as GitHub Desktop has them, come from the button in the description's corner:

 * Each is `Name <email>`, apart by commas, typed, or picked from those who have committed to the repository lately, as its history names them, `.mailmap` and all.
 * It suggests them as you type, the arrows going through them and Enter taking one.
 * They go in the commit as `Co-authored-by:` trailers, after a blank line, as git and GitHub read them.
 * Commit waits while one typed isn't `Name <email>` yet.

Every file starts ticked. Once anything is staged, by `git add` in a terminal say, only what is staged is ticked, as `git commit` would take it, and a tick you set yourself stays as you set it. **Start with no file ticked**, on the **Code** page of **Options**, has none ticked but what is staged. A file only partly staged is ticked whole: pick its lines in the [diff](#pick-lines) for a part of it.

A file's right-click menu in the folder list has a **Git** submenu, in a repository in the code folder:

 * **Stage** and **Unstage**, for the files selected.
 * **Commit…**, which ticks them alone and shows Changes, for a summary to be typed.
 * **Discard changes…**, having asked, the files as they were going to the Recycle Bin first.
 * **Ignore**, for files git doesn't track.

Then **Commit to** the branch (Ctrl+Enter): only the ticked files go in, and what else is staged stays staged. Once it is in, the summary, description and co-authors are cleared, but for one typed over while it was under way, held by a slow hook say, the next message begun, which is kept. A commit under way holds back Commit in its own repository only.

Part way through a merge, or a revert, everything is committed. The summary starts as the first line of git's message for it and the description as the rest, a revert's `This reverts commit` or the commits merged in as `merge.log` lists them, less the lines git comments out, so the commit keeps the whole message.

Pick a file for its [diff](#diff); double-click it for its changes in the text editor, when it is VS Code or one made from it, or in git's diff tool when one is set. Right-click a file to:

 * Discard the changes, the files as they were going to the Recycle Bin first.
 * **Stash all changes**, new files included, with a message.
 * Open it, show it in its folder, or copy its path.
 * Have git ignore it, with a line for it at the end of the repository's `.gitignore`, or, as GitHub Desktop offers them, every file of its type, **Ignore all .log files** writing `*.log`, or a folder it is in, **Ignore folder** writing `/logs/`, from the top.

Right-click the row over the files, as in GitHub Desktop, to **Discard all changes** or **Stash all changes**, those the filter hides too.

A folder too long for its row is cut short at its start, as it is the end that tells apart files of one name. Hover a file's icon for what happened to it, or its row for its whole path.

With nothing uncommitted, it says so in place of the files, and suggests what to do next, the commits to pull or push, or, in a fork, to sync, each button asking first as the status bar does. A [pull](git.md#pull) or sync that would conflict is undone, which leaves the commits still to pull, so it says that, and which files, till the branch moves on. **Pull and settle** pulls again and leaves the conflicts here, [to settle](#conflicts), then commit the merge or continue the rebase, or abort it, which puts the branch back. **Resolve with** hands them to the AI app picked in Options, as the pull's line in the **Actions** panel does:

![A pull that would conflict](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.ChangesPullUndone.verified.png)

Where git can't read what is uncommitted, refusing a repository owned by another user say, as it does one on exFAT or a share until it is a `safe.directory`, what git said shows there instead, with nothing to commit. The files read last, and their ticks, are kept for when it can again.

Ticks and what is typed are kept for each repository while Lode runs, the same in every window on it.


## Conflicts

Left part way by conflicts, as GitHub Desktop's, a bar over the files says what is merging into what and how many files are left, with **Abort merge**, which puts the branch and its files back as they were.

 * Each file in conflict says how many conflicts are marked in it, **No conflicts left** once its markers are gone, settled in the editor, or **Pick a side** for one a side deleted, or that isn't text.
 * Right-click one to **Use the file from** the branch checked out, or the branch merged in, whole, or the deletion where that side deleted it, or to **Mark as resolved** as it is, once no markers are left in it.
 * **Commit merge** waits till none are left.

A rebase stopped by conflicts, by `git pull --rebase` or `git rebase` in a terminal say, has the bar too, saying what is being rebased onto what, with **Continue rebase** and **Abort rebase**. Its sides are named as GitHub Desktop names them: **Use the file from** what it goes onto, or from the branch being rebased, whose commit is being replayed. **Continue rebase**, which Commit is then too, waits till none are left, puts the files git tracks in that commit, with its own message, and goes on with the rebase; files git doesn't track stay out of it.

A cherry-pick stopped by conflicts, History's or a terminal's, has the bar too, saying which commit is being cherry-picked onto which branch, with **Continue cherry-pick** and **Abort cherry-pick**. Its sides are the branch checked out and the commit. **Continue cherry-pick**, which Commit is then too, waits till none are left, and makes the commit with its own message and author, of what it changed and the files that were in conflict as settled; any other change stays uncommitted.

A merge left part way by conflicts:

![Conflicts in Changes](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.ChangesConflicted.verified.png)


## <a id="stashes"></a>Stashed changes

**Stashed changes**, under the files, lists the repository's stashes, newest first, those left on a branch switched off and any made in a terminal, each with the branch it was made on and how long ago, or the date, the date and time when hovered either way; click it to show them. The stopwatch at its right, while they show, switches to the date, and the calendar it becomes switches back, as [History](#history)'s does, the one switch for both.

 * Right-click one to **Restore** it, its changes put back, new files too, and the stash dropped, or **Discard** it, having asked, as that can't be undone.
 * A stash that clashes with what is there now is kept, and its clashes are files in conflict, to settle as a merge's are, **Use the file from** the branch or the stash.
 * One git refuses to restore, over changes it would overwrite, changes nothing, and is kept too.
 * Changes left on a branch that is then deleted stay, as left on a branch since deleted, and aren't put back on a branch made later with its name.
 * Neither stashing nor restoring is offered part way through a merge or rebase, or with conflicts left.


## History

**History** lists the branch's commits, newest first: subject, author, when it was made, tags, and an arrow for those not pushed, each tag and arrow saying what it is when hovered. When is how long ago, as GitHub Desktop says it. The stopwatch at the top right of History switches to the date and time instead, as **Date modified** shows a file's, so the list can be scanned for a date, and the calendar it becomes switches back: in every window, for Stashed changes and the status bar's branches too, and kept. The commit picked gives its date either way. Pick one for the files it changed, a merge's against its first parent, and click it again to put them away. Pick a file for its [diff](#diff), or double-click it for its changes in the text editor.

Right-click a commit to:

 * Copy its SHA or message.
 * **Push** it, one not pushed yet, as its arrow does: every commit not pushed goes, newer ones too. On a branch not on origin yet, the last commit has it, to publish the branch.
 * Make a branch at it and switch to it (**Create branch from commit**).
 * Check it out on no branch (**Checkout commit**).
 * Tag it, or delete one of its tags, from origin too. Tagging the commit checked out with changes uncommitted, it says they won't be in the tag.
 * View it on GitHub, Azure DevOps, GitLab or Bitbucket.

A commit whose subject names an issue or pull request, as a squash merge's `(#167)` does, also has **View #167 on** the site, a fork's on the repository it was made from, its upstream remote:

 * `#167` is an issue, GitHub's page taking a pull request's number too, or a work item on Azure DevOps.
 * Bitbucket's `pull request #167` is its pull request.
 * `!167` is GitLab's merge request or Azure DevOps' pull request, as is its `Merged PR 167`.

**Compare to branch…**, in the ⋯ menu and the command palette, or on a branch right-clicked in the status bar's branches, lists instead the commits another branch has that the one checked out hasn't, **Behind**, and those it has that the other hasn't, **Ahead**, with how many each way. From Behind it merges them in; × goes back to the branch's own. Comparing, a commit behind, which the branch checked out hasn't got, can be made again on it, with its message and author (**Cherry-pick onto** the branch); one that conflicts is left part way, for Changes to settle and continue, or abort.

History comparing the branch with develop:

![History comparing](../src/Lode.Tests/GitPanes/GitPanesCaptureTests.HistoryComparing.verified.png)


## Diff

Pick a file in Changes or History for its changes, drawn as GitHub Desktop draws them, from git's own diff. As **Changes** on the **General** page of **Options** says, they show:

 * In a **Diff** tab beside the folders' tabs, the panes staying beside it. The tab, the address bar and the window's title name the repository with the file, so it reads which with the folders' tabs closed. It closes once what it shows is no longer uncommitted: discarded, committed or stashed.
 * Over the folder list, Esc or the × putting it away.
 * In a window of their own, with the files changed down its left.
 * In the text editor, as before.

Double-click a file, or press Enter, for the text editor, or for the window where changes show in one. Rows clicked copy with Ctrl+C.

The Diff tab, Changes beside it:

![The Diff tab](../src/Lode.Tests/Diff/DiffPlacementCaptureTests.Tab.verified.png)


### Layout

One above the other, the old and new line numbers side by side, or the old file beside the new, **Hide whitespace changes**, and **Wrap long lines**, from the button along its top, kept for every diff. Where a run of changes deletes as many lines as it adds, the part of each line that changed is darker, as on github.com.

Wrapped, a long line goes on down onto as many lines as it takes, broken after a space where there is one, rather than scrolling sideways, its numbers beside its first. Side by side, a row is as tall as the longer of its sides.

The arrows in a hunk's heading show 20 more lines of the file above or below it, or all of a short gap at once. Right-click for **Expand whole file** or **Collapse expanded lines**.

A picture shows as it was beside as it is. Right-click either for **Copy image**, which pastes as a picture, or, into a folder, as the file. A binary file, an empty one, one only renamed, and a diff too big to show straight away say so, the last with **Show diff**.

The old file beside the new:

![Split](../src/Lode.Tests/Diff/DiffViewCaptureTests.Split.verified.png)

Long lines wrapped:

![Wrapped](../src/Lode.Tests/Diff/DiffViewCaptureTests.Wrapped.verified.png)


### Colours

Code is coloured as github.com colours it, keywords, strings, comments, numbers, and in markup tags and attributes, in its light or dark colours as Lode's theme is. By the file's extension, for C#, JavaScript and TypeScript, JSON, XML, HTML, XAML and the project files, CSS, SCSS and Less, Python, PowerShell and YAML.

What goes on over lines, a block comment, a verbatim or raw string, a tag's attributes, is followed through the file, given its lines, and through each hunk. For a file too big to expand, where a hunk starts is a guess, in a comment where its lines close one before opening one.

Code in github.com's colours:

![Coloured](../src/Lode.Tests/Diff/DiffViewCaptureTests.Coloured.verified.png)


### <a id="pick-lines"></a>Pick lines to commit

In an uncommitted change, click a line's numbers, or drag down them, to leave it out of the commit or put it back; the strip beside the numbers does a run of changes at once. Shift+click takes every line from the one clicked last. With lines selected in the text, Space, or **Leave lines out of the commit** in the right-click menu, does them all, and again puts them back. The file's tick shows a dash while only some of its lines go in, and Commit takes only those: the rest stay changed, and whatever else was staged stays staged.

Lines aren't picked with whitespace hidden, part way through a merge, or in a renamed file, which goes in whole. Should the file change after its lines were picked, nothing is committed, and it is ticked whole again.


### Discard lines

In an uncommitted change, as GitHub Desktop has them, right-click:

 * A line added or deleted for **Discard line**, or one of the lines selected to discard them all.
 * Anywhere in a hunk for **Discard hunk**.

A line added goes, and a line deleted comes back, in the file on disk alone, whatever is staged staying staged. It asks first, and the file as it is goes to the Recycle Bin before, so it can be got back. Lines left out of the commit stay left out.

Not offered with whitespace hidden, part way through a merge, or in a file new, deleted, renamed or in conflict, which **Discard changes** in Changes puts back whole. Should the file have changed since its diff showed, nothing is discarded.


### <a id="find-in-diff"></a>Find

Ctrl+F with the focus in the diff opens a find bar under its header, rather than going to the folder's search box. What is typed is marked wherever it is in the lines shown, as they are expanded, though not in the lines of the file between hunks until they are shown, and the first match from where it was is gone to.

 * Enter or F3 goes to the next, Shift+Enter or Shift+F3 to the one before, round from the last to the first, each scrolled into view, sideways too along a long line.
 * **Aa**, or Alt+C, matches case.
 * Escape closes it, the focus back on the lines.
 * With a part of a line selected, Ctrl+F finds that.

A commit's changes in a window of their own:

![The diff window](../src/Lode.Tests/Diff/DiffPlacementCaptureTests.Window.verified.png)
