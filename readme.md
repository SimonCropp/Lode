#  <img src='/src/icon.png' height='30px'> Lode

[![Build status](https://github.com/SimonCropp/Lode/actions/workflows/build.yml/badge.svg)](https://github.com/SimonCropp/Lode/actions/workflows/build.yml)
[![NuGet Status](https://img.shields.io/nuget/v/Lode.svg)](https://www.nuget.org/packages/Lode/)

Alternative to Windows Explorer with a built in Git client and package manager.

![Lode](src/Lode.Tests/Window/MainFormTests.Default.verified.png)


## Highlights

 * [A right-click menu that opens at once](#right-click-menu), touching no shell extension, with the full Windows menu a click away.
 * [Git on the folder](#code-folder): fetch, pull, push, tag, discard and purge every repository under it, bring in the default branch, merge, squash and merge, or rebase onto another branch, [clean up branches](#clean-up-branches) that look done with, and sync every fork with the repository it was made from, from the right-click menu, the actions bar or the command palette.
 * [The state of each repository and file](#git-state) in a Git column, in changed files' names, and in the status bar, kept current by [fetching in the background](#background-fetch), with [Create pull request](#create-pull-request) (Ctrl+R) for the branch.
 * [Worktrees](#worktrees), as GitHub Desktop has them: each one's branch and changes, gone to, made, renamed and deleted from the status bar.
 * [Changes and History panes](#changes-and-history) on the right edge, as GitHub Desktop's tabs: pick the files to commit, stash changes and restore them, and see the commits and what each changed, with GitHub Desktop's [diff](#diff), [lines picked to commit](#pick-lines), [lines and hunks discarded](#discard-lines) and all.
 * [Clone](#clone) a repository from GitHub, Azure DevOps or a url, signed in as git signs in.
 * [Coding agents](#coding-agent) and [Claude](#open-in-claude) started in the folder, and [an MCP server](#mcp-server) for an AI assistant to say where every repository stands and clean up branches.
 * [Find in Files](#find-in-files), with replace, leaving out what git ignores.
 * [A search box](#search-box) that searches every folder beneath, as quick however much it finds.
 * [Tabs](#tabs), dragged between windows.
 * Has a [command palette](#command-palette).
 * [Undo and redo](#undo) of renames, moves, copies and deletes, across every window.
 * [Stands in for File Explorer](#replacing-file-explorer), so Win+E and folders other apps open land in Lode, and [opens repository links](#repository-links) from GitHub Desktop and Visual Studio.
 * [Installs as a dotnet tool](#install), and says when there is a newer version, which one click installs.
 * [On a Mac](#macos), a first version: tabs, the sidebar, the list with its Git column, and fetch, pull and push.


## Why Lode


### Why not a File Explorer extension

Most of what Lode does can't be added to File Explorer, or not well:

 * **A shell extension runs inside Explorer.** Overlay icons, columns and thumbnails are read for every item of every folder shown, in every Explorer window and every app's open and save dialogs. One that is slow slows them all, and one that crashes takes them down with it. Git status is just that kind of reading, which is where git extensions go slow. Hiding their menu items doesn't change this.
 * **Windows 11 hides the menu.** Its right-click menu shows extensions only under **Show more options**, unless they are written against its newer API and shipped in a package, and that classic menu waits on every installed extension before it opens. Lode's [opens at once](#right-click-menu), with git's commands on it, and Explorer's a click away for when an extension is needed.
 * **Explorer has nowhere to put things.** An extension gets a menu item, a column, or an overlay icon, and Windows has only 15 overlay slots shared by everything installed (OneDrive, Dropbox, TortoiseGit and the rest), so some never show. There is no pane for [Changes and History](#changes-and-history), no [actions bar](#actions-bar), no [command palette](#command-palette), no [Actions panel](#actions-panel) for what is running.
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

 * [Changes and History](#changes-and-history): pick the files and lines to commit, see what each commit changed, stash, settle conflicts.
 * [Every repository under the code folder](#code-folder) at once: fetch, pull, push, discard, purge, sync forks, merge or rebase onto the default branch.
 * Each repository's state in the list, kept current by [fetching in the background](#background-fetch).
 * GitHub, Azure DevOps, GitLab or Bitbucket, signed in as git signs in, with no connecting first.

Files has also long used a lot of memory and CPU. It doesn't publish figures, but its issues report:

 * About 85 to 105 MB when it starts, near no CPU idle ([#8176](https://github.com/files-community/Files/issues/8176), [#18984](https://github.com/files-community/Files/issues/18984)).
 * 1 to 2 GB in use: 1.4 GB with three tabs of about a hundred items ([#19062](https://github.com/files-community/Files/issues/19062)), over 2 GB in folders of thumbnails ([#18567](https://github.com/files-community/Files/issues/18567)), over 1 GB and 30% CPU after a day running ([#18117](https://github.com/files-community/Files/issues/18117)).
 * 60% CPU and more while searching ([#18984](https://github.com/files-community/Files/issues/18984), [#18982](https://github.com/files-community/Files/issues/18982)).

Its maintainers track it in [#4180](https://github.com/files-community/Files/issues/4180), and v4.3 and the preview builds have better perf.

Lode, a window with a tab on a repository, open for hours, uses 53 MB (the private working set, what Task Manager shows), and no CPU while idle. That is one machine, not a side by side test, so take it as a rough guide.

Part of the difference is what each is built on. Lode is WinForms, a thin layer over the controls Windows draws itself, which every process shares. Files is WinUI 3 (XAML) on the Windows App SDK, which brings its own UI framework and renderer into the process.


### Why not Lode

Lode may not suit you if:

 * You aren't on Windows. [On a Mac](#macos) Lode is a small part of what it is on Windows, and there is none for Linux.
 * You don't use git, or don't keep your repositories in one folder. Much of Lode is built around the [code folder](#code-folder).
 * You want a dual pane file manager, file previews, or a file manager that does everything. Lode is a file manager for working with code, not a replacement for every one of Explorer's corners: Control Panel, the Recycle Bin and libraries still open in Explorer, as do the taskbar's File Explorer button and apps that start `explorer.exe` themselves.
 * You want every git command. Lode does what is done day to day, across many repositories at once. An interactive rebase, say, is for a terminal or a full git client.
 * You don't want the .NET runtime installed. Lode is a [dotnet tool](#install).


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

 * the [code folder](#code-folder), the folder your git repositories are in,
 * the folder new tabs open in,
 * the theme,
 * whether folders open in Lode instead of [File Explorer](#replacing-file-explorer).

**Start** applies them. **Skip** keeps the defaults: no code folder, your user folder, the theme Windows has, and File Explorer. Each one can be changed later in **Options**.

![The first start](src/Lode.Tests/Options/FirstStartFormTests.Default.verified.png)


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

From source: `dotnet run --project src/Lode.Windows`, the window itself, which `src/Lode`, the `lode` command, only starts. Benchmarks: `dotnet run -c Release --project src/Lode.Benchmarks`, with `LodeBenchmarkCode` naming a code folder for the git state benchmark to read.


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


### Code folder

Choose the folder your git repositories are in, on the **Code** page of Options. Lode watches it while it runs, so Windows won't let a folder it is in be renamed or moved: **Clear** it first, or exit Lode.

 * **Exclude from Defender…** stops Defender scanning it, which speeds up builds and git. Rider keeps asking to exclude each project from Defender, as it can't see the code folder is excluded: turn its notification off for all projects, from **More** on it.
 * **GitHub Enterprise** takes the hosts of the GitHub Enterprise servers you use, a space between them. Each is then GitHub to Lode: its repositories listed in [Clone](#clone), its **Open with GitHub Desktop** links found or cloned in the code folder, and **View on** and [Create pull request](#create-pull-request) going to its pages, as for github.com.

Folders in it get a **Git** submenu, **Update NuGets** and **Update npm packages** (each also with a build), and [Preview NuGet updates…](#preview-nuget-updates). Each acts on the repository the folder is in, or every repository up to two levels down, six at a time, a repository and its worktrees one after another, as they share one set of branches. Each runs in the [Actions panel](#actions-panel).

The **Code** page of **Options**:

![The Code page of Options](src/Lode.Tests/Options/OptionsFormTests.CodePage.verified.png)


### Fetch, pull, push and discard

**Fetch**, **Pull**, **Push** and **Discard** do as git does them.

 * Push, Discard and Purge ask first, but for Push with nothing to commit once [Push without asking](#git-state) is on.
 * Push isn't offered with nothing to push, nor Discard with nothing uncommitted.


#### Push

Push commits every change first, asking for the message, and saying how many new files go in and which repositories inside it leaves out. New files go in, but not what git ignores, nor a repository of its own inside that git doesn't track, a clone or a worktree say, which git would commit only as a link to its commit.

Where files are still in conflict, or no branch is checked out, that repository is left, and says why, and what to do: settle the conflicts in [Changes](#conflicts), or abort the merge there.

A branch tracking none, as one made here, Push publishes, as GitHub Desktop does: to a branch of its name on origin, which it tracks from then on.

On a folder holding repositories, Push looks in them all at once before it asks, and leaves those already known to have nothing to push, rather than going to origin for nothing.

A push refused as origin has commits the branch hasn't is not pulled unasked. Origin is fetched, so how far behind the branch is shows, and the **Actions** panel says to pull first, and offers **Pull, then push**. Should that pull conflict, nothing is pulled or pushed. For one repository already known to have diverged, Push asks about pulling first instead.


#### Discard

Discard puts back every uncommitted change, staged ones too, and deletes new files, though not what git ignores, nor a repository of its own inside. The files as they were go to the Recycle Bin first, as Changes' discard sends them. On a folder inside a repository, it discards only what is in that folder, as Purge purges only it.


#### Pull

A pull that would conflict, merging or rebasing as your git config says, is undone, saying which files would, so no repository is left part way through one. Its details offer **Resolve with** the AI app picked on the Code page of Options (the first found of the Claude app, Claude Code in a terminal and Cursor, by default): it opens in the repository with a prompt typed, for you to read and send, to pull again, settle the conflicts and finish the merge or rebase, pushing nothing. Of several that would conflict, the summary says how many, and the button too, **Resolve 3 with Claude**: one session opens, in the folder holding them all, with one prompt naming each, to work through in turn. With no app, Clipboard only picked, or a prompt too long for the app's link, the prompt is copied instead. Sync fork's merges that would conflict offer the same. Nor does Pull go into one part way through a merge or rebase already.

Cancelling a pull stops its fetch, but a merge or rebase it has begun is left to finish, so none is left part way, the repository locked.


#### Fetch

In a fork, Fetch learns what upstream has too. Fetch prunes, as `git fetch --prune` does: a branch deleted on origin, merged and deleted on its site say, goes from the branches here, rather than staying as `origin/x`.


#### No prompts nobody would see

 * Git is never left waiting on an editor: an interactive rebase, as `pull.rebase=interactive` asks for, fails at once, changing nothing.
 * Nor on ssh asking for a key's passphrase, from any git, the ssh an LFS filter runs for a switch or a merge among them: it fails instead, unless your git config has an ssh command of its own, `core.sshCommand`, which is left to ask as it does.


### Sync fork

In a fork: a repository with an `upstream` remote, the repository it was made from, as GitHub Desktop sets one up. It does what GitHub Desktop's **Fetch origin**, **Update from upstream** and **Push origin** do, one after another:

 1. Fetches origin and upstream.
 2. Brings in what origin has that the branch hasn't.
 3. Merges upstream's default branch into the branch checked out. A branch with commits of its own gets a merge commit.
 4. Pushes the branch to origin, publishing one tracking none as Push does.

A merge that would conflict is undone, and nothing is pushed, as is a branch that has diverged from origin, or one part way through a merge or rebase already. On a folder holding repositories, it syncs only the forks.


### Default branch

 * **Switch to default branch**, origin's, unless anything is uncommitted. Not offered when already on it.
 * **Update from default branch**, as GitHub Desktop's: fetches, and merges origin's default branch into the branch checked out, or in a fork, upstream's. Nothing is pushed. Not offered when already on the default branch, which Pull brings up to date.


### <a id="merge"></a>Merge, squash and rebase

**Merge into current branch**, **Squash and merge into current branch** and **Rebase current branch**, as GitHub Desktop's: pick a branch, filtering them by name, and it says what it would do, as GitHub Desktop says it (`This will merge 3 commits from feature into main`), or that there is nothing to. Each needs nothing uncommitted but new files, and is for one repository at a time.

 * **Merge**: a merge that would conflict is found before it begins, as git would merge it, without touching the folder, and the files that would conflict listed. Merged, it is left part way, and [Changes](#conflicts) slides out to settle them.
 * **Squash** commits the branch's commits as one, with git's message listing them. One that would conflict can't be squashed here; one that conflicts after all is undone, saying which files.
 * **Rebase**: one that conflicts is undone, saying which files. One that rewrites commits origin has says so, and offers to force push afterwards, overwriting origin's branch only where the branch has every commit on it, so nothing anyone else pushed is lost. With commits fetched but not pulled, force push isn't offered, and pull first is.

Right-click a branch in the status bar's branches to merge it, squash and merge it, rebase onto it, or compare with it.

Merge into current branch, a branch picked:

![Merge into main](src/Lode.Tests/Code/CodeMenuTests.MergeDialog.verified.png)

Rebase current branch, rewriting commits origin has, so offering to force push:

![Rebase main](src/Lode.Tests/Code/CodeMenuTests.RebaseDialog.verified.png)

A branch right-clicked in the status bar's branches:

![A branch's right-click menu](src/Lode.Tests/Menus/MenuTests.BranchMenu.verified.png)


### Clean up branches

**Clean up branches…**, in the Git menu, lists the local branches of every repository the folder is or holds, and **Clean up**, in the status bar's [branches](#switch-branch), those of the repository the status bar shows, each under its repository where there are several, with how long ago it was last committed to, how it stands with its remote, how far it is from the default branch, and why it looks done with or not. None starts ticked. **Tick suggested** ticks those that look done with, leaving the rest as they are. **Delete** deletes those ticked, here only: what they track on the remote is left there. It all runs in one entry of the [Actions panel](#actions-panel), which stays, with the commit each branch was at, to get it back.

 * Done with, whatever their age, as nothing would be lost, or the remote let them go: those merged into the default branch, origin's or the local one; those whose changes are in it, though not their commits, squashed or rebased in, found as git would merge them, without touching the folder; and those deleted from their remote, as a pull request's branch is once merged.
 * Stale ones, with no commit for as long as **Stale after** says, are done with where their remote has every commit, so they can be checked out again from there. Those never published, or with commits not pushed, aren't. 3 months at first, as GitHub's branches page has it. Pick another, from 2 weeks to a year, and why each looks done with or not is said again by it. The one picked is kept for next time.
 * A branch with changes left on it, stashed by [Switch branch](#switch-branch), isn't done with, as they wait for it.
 * One ticked with commits neither its default branch nor its remote has is warned of under the list, by name.
 * The box beside how many are ticked ticks every one, or unticks them all where every one is ticked.
 * The default branch, the branch checked out, and one another [worktree](#worktrees) has checked out, which git won't delete, aren't listed. A repository and its worktrees share their branches, so they are listed once.
 * Nor are those kept for good: the default branch of any remote, upstream's of a fork say, beside origin's, and those [git flow](https://github.com/gittower/git-flow-next) keeps, its master and develop, as git flow AVH or git-flow-next record them. Where git flow isn't set up, those named main, master, develop, development, dev or trunk are kept, master in a repository whose default is develop say. Not one its remote has deleted, as master is once renamed main.
 * Nothing to clean up, nothing is asked.

![Clean up branches](src/Lode.Tests/Git/CleanUpBranchesFormTests.Dialog.verified.png)


### MCP server

`lode --mcp` runs a [Model Context Protocol](https://modelcontextprotocol.io/) server over stdin and stdout, so an AI assistant can say where each repository in the code folder stands, as the [Git column](#git-state) does, and [clean up branches](#clean-up-branches) as the dialog does: say which look done with, and why, and delete those asked for. It runs git itself, so Lode needn't be running, and opens no window. It reads the code folder and **Stale after** from Lode's options at each call, and never changes them.

Claude Code:

```
claude mcp add --transport stdio lode --scope user -- lode --mcp
```

Or in a `.mcp.json`, or Claude Desktop's `claude_desktop_config.json`, giving the full path to `lode.exe` where the tool folder isn't on the path the app starts with:

```json
{
  "mcpServers": {
    "lode": {
      "command": "lode",
      "args": ["--mcp"]
    }
  }
}
```

The tools are for the assistant to call: ask "what haven't I pushed?", "which of my branches can go?" or "clean up the merged branches in Lode", and it picks them.

 * **list_repositories** lists where each repository of the code folder, or of a folder given, stands: its branch, or the commit when detached, and the branch it tracks, then only what there is to say, changes not committed, commits ahead and behind, a branch yet to be pushed or one its remote has deleted, how far a fork is behind upstream, and its tag and version. Those with nothing to commit, push, pull or bring in from upstream are counted, or listed too with `includeClean`. It reads what git has, as it last fetched, and changes nothing.
 * **list_stale_branches** lists the branches that look done with in every repository of the code folder, or of a folder given, each under its repository, oldest commit first: the day it was last committed to, how far it is from the default branch, why it looks done with, whether deleting it loses commits no other branch has, and the remote branch deleting it from the remote too would delete. The rest are counted, or listed too with `includeAll`, each saying why not. Origin's branches no local branch tracks are counted, or weighed and listed with `includeRemoteOnly`. `staleDays` stands in for **Stale after**. It reads what git has, as it last fetched, and changes nothing.
 * **delete_branches** deletes the branches named, here only unless `fromRemote`, and says the commit each was at, to get it back. Each is weighed again first, so one the dialog wouldn't list, the default branch, one kept for good, or one checked out here or in another worktree, is refused, with why, rather than deleted.

Over a code folder of 186 repositories, list_repositories takes 2 seconds or so and list_stale_branches 15, and the assistant is told how many are read as it goes.

An assistant starts a server for each session, which keeps the version it started with. [Updating](#updating) Lode stops them, as it stops anything run from the version it replaces; connect again after it (from `/mcp` in Claude Code).


### Tag

**Tag** tags the commit checked out and pushes the tag to origin, offering the one after the latest, 2.0.1 after 2.0.0. The tag is annotated, its name its message, and signed where your git config says, `tag.gpgSign`.

 * Commits not yet pushed go with it, in the one push, so origin's branch has the commit tagged, and a branch origin hasn't got goes too; both go or neither does.
 * Uncommitted changes aren't in the tag unless **Commit the changes first** is ticked, with a message, as Push commits them.
 * A branch diverged from origin's is left, to be pulled first. Detached, the tag goes alone.
 * Offered only for repositories, not a folder holding them. Deleting a tag is History's.


### Purge

**Purge** deletes everything git doesn't track, ignored files included (`git clean -xdf`), but for what Options keeps: patterns as in `.gitignore`, passed to `git clean` as `-e`. At first those are `.env`, `.env.*`, `.vs/`, `.idea/` and `*.user`, secrets and what IDEs keep for you, which no build makes again.

It asks once it knows how many items, and how big, naming the first of them, what isn't build output (`bin`, `obj`, `node_modules` and the like) before what is, and what it keeps. It has a button for the Recycle Bin and one for deleting permanently, which is faster; Options says which is the default.

Each worktree is purged as a repository of its own, its build output being its own. The question names it under its repository, and by its branch where its folder is named as Lode names one: `in 6 worktrees of OfficeIMO (excel-read, svg-fonts, …)`, not `OfficeIMO-excel-read` and the rest.


### Actions panel

Each runs in the **Actions** panel under the tree, with progress.

 * Click a line for what it reported, and what can be done about it, **Pull, then push** where a push was refused say, which its right-click menu has too. Where more than one thing can be done, as with a push refused in one repository and a pull that would conflict in another, each has its button, and the line stays till the last is started.
 * Right-click to cancel or remove it. Cancelled, it says what it did till then; a Cancel that comes as it finishes, too late to stop anything, leaves it as it went.
 * A line that went well leaves after a minute. One that failed stays, as does a deleted branch's, which says the commit the branch was at.

The **Actions** panel, with one action running, one that failed and one done:

![Actions panel](src/Lode.Tests/Window/MainFormTests.Actions.verified.png)


### Git state

A **Git** column says of each repository its branch, changes, and commits ahead and behind (`main · 3 changes · 2 ahead`), in a fork how far behind upstream it is (`main · 12 behind upstream`). Beside it, a **Tag** column says of each repository its most recent tag, the nearest back from the commit checked out, as `git describe --tags` finds it. Then a **Version** column says its version: the nearest tag back that names one, `1.2.3` or `v1.2.3`, passing over others such as a release name, shown without its `v`.

In a repository, each changed file's name is in the colour for what has become of it, with its letter after it, M for Modified say, and each folder holding changes has how many after its name, as an editor marks them. The Git column, which would say it again, shows there only once shown from the column headers' right-click menu.

The status bar says it of the repository, links to its page on GitHub, Azure DevOps, GitLab or Bitbucket, and acts on it when clicked:

 * Behind offers Pull, and behind upstream Sync fork.
 * Ahead offers Push.
 * Changes offer Commit and push or Discard.
 * Part way through a merge, it offers Abort merge.

Each asks first, but **Push without asking from now on**, ticked under Push, or on the **Code** page of Options, has ahead push straight away. So do History's push arrow, Push… in Changes, and the Git menu's Push with nothing to commit. A branch that has diverged still asks, as it has to pull first.

In dark, a repository on Azure DevOps, with a newer Lode out:

![The status bar in dark](src/Lode.Tests/Window/StatusBarLinkTests.Dark.verified.png)

Tick **Show the most recent tag in the status bar** on the **View** page of Options for the repository's most recent tag after the branch; it is off by default. Right-click the tag to copy it, view it on the site, or **Hide tag**, which unticks it again. **Show the version in the status bar**, also off by default, puts the version after it, `v1.2.3`; right-click it to copy it or **Hide version**.

Each repository is read once and again only when something in it changes, so going back to a folder reads nothing. F5 reads them all again. How it works: [docs/git-status.md](docs/git-status.md).


### <a id="background-fetch"></a>Fetching in the background

Ahead and behind are as of the last fetch, so the repositories open in tabs are fetched as GitHub Desktop fetches them, and the status bar and the Git column follow.

 * Each is fetched an hour after it was last fetched, by Lode or by git anywhere else, as git's `FETCH_HEAD` says.
 * Quietly: nothing in the Actions panel, and no dialog when one fails, offline say, which is tried again an hour later.
 * It never asks for a password, nor lets Git Credential Manager show its window to sign in. Where git would have to ask, it fails, and Fetch, from the Git menu, asks as git does.
 * Never two at once for one repository, a repository and its worktrees being one, nor while anything in the Actions panel, a pull say, runs on it.
 * Only those of windows showing, not those gone to the tray.

On the **Code** page of Options: on or off, and how many minutes apart.


### Create pull request

Ctrl+R, as GitHub Desktop's. Right-click the branch in the status bar, where it also copies its name and views it on GitHub, a GitHub Enterprise server added on the **Code** page of Options, Azure DevOps, GitLab or Bitbucket, or find it in the ⋯ menu and the command palette.

It opens the site's page that creates one from the branch, GitLab's a merge request. It is offered where the branch tracks one of origin's that is there still, as View on is, by its name there.

 * A branch tracking none isn't on origin yet, so it asks to push it first, publishing it as Push does, and opens the page once it is there.
 * A branch tracking one gone from origin, one of the repository's own, or another remote's, has none on origin to make one from, which Ctrl+R says.


### Switch branch

Click the branch in the status bar, or press Ctrl+B, for the repository's branches, as GitHub Desktop lists them, each with how long ago it was last committed to, or the date and time, as [History](#history) is switched to. Type to filter; Enter switches.

After the default branch come those long-lived by name, `main`, `master`, `develop`, `development`, `dev` and `trunk` in that order, each local before origin's, then those switched to recently: in a git-flow repository whose default is `develop`, `master` is next. Merge, squash, rebase and compare list the branches to pick from in the same order, and so do **Git switch branch…** and **Git merge current branch into…** across several repositories, with a default branch first only where it is the default of every one.

As they open, the remote the branch checked out tracks, origin otherwise, is fetched, and the branches are shown again once it has brought anything, the one highlighted staying highlighted. Switching waits for that fetch, then fetches the remote the branch picked is on, where that is another, so a branch only on the remote gets its local branch at the commit the remote has now, and the status bar says how far behind its remote a branch is. Nothing is pulled. Like [fetching in the background](#background-fetch), it never asks for a password or a sign-in: a fetch that fails, offline say, doesn't stop the switch, and the switch's details in the **Actions** panel say why. **Git switch branch…**, on the right-click menu, fetches each repository's remote before switching too.

Uncommitted changes can be left on the branch, stashed, or brought along; those left wait in [Stashed changes](#stashes). Should git stash them but not clear them from the folder, over a file another program has open, nothing is switched, and the changes are as they were, with no stash left over.

**Clean up**, beside **New branch**, [cleans up the repository's branches](#clean-up-branches). It also makes, renames and deletes branches, copies a branch's name, and checks one out in a new worktree. Right-click the branch checked out for what the Git menu does with it: switch to or update from the default branch, merge, squash and merge, rebase, and tag.

A branch another [worktree](#worktrees) has checked out, which git won't check out twice, says which after its name, and picking it goes to that worktree instead, as GitHub Desktop does. Where that worktree's folder has gone, it asks to remove the worktree, then switches.


### Worktrees

A repository with worktrees added to it, by **Checkout in new worktree…**, a coding agent, or `git worktree add`, has the worktree the folder is in before the branch in the status bar, by its folder's name, as GitHub Desktop's Current worktree. A worktree added inside the repository, as Claude's in `.claude\worktrees`, is easy to forget is there: this says so from the repository's own folder.

![The worktree in the status bar](src/Lode.Tests/Window/StatusBarWorktreeTests.Capture.verified.png)

Click it for the repository's worktrees: the main one, then those added, each with the branch it has checked out and, once read, what it has to commit, publish, push and pull. Type to filter, by name or branch; Enter, or a click, goes to one's folder in the tab showing. One whose folder has gone is marked missing, and picking it asks to remove it, which frees its branch.

![The worktrees](src/Lode.Tests/Menus/MenuTests.WorktreePickerTest.verified.png)

 * **New worktree** asks for the branch, one there is or a new one made at the commit checked out, and the folder, beside the main worktree unless changed, then makes it and goes there.
 * Right-click one to open it in a new tab, copy its name or folder, **Rename…** its folder, or **Delete…** it, its folder with it. Its branch stays. Delete says how many changes it has not committed, which are lost with it. Going from the worktree shown, the tab goes to the main worktree first. The main worktree is neither renamed nor deleted, nor is one git has locked.
 * Right-click the worktree in the status bar for **New worktree…** and the same.
 * **Switch worktree** and **New worktree…** are in the command palette.


### Changes and History

Inside a repository, the two panes go where the window has room for them:

 * With room beside the list for both, they are side by side, Changes then History.
 * With room for one, they share it as tabs along its top. Click a tab to show its pane; the one showing, or the one used last, is kept for each repository.
 * With room for neither, a strip down the window's right edge has a tab for each, with its icon. Hover one and its pane slides out over the list, sliding back once the pointer leaves it and the focus isn't in it; click it to open it with the focus in it.

Right-click the strip to write the names down it (Vertical names), across under the icons (Horizontal names), or not at all (Icons only). Without the names down it, how many files have changed shows in a badge beside Changes' icon.

Ctrl+Shift+G (Changes) and Ctrl+Shift+H (History) put the focus in a pane, choosing its tab or sliding it out, and again give it back to the list.

Changes and History side by side, with room for both:

![Changes and History side by side](src/Lode.Tests/GitPanes/GitPanesCaptureTests.BothBeside.verified.png)

As tabs, with room for one, History chosen:

![Changes and History as tabs](src/Lode.Tests/GitPanes/GitPanesCaptureTests.HistoryTab.verified.png)

Changes slid out from the strip, with room for neither:

![Changes slid out](src/Lode.Tests/GitPanes/GitPanesCaptureTests.ChangesSlidOut.verified.png)


#### Changes

**Changes** lists what is uncommitted, each file on its own, ticked to go in the commit. The funnel beside how many have changed shows a filter, to list only the files whose names match; Escape, or the funnel again, puts it away.

Type a summary, and a description if you like, from the button beside the summary, which stays shown while it holds something. Co-authors, as GitHub Desktop has them, come from the button in the description's corner:

 * Each is `Name <email>`, apart by commas, typed, or picked from those who have committed to the repository lately, as its history names them, `.mailmap` and all.
 * It suggests them as you type, the arrows going through them and Enter taking one.
 * They go in the commit as `Co-authored-by:` trailers, after a blank line, as git and GitHub read them.
 * Commit waits while one typed isn't `Name <email>` yet.

Then **Commit to** the branch (Ctrl+Enter): only the ticked files go in, and what else is staged stays staged. Once it is in, the summary, description and co-authors are cleared, but for one typed over while it was under way, held by a slow hook say, the next message begun, which is kept. A commit under way holds back Commit in its own repository only.

Part way through a merge, or a revert, everything is committed. The summary starts as the first line of git's message for it and the description as the rest, a revert's `This reverts commit` or the commits merged in as `merge.log` lists them, less the lines git comments out, so the commit keeps the whole message.

Pick a file for its [diff](#diff); double-click it for its changes in the text editor, when it is VS Code or one made from it, or in git's diff tool when one is set. Right-click a file to:

 * Discard the changes, the files as they were going to the Recycle Bin first.
 * **Stash all changes**, new files included, with a message.
 * Open it, show it in its folder, or copy its path.
 * Have git ignore it, with a line for it at the end of the repository's `.gitignore`, or, as GitHub Desktop offers them, every file of its type, **Ignore all .log files** writing `*.log`, or a folder it is in, **Ignore folder** writing `/logs/`, from the top.

Right-click the row over the files, as in GitHub Desktop, to **Discard all changes** or **Stash all changes**, those the filter hides too.

A folder too long for its row is cut short at its start, as it is the end that tells apart files of one name. Hover a file's icon for what happened to it, or its row for its whole path.

With nothing uncommitted, it says so in place of the files, and suggests what to do next, the commits to pull or push, or, in a fork, to sync, each button asking first as the status bar does.

Where git can't read what is uncommitted, refusing a repository owned by another user say, as it does one on exFAT or a share until it is a `safe.directory`, what git said shows there instead, with nothing to commit. The files read last, and their ticks, are kept for when it can again.

Ticks and what is typed are kept for each repository while Lode runs.


#### Conflicts

Left part way by conflicts, as GitHub Desktop's, a bar over the files says what is merging into what and how many files are left, with **Abort merge**, which puts the branch and its files back as they were.

 * Each file in conflict says how many conflicts are marked in it, **No conflicts left** once its markers are gone, settled in the editor, or **Pick a side** for one a side deleted, or that isn't text.
 * Right-click one to **Use the file from** the branch checked out, or the branch merged in, whole, or the deletion where that side deleted it, or to **Mark as resolved** as it is, once no markers are left in it.
 * **Commit merge** waits till none are left.

A rebase stopped by conflicts, by `git pull --rebase` or `git rebase` in a terminal say, has the bar too, saying what is being rebased onto what, with **Continue rebase** and **Abort rebase**. Its sides are named as GitHub Desktop names them: **Use the file from** what it goes onto, or from the branch being rebased, whose commit is being replayed. **Continue rebase**, which Commit is then too, waits till none are left, puts the files git tracks in that commit, with its own message, and goes on with the rebase; files git doesn't track stay out of it.

A cherry-pick stopped by conflicts, History's or a terminal's, has the bar too, saying which commit is being cherry-picked onto which branch, with **Continue cherry-pick** and **Abort cherry-pick**. Its sides are the branch checked out and the commit. **Continue cherry-pick**, which Commit is then too, waits till none are left, and makes the commit with its own message and author, of what it changed and the files that were in conflict as settled; any other change stays uncommitted.

A merge left part way by conflicts:

![Conflicts in Changes](src/Lode.Tests/GitPanes/GitPanesCaptureTests.ChangesConflicted.verified.png)


#### <a id="stashes"></a>Stashed changes

**Stashed changes**, under the files, lists the repository's stashes, newest first, those left on a branch switched off and any made in a terminal, each with the branch it was made on and how long ago, or the date, the date and time when hovered either way; click it to show them. The stopwatch at its right, while they show, switches to the date, and the calendar it becomes switches back, as [History](#history)'s does, the one switch for both.

 * Right-click one to **Restore** it, its changes put back, new files too, and the stash dropped, or **Discard** it, having asked, as that can't be undone.
 * A stash that clashes with what is there now is kept, and its clashes are files in conflict, to settle as a merge's are, **Use the file from** the branch or the stash.
 * One git refuses to restore, over changes it would overwrite, changes nothing, and is kept too.
 * Neither stashing nor restoring is offered part way through a merge or rebase, or with conflicts left.


#### History

**History** lists the branch's commits, newest first: subject, author, when it was made, tags, and an arrow for those not pushed, each tag and arrow saying what it is when hovered. When is how long ago, as GitHub Desktop says it. The stopwatch at the top right of History switches to the date and time instead, as **Date modified** shows a file's, so the list can be scanned for a date, and the calendar it becomes switches back: in every window, for Stashed changes and the status bar's branches too, and kept. The commit picked gives its date either way. Pick one for the files it changed, a merge's against its first parent, and click it again to put them away. Pick a file for its [diff](#diff), or double-click it for its changes in the text editor.

Right-click a commit to:

 * Copy its SHA or message.
 * Make a branch at it and switch to it (**Create branch from commit**).
 * Check it out on no branch (**Checkout commit**).
 * Tag it, or delete one of its tags, from origin too.
 * View it on GitHub, Azure DevOps, GitLab or Bitbucket.

A commit whose subject names an issue or pull request, as a squash merge's `(#167)` does, also has **View #167 on** the site, a fork's on the repository it was made from, its upstream remote:

 * `#167` is an issue, GitHub's page taking a pull request's number too, or a work item on Azure DevOps.
 * Bitbucket's `pull request #167` is its pull request.
 * `!167` is GitLab's merge request or Azure DevOps' pull request, as is its `Merged PR 167`.

**Compare to branch…**, in the ⋯ menu and the command palette, or on a branch right-clicked in the status bar's branches, lists instead the commits another branch has that the one checked out hasn't, **Behind**, and those it has that the other hasn't, **Ahead**, with how many each way. From Behind it merges them in; × goes back to the branch's own. Comparing, a commit behind, which the branch checked out hasn't got, can be made again on it, with its message and author (**Cherry-pick onto** the branch); one that conflicts is left part way, for Changes to settle and continue, or abort.

History comparing the branch with develop:

![History comparing](src/Lode.Tests/GitPanes/GitPanesCaptureTests.HistoryComparing.verified.png)


### Diff

Pick a file in Changes or History for its changes, drawn as GitHub Desktop draws them, from git's own diff. As **Changes** on the **General** page of **Options** says, they show:

 * In a **Diff** tab beside the folders' tabs, the panes staying beside it. The tab, the address bar and the window's title name the repository with the file, so it reads which with the folders' tabs closed. It closes once what it shows is no longer uncommitted: discarded, committed or stashed.
 * Over the folder list, Esc or the × putting it away.
 * In a window of their own, with the files changed down its left.
 * In the text editor, as before.

Double-click a file, or press Enter, for the text editor, or for the window where changes show in one. Rows clicked copy with Ctrl+C.

The Diff tab, Changes beside it:

![The Diff tab](src/Lode.Tests/Diff/DiffPlacementCaptureTests.Tab.verified.png)


#### Layout

One above the other, the old and new line numbers side by side, or the old file beside the new, **Hide whitespace changes**, and **Wrap long lines**, from the button along its top, kept for every diff. Where a run of changes deletes as many lines as it adds, the part of each line that changed is darker, as on github.com.

Wrapped, a long line goes on down onto as many lines as it takes, broken after a space where there is one, rather than scrolling sideways, its numbers beside its first. Side by side, a row is as tall as the longer of its sides.

The arrows in a hunk's heading show 20 more lines of the file above or below it, or all of a short gap at once. Right-click for **Expand whole file** or **Collapse expanded lines**.

A picture shows as it was beside as it is. Right-click either for **Copy image**, which pastes as a picture, or, into a folder, as the file. A binary file, an empty one, one only renamed, and a diff too big to show straight away say so, the last with **Show diff**.

The old file beside the new:

![Split](src/Lode.Tests/Diff/DiffViewCaptureTests.Split.verified.png)

Long lines wrapped:

![Wrapped](src/Lode.Tests/Diff/DiffViewCaptureTests.Wrapped.verified.png)


#### Colours

Code is coloured as github.com colours it, keywords, strings, comments, numbers, and in markup tags and attributes, in its light or dark colours as Lode's theme is. By the file's extension, for C#, JavaScript and TypeScript, JSON, XML, HTML, XAML and the project files, CSS, SCSS and Less, Python, PowerShell and YAML.

What goes on over lines, a block comment, a verbatim or raw string, a tag's attributes, is followed through the file, given its lines, and through each hunk. For a file too big to expand, where a hunk starts is a guess, in a comment where its lines close one before opening one.

Code in github.com's colours:

![Coloured](src/Lode.Tests/Diff/DiffViewCaptureTests.Coloured.verified.png)


#### <a id="pick-lines"></a>Pick lines to commit

In an uncommitted change, click a line's numbers, or drag down them, to leave it out of the commit or put it back; the strip beside the numbers does a run of changes at once. The file's tick shows a dash while only some of its lines go in, and Commit takes only those: the rest stay changed, and whatever else was staged stays staged.

Lines aren't picked with whitespace hidden, part way through a merge, or in a renamed file, which goes in whole. Should the file change after its lines were picked, nothing is committed, and it is ticked whole again.


#### Discard lines

In an uncommitted change, as GitHub Desktop has them, right-click:

 * A line added or deleted for **Discard line**, or one of the lines selected to discard them all.
 * Anywhere in a hunk for **Discard hunk**.

A line added goes, and a line deleted comes back, in the file on disk alone, whatever is staged staying staged. It asks first, and the file as it is goes to the Recycle Bin before, so it can be got back. Lines left out of the commit stay left out.

Not offered with whitespace hidden, part way through a merge, or in a file new, deleted, renamed or in conflict, which **Discard changes** in Changes puts back whole. Should the file have changed since its diff showed, nothing is discarded.


#### <a id="find-in-diff"></a>Find

Ctrl+F with the focus in the diff opens a find bar under its header, rather than going to the folder's search box. What is typed is marked wherever it is in the lines shown, as they are expanded, though not in the lines of the file between hunks until they are shown, and the first match from where it was is gone to.

 * Enter or F3 goes to the next, Shift+Enter or Shift+F3 to the one before, round from the last to the first, each scrolled into view, sideways too along a long line.
 * **Aa**, or Alt+C, matches case.
 * Escape closes it, the focus back on the lines.
 * With a part of a line selected, Ctrl+F finds that.

A commit's changes in a window of their own:

![The diff window](src/Lode.Tests/Diff/DiffPlacementCaptureTests.Window.verified.png)


### Clone

Ctrl+Shift+O, or **Clone a repository…** in the ⋯ menu, as GitHub Desktop's:

 * **GitHub** and **Azure DevOps** list the repositories you can clone, those already in the code folder left out, and a filter narrows them.
 * **URL** takes any url, or a GitHub repository's `owner/name`. A page of a repository on GitHub, Bitbucket or Azure DevOps, pasted from the browser, a branch's files or a pull request say, clones the repository.

![Clone](src/Lode.Tests/Clone/CloneDialogTests.GitHub.verified.png)


#### Signing in

It signs in with the credential git uses for the site, from Git Credential Manager or `gh auth login`, so Lode keeps no token; Git Credential Manager may ask you to sign in the first time. As git does, it tells git how the credential went: one the site took is kept, so the clone, and Lode next time, sign in with it rather than asking again, and one the site refused, a token since revoked say, is dropped, so the next asks you to sign in again.

 * **GitHub** lists each GitHub Enterprise server added on the **Code** page of Options, by host, after github.com, under headings of its own, signed in with the credential git uses for that server, and told back to git as github.com's is.
 * **Azure DevOps** lists the organizations the code folder has clones from, any you add, and the others your account belongs to.


#### The clone

It goes in a folder named for the repository in the code folder, which you can change, runs in the Actions panel, and opens in a tab.

Its submodules come too, and theirs in turn, checked out as `git submodule update --init --recursive` does, so it builds, as GitHub Desktop's clone does. Git takes their urls as it would in a terminal, refusing a `file://` one unless your config allows it, as `protocol.file.allow` does. One that can't be fetched fails the clone in the Actions panel, saying why, but the clone stays, and opens. So does one cancelled once it is cloned, as its upstream is set up or its submodules come: the Actions panel says Cancelled, and what was left undone.

A fork on GitHub gets the repository it was made from as its `upstream` remote, with its default branch recorded, as GitHub Desktop sets one up, ready for [Sync fork](#sync-fork). GitHub is asked with the credential git keeps, never showing a window to sign in, and without one where there is none.


## Packages


### Preview NuGet updates

**Preview NuGet updates…** finds every update **Update NuGets** would make, making none, then lists them, each under the file it is in, with the version it is at, the version it would move to, how long ago that was published, and the [minimum publish age](https://learn.microsoft.com/nuget/consume-packages/minimum-package-publish-age) it is held to. **Update** makes those ticked, at the versions listed, even where a newer one has come out since, and with **Build afterwards** ticked, builds each solution whose packages changed. It all runs in one entry of the [Actions panel](#actions-panel).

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
 * As Update NuGets takes only solutions using central package management, it takes only packages with a lockfile, their own or their workspace's, so a test's fixture is left alone.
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
 * **Advanced**: **Open settings folder** closes Options and opens the folder Lode keeps its settings in, `%APPDATA%\Lode`, in a tab.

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
 * A Debug build keeps its own, and runs beside the installed Lode.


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

On a Mac Lode is a first version, with a small part of what the rest of this page describes: a tabbed file manager that says where each repository stands. It installs as it does on Windows, with `dotnet tool install -g Lode`, and needs the .NET Runtime 11 or later and macOS 12 or later, on Apple silicon or Intel.

```
lode
lode ~/Code
lode ~/Code/readme.md
```

A folder opens in a tab; a file opens its folder with it selected; nothing reopens the tabs from last time. A `lode` started while one is running hands it what it was given. [`lode --mcp`](#mcp-server) is the server it is on Windows.

![Lode's window on a Mac](src/Lode.Mac.Tests/ScreenshotTests.Folder.verified.png)

And a repository, in dark:

![A repository in Lode's window on a Mac, in dark](src/Lode.Mac.Tests/ScreenshotTests.RepositoryInDark.verified.png)

What it has:

 * Tabs, each with its own folder, history and selection, reopened at the next start.
 * A sidebar of the folders Finder starts with, and the volumes mounted.
 * The path as a row of folders to click, with back, forward and the enclosing folder beside it.
 * The list, sorted by a click on a column's header: name, date modified, size, and a Git column. In a folder of repositories it says where each stands, and in a repository what has changed in each file and folder, as the [Git column](#git-state) on Windows does. The list follows the folder as files in it change.
 * Fetch, pull and push for the repository the folder is in, from the toolbar and the Git menu.
 * A right-click menu: open, open in a new tab, reveal in Finder, open in Terminal, copy the path, rename, move to the Trash, and a new folder.
 * Light and dark, as macOS has it.

What it doesn't have yet: Changes, History and the diff, the folder tree, the search box and Find in Files, copying and moving, drag and drop, undo, clone, branches and worktrees, the package updates, the actions panel, Options, and updating itself, which `dotnet tool update -g Lode` does.

| Keys                              | Action                        |
|-----------------------------------|-------------------------------|
| ⌘T, ⌘W                            | New tab, close tab            |
| ⇧⌘], ⇧⌘[                          | Next tab, previous tab        |
| ⌘[, ⌘], ⌘↑                        | Back, forward, enclosing folder |
| ⌘↓, Return                        | Open                          |
| ⇧⌘H, ⇧⌘G                          | Home, go to a folder          |
| ⇧⌘N                               | New folder                    |
| ⌘⌫                                | Move to the Trash             |
| ⌥⌘R, ⌥⌘C                          | Reveal in Finder, copy the path |
| ⌘R                                | Refresh                       |
| ⇧⌘.                               | Show or hide hidden files     |
| ⇧⌘F, ⇧⌘P, ⇧⌘U                     | Fetch, pull, push             |
| ↑, ↓, Shift with either, typing   | Move, extend, pick by name    |


### How it is made

Lode is a head for each system over one core, as [BuildMonitor](https://github.com/SimonCropp/BuildMonitor) is, held together by [PlatformHeads](https://github.com/SimonCropp/PlatformHeads):

 * [src/Lode.Core](src/Lode.Core) is everything that draws nothing: git, the files git keeps, the package updates, the settings, the MCP server.
 * [src/Lode](src/Lode) is the `lode` command, a launcher. It runs the MCP server itself, hands folders to a Lode already running, and otherwise starts the head for the system it is on, one of which is in the package for each.
 * [src/Lode.Windows](src/Lode.Windows) is the Windows head, in WinForms.
 * [src/Lode.Mac](src/Lode.Mac) is the macOS head. It lays the window out, and answers the mouse and the keys, in C#, and hands what to draw to [native/swift](native/swift), a small AppKit renderer, through the C functions of [native/include/lode.h](native/include/lode.h).

Since the Mac window is laid out in C#, [src/Lode.Mac.Tests](src/Lode.Mac.Tests) runs on Windows and Linux as it does on a Mac, drawing the window to an SVG in place of AppKit. The two pictures above are the exception: they are drawn by the renderer, in tests that run only where `LODE_SCREENSHOTS` is `true`, which is the `mac` job of the [Build](.github/workflows/build.yml) workflow, on the macOS they were made on. What the renderer decides by itself, how a screen is read out of the structs, what a menu's items do, what a press, a key and the wheel are reported as, has tests of its own in [native/swift/Tests](native/swift/Tests), run there and by Build native:

```
swift test --package-path native/swift
```

The renderer, `liblode_ui.dylib`, is built by the [Build native](.github/workflows/build-native.yml) workflow whenever `native/` changes, and proposed in a pull request to `src/Lode.Mac/runtimes`, so that a build on Windows makes a package that runs on a Mac and nobody needs Xcode to work on Lode. The macOS heads are in the package once it is there. To build it by hand, on a Mac:

```
swift build -c release --package-path native/swift
```

and copy `liblode_ui.dylib` from the folder `--show-bin-path` names to `src/Lode.Mac/runtimes/osx-arm64/native` (`osx-x64` on an Intel Mac). Then `dotnet run --project src/Lode.Mac` runs it.


## Icon

https://thenounproject.com/icon/navigation-4075063/
