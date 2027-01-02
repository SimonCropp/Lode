# Git

What Lode does with git, from the right-click menus, the actions bar, the status bar and the command palette. Committing, conflicts, stashes, history and diffs are in [Changes and History](changes-and-history.md), and the server for AI assistants is in [MCP server](mcp-server.md).


## Code folder

Choose the folder your git repositories are in, on the **Code** page of Options. Lode watches it while it runs, so Windows won't let a folder it is in be renamed or moved: **Clear** it first, or exit Lode.

 * **Exclude from Defender…** stops Defender scanning it, which speeds up builds and git. Rider keeps asking to exclude each project from Defender, as it can't see the code folder is excluded: turn its notification off for all projects, from **More** on it.
 * **GitHub Enterprise** takes the hosts of the GitHub Enterprise servers you use, a space between them. Each is then GitHub to Lode: its repositories listed in [Clone](#clone), its **Open with GitHub Desktop** links found or cloned in the code folder, and **View on** and [Create pull request](#create-pull-request) going to its pages, as for github.com.

Folders in it get a **Git** submenu, **Update NuGets** and **Update npm packages** (each also with a build), and [Preview NuGet updates…](../readme.md#preview-nuget-updates). Each acts on the repository the folder is in, or every repository up to two levels down, six at a time, a repository and its worktrees one after another, as they share one set of branches. Each runs in the [Actions panel](#actions-panel).

The **Code** page of **Options**:

![The Code page of Options](../src/Lode.Tests/Options/OptionsFormTests.CodePage.verified.png)


## Fetch, pull, push and discard

**Fetch**, **Pull**, **Push** and **Discard** do as git does them.

 * Push, Discard and Purge ask first, but for Push with nothing to commit once [Push without asking](#git-state) is on.
 * Push isn't offered with nothing to push, nor Discard with nothing uncommitted.


### Push

Push commits every change first, asking for the message, and saying how many new files go in and which repositories inside it leaves out. New files go in, but not what git ignores, nor a repository of its own inside that git doesn't track, a clone or a worktree say, which git would commit only as a link to its commit.

Where files are still in conflict, or no branch is checked out, that repository is left, and says why, and what to do: settle the conflicts in [Changes](changes-and-history.md#conflicts), or abort the merge there.

A branch tracking none, as one made here, Push publishes, as GitHub Desktop does: to a branch of its name on origin, which it tracks from then on.

On a folder holding repositories, Push looks in them all at once before it asks, and leaves those already known to have nothing to push, rather than going to origin for nothing.

A push refused as origin has commits the branch hasn't is not pulled unasked. Origin is fetched, so how far behind the branch is shows, and the **Actions** panel says to pull first, and offers **Pull, then push**. Should that pull conflict, nothing is pulled or pushed. For one repository already known to have diverged, Push asks about pulling first instead.


### Discard

Discard puts back every uncommitted change, staged ones too, and deletes new files, though not what git ignores, nor a repository of its own inside. The files as they were go to the Recycle Bin first, as Changes' discard sends them. On a folder inside a repository, it discards only what is in that folder, as Purge purges only it.


### Pull

A pull that would conflict, merging or rebasing as your git config says, is undone, saying which files would, so no repository is left part way through one. Its details offer **Resolve with** the AI app picked on the Code page of Options (the first found of the Claude app, Claude Code in a terminal and Cursor, by default): it opens in the repository with a prompt typed, for you to read and send, to pull again, settle the conflicts and finish the merge or rebase, pushing nothing. Of several that would conflict, the summary says how many, and the button too, **Resolve 3 with Claude**: one session opens, in the folder holding them all, with one prompt naming each, to work through in turn. With no app, Clipboard only picked, or a prompt too long for the app's link, the prompt is copied instead. Sync fork's merges that would conflict offer the same. Nor does Pull go into one part way through a merge or rebase already. To settle the conflicts yourself, **Pull and settle** in [Changes](changes-and-history.md#changes), on Windows, pulls again and leaves them there.

Cancelling a pull stops its fetch, but a merge or rebase it has begun is left to finish, so none is left part way, the repository locked.


### Fetch

In a fork, Fetch learns what upstream has too. Fetch prunes, as `git fetch --prune` does: a branch deleted on origin, merged and deleted on its site say, goes from the branches here, rather than staying as `origin/x`.


### No prompts nobody would see

 * Git is never left waiting on an editor: an interactive rebase, as `pull.rebase=interactive` asks for, fails at once, changing nothing.
 * Nor on ssh asking for a key's passphrase, from any git, the ssh an LFS filter runs for a switch or a merge among them: it fails instead, unless your git config has an ssh command of its own, `core.sshCommand`, which is left to ask as it does.


## Sync fork

In a fork: a repository with an `upstream` remote, the repository it was made from, as GitHub Desktop sets one up. It does what GitHub Desktop's **Fetch origin**, **Update from upstream** and **Push origin** do, one after another:

 1. Fetches origin and upstream.
 2. Brings in what origin has that the branch hasn't.
 3. Merges upstream's default branch into the branch checked out. A branch with commits of its own gets a merge commit.
 4. Pushes the branch to origin, publishing one tracking none as Push does.

A merge that would conflict is undone, and nothing is pushed, as is a branch that has diverged from origin, or one part way through a merge or rebase already. On a folder holding repositories, it syncs only the forks.


## Default branch

 * **Switch to default branch**, origin's, unless anything is uncommitted: the local branch of its name, or one of a long-lived name still tracking it, `master` where origin has renamed its own `main` say. Not offered when already on it.
 * **Update from default branch**, as GitHub Desktop's: fetches, and merges origin's default branch into the branch checked out, or in a fork, upstream's. Nothing is pushed. Not offered when already on the default branch, which Pull brings up to date.


## <a id="merge"></a>Merge, squash and rebase

**Merge into current branch**, **Squash and merge into current branch** and **Rebase current branch**, as GitHub Desktop's: pick a branch, filtering them by name, and it says what it would do, as GitHub Desktop says it (`This will merge 3 commits from feature into main`), or that there is nothing to. Each needs nothing uncommitted but new files, and is for one repository at a time.

 * **Merge**: a merge that would conflict is found before it begins, as git would merge it, without touching the folder, and the files that would conflict listed. Merged, it is left part way, and [Changes](changes-and-history.md#conflicts) slides out to settle them.
 * **Squash** commits the branch's commits as one, with git's message listing them. One that would conflict can't be squashed here; one that conflicts after all is undone, saying which files.
 * **Rebase**: one that conflicts is undone, saying which files. One that rewrites commits origin has says so, and offers to force push afterwards, overwriting origin's branch only where the branch has every commit on it, so nothing anyone else pushed is lost. With commits fetched but not pulled, force push isn't offered, and pull first is.

Right-click a branch in the status bar's branches to merge it, squash and merge it, rebase onto it, or compare with it.

Merge into current branch, a branch picked:

![Merge into main](../src/Lode.Tests/Code/CodeMenuTests.MergeDialog.verified.png)

Rebase current branch, rewriting commits origin has, so offering to force push:

![Rebase main](../src/Lode.Tests/Code/CodeMenuTests.RebaseDialog.verified.png)

A branch right-clicked in the status bar's branches:

![A branch's right-click menu](../src/Lode.Tests/Menus/MenuTests.BranchMenu.verified.png)


## Clean up branches

**Clean up branches…**, in the Git menu, lists the local branches of every repository the folder is or holds, and **Clean up**, in the status bar's [branches](#switch-branch), those of the repository the status bar shows, each under its repository where there are several, with how long ago it was last committed to, how it stands with its remote, how far it is from the default branch, and why it looks done with or not. None starts ticked. **Tick suggested** ticks those that look done with, leaving the rest as they are. **Delete** deletes those ticked, here only: what they track on the remote is left there. It all runs in one entry of the [Actions panel](#actions-panel), which stays, with the commit each branch was at, to get it back.

 * Done with, whatever their age, as nothing would be lost, or the remote let them go: those merged into the default branch, origin's or the local one; those whose changes are in it, though not their commits, squashed or rebased in, found as git would merge them, without touching the folder; and those deleted from their remote, as a pull request's branch is once merged.
 * Stale ones, with no commit for as long as **Stale after** says, are done with where their remote has every commit, so they can be checked out again from there. Those never published, or with commits not pushed, aren't. 3 months at first, as GitHub's branches page has it. Pick another, from 2 weeks to a year, and why each looks done with or not is said again by it. The one picked is kept for next time.
 * A branch with changes left on it, stashed by [Switch branch](#switch-branch), isn't done with, as they wait for it.
 * One ticked with commits neither its default branch nor its remote has is warned of under the list, by name.
 * The box beside how many are ticked ticks every one, or unticks them all where every one is ticked.
 * The default branch, the branch checked out, and one another [worktree](#worktrees) has checked out, which git won't delete, aren't listed. A repository and its worktrees share their branches, so they are listed once.
 * Nor are those kept for good: the default branch of any remote, upstream's of a fork say, beside origin's, and those [git flow](https://github.com/gittower/git-flow-next) keeps, its master and develop, as git flow AVH or git-flow-next record them. Where git flow isn't set up, those named main, master, develop, development, dev or trunk are kept, master in a repository whose default is develop say. Not one its remote has deleted, as master is once renamed main.
 * Nothing to clean up, nothing is asked.

![Clean up branches](../src/Lode.Tests/Git/CleanUpBranchesFormTests.Dialog.verified.png)


## Tag

**Tag** tags the commit checked out and pushes the tag to origin, offering the one after the latest, 2.0.1 after 2.0.0, or 2024.01.06 after 2024.01.05. The tag is annotated, its name its message, and signed where your git config says, `tag.gpgSign`.

 * Commits not yet pushed go with it, in the one push, so origin's branch has the commit tagged, and a branch origin hasn't got goes too; both go or neither does.
 * Uncommitted changes aren't in the tag unless **Commit the changes first** is ticked, with a message, as Push commits them. On a branch behind origin's they can't be committed first, as the commit would leave it diverged from origin's: it says so, to pull first, and where another repository's are committed, that one is left as it is, nothing committed or tagged.
 * A branch diverged from origin's is left, to be pulled first. Detached, or on a branch tracking another remote's, a fork's upstream say, the tag goes alone.
 * A push origin refuses, or that doesn't reach it, takes the tag off again, to tag once that is put right. One cancelled part way may have reached origin all the same, so its tag is kept, and it says so.
 * Offered only for repositories, not a folder holding them. Deleting a tag is History's.


## Purge

**Purge** deletes everything git doesn't track, ignored files included (`git clean -xdf`), but for what Options keeps: patterns as in `.gitignore`, passed to `git clean` as `-e`. At first those are `.env`, `.env.*`, `.vs/`, `.idea/` and `*.user`, secrets and what IDEs keep for you, which no build makes again.

It asks once it knows how many items, and how big, naming the first of them, what isn't build output (`bin`, `obj`, `node_modules` and the like) before what is, and what it keeps. It has a button for the Recycle Bin and one for deleting permanently, which is faster; Options says which is the default.

Each worktree is purged as a repository of its own, its build output being its own. The question names it under its repository, and by its branch where its folder is named as Lode names one: `in 6 worktrees of OfficeIMO (excel-read, svg-fonts, …)`, not `OfficeIMO-excel-read` and the rest.


## Actions panel

Each runs in the **Actions** panel under the tree, with progress.

 * The newest is at the top, which the panel scrolls back to as an action starts.
 * Click a line for what it reported, and what can be done about it, **Pull, then push** where a push was refused say, which its right-click menu has too. Where more than one thing can be done, as with a push refused in one repository and a pull that would conflict in another, each has its button, and the line stays till the last is started.
 * Right-click to cancel or remove it. Cancelled, it says what it did till then; a Cancel that comes as it finishes, too late to stop anything, leaves it as it went.
 * A line that went well leaves after a minute. One that failed stays, as does a deleted branch's, which says the commit the branch was at. A pull that would conflict, tried again with nothing here changed, takes the place of its last line.

The **Actions** panel, with one action running, one that failed and one done:

![Actions panel](../src/Lode.Tests/Window/MainFormTests.Actions.verified.png)


## Git state

A **Git** column says of each repository its branch, changes, and commits ahead and behind (`main · 3 changes · 2 ahead`), in a fork how far behind upstream it is (`main · 12 behind upstream`). Beside it, a **Tag** column says of each repository its most recent tag, the nearest back from the commit checked out, as `git describe --tags` finds it. Then a **Version** column says its version: the nearest tag back that names one, `1.2.3` or `v1.2.3`, passing over others such as a release name, shown without its `v`.

In a repository, each changed file's name is in the colour for what has become of it, with its letter after it, M for Modified say, and each folder holding changes has how many after its name, as an editor marks them. The Git column, which would say it again, shows there only once shown from the column headers' right-click menu.

The status bar says it of the repository, links to its page on GitHub, Azure DevOps, GitLab or Bitbucket, and acts on it when clicked:

 * Behind offers Pull, and behind upstream Sync fork.
 * Ahead offers Push.
 * Changes offer Commit and push or Discard.
 * Part way through a merge, it offers Abort merge.

Each asks first, but **Push without asking from now on**, ticked under Push, or on the **Code** page of Options, has ahead push straight away. So do History's push arrow and its commits' Push…, Push… in Changes, and the Git menu's Push with nothing to commit. A branch that has diverged still asks, as it has to pull first.

In dark, a repository on Azure DevOps, with a newer Lode out:

![The status bar in dark](../src/Lode.Tests/Window/StatusBarLinkTests.Dark.verified.png)

Tick **Show the most recent tag in the status bar** on the **View** page of Options for the repository's most recent tag after the branch; it is off by default. Right-click the tag to copy it, view it on the site, or **Hide tag**, which unticks it again. **Show the version in the status bar**, also off by default, puts the version after it, `v1.2.3`; right-click it to copy it or **Hide version**.

Each repository is read once and again only when something in it changes, so going back to a folder reads nothing. F5 reads them all again. How it works: [docs/git-status.md](git-status.md).


## <a id="background-fetch"></a>Fetching in the background

Ahead and behind are as of the last fetch, so the repositories open in tabs are fetched as GitHub Desktop fetches them, and the status bar and the Git column follow.

 * Each is fetched an hour after it was last fetched, by Lode or by git anywhere else, as git's `FETCH_HEAD` says.
 * Quietly: nothing in the Actions panel, and no dialog when one fails, offline say, which is tried again an hour later.
 * It never asks for a password, nor lets Git Credential Manager show its window to sign in. Where git would have to ask, it fails, and Fetch, from the Git menu, asks as git does.
 * Never two at once for one repository, a repository and its worktrees being one, nor while anything in the Actions panel, a pull say, runs on it.
 * One still going after ten minutes, waiting for another to end included, is stopped, as git can wait for ever on a connection that stalled, and tried again an hour later.
 * Only those of windows showing, not those gone to the tray.

On the **Code** page of Options: on or off, and how many minutes apart.


## Create pull request

Ctrl+R, as GitHub Desktop's. Right-click the branch in the status bar, where it also copies its name and views it on GitHub, a GitHub Enterprise server added on the **Code** page of Options, Azure DevOps, GitLab or Bitbucket, or find it in the ⋯ menu and the command palette.

It opens the site's page that creates one from the branch, GitLab's a merge request. It is offered where the branch tracks one of origin's that is there still, as View on is, by its name there.

 * A branch tracking none isn't on origin yet, so it asks to push it first, publishing it as Push does, and opens the page once it is there.
 * A branch tracking one gone from origin, one of the repository's own, or another remote's, has none on origin to make one from, which Ctrl+R says.


## Switch branch

Click the branch in the status bar, or press Ctrl+B, for the repository's branches, as GitHub Desktop lists them, each with how long ago it was last committed to, or the date and time, as [History](changes-and-history.md#history) is switched to. Type to filter; Enter switches.

The default branch is origin's: the local branch of its name, or one of a long-lived name still tracking it, `master` where origin has renamed its own `main` say, or, with neither, origin's own. After it come those long-lived by name, `main`, `master`, `develop`, `development`, `dev` and `trunk` in that order, each local before origin's, then those switched to recently: in a git-flow repository whose default is `develop`, `master` is next. Merge, squash, rebase and compare list the branches to pick from in the same order, and so do **Git switch branch…** and **Git merge current branch into…** across several repositories, with a default branch first only where it is the default of every one.

As they open, the remote the branch checked out tracks, origin otherwise, is fetched, and the branches are shown again once it has brought anything, the one highlighted staying highlighted. Switching waits for that fetch, then fetches the remote the branch picked is on, where that is another, so a branch only on the remote gets its local branch at the commit the remote has now, and the status bar says how far behind its remote a branch is. Nothing is pulled. Like [fetching in the background](#background-fetch), it never asks for a password or a sign-in: a fetch that fails, offline say, doesn't stop the switch, nor does one still going after half a minute, on a connection that stalled say, and the switch's details in the **Actions** panel say why. A fetch still going after ten minutes is stopped. **Git switch branch…**, on the right-click menu, fetches each repository's remote before switching too.

Uncommitted changes can be left on the branch, stashed, or brought along; those left wait in [Stashed changes](changes-and-history.md#stashes). Should git stash them but not clear them from the folder, over a file another program has open, nothing is switched, and the changes are as they were, with no stash left over.

**Clean up**, beside **New branch**, [cleans up the repository's branches](#clean-up-branches). It also makes, renames and deletes branches, copies a branch's name, and checks one out in a new worktree. Right-click the branch checked out for what the Git menu does with it: switch to or update from the default branch, merge, squash and merge, rebase, and tag.

A branch another [worktree](#worktrees) has checked out, which git won't check out twice, says which after its name, and picking it goes to that worktree instead, as GitHub Desktop does. Where that worktree's folder has gone, it asks to remove the worktree, then switches. **Git switch branch…** leaves a repository with the branch in another worktree as it is, saying so, and doesn't offer a branch none could switch to.


## Worktrees

A repository with worktrees added to it, by **Checkout in new worktree…**, a coding agent, or `git worktree add`, has the worktree the folder is in before the branch in the status bar, by its folder's name, as GitHub Desktop's Current worktree. A worktree added inside the repository, as Claude's in `.claude\worktrees`, is easy to forget is there: this says so from the repository's own folder.

![The worktree in the status bar](../src/Lode.Tests/Window/StatusBarWorktreeTests.Capture.verified.png)

Click it for the repository's worktrees: the main one, then those added, each with the branch it has checked out and, once read, what it has to commit, publish, push and pull. Type to filter, by name or branch; Enter, or a click, goes to one's folder in the tab showing. One whose folder has gone is marked missing, and picking it asks to remove it, which frees its branch.

![The worktrees](../src/Lode.Tests/Menus/MenuTests.WorktreePickerTest.verified.png)

 * **New worktree** asks for the branch, one there is or a new one made at the commit checked out, and the folder, beside the main worktree unless changed, then makes it and goes there.
 * Right-click one to open it in a new tab, copy its name or folder, **Rename…** its folder, or **Delete…** it, its folder with it. Its branch stays. Delete says how many changes it has not committed, which are lost with it. One with a submodule that has commits, or a stash, none of its remotes has isn't deleted, and says which: git keeps them in the worktree, so they would go with it. Nor is one whose folder has gone removed, while git still keeps such a submodule for it, and it says where. Going from the worktree shown, the tab goes to the main worktree first. The main worktree is neither renamed nor deleted, nor is one git has locked.
 * Right-click the worktree in the status bar for **New worktree…** and the same.
 * **Switch worktree** and **New worktree…** are in the command palette.


## Clone

Ctrl+Shift+O, or **Clone a repository…** in the ⋯ menu, as GitHub Desktop's:

 * **GitHub** and **Azure DevOps** list the repositories you can clone, those already in the code folder left out, and a filter narrows them.
 * **URL** takes any url, or a GitHub repository's `owner/name`. A page of a repository on GitHub, Bitbucket or Azure DevOps, pasted from the browser, a branch's files or a pull request say, clones the repository.

![Clone](../src/Lode.Tests/Clone/CloneDialogTests.GitHub.verified.png)


### Signing in

It signs in with the credential git uses for the site, from Git Credential Manager or `gh auth login`, so Lode keeps no token; Git Credential Manager may ask you to sign in the first time. As git does, it tells git how the credential went: one the site took is kept, so the clone, and Lode next time, sign in with it rather than asking again, and one the site refused, a token since revoked say, is dropped, so the next asks you to sign in again.

 * **GitHub** lists each GitHub Enterprise server added on the **Code** page of Options, by host, after github.com, under headings of its own, signed in with the credential git uses for that server, and told back to git as github.com's is.
 * **Azure DevOps** lists the organizations the code folder has clones from, any you add, and the others your account belongs to.


### The clone

It goes in a folder named for the repository in the code folder, which you can change, runs in the Actions panel, and opens in a tab.

Its submodules come too, and theirs in turn, checked out as `git submodule update --init --recursive` does, so it builds, as GitHub Desktop's clone does. Git takes their urls as it would in a terminal, refusing a `file://` one unless your config allows it, as `protocol.file.allow` does. One that can't be fetched fails the clone in the Actions panel, saying why, but the clone stays, and opens. So does one cancelled once it is cloned, as its upstream is set up or its submodules come: the Actions panel says Cancelled, and what was left undone.

A fork on GitHub gets the repository it was made from as its `upstream` remote, with its default branch recorded, as GitHub Desktop sets one up, ready for [Sync fork](#sync-fork). GitHub is asked with the credential git keeps, never showing a window to sign in, and without one where there is none.
