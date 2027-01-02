
#  <img src='/src/icon.png' height='30px'> Lode

[![Build status](https://github.com/SimonCropp/Lode/actions/workflows/build.yml/badge.svg)](https://github.com/SimonCropp/Lode/actions/workflows/build.yml)
[![NuGet Status](https://img.shields.io/nuget/v/Lode.svg)](https://www.nuget.org/packages/Lode/)

Alternative to Windows Explorer with a built in Git client and package manager.

![Lode](src/Lode.Tests/Window/MainFormTests.Default.verified.png)


## Highlights

 * [A right-click menu that opens at once](#right-click-menu), touching no shell extension, with the full Windows menu a click away.
 * [Git on the folder](docs/git.md#code-folder): fetch, pull, push, tag, discard and purge every repository under it, bring in the default branch, merge, squash and merge, or rebase onto another branch, [clean up branches](docs/git.md#clean-up-branches) that look done with, and sync every fork with the repository it was made from, from the right-click menu, the actions bar or the command palette.
 * [The state of each repository and file](docs/git.md#git-state) in a Git column, in changed files' names, and in the status bar, kept current by [fetching in the background](docs/git.md#background-fetch), with [Create pull request](docs/git.md#create-pull-request) (Ctrl+R) for the branch.
 * [Worktrees](docs/git.md#worktrees), as GitHub Desktop has them: each one's branch and changes, gone to, made, renamed and deleted from the status bar.
 * [Changes and History panes](docs/changes-and-history.md) on the right edge, as GitHub Desktop's tabs: pick the files to commit, stash changes and restore them, and see the commits and what each changed, with GitHub Desktop's [diff](docs/changes-and-history.md#diff), [lines picked to commit](docs/changes-and-history.md#pick-lines), [lines and hunks discarded](docs/changes-and-history.md#discard-lines) and all.
 * [Clone](docs/git.md#clone) a repository from GitHub, Azure DevOps or a url, signed in as git signs in.
 * [Coding agents](#coding-agent) and [Claude](#open-in-claude) started in the folder, and [an MCP server](docs/mcp-server.md) for an AI assistant to say where every repository stands and clean up branches.
 * [Find in Files](#find-in-files), with replace, leaving out what git ignores.
 * [A search box](#search-box) that searches every folder beneath, as quick however much it finds.
 * [Tabs](#tabs), dragged between windows.
 * Has a [command palette](#command-palette).
 * [Undo and redo](#undo) of renames, moves, copies and deletes, across every window.
 * [Stands in for File Explorer](#replacing-file-explorer), so Win+E and folders other apps open land in Lode, and [opens repository links](#repository-links) from GitHub Desktop and Visual Studio.
 * [Installs as a dotnet tool](#install), and says when there is a newer version, which one click installs.
 * [On a Mac](#macos), a first version: tabs, the folder tree, search and Find in Files, and the git client, with Changes, History and a diff to pick lines from.


## Why Lode


### Why not a File Explorer extension

Most of what Lode does can't be added to File Explorer, or not well:

 * **A shell extension runs inside Explorer.** Overlay icons, columns and thumbnails are read for every item of every folder shown, in every Explorer window and every app's open and save dialogs. One that is slow slows them all, and one that crashes takes them down with it. Git status is just that kind of reading, which is where git extensions go slow. Hiding their menu items doesn't change this.
 * **Windows 11 hides the menu.** Its right-click menu shows extensions only under **Show more options**, unless they are written against its newer API and shipped in a package, and that classic menu waits on every installed extension before it opens. Lode's [opens at once](#right-click-menu), with git's commands on it, and Explorer's a click away for when an extension is needed.
 * **Explorer has nowhere to put things.** An extension gets a menu item, a column, or an overlay icon, and Windows has only 15 overlay slots shared by everything installed (OneDrive, Dropbox, TortoiseGit and the rest), so some never show. There is no pane for [Changes and History](docs/changes-and-history.md), no [actions bar](#actions-bar), no [command palette](#command-palette), no [Actions panel](docs/git.md#actions-panel) for what is running.
 * **Explorer's own behaviour can't be changed**: its search, its tabs, its address bar, what it does with a repository.
 * **Explorer picks a folder's view from what is in it.** [Automatic Folder Type Discovery](https://www.xda-developers.com/this-windows-xp-era-feature-in-windows-11-is-why-file-explorer-stutters/) samples a folder's files each time it opens, and one with enough images in it is switched to the Pictures template and its large thumbnails, whatever view was chosen for folders. A repository with a few screenshots or icons in it opens as a gallery. The registry edit said to turn it off doesn't stop it, and Explorer not keeping the folder type chosen is a [known bug in Windows 11](https://learn.microsoft.com/en-us/answers/questions/4320586/%28guide%29-how-to-fix-windows-11-refusing-to-change-f). In Lode a folder shows in [Large icons](#large-icons) only when it was switched to them.

So Lode is an app of its own that [stands in for Explorer](#replacing-file-explorer) where Windows lets it, and hands back to Explorer what it doesn't show.


### Why not Files

[Files](https://github.com/files-community/Files) is a fine file manager, open source, and does more as one than Lode: dual pane, tags, cloud drives, FTP, a background image. Its [git](https://files.community/docs/features/git) is a part of it, for the repository open:

 * The branch, and commits ahead and behind, in the status bar, with switching and creating a branch, push and pull.
 * Git status, last commit, its hash and author as columns.
 * Clone from GitHub, and push, pull and sync need Files connected to GitHub.

There is no commit, diff, history, stash, merge or rebase, so a git client is still needed beside it.

Lode is the other way round: git is the point of it, and the file manager is built around it.

 * [Changes and History](docs/changes-and-history.md): pick the files and lines to commit, see what each commit changed, stash, settle conflicts.
 * [Every repository under the code folder](docs/git.md#code-folder) at once: fetch, pull, push, discard, purge, sync forks, merge or rebase onto the default branch.
 * Each repository's state in the list, kept current by [fetching in the background](docs/git.md#background-fetch).
 * GitHub, Azure DevOps, GitLab or Bitbucket, signed in as git signs in, with no connecting first.

Files has also long used a lot of memory and CPU. It doesn't publish figures, but its issues report:

 * About 85 to 105 MB when it starts, near no CPU idle ([#8176](https://github.com/files-community/Files/issues/8176), [#18984](https://github.com/files-community/Files/issues/18984)).
 * 1 to 2 GB in use: 1.4 GB with three tabs of about a hundred items ([#19062](https://github.com/files-community/Files/issues/19062)), over 2 GB in folders of thumbnails ([#18567](https://github.com/files-community/Files/issues/18567)), over 1 GB and 30% CPU after a day running ([#18117](https://github.com/files-community/Files/issues/18117)).
 * 60% CPU and more while searching ([#18984](https://github.com/files-community/Files/issues/18984), [#18982](https://github.com/files-community/Files/issues/18982)).

Its maintainers track it in [#4180](https://github.com/files-community/Files/issues/4180), and v4.3 and the preview builds have better perf.

Lode, a window with a tab on a repository, open for hours, uses 53 MB (the private working set, what Task Manager shows), and no CPU while idle. That is one machine, not a side by side test, so take it as a rough guide.

Part of the difference is what each is built on. Lode is WinForms, a thin layer over the controls Windows draws itself, which every process shares. Files is WinUI 3 (XAML) on the Windows App SDK, which brings its own UI framework and renderer into the process.


### Alternatives

File managers:

 * [Files](https://files.community/): a modern open source file manager, with tabs, panes and some git. See [Why not Files](#why-not-files).
 * [Directory Opus](https://www.gpsoft.com.au/): long established, deeply configurable, paid.
 * [Total Commander](https://www.ghisler.com/) and [Double Commander](https://doublecmd.sourceforge.io/): dual pane, keyboard driven.
 * [XYplorer](https://www.xyplorer.com/) and [OneCommander](https://onecommander.com/): tabbed, with many views.

Git clients:

 * [GitHub Desktop](https://desktop.github.com/), whose Changes and History Lode's follow.
 * [TortoiseGit](https://tortoisegit.org/): git as a File Explorer extension, with overlay icons.
 * [Fork](https://git-fork.com/), [GitKraken](https://www.gitkraken.com/), [Sourcetree](https://www.sourcetreeapp.com/) and [Git Extensions](https://gitextensions.github.io/).
 * [lazygit](https://github.com/jesseduffield/lazygit), in a terminal.

These are a file manager or a git client. Lode is both, for a folder of many repositories at once.


## Install

Lode ships as a [dotnet tool](https://learn.microsoft.com/en-us/dotnet/core/tools/global-tools), [Lode](https://www.nuget.org/packages/Lode). On Windows it needs the .NET Desktop Runtime 11 or later, and [on a Mac](#macos) the .NET Runtime 11 or later.

```
dotnet tool install -g Lode
```


### First start

The first time Lode starts, before its window opens, it asks for:

 * the [code folder](docs/git.md#code-folder), the folder your git repositories are in,
 * the folder new tabs open in,
 * the theme,
 * whether folders open in Lode instead of [File Explorer](#replacing-file-explorer).

**Start** applies them. **Skip** keeps the defaults: no code folder, your user folder, the theme Windows has, and File Explorer. Each one can be changed later in **Options**.

![The first start](src/Lode.Tests/Options/FirstStartFormTests.Default.verified.png)

On a Mac it asks for the code folder and whether Lode is light or dark, over its first window. Both are in **Settings** too.

To be asked again, on the **Advanced** page of **Options**, or at the end of **Settings** on a Mac:

 * **Restart as first start** closes Lode and starts it again asking, with the settings, windows and tabs it had. **Skip** then leaves each as it is.
 * **Purge settings and restart** asks first, then starts Lode as a new install: every setting, window and tab is gone for good, the backup of the settings too. Folders and links that open in Lode still do.


### Updating

Once a day Lode checks nuget.org for a newer version, prereleases included, and says so in the status bar. A local build doesn't check.

 * **Check now**, on the **Updates** page of **Options**, or **Check for updates** in the tray icon's menu, checks straight away. From the tray, a balloon says what it found.
 * Click the status bar, or **Update and restart** on the **Updates** page, to update.
 * The tray icon's menu has **Update to Lode {version}** too, which asks first while anything is running, as **Exit** does.

Once nothing is running in the Actions panel, Lode closes, runs `dotnet tool update`, and starts again with the windows it had, each where it was with its tabs, the one used last in front.

A folder or link opened meanwhile, by Win+E or another program, waits for the update, which it would otherwise stop, and opens in the Lode it starts. Any other start opens one window, with the tabs of the window closed last.

A newer Lode, in the status bar:

![An update available](src/Lode.Tests/Window/MainFormTests.UpdateAvailable.verified.png)

The **Updates** page of **Options**:

![The Updates page of Options](src/Lode.Tests/Options/OptionsFormTests.UpdatesPage.verified.png)


## Run

```
lode
lode D:\Code
lode D:\Code\readme.md
```

A folder opens it; a file opens its folder with it selected; nothing reopens the tabs from last time. `lode --help` lists the switches.


## Replacing File Explorer

```
lode --replace-explorer
lode --restore-explorer
```

Also buttons on the **File Explorer** page of **Options**. Replacing makes Lode what opens folders and drives, from double-clicks, folder shortcuts and other apps, and what Win+E starts. Restoring puts back whichever app opened folders before.

![The File Explorer page of Options](src/Lode.Tests/Options/OptionsFormTests.ExplorerInCharge.verified.png)

 * It writes only to `HKEY_CURRENT_USER\Software\Classes`: the current account, no administrator rights.
 * Folders are pointed at the installed tool (`%USERPROFILE%\.dotnet\tools\lode.exe`) whenever it exists, so cleaning a build folder never breaks opening folders.
 * Explorer's own **Open** stays on folders' right-click menus.
 * Apps that ask to *explore* a folder, as Electron apps do (GitHub Desktop's **Show in Explorer**), get Lode too. Folders Lode can't show (Control Panel, the Recycle Bin, libraries) go to Explorer.
 * Apps that show a file selected (a browser's **Show in folder**, VS Code's **Reveal in File Explorer**) get it selected in Lode, in the tab showing its folder, or a new one.
 * Scripts and tools that find the folder Explorer shows through `Shell.Application`'s `Windows()` find Lode's tabs there too, with `LocationURL`, `LocationName` and `Document.Folder.Self.Path` as Explorer's windows have them, so PowerShell's `(New-Object -ComObject Shell.Application).Windows()` lists them. A tab on the network isn't there, as naming it to the shell can wait on the network.
 * The taskbar's File Explorer button, and apps that start `explorer.exe` themselves, still open Explorer.
 * Run `lode --restore-explorer` before uninstalling the tool.


### Going back to File Explorer

 * In Lode: **Options**, **File Explorer**, **Restore File Explorer**.
 * From a terminal: `lode --restore-explorer`.

If a folder still opens in Lode afterwards, sign out and back in, or restart Explorer.


#### By hand

If Lode is uninstalled, or won't start, remove its registry entries by hand.

First, read the `Lode` key's `LodePreviousDefault` value, which names the app that opened folders before Lode.

Then delete Lode's own keys:

```
reg delete "HKCU\Software\Classes\Directory\shell\Lode" /f
reg delete "HKCU\Software\Classes\Drive\shell\Lode" /f
reg delete "HKCU\Software\Classes\Directory\shell" /ve /f
reg delete "HKCU\Software\Classes\Drive\shell" /ve /f
```

Then these four, but only if Lode added them: each `explore` key, and the CLSID key's `shell\opennewwindow`, has a `CreatedBy` value of `Lode`.

```
reg delete "HKCU\Software\Classes\Directory\shell\explore" /f
reg delete "HKCU\Software\Classes\Drive\shell\explore" /f
reg delete "HKCU\Software\Classes\Folder\shell\explore" /f
reg delete "HKCU\Software\Classes\CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}" /f
```

If one of those keys' `command` has a `LodePreviousCommand` value, don't delete the key: copy that value back to the `command` key's default value, and `LodePreviousDelegateExecute` to its `DelegateExecute`.


## Repository links

On the **Links** page of **Options**, Lode can take over the links code sites use to hand a repository to a desktop app, and open the repository in a tab from the code folder instead:

 * GitHub's **Open with GitHub Desktop** (`x-github-client://openRepo/…`). A file's link selects the file. A GitHub Enterprise server's are as github.com's, once it is added on the **Code** page of **Options**.
 * GitHub's **Open with Visual Studio**, and Azure DevOps' **Clone in Visual Studio** (`git-client://clone?repo=…`).

![The Links page of Options](src/Lode.Tests/Options/OptionsFormTests.LinksPage.verified.png)

Each has **Open in Lode**, and **Revert** to give the links back.

 * The repository is found up to two levels into the code folder, by its origin, however its url is written.
 * The app's other links, GitHub Desktop's sign-in say, go straight to it, as Windows would have handed them on. A link handed on reaches the app exactly as it came, as one argument, whatever it holds.
 * It writes only to `HKEY_CURRENT_USER\Software\Classes`, keeping what was there for Revert.
 * GitHub Desktop may take its links back when it updates: the **Links** page then says so.


### A repository not in the code folder

It can be cloned into the code folder, with the git you have installed, then opened. Or the link can go to the app it was for.

 * The clone goes in a folder named for the repository, or, with that taken, one in a folder named for its owner.
 * A pull request's link checks out its branch, where the repository has it.

A repository with submodules then asks before fetching them, saying where each comes from, as a link from a web page could point anywhere. Fetched, they are checked out, as `git submodule update --init --recursive` does; left out, their folders stay empty. One that can't be fetched says why, and the clone opens all the same.


## Window


### Address bar

Each folder up the path is a button, as in Explorer:

 * Click one to go there.
 * Middle-click or Ctrl+click it to open it in a new tab.
 * Shift+click it to open it in a new window.
 * Right-click it to **Copy address** or **Open in new tab**.

Click the chevron after a folder to drop down the folders in it, hidden ones and Windows' own as the options show them. Where the bar is too narrow for the whole path, the **…** at its start drops down the folders it stands for, the nearest first. Pick one to go there, with the mouse or the arrow keys and Enter, or press Escape to close the list.

Click the empty space after the path, or press Ctrl+L, to type:

 * A path, full or from the folder open (`src`, `..`).
 * A shell name, `shell:downloads`.
 * A command, `cmd`, `wt` or `code .`, run in the folder open.

As you type, it suggests:

 * The folders in the folder the text is in, hidden ones as the options show them. A path that isn't full is taken from the folder open, as Enter takes it: `src\Lo` offers `src\Lode`, and `..\` the folders beside the folder open.
 * Once the text starts with `shell:`, the shell's names: `shell:Downloads`, `shell:AppData` and the rest Windows knows.

Pick one with the arrow keys or the mouse. A share slow to answer holds up the suggestions, never the typing.

Over Find Results and the Diff tab, which have no folder, it says what the tab is, the Diff tab's file and repository with it.


### Actions bar

A button for any of the right-click menus' actions, enabled when it applies to the selection. In the Diff tab, which has no folder, the git, NuGet and npm actions act on the diff's repository, and the rest are greyed out.

Which actions show where:

 * On the **Button actions** page of Options, choose which actions are buttons, and which are nested under their parent (Clipboard, File, Open, Terminal, AI, Git, Packages) in a drop-down button, which comes after the rest of that parent's buttons.
 * On the **Menu actions** page, choose which are in the right-click menus, and which are nested under their parent in a submenu.
 * The rest are under **See more** (⋯), as are the buttons a narrow window has no room for. **Customize buttons…**, at its top, opens the Button actions page.

Right-click an action for its options: its button, its entry in a drop-down or See more, or its entry in a right-click menu, greyed out or not. **Button options** and **Menu options** each have **Show** and, for an action with a parent, **Nested** under it. A button not shown is under See more. OK changes every window, as a tick in Options does.

![An action's options](src/Lode.Tests/Options/ActionOptionsFormTests.NestedAction.verified.png)

Right-click elsewhere on the bar:

 * A parent's drop-down, to hide it, or un-nest what is in it, all of it or one.
 * **Customize buttons…**, on the same menu, opens the Button actions page.

A drop-down has its name beside its icon, and the rest have theirs as a tooltip. Tick **Show text beside the buttons' icons** on the Button actions page for every button to have its name beside its icon, a git action's without the Git: **Pull**, with **Git pull** as its tooltip.

Text beside the buttons' icons:

![Text beside the buttons' icons](src/Lode.Tests/Window/MainFormTests.ButtonText.verified.png)

Right-clicking the **Git** drop-down:

![Right-clicking the Git drop-down](src/Lode.Tests/Menus/MenuTests.BarMenu.verified.png)

**See more**, with the actions that aren't buttons:

![See more](src/Lode.Tests/Menus/MenuTests.SeeMore.verified.png)

The **Button actions** page of **Options**:

![The Button actions page of Options](src/Lode.Tests/Options/OptionsFormTests.ButtonActionsPage.verified.png)


### Tabs

Each tab has its own history: right-click **Back** or **Forward** for where it goes, to go several steps at once. A folder deleted since is passed over.

 * Right-click a tab to duplicate, pin or close it, or the others.
 * **Reopen closed tab** (Ctrl+Shift+T) brings back the last closed, in whichever window it was closed, a window's own tabs among them once it is closed.
 * **Recently closed**, in the ⋯ menu and a tab's right-click menu, lists them, the most recent first, to bring back any one. They are kept while Lode runs, not from one start to the next.
 * A tab follows its folder when it is renamed or moved, and goes up when it is deleted.
 * Drag a tab along the row to reorder it, off the row for a window of its own, or onto another window to move it there.
 * **Close tabs not looked at for**, on the **General** page of Options, closes tabs unused for the hours given.

![Tabs](src/Lode.Tests/Window/MainFormTests.Tabs.verified.png)


### Command palette

Ctrl+Shift+P: type part of a command's name and press Enter. It has the window's commands and what the right-click menu offers for the selection.

![Command palette](src/Lode.Tests/Menus/MenuTests.CommandPalette.verified.png)


### Tray, copies and jump list

 * **The tray**: closing the last window hides it there. Click the tray icon, or launch Lode, to bring it back; Shift+click for a new window. **Exit** quits, asking first while anything is running.
 * **One copy per account**: launching Lode again hands its folders to the running copy, in a new tab, or the tab already showing the folder. Lode run as administrator is a copy of its own, beside the one that isn't, with its own window size and tabs, and the same options: what either changes the other has the next time it starts.
 * **Jump list**: right-click Lode on the taskbar for the folders pinned to Quick access, and those used often.


## Folders and files


### Folder tree

 * **Pinned**: Quick access, as in Explorer.
 * **Recent**.
 * **This PC**, with the drives.
 * **Network**, with the machines of folders pinned or gone to, each listing what it shares, and the shares of folders pinned or gone to that it doesn't list: an administrative share such as `c$`, or any on a machine that won't say what it shares. WSL's, `\\wsl.localhost`, shares the Linux distributions installed.

Pinned, Recent, This PC and Network stay as you collapse them, the next time Lode starts too.


#### Pinned and Recent

Pinned and Recent are read from Quick access again on F5, when a window comes back to the front a few minutes after they were last read, and when Lode moves, renames or deletes one of them, so a folder pinned in Explorer or a file dialog shows too.

 * To pin a folder, drag it or its tab into **Pinned**, or right-click it.
 * Drag a pin, or press Alt+Shift+Up and Down, to reorder.
 * Right-click a folder in **Recent** for **Remove from Quick access**, as in Explorer, which takes it out of Quick access.


#### Keeping up

Drives come and go as they are plugged in or mapped. The folders showing in the tree keep up with what changes in them, and F5 reads them all again, for one on a share that sends no word of its changes, as WSL's doesn't.

The tree follows the tab to the open folder, unless **Expand the folder tree to the open folder** is off on the **View** page. Following the tab to a folder in This PC or Network opens it, to show where the tab is, as Explorer does.


#### Right-click menus

Folders in the tree have the list's right-click menu and keys.

 * On the network, **Windows Explorer menu** and **Properties** wait for the machine to answer without holding up any window, and say it can't be reached if it doesn't within a few seconds.
 * **This PC**'s menu is Explorer's: Manage, Map network drive and the rest.
 * A drive's menu, in the tree and in This PC, has **Eject** for a removable or optical drive and **Disconnect** for a mapped one, Windows' own, which ask or refuse while a file on it is open, without holding up any window.
 * One of the machine's own disks has **Rename** (F2) too, which edits its label. It says why when the label is too long or has characters its file system won't take, and, as Explorer does, offers to rename it as administrator where Windows asks for one.

![This PC's right-click menu](src/Lode.Tests/Menus/MenuTests.ThisPCMenu.verified.png)


### The list

Details with shell icons and types, natural sort, each folder keeping its own sort. What is cut shows dimmed.

 * **Date modified** sorts newest first, as Explorer's does, and the other way when clicked again. It shows the date in the order your region's settings write it, the day and month in two digits and the year in full.
 * **Age**, hidden until ticked from the column headers' right-click menu, shows beside it how long ago each item was changed, in the largest whole unit (`5 minutes`, `3 hours`, `2 days`, `4 months`, `1 year`), kept current as the list stays open. It sorts youngest first.
 * Right-click a column header to size columns to fit, or show or hide them, in every tab.
 * **Sort by**, first on the right-click menu where nothing is clicked, under See more, and in the command palette, sorts by any column, a hidden one too. That one then shows for as long as the list is sorted by it, so Date modified can stay hidden until it is sorted by.
 * Drag from the margin left of the list to select.
 * Opening more than 15 items at once, with Ctrl+A and Enter say, asks first, as Explorer does.

![Column header menu](src/Lode.Tests/Menus/MenuTests.ColumnMenu.verified.png)


### Large icons

Each item's thumbnail, a picture's, a video's or a document's, where the shell can make one, or else its icon, big, with its name under it. A changed file's letter is at the foot of its picture.

Ctrl+Shift+2, or Ctrl and the mouse wheel turned away, as in Explorer; **Details** (Ctrl+Shift+6, or the wheel turned back) is the columns again. Both are on the ⋯ menu. Each folder keeps the view it was last shown in, in every tab and the next time Lode starts, as Explorer's do.

Thumbnails are read in the background, only for what is on screen, and kept while the folder is open.

Selecting, renaming, dragging and the keys work as in Details. The columns, the Git column's state of each repository among them, and dragging a selection rectangle from the margin, are Details' alone.

![Large icons](src/Lode.Tests/Window/MainFormTests.LargeIcons.verified.png)


### Promoted files

At a git repository's root, the files just below it that you name, `src\Lode.slnx` or `src\Directory.Build.props` say, are listed there too, as shortcuts with the arrow, so they open without going into `src`. One with the same name as another there has its folder after its name, `Directory.Build.props (src)`.

Name them on the **Promoted files** page of Options, one a line: a whole name, or one with a `*`, before which is how the name starts and after which how it ends (`*.slnx`, `Directory.*.props`).

They open, edit, copy and drag as the file itself, but Rename, Cut and Delete aren't offered on them at the root. Only the folders just below the root are looked in, and nothing is written to the repository.

The **Promoted files** page of **Options**:

![The Promoted files page of Options](src/Lode.Tests/Options/OptionsFormTests.PromotedFilesPage.verified.png)


### Right-click menu

It opens at once: Open, Terminal, Terminal (admin), Cut, Copy, Rename, Delete, Create shortcut, Copy as path, Properties and so on.

 * **Open with** lists the apps Windows recommends.
 * **New** on empty space makes a folder, or a file of a type Windows offers.
 * **Windows Explorer menu**, or Shift+right-click, opens the classic Windows menu, with installed shell extensions. Its Delete, Create shortcut and New are done by Lode, so Ctrl+Z undoes them.
 * **Git**, on files in a repository in the [code folder](docs/git.md#code-folder), [stages, unstages, commits, discards or ignores](docs/changes-and-history.md#changes) them.
 * **Command palette**, last, opens the [command palette](#command-palette), which has every command there is.
 * Right-click an entry for [its options](#actions-bar): whether it shows in the menus and as a button, and nested under its parent in each.

The right-click menu on a folder:

![Right-click menu on a folder](src/Lode.Tests/Menus/MenuTests.FolderMenu.verified.png)

**New**, on empty space:

![New](src/Lode.Tests/Menus/MenuTests.NewMenu.verified.png)

The **Menu actions** page of **Options**, for which actions the menus offer:

![The Menu actions page of Options](src/Lode.Tests/Options/OptionsFormTests.MenuActionsPage.verified.png)


### Editors, scripts and agents

 * **Edit**, on text files, opens them in the editor chosen in Options: VS Code, Notepad++ and others are found; Notepad is always there.
 * **Run**, on PowerShell scripts, runs each in a Windows Terminal tab in its folder, by PowerShell 7 where it is installed.
 * <a id="open-in-claude"></a>**Open in Claude** starts a Claude Code session in the folder, in the [Claude desktop app](https://claude.com/download), when it is installed.
 * <a id="coding-agent"></a>**Coding agent** starts an installed coding agent in a Windows Terminal tab in the folder: [Claude Code](https://code.claude.com), [GitHub Copilot CLI](https://github.com/github/copilot-cli), [Codex CLI](https://github.com/openai/codex) or [Gemini CLI](https://github.com/google-gemini/gemini-cli).


### Copy, move, delete and rename

They go through the Windows shell, as Explorer's do, with its progress, conflict prompts and Recycle Bin. What is pasted is selected. With several selected, the name typed for one is given to them all, numbered: `Plan (1).txt`, `Plan (2).md`.


### <a id="undo"></a>Undo and redo

**Undo** (Ctrl+Z) and **Redo** (Ctrl+Y), across every window: renames, moves, copies, deletes to the Recycle Bin, and new items. A delete is undone as the Recycle Bin's Restore does it on all its items selected: in one go, with one prompt for all those with something of the same name back where they were. Permanent deletes can't be undone.


### Drag and drop

With Explorer and other apps.

 * The folder a drag would drop into is highlighted. In the tree, a folder held over opens.
 * The tree and the list scroll when a drag is held near their top or bottom, and the list sideways near a side where it scrolls that way.
 * A tab held over switches to it, as in Explorer. Drop on a tab, or on a folder in the address bar, and it goes into that folder.
 * Drag with the right button to choose Copy here, Move here or Create shortcuts here.

Files that aren't on disk, as Explorer takes them, are copied in too: an attachment dragged from Outlook, a photo from a phone, what is in a zip Explorer has open.

 * Each comes with its name, folders and times, through Windows' prompt for anything of the same name there, and Ctrl+Z undoes the copy.
 * A name that would go outside the folder, or that Windows can't have or keeps for a device, is left out, and said to be.
 * From a source that says it can be read once the drop is over, it is read in the background; from one that can't, before the drop returns, as Explorer reads it.


### Zips and tars

**Compress to ZIP file**, **Extract All**, **Extract here** and **Extract to…**, which picks the folder, run in the Actions panel, and can be undone. Extracted into a folder holding something of the same name, what is extracted is moved into place by the shell, which asks, as Explorer does, whether to replace, skip or compare each file there already.

Double-click a zip to go into it as a folder, without changing it. What is opened, copied or dragged from it is extracted first, in the background. A drag starts once what it carries is out, with the button still held, the status bar saying how far it has got; let go, or press Esc, before then to stop it.

A tar, `.tar`, `.tar.gz` or `.tgz`, is extracted and gone into as a zip is, leaving out its links, which could lead outside the folder. Lode doesn't make one.

7z and rar archives aren't opened, which would need a library.


### Search box

Type part of a name, or `*.csproj`. The folder's matches show at once, then those in every folder beneath, with a **Folder** column. In a repository it leaves out what git ignores, and `.git`. It stops at 100,000.

 * What Lode renames, moves or deletes among them shows as it now is, and goes where it no longer matches.
 * Right-click one for **Open file location**, or **Open folder location** for a folder, as in Explorer's results: its folder opens with it selected, and the box is cleared.
 * A new folder or file, a paste or an extract that it doesn't match clears it, so what was made shows, selected.
 * **Search inside the files**, or Ctrl+Enter, searches with Find in Files instead.

![Filtered](src/Lode.Tests/Window/MainFormTests.Filtered.verified.png)


### Find in Files

Ctrl+Shift+F searches what files hold, reading every file, so nothing needs indexing. In its strip along the bottom:

 * **Find**: text, or a regular expression (**.\***), case (**Aa**) and whole word (**ab**) as wanted.
 * **Where**: folders and files, `<open folders>`, and patterns: `*.cs` to include, `-*.min.js` or `-node_modules\` to exclude, `**\` for any number of folders, none among them (`src\**\*.cs`), and braces for alternatives (`*.{ts,tsx}`). A folder with a comma in its name goes in quotes.
 * In a repository only what git doesn't ignore is searched, unless **Git-ignored** is on. `.git` never is, nor binary files.

**Find Results** opens in a tab: each file's matching lines, with context. Enter opens the file in the editor at the line; F4 and Shift+F4 go through the matches. Delete takes a matching line out of the results, and so out of Replace, which leaves it as it is; on the file's own row, the whole file.

**Replace** replaces in every file found, asking first, keeping each file's encoding and line endings, and can be undone. With a regular expression:

 * `$1` or `${name}` puts in a group.
 * `\n`, `\t`, `\r` and `\\` are a line break, a tab, a carriage return and a backslash, as in VS Code, the line break ended as the file's lines end.
 * `\n` in what is looked for matches a line ended as Windows ends it too.

**Preview replace** (Space, or the right-click menu) on a file in the results shows, in the Diff tab, the file as it is against the file as Replace would leave it, before anything is replaced.

![Find Results](src/Lode.Tests/Window/MainFormTests.FindResults.verified.png)


## Git

Choose the folder your repositories are in, the [code folder](docs/git.md#code-folder), on the **Code** page of Options. Folders in it get a **Git** submenu, which acts on the repository the folder is in, or on every repository up to two levels down.

 * [Fetch, pull, push and discard](docs/git.md#fetch-pull-push-and-discard). A pull that would conflict is undone, saying which files would.
 * [Sync fork](docs/git.md#sync-fork): bring in what the repository a fork was made from has, and push it.
 * [Default branch](docs/git.md#default-branch): switch to it, or update from it.
 * [Merge, squash and rebase](docs/git.md#merge), each saying what it would do first.
 * [Switch branch](docs/git.md#switch-branch) from the status bar, and [clean up branches](docs/git.md#clean-up-branches) that look done with.
 * [Worktrees](docs/git.md#worktrees): go to, make, rename and delete them from the status bar.
 * [Tag](docs/git.md#tag) the commit checked out, and push the tag.
 * [Purge](docs/git.md#purge) what git doesn't track, but for what Options keeps.
 * [Git state](docs/git.md#git-state) of each repository and file, in the list and the status bar, kept current by [fetching in the background](docs/git.md#background-fetch).
 * [Create pull request](docs/git.md#create-pull-request), on the repository's site.
 * [Clone](docs/git.md#clone) from GitHub, Azure DevOps or a url.
 * [Actions panel](docs/git.md#actions-panel): what is running, what each action did, and what to do about one that failed.


### Changes and History

Two panes on the right edge of the window, as GitHub Desktop's tabs: pick the files and lines to commit, settle conflicts, stash changes and restore them, and see the commits and the diff of each file. See [docs/changes-and-history.md](docs/changes-and-history.md).

![Changes and History side by side](src/Lode.Tests/GitPanes/GitPanesCaptureTests.BothBeside.verified.png)


### MCP server

`lode --mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io/) server, so an AI assistant can say where each repository in the code folder stands, and clean up branches. To add it to Claude Code:

```
claude mcp add --transport stdio lode --scope user -- lode --mcp
```

Other apps, and what the assistant can do with it: [docs/mcp-server.md](docs/mcp-server.md).


## Packages


### Preview NuGet updates

**Preview NuGet updates…** finds every update **Update NuGets** would make, making none, then lists them, each under the file it is in, with the version it is at, the version it would move to, how long ago that was published, and the [minimum publish age](https://learn.microsoft.com/nuget/consume-packages/minimum-package-publish-age) it is held to. **Update** makes those ticked, at the versions listed, even where a newer one has come out since, and with **Build afterwards** ticked, builds each solution whose packages changed. It all runs in one entry of the [Actions panel](docs/git.md#actions-panel).

 * Where `nuget.config` sets a minimum publish age for a source, with `minPublishAgeHours`, it decides. A version that hasn't reached it, and is newer than any that has, is offered all the same, but starts unticked, to be picked knowingly, as restore wouldn't take it unasked. Those that have reached it start ticked, as does a package `minPublishAgeExceptions` exempts, whatever its age.
 * Elsewhere, each starts ticked but those to a version that hasn't reached the dialog's **Minimum publish age**, 1 day at first, as a version only just out is the likeliest to be pulled again, or to have been published by someone who shouldn't have. Pick another, from none to 30 days, and the list is ticked again by it. The one picked is kept for next time, whether **Update** is pressed or not, and can be changed on the **Code** page of [Options](#options) too. Where `nuget.config` sets one for every update listed, it is greyed out.
 * A version whose feed doesn't say when it was published starts unticked, as NuGet never takes one to have reached a minimum publish age.
 * One ticked by hand whose version hasn't reached its minimum publish age is warned of under the list, by name.
 * The box beside how many are ticked, under the list, ticks every one, whatever its age, or unticks them all where every one is ticked.
 * **Reset** puts the **Minimum publish age** and the ticks back as they were when the dialog opened, leaving **Build afterwards** as it is.
 * Right-click those selected, one or several, or every one with Ctrl+A, to **Copy** them, Ctrl+C too, a line each, as the list shows them, then the file each is in, a cell to a tab, so they paste into a spreadsheet; or **Copy package name**, each once.
 * A package changed in its file since it was listed is left as it is. One ticked is updated even where the minimum publish age `nuget.config` sets holds its version back, as it was picked.
 * Nothing to update, nothing is asked.

![Preview NuGet updates](src/Lode.Tests/Code/NugetPreviewTests.Dialog.verified.png)


### Exclude from package updates

**Exclude from package updates**, under **Packages** on a repository's right-click menu, has Update NuGets, Preview NuGet updates and Update npm packages leave it as it is when they are run on a folder it is in. It is ticked while the repository is excluded: click it again to let it back in. With several repositories selected, it takes in all of them.

Updating an excluded repository itself, or a folder in it, warns that it is excluded first:

 * **Preview**, for NuGets, opens [Preview NuGet updates](#preview-nuget-updates) instead, to pick which to make.
 * **Proceed** updates it this once. It stays excluded.
 * **Leave it out**, where others are selected too, updates only those.
 * **Cancel** updates nothing.

**Preview NuGet updates…** on an excluded repository itself opens without the warning, as it updates nothing unasked.

The **Code** page of [Options](#options) lists the excluded repositories, one a line, by where each is in the code folder: `Lode`, or `Libraries\Verify`. A folder of repositories there excludes every one in it.


### Update npm packages

**Update npm packages** raises each dependency in every `package.json` to the newest version on registry.npmjs.org, its `latest` tag, keeping its `^` or `~`. It does so in `dependencies`, `devDependencies` and `optionalDependencies`, but not `peerDependencies`, and changes nothing else in the file.

 * A range that isn't a plain version (`>=1 <2`, `1.x`, `workspace:`, `file:`, a git URL, an `npm:` alias) is left as it is.
 * So is a package the registry hasn't got, one from a registry of your company's say, which it names.
 * As Update NuGets takes only solutions using central package management, it takes only packages with a lockfile: their own, or that of a workspace that takes them in, by the `workspaces` in its `package.json`, or for pnpm the `packages` in its `pnpm-workspace.yaml`. So a test's fixture is left alone, one under a workspace's lockfile too.
 * A workspace is looked for as far up as the repository goes, and in no repository no further up than the folder updated.
 * A workspace's packages depending on each other are never asked of the registry.
 * As Update NuGets does, it skips a fork, or a worktree added to a repository, found in the folder or one of several picked, as its packages are for its upstream or the repository to update. Pick one alone to update it.

Then it installs where anything changed, so the lockfile follows, with the package manager the lockfile is for: npm for `package-lock.json`, or pnpm, yarn or bun. With a build, every package installs and runs its `build` script, where it has one. npm is found on the PATH as Windows has it now, so one installed since Lode started is found.

**Open npm cache** and **Purge npm cache** (`npm cache clean --force`), in the ⋯ menu and the command palette beside their NuGet counterparts, open and clear what npm has fetched. A purge waits for an update to finish.


## Options

In the ⋯ menu. Changes apply straight away.

 * **General**: the folder new tabs open in, the text editor, closing unused tabs.
 * **View**: the theme (light, dark, or as Windows, taken on at the next start), hidden items (also Ctrl+H), system files, expanding the tree to the open folder, the Recent section.
 * **Button actions**: the bar's buttons, whether they have text beside their icons, and **Reset** to put them back as they were at first.
 * **Menu actions**: the right-click menus' entries, and **Reset** to put them back as they were at first.
 * **Search**: whether the search box searches what git ignores, Find in Files' context lines, and turning Windows Search off, or on again, which Lode doesn't use.
 * **Code**: the code folder, fetching in the background, pushing without asking, NuGet and npm integration, [Preview NuGet updates](#preview-nuget-updates)' minimum publish age, the repositories [excluded from package updates](#exclude-from-package-updates), what Git purge keeps and how it deletes, excluding the code folder from Defender.
 * **Promoted files**: [the files just below a repository's root listed there too](#promoted-files).
 * **File Explorer**: replace it, or restore it.
 * **Links**: [Repository links](#repository-links).
 * **Updates**: [checking for a newer Lode, and updating to it](#updating).
 * **Advanced**: **Open settings folder** closes Options and opens the folder Lode keeps its settings in, `%APPDATA%\Lode`, in a tab. **Restart as first start** and **Purge settings and restart** [start Lode over](#first-start).

The ⋯ menu:

![The ⋯ menu](src/Lode.Tests/Menus/MenuTests.WindowMenu.verified.png)

The **General** page of **Options**:

![The General page of Options](src/Lode.Tests/Options/OptionsFormTests.GeneralPage.verified.png)

The **View** page of **Options**:

![The View page of Options](src/Lode.Tests/Options/OptionsFormTests.ViewPage.verified.png)


## Behind the scenes

 * **The list refreshes itself** when the folder changes on disk. Lode lets go of a drive while Windows removes it, so it never blocks **Safely remove**.
 * **A shell extension that stops answering** is cut off after 3 seconds, and skipped for the session. One that answers building the menu, then stops answering asked for its entries' verbs or filling in a submenu, is cut off after 3 seconds too, and one that stops answering running the entry chosen after 30 seconds of waiting on it.


### Settings

Settings are kept in `%AppData%\Lode\settings.json`: window size, tabs and options, which of Changes and History shows for each repository, how the strip labels them, where diffs show and how, the Azure DevOps organizations added in Clone, and the GitHub Enterprise servers.

 * The tabs are saved as they change, those of the window used last, so they come back after a crash too.
 * Each save is on the disk before it takes the file's place, and the file it replaces is kept as `settings.backup.json`. Lode starts with that, saying so, should `settings.json` be unreadable, however it was started, by a repository's link too.
 * Going back a version, a setting a newer Lode added, or a choice of one it added, a place for diffs say, is read as its default, and the rest as they were.
 * Each save writes only what that copy of Lode has changed, so one run as administrator and one that isn't keep each other's changes. The one run as administrator keeps its window size and tabs in `settings.administrator.json`, starting from the other's.


## Keyboard


### Going places

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| Alt+Left / Backspace, Alt+Right   | Back, forward                 |
| Alt+Up                            | Up one level                  |
| Ctrl+L, Alt+D, F4                 | Address bar                   |
| F5                                | Refresh                       |
| Ctrl+Shift+P                      | Command palette               |


### Tabs and windows

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| Ctrl+T, Ctrl+W                    | New tab, close tab            |
| Ctrl+Shift+T                      | Reopen closed tab             |
| Ctrl+Tab, Ctrl+Shift+Tab          | Next tab, previous tab        |
| Ctrl+1 to Ctrl+8, Ctrl+9          | That tab, the last tab        |
| Ctrl+N                            | New window                    |


### Files

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| F2                                | Rename                        |
| Delete, Shift+Delete              | Recycle, delete permanently   |
| Ctrl+C, Ctrl+X, Ctrl+V            | Copy, cut, paste              |
| Ctrl+Shift+C                      | Copy as path                  |
| Ctrl+Z, Ctrl+Y                    | Undo, redo                    |
| Ctrl+Shift+N                      | New folder                    |
| Alt+Enter                         | Properties                    |


### View

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| Ctrl+H                            | Show or hide hidden items     |
| Ctrl+Shift+2, Ctrl+Shift+6        | Large icons, details          |
| Ctrl+mouse wheel                  | Large icons or details        |


### Search

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| Ctrl+F, F3                        | Search box                    |
| Ctrl+Enter (search box)           | Search inside the files       |
| Ctrl+Shift+F                      | Find in Files                 |
| F4, Shift+F4 (Find Results)       | Next match, previous match    |
| Space (Find Results)              | Preview replace               |
| Delete (Find Results)             | Take a line or file out       |
| Ctrl+F (diff)                     | Find in the diff              |
| F3, Shift+F3 (diff)               | Next match, previous match    |


### Git

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| Ctrl+B                            | Switch branch                 |
| Ctrl+R                            | Create pull request           |
| Ctrl+Shift+G, Ctrl+Shift+H        | Changes, History              |
| Ctrl+Shift+O                      | Clone a repository            |


### Mouse

Click a tab's cross or middle-click the tab to close it. Middle-click or Ctrl+click a folder in the tree or the address bar, or middle-click one in the list, to open it in a new tab, behind the one showing. Shift+click a folder in the tree or the address bar to open it in a new window. The mouse back and forward buttons work too.


## macOS

On a Mac Lode is a first version, with much, not all, of what the rest of this page describes: a tabbed file manager with the git client in it. It installs as it does on Windows, with `dotnet tool install -g Lode`, and needs the .NET Runtime 11 or later and macOS 12 or later, on Apple silicon or Intel.

```
lode
lode ~/Code
lode ~/Code/readme.md
```

A folder opens in a tab; a file opens its folder with it selected; nothing reopens the tabs from last time. A `lode` started while one is running hands it what it was given. [`lode --mcp`](docs/mcp-server.md) is the server it is on Windows, and looks in the code folder chosen in Settings.

![Lode's window on a Mac](src/Lode.Mac.Tests/ScreenshotTests.Folder.verified.png)

And a repository, in dark:

![A repository in Lode's window on a Mac, in dark](src/Lode.Mac.Tests/ScreenshotTests.RepositoryInDark.verified.png)

What it has, in the window:

 * [Tabs](#tabs), each with its own folder, history and selection, reopened at the next start. A tab is dragged along the row to move it, and its right-click menu duplicates it, pins its folder, moves it to a new window, closes the others or those to its right, and brings back one that was closed. Dragged onto the sidebar, a tab pins its folder there, the sidebar edged to say so. **Close tabs not looked at**, in Settings, closes those unused for the hours given, never the one showing.
 * More than one window: **New Window** (Cmd+N) opens another on the folder shown, and **Close Window** (Shift+Cmd+W) closes one, tabs and all. A tab dragged off its row and let go on another window moves there, between the two tabs it was let go on, and one let go anywhere else gets a window of its own. As it is dragged it is drawn under the pointer, as far as its own window goes, and the window it is over marks where it would go. A tab closed in one window, or with its window, is brought back in any of them. Quit with several open and the next start opens each where it was, with its tabs, the one used last in front.
 * A sidebar, as the [folder tree](#folder-tree) is: the folders Finder starts with and the volumes mounted, the folders pinned, and those lately gone to, each opening to the folders in it, down to the folder the tab shows. A heading folds its section away, and the sidebar's edge is dragged to widen it.
 * The path as a row of folders to click, with back, forward and the enclosing folder beside it. Cmd+click a folder of it, or of the sidebar, for it in a new tab, or Shift+click for a new window. The right-click menu of either has both, and reveals it in Finder, opens it in the terminal, copies its path or pins it.
 * The list, with columns for name, date modified, kind, size and Git, and one for age that a header's right-click menu ticks. A click on a header sorts the folder, which keeps its own sort. In a folder of repositories the Git column says where each stands, and in a repository what has changed in each file and folder, as the [Git column](docs/git.md#git-state) on Windows does. Where one of those repositories has a tag, or a tag that names a version, a **Tag** and a **Version** column say each one's. The list follows the folder as files in it change.
 * [Promoted files](#promoted-files): the files just below a repository's root that Settings names, apart by spaces, `*.slnx Directory.Build.props` say, are listed at the root too, each with an arrow on its icon, and its folder after its name where another there has the name. Rename and Move to Trash aren't offered on them there, and one dragged to a folder is copied.
 * The [search box](#search-box) (Cmd+F), which narrows the rows to the names with what is typed in them and finds those in the folders beneath, leaving out what git ignores unless Settings says otherwise. Option+Return in it looks inside the files.
 * [Find in Files](#find-in-files) (Option+Cmd+F): a strip under the rows to say what to find, where, and what each match becomes, with what it found in a tab of its own. Return, or a double-click, opens a result in the text editor at its line. Space on a file, or **Preview Replace** in its right-click menu, shows the file as it is against the file as Replace would leave it, in the diff's place, before anything is replaced: what the Replace box says as it is typed. **Replace All…** asks first, and **Undo Replace** puts the files back.
 * A text editor, as [Edit](#editors-scripts-and-agents) has on Windows, chosen in Settings from those installed, VS Code and those made from it, Zed, Sublime Text, BBEdit, TextMate and Xcode, or any app picked. **Open in Editor** (Cmd+E), and a text file's right-click menu, open the text files picked in it, and Find Results a file at its line, where the editor has a tool to be told one through.
 * The [command palette](#command-palette) (Cmd+K), with every command of the menu bar.
 * [Large icons](#large-icons) (Option+Cmd+1, and Option+Cmd+2 for the list again): each file as a thumbnail of what is in it, where macOS can make one, and as its icon where not, over its name and what git says of it. A folder keeps its own view, as it keeps its sort, and the arrow keys move across and down.
 * Copy and paste (Cmd+C, Cmd+V): the files picked are copied as files, for Finder too, and those copied here or in Finder are pasted into the folder shown. One named as something already there is kept beside it, as `notes copy.txt`. **Move Items Here** (Option+Cmd+V) moves them there instead, as it does in Finder.
 * [Drag and drop](#drag-and-drop): the files picked are dragged to a folder's row or icon, a tab, a folder of the path or of the sidebar, or out to Finder or any app, and files dragged in from those are taken the same way. They are moved where that is on the same volume and copied where it is on another. Option held copies, and Command moves. The folder that would take them is outlined. Held over a tab, they bring it to the front, and over a folder of the sidebar with folders in it, open it. Near the top or the bottom of the list or the sidebar, they scroll it.
 * [Undo and redo](#undo) (Cmd+Z, Shift+Cmd+Z) of a rename, a new folder, a copy, a move, something moved to the Trash, and a zip made or extracted. What an undo takes away goes to the Trash, and what went to the Trash is put back where it was.
 * [Zips and tars](#zips-and-tars): **Compress** makes a zip of what is picked, and **Extract All**, **Extract Here** and **Extract to…** take one apart, into a folder named for it, the folder it is in, or one picked. Each is a line of the Actions panel, with a cross to stop it. Double-click a zip or a tar to go into it as a folder, without changing it: what is opened or copied from it is extracted first, and nothing is made, pasted, renamed or put in the Trash there.
 * A right-click menu: open, **Open With** any app that can open the file or one picked from all of them, the text editor for text files, open in a new tab, reveal in Finder, open in Terminal, copy the path, compress and extract, rename, move to the Trash, pin, paste, move items here, a new folder, and icons or a list. **Git**, on files in a repository, stages, unstages, commits, discards or ignores them, and **Command Palette…** has the rest.
 * **Open in Terminal** opens macOS's Terminal, or the one chosen in Settings: Ghostty, iTerm, kitty or Warp where installed, or any app picked.
 * **Settings…** (Cmd+,), in the Lode menu, shown in place of the list, and scrolled where the window is too short for it: the code folder, light or dark, hidden files, what the sidebar and the search box do, the text editor, closing tabs not looked at, promoted files, the background fetch, the minimum age of a NuGet update, what Git Purge keeps, whether changes start unticked, the terminal, and [starting Lode over](#first-start).
 * Light and dark, as macOS has it or as Settings says.

For git:

 * [Fetch, pull and push](docs/git.md#fetch-pull-push-and-discard) for the repository the folder is in, from the toolbar and the Git menu. Push commits what is uncommitted first, asking for the message, and publishes a branch origin hasn't got.
 * [Changes](docs/changes-and-history.md#changes) (Cmd+1), beside the list, there by itself in a repository where the window has room for it, until its cross puts it away: what is uncommitted, each file ticked to go in the commit, or, once any is staged, those staged. Cmd+click and Shift+click pick several files, the arrows move through them, Space ticks those picked, and their right-click menu stages, unstages or discards them. With them are a box for the commit's summary and one under it for the rest of its message. The button beside the summary shows a box for [co-authors](docs/changes-and-history.md#changes), each `Name <email>`, typed, or picked from those the history names as a name is typed, which go in the commit as `Co-authored-by:` trailers. Cmd+Return commits. **Amend Commit…**, in the right-click menu of the last commit in History, puts its message back to change, and what is committed then takes its place. A file's right-click menu discards it, opens it, or has git ignore it, its type or its folder.
 * The [diff](docs/changes-and-history.md#diff) of the file picked there, in place of the list. A tick beside a line or a hunk leaves it out of the commit or puts it back, so [part of a file is committed](docs/changes-and-history.md#pick-lines). Drag over lines, or Shift+click, to pick several, for Space to tick or untick together and Cmd+C to copy, and a right-click [discards a line or a hunk](docs/changes-and-history.md#discard-lines), with the file as it was put in the Trash first. A picture is shown as it was beside it as it is. Code is in [its language's colours](docs/changes-and-history.md#colours), and the button in the diff's bar shows the old file beside the new, hides changes in whitespace, or shows the whole file. The arrows in a hunk's heading show more of the file above or below it. A line too long for the window is scrolled sideways, by the trackpad or the left and right arrows. Cmd+F [finds in the diff](docs/changes-and-history.md#find-in-diff), every match lit, and Cmd+G and Option+Cmd+G go from one to the next.
 * [Stashes](docs/changes-and-history.md#stashes) under the changed files, to restore or discard, and **Stash All Changes…**.
 * [Conflicts](docs/changes-and-history.md#conflicts): while a merge, rebase or cherry-pick is part way, a bar over the files to go on with it or abort it, and for each file in conflict either side's, or marking it resolved once settled by hand.
 * [History](docs/changes-and-history.md#history) (Cmd+2): the branch's commits, and under them the files the one picked changed, each with its diff. A commit's right-click menu copies its sha or message, pushes it where it isn't yet, makes a branch from it, checks it out, or opens it on the site.
 * [Switch branch](docs/git.md#switch-branch) (Cmd+B): the branches in a list narrowed by what is typed, with what is uncommitted left behind or brought along, and a new branch, a rename and a delete from the same list. [Worktrees](docs/git.md#worktrees) are listed the same way, to go to, add, rename and delete.
 * [Merge, squash and rebase](docs/git.md#merge), each saying what it would do before it does it, and [Clean up branches](docs/git.md#clean-up-branches), which ticks those that look done with.
 * [Clone](docs/git.md#clone) (Shift+Cmd+O): a repository GitHub or Azure DevOps lists, or one typed, into the code folder and opened in a tab.
 * From the Git menu too: [Sync fork](docs/git.md#sync-fork), switch to the [default branch](docs/git.md#default-branch), update from it, [Tag](docs/git.md#tag), which offers the tag after the latest, [Create pull request](docs/git.md#create-pull-request), and [Discard](docs/git.md#discard), which asks first and puts the files as they were in the Trash.
 * In a folder of the [code folder](docs/git.md#code-folder) that is in no repository, fetch, pull, push, sync fork, the default branch commands, discard and clean up branches are for every repository in it, up to two levels down, as on Windows.
 * The [Actions panel](docs/git.md#actions-panel), under the list, with a line for each command: how far it has got, then how it ended. Click a line for what it reported and what can be done about it, **Pull, then push** where origin refused a push say. The cross at its end, under the pointer, stops one under way or takes a finished one off the list, as its right-click menu does. A line that went well leaves after a minute.
 * [Fetching in the background](docs/git.md#background-fetch), for the repository showing, where it is in the code folder.

And from the Code menu:

 * **Update NuGet Packages** and [Preview NuGet Updates…](#preview-nuget-updates), [Update npm Packages](#update-npm-packages), each with a build afterwards if asked, for the folders picked or the folder shown. A repository [excluded from package updates](#exclude-from-package-updates) is asked about first.
 * [Git Purge…](docs/git.md#purge), which moves what git doesn't track to the Trash, or deletes it.
 * A newer Lode is said in the status line, and **Check for Updates…**, in the Lode menu, asks NuGet for one. The update closes Lode, runs `dotnet tool update -g Lode`, and starts it again with its windows and their tabs.

And as an app of macOS's, each a row on the **macOS** page of Settings:

 * **Lode.app**: Lode in your Applications folder, `~/Applications/Lode.app`, to start from Finder, Spotlight, Launchpad or the Dock, with its own icon there, and to drop a folder on. A dotnet tool is a bare program, which macOS hands nothing to, so the app is a copy of the tool's program for this Mac. `lode` in a terminal starts Lode through it from then on, and makes it a copy of the new version after an update. The same row removes it.
 * [Repository links](#repository-links): GitHub's **Open with GitHub Desktop**, and GitHub's **Open with Visual Studio** and Azure DevOps' **Clone in Visual Studio**, each kind with a switch. A link opens the repository in a tab, from the code folder, and a file's link selects the file. [A repository not there](#a-repository-not-in-the-code-folder) is cloned once asked, or the link goes to the app it was for. Switched off, the links go back to the app that had them.
 * **Folders open in Lode**: a folder another app opens comes to Lode, in the tab showing it or a new one, and a file another app shows in Finder is picked in its folder's tab. Switched off, folders are Finder's again.
 * A Dock menu, on Lode's icon there: a new window, a new tab, the folders pinned, and those lately gone to.

The switches need Lode.app, and make it once asked. Lode then starts again from it, with its windows and their tabs.

macOS asks before an app first reads the Desktop, Documents or Downloads folder, or a removable or network volume. After a **Don't Allow**, Lode says what to turn on in System Settings, in place of the folder's rows and under the folder in the sidebar. Started without Lode.app, Lode is, to macOS, part of the terminal it was started from, and it is the terminal that is allowed or not.

What it doesn't have yet:

 * **In the diff**: wrapping long lines, which are scrolled sideways, and a tab or a window of its own for it.
 * **In a zip**: dragging out of one. Copy what is wanted from it, and paste.
 * **The text editor**: a file's changes side by side in it, as a double-click in Changes has on Windows.

What works differently from Windows:

 * **The Git menu** offers every command whatever the folder. One with nothing to do says so, where Windows would not offer it: Discard with nothing uncommitted, Sync fork outside a fork.
 * **A repository outside the code folder** has every command too, where Windows offers them only in the code folder.
 * **Push**, with nothing to commit, pushes one repository without asking, and asks before pushing several.
 * **Tag** has no **Commit the changes first**, so uncommitted changes aren't in the tag. It and **Create pull request** are for one repository, not for a folder of them.
 * **The code folder** is picked at the first start, and typed in Settings as a path, `~/Code` say. It isn't watched.
 * **The Actions panel** shows five lines, and scrolls for the rest. A line's details are in an alert, which cuts a long report short: **Copy Details** has all of it.
 * **The Git column** and Changes are read again when something in the folder open changes, after a git command run from Lode, and when a file is staged, a commit made or a branch switched in a terminal. A file edited deeper than the folder shown may not show until **Refresh** (Cmd+R).
 * **Settings** asks for a path or a number in a prompt, where Options on Windows has a box on the page.
 * **The Tag and Version columns** are there where a repository listed has a tag, or a version, and not for every folder of repositories.
 * **Promoted files** are named in one prompt, apart by spaces, where Options on Windows has a page for them. One dragged out to another app is moved or copied as that app chooses.
 * **A drag held over a folder** opens it in the sidebar, as on Windows. A folder's row in the list doesn't open under one.
 * **The text editor** is found as an app in Applications, and with none of those Lode knows installed and none chosen, a file opens in the app macOS has for it: there is no Notepad to fall back on. One Lode doesn't know, or one without its command line tool, is handed the file without the line.
 * **A zip's files** have the icon of their kind, and no thumbnail, until they are taken out.
 * **Previous Match** is Option+Cmd+G, since Shift+Cmd+G is Go to Folder, as it is in Finder.
 * **The last window closed** quits Lode, asking first while anything is running: there is no tray to hide in. One of several closes alone, and what is running goes on.
 * **Undo** is each window's own, where on Windows it is across every window. A tab moved to another window leaves what was done in it to the window it left.
 * **Moving a file** with the keyboard is Copy and then **Move Items Here**, as it is in Finder: there is no Cut.
 * **A file named as one already there** is never asked about, where the Windows shell asks whether to replace it. A paste keeps both, a move leaves the file where it was, an extract skips it, and an undo doesn't put a file back over one made since. The Actions panel says which.
 * **Undo** puts back what went to the Trash where macOS said where in the Trash it went, and lets it be moved back out. Where it doesn't, Lode says so, and Finder's **Put Back** has it.
 * **Large icons** have no column headers. They are sorted from the right-click menu of the space beside them.
 * **Open With** opens the file in the app this once. Which app opens it by default is set in Finder's **Get Info**.
 * **Lode in Finder's place** is as far as macOS lets an app go: the folders other apps open, and the files they show. Finder still runs, and its own windows, the desktop and the Dock's folders stay its. Lode is made what opens folders, and what `NSFileViewer` names in the defaults every app reads, with no `lode --replace-explorer`: the switch in Settings is the only way in, and out.
 * **Repository links** are taken by macOS being told Lode.app opens them, and given back by it being told the app that had them does. GitHub Desktop makes itself what opens its links each time it starts: Settings then says so, and a click has them open in Lode again.
 * **Going back by hand**, should Lode not start: move `~/Applications/Lode.app` to the Trash, which gives back the links and the folders, and run `defaults delete -g NSFileViewer` for the files other apps show.

| Keys                                  | Action                                   |
|---------------------------------------|------------------------------------------|
| Cmd+N, Shift+Cmd+W                    | New window, close window                 |
| Cmd+T, Cmd+W, Shift+Cmd+T             | New tab, close tab, reopen a closed tab  |
| Shift+Cmd+], Shift+Cmd+[              | Next tab, previous tab                   |
| Cmd+[, Cmd+], Cmd+Up                  | Back, forward, enclosing folder          |
| Cmd+Down, Return                      | Open                                     |
| Cmd+E                                 | Open in the text editor                  |
| Shift+Cmd+H, Shift+Cmd+G              | Home, go to a folder                     |
| Shift+Cmd+N                           | New folder                               |
| Cmd+Delete                            | Move to the Trash                        |
| Cmd+C, Cmd+V, Option+Cmd+V            | Copy the files picked, paste, move here  |
| Cmd+Z, Shift+Cmd+Z                    | Undo, redo                               |
| Option+Cmd+R, Option+Cmd+C            | Reveal in Finder, copy the path          |
| Cmd+F, Option+Cmd+F                   | Search this folder, Find in Files        |
| Cmd+G, Option+Cmd+G                   | Next match, previous match               |
| Space (Find Results)                  | Preview the replace in a file            |
| Cmd+F (diff)                          | Find in the diff                         |
| Left, Right (diff)                    | Scroll a long line sideways              |
| Space (Changes, diff)                 | Tick or untick what is picked            |
| Cmd+A, Return (Changes)               | Pick every file, open the one picked     |
| Cmd+K                                 | Command palette                          |
| Cmd+R                                 | Refresh                                  |
| Shift+Cmd+.                           | Show or hide hidden files                |
| Cmd+,                                 | Settings                                 |
| Cmd+1, Cmd+2                          | Changes, History                         |
| Option+Cmd+1, Option+Cmd+2            | As icons, as a list                      |
| Cmd+Return                            | Commit                                   |
| Cmd+B, Shift+Cmd+O                    | Switch branch, clone a repository        |
| Shift+Cmd+F, Shift+Cmd+P, Shift+Cmd+U | Fetch, pull, push                        |
| Up, Down, Shift with either, typing   | Move, extend, pick by name               |
| Left, Right                           | The icon beside, in large icons          |
| Esc                                   | Close the diff, a list, or Find in Files |

## Contributing

How the code is laid out, how to run it from source, and how to test and build the macOS renderer: [contributing.md](contributing.md).


## Icon

https://thenounproject.com/icon/navigation-4075063/
