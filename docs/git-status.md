# How Git state is detected

Lode shows the git state of repositories in the code folder: in the **Git** column of a folder listing them, in the colours of changed files' names and the marks after them inside one, and in the status bar of a folder inside a repository. This page explains how that state is read, kept, and brought up to date.

The short version: each repository is read once and cached. One watch on the code folder reports every change in it, and a change in a repository marks it stale. Once its changes have stopped for a moment, the views showing it read it again. Most of the code is about not reading when there is no need to.

| Part | File | What it does |
| --- | --- | --- |
| `GitState` | [src/Lode.Core/Git/GitState.cs](../src/Lode.Core/Git/GitState.cs) | What is known of a repository, and the reader that runs `git status` |
| `InProcessState` | [src/Lode.Core/Git/InProcessState.cs](../src/Lode.Core/Git/InProcessState.cs) | The in-process reader, and which folders git ignores |
| `GitFiles` | [src/Lode.Core/GitFiles](../src/Lode.Core/GitFiles) | Reading the files git keeps: config, refs, objects, the commit graph, the index, ignore and attribute rules |
| `GitCache` | [src/Lode.Core/Git/GitCache.cs](../src/Lode.Core/Git/GitCache.cs) | The cache, the watch on the code folder, and when a repository is read again |
| `FolderView` | [src/Lode.Windows/FolderList/FolderView.cs](../src/Lode.Windows/FolderList/FolderView.cs) | Decides which repositories it shows, reads them, and draws the result |


## Overview

```mermaid
flowchart TD
    Code[("Code folder")] -->|every change| Watch["FolderWatcher<br/>on the code folder"]
    Watch -->|path| Filter["GitCache.ChangedAt<br/>drops what doesn't matter"]
    Filter -->|repository is stale| Timer["Settle timer"]
    Timer -->|Stale event| Views["FolderViews that show<br/>one of the repositories"]
    Views -->|"GitCache.Read"| Reader["In process, or git status"]
    Reader -->|"GitCache.Store"| Cache[("Cached GitState<br/>per repository")]
    Cache -->|"GitCache.TryGet"| Views
```


## What a state is

`GitState` is a record of:

- the branch, or null when HEAD is detached
- the commit, or null before the first commit
- how many commits it is ahead of and behind the branch it tracks, as of the last fetch
- the branch it tracks, if any, as `git status` names it, `origin/main` say (`UpstreamName`), and whether that branch is gone, deleted on origin and pruned since say, as `git status -sb` says `[gone]` (`UpstreamGone`). The status bar views a branch on origin's site only where it tracks one of origin's that is there still, by its name on origin (`OriginBranch`)
- in a fork, how many commits upstream's default branch has that the commit checked out hasn't, as of the last fetch (`ForkBehind`)
- the most recent tag the commit checked out has in its history, as `git describe --tags --abbrev=0` finds it (`Tag`), shown in the **Tag** column of a folder listing repositories
- the files with changes not yet committed, each with a `GitChange`: Modified, Staged, Added, Renamed, Deleted, Untracked or Conflicted

A folder git doesn't track counts as one file, as `git status` lists it. Ignored files don't count. Two states are equal only when all of this is equal, files included, which the backoff described below relies on.

## Which repositories a view shows

When a `FolderView` loads a folder in the code folder, `FindRepos` works out, on a background thread:

- the repository the folder is in (`containingRepo`), looking up as far as the code folder, or
- when it is in none, which of the folders it lists are repositories (`repos`).

`ReadGitState` then wants the containing repository, plus the listed ones when the Git or Tag column is showing. It runs when:

- the folder has been read
- the view becomes visible, or the window comes back to the front
- a git action in the Actions panel finishes
- Refresh (F5) is pressed, which first marks the view's repositories stale
- `GitCache` says one of its repositories has gone stale

For each repository wanted, `ShowCached` asks `GitCache.TryGet`. Whatever is cached is shown at once. Only repositories never read, or not fresh, go on to be read.


## Reading a repository

`InProcessState.FromFaster` reads a repository in Lode's own process, from the files git keeps, with the code in [src/Lode.Core/GitFiles](../src/Lode.Core/GitFiles). Where the repository has what isn't read there as git would read it, it runs `git status` instead.

```mermaid
flowchart TD
    Start(["FromFaster(repo)"]) --> Read["Read in process,<br/>from the files git keeps"]
    Read --> Ok{"Read?"}
    Ok -->|yes| Done(["GitState"])
    Ok -->|"no: a filter only git<br/>can run, say"| Git["git status --porcelain=v2<br/>--branch -z"]
    Git --> Done
```

In process, the reader:

- reads the config as git does: the system's, the user's, in their home as Git for Windows finds it (`HOME`, else `HOMEDRIVE` and `HOMEPATH` where that folder is there, a home share connected say, else the profile), the repository's, and what each includes, an `includeIf "hasconfig:remote.*.url:..."`, as companies have to pick a work email, by the urls of all the config's remotes
- compares HEAD's tree with the index a folder at a time, passing over each folder whose tree the index's cache tree says is HEAD's, which is usually all of them
- lists each folder the index has files in, once. The listing gives each file's size and times without opening it, as git for Windows' fscache does. A repository of 500 folders or more has them listed on four threads. One that can't be listed ahead, a file now where it was say, is listed when it is reached, as where there are fewer.
- hashes only a file whose times aren't those staged, its line endings converted as `core.autocrlf` and `.gitattributes` say, as git would stage it. The file is read sharing it for writing and deleting, as git's own files are, so one something else has open, a database or a log in use say, is still read here, and nothing is kept from writing to it or deleting it meanwhile
- hashes a file found unchanged so, written again as it was by `npm install`, a formatter or a build say, only once. `git status` would write what it found into the index, but Lode runs it with `--no-optional-locks` and never writes the index itself, so without this each such file was read and hashed on every read until something else wrote the index. What was found is kept by repository (`KnownContent`), for each file while its size and times, the blob staged for it and its attributes are as they were, and all of it while the index's file and the config are
- stops hashing at the file it is on when the read is cancelled, as one is when its view goes to another folder, and keeps what it had found unchanged by then, so a read begun in its place hashes only the files that one hadn't reached
- lists what isn't tracked, as `status.showUntrackedFiles` says, by `.gitignore`, `info/exclude` and `core.excludesFile`
- finds staged renames as git does, by how alike the files are
- walks commits by the commit graph, where git has written one, for ahead, behind, how far behind upstream a fork is, and the tag

It leaves to git a repository with:

- a file to hash that a filter, LFS's say, `ident`, or a `working-tree-encoding` other than UTF-8 applies to
- a split or sparse index
- SHA-256 objects, reftable refs, or a partial clone's objects left on the server
- objects replaced, or grafts
- `core.fileMode` on, or not set, which git takes as on: git for Windows' `git init` sets it off, but a repository made otherwise may leave it out
- `status.renames`, or `diff.renames` where git status takes it, set to `copies` or `copy`, with a file added that could be a copy, or set to what git refuses
- a config include on a condition other than `gitdir:`, `onbranch:` and `hasconfig:remote.*.url:`, or a remote's url in a file an `includeIf` includes where the config has a `hasconfig:remote.*.url:` include, which git refuses
- `HOME` set to nothing, which has git read the user's config from the top of whichever drive it is run in
- a folder it can't list, in use or denied by its ACL, where git, unless its `core.fscache` lists the folder too, opens each file by its path and finds it there, or a file deleted between being listed and being hashed
- a pack or index that is corrupt: a delta whose base isn't before it, or isn't in its pack, a chain of deltas that goes round, or an index counting more entries than it has room for. Each is refused as soon as it is met, rather than followed round till the reader ran out of memory or stack

`git status` runs with `--no-optional-locks`, so it never takes the index lock, and a commit made at the same time doesn't fail on it. `--ignore-submodules=dirty` leaves out what is uncommitted inside a submodule; in process, a submodule's commit is all that is compared too.

For a code folder of 187 repositories, read six at a time, reading all of them took 310 ms in process, against 2,678 ms for git and 1,155 ms for LibGit2Sharp, which Lode read them with before. A repository of 20,000 files took 10 ms, against 53 ms for git and 27 ms for LibGit2Sharp. See `GitStateBenchmarks`.

A fork is a repository with an `upstream` remote, as GitHub Desktop sets one up. Its upstream's default branch is `refs/remotes/upstream/HEAD`, which GitHub Desktop records, as do Lode's Clone and Sync fork. How far behind that the commit checked out is, is counted by each reader its own way:

- **In process**: the commits upstream's HEAD has that HEAD hasn't, found walking back from both by date until what is left is in both, in the same pass.
- **`git status`**: only in a fork, as the config says, one more run, `git rev-list --count HEAD..refs/remotes/upstream/HEAD`. Other repositories pay nothing for it.

Without `upstream/HEAD` recorded, an upstream added by hand say, it counts as 0.

The most recent tag is found by each reader its own way too:

- **In process**: as `git describe --tags` finds it, walking back by date until ten tags are found, in the same pass. With the commit graph a walk of the whole history takes a few milliseconds even for a long one; without it, as a fresh clone has until gc writes one, each commit's object is inflated. So nothing is walked where there are no tags, and what is found is kept for the repository, with the commit checked out, where a shallow clone's history stops, and when each of `packed-refs` and the files in `refs/tags` was last written and how long it is: while all of those are as they were, as for every read after a save, the tag is as it was, and nothing is walked. What each loose annotated tag is of is kept too, by its id, so it isn't read again once a commit has been made.
- **`git status`**: one more run, `git describe --tags --abbrev=0`, some 55 ms however long the history, most of it git starting.

A repository with no tags, or none its commit reaches, has no tag. A new tag, or one fetched, changes `.git/refs/tags` or `packed-refs`, which makes the repository stale like any other change, and has the tag found again.

A view reads its repositories in parallel on background threads, in the order they are listed, and shows each as it arrives.


## The cache and the watch

`GitCache` keeps one `Known` entry per repository that a view has asked about. It holds the last `GitState`, the repository's remote site, and a count of the changes seen in it. An entry is **fresh** while that count is the same as when it was last read.

`GitCache.Watch` puts a single `FileSystemWatcher` on the code folder, with subfolders included, so nothing else on the drive is heard of.

Where the code folder can't be watched, on a network share say, or because it isn't there, nothing is ever fresh. Repositories are then read whenever the folder is, and when its tab or window comes back to the front.


### What the watch holds

The watch keeps the code folder open for as long as it is the code folder and Lode is running. Windows treats that as follows:

| Done outside Lode | What happens |
| --- | --- |
| Rename, move or delete something inside the code folder | Works |
| Rename or move a folder the code folder is in | Refused by Windows: the folder is in use |
| Rename or move the code folder itself | Works, but Lode goes on looking for it where it was |
| Delete the code folder | Works. The watch fails, and is started again if the folder comes back |

So choosing a code folder in Options asks first, saying this. Clearing it there, or choosing another, calls `GitCache.LetGo`, which stops the watch at once. Exiting Lode does too.

Lode's own moves, renames and deletes are not affected: `FolderWatcher.LetGo` lets go of every watch at or beneath what is being moved, for as long as that takes.

A code folder that is no longer there when Lode starts is reported in a message before the first window, as `Settings.MissingCodeDirectory` finds it. Nothing then gets a Git menu or column until another is chosen.


## What happens to a change

Every change in the code folder reaches `GitCache.ChangedAt`, on a background thread, so it does as little as it can and allocates nothing.

```mermaid
flowchart TD
    Change(["A path changed in the code folder"]) --> Noise{"Git's own noise<br/>in .git?"}
    Noise -->|yes| Drop(["Dropped"])
    Noise -->|no| Ignored{"In a folder known<br/>to be ignored?"}
    Ignored -->|yes| Drop
    Ignored -->|no| Walk["Walk up the path to the<br/>innermost known repository"]
    Walk --> Found{"Found one?"}
    Found -->|no| Drop
    Found -->|yes| Mark["Count the change:<br/>the repository is stale"]
    Mark --> Learn["First change in this folder:<br/>ask, off this thread,<br/>whether git ignores it"]
    Mark --> Arm["Arm the settle timer"]
```


### Noise in `.git`

Some of what git writes changes no state, so `IsNoise` drops it:

| Path in `.git` | Why it is no change |
| --- | --- |
| `objects/` | An object counts only once a branch or the index names it, and that is a change of its own |
| `logs/` | Only a history of where each branch has been |
| `*.lock` | Taken to write the file beside it, whose change is seen anyway |
| `fsmonitor--daemon/` | Cookie files made and deleted for every status, Lode's own included. Counted, each read would cause the next |

What a state is made of still counts: `index`, `HEAD`, `refs/`, `packed-refs`, `config`, `info/exclude`.


### Folders git ignores

A build writes thousands of files to `bin` and `obj`, none of which change the state. So:

1. The first change in a folder still counts. It also queues the folder to be looked at.
2. On a background task, `InProcessState.Ignored` asks the repository whether git ignores the folder, or a folder it is in.
3. If it does, later changes in it are dropped without the repository going stale.

A folder that is ignored but holds a file git tracks all the same, one added by force say, is not treated as ignored, as a change to that file is a real change. A folder in it that holds no such file is: with `bin/` ignored and `bin/keep.txt` tracked, the first change in `bin\Debug` learns that `bin` isn't ignored and `bin\Debug` is, so later changes in `bin\Debug` are dropped, while those in `bin` itself, or in a folder in it holding a tracked file, still count.

What was learned of a repository is forgotten, and asked again, when what git ignores may have changed: a `.gitignore` in it changes, or its `index`, `config` or `info/exclude`; on Refresh; when the watch loses track; and when a read of it finds nothing, git refusing it for a moment say, which has it known no longer, so that no change to it is heard until it is read again.

A repository nested in another, a clone in a folder the other ignores say, is its own once it is known: what the other learned of folders in it is forgotten then, and what it finds of them after is not kept, so a change at the nested one's top, to its README or its own `.gitignore`, is a change to it rather than dropped as in a folder the other ignores.

Only folders are learned. A single ignored file in a folder that isn't ignored still counts.


### Worktrees and submodules

A worktree and a submodule have a `.git` *file*, not a folder. Their index and HEAD are in the `.git` of the repository they belong to: `.git/worktrees/<name>` or `.git/modules/<name>`. Left alone, a commit in a worktree would look like a change to the main repository only.

When a repository is first asked about, `GitCache` reads where its git folder really is, and remembers it. A change in `.git` is then routed like this:

```mermaid
flowchart TD
    Change(["Change inside a .git folder"]) --> Own{"In the git folder of a<br/>known worktree or submodule?"}
    Own -->|worktree| W(["Stale: that worktree only"])
    Own -->|submodule| S(["Stale: the submodule, and<br/>the repository it is in"])
    Own -->|no| Shared{"refs, packed-refs<br/>or config?"}
    Shared -->|yes| Both(["Stale: the repository and<br/>every worktree of it"])
    Shared -->|no| Main(["Stale: the repository"])
```

- A worktree's index and HEAD are its own alone.
- Branches and config are shared by all worktrees, so each is stale when one moves.
- A submodule's HEAD is also the commit its parent has it at, so the parent is stale too.
- A repository in another with a `.git` *folder* of its own, a submodule cloned by an older git say, or a clone added as it was, is its own once it is known, and the commit it is at is what the one it is in has it at. So a change in its `.git` that may move that commit, anything but its index, makes the nearest known repository it is in stale too, with its history as it was. Whether that one has it at a commit isn't looked into: one that doesn't, with a clone in a folder it ignores say, is read again all the same, once for all that changes until they settle.
- A worktree's own git folder made or deleted, `.git/worktrees/<name>` itself, is a worktree added or removed. Each worktree's state counts how many there are, which the status bar shows them by, so the repository and every worktree of it is stale, whatever else the change is. Only that folder's time changing, as its index or HEAD is written, is no such change.

This works only where the main repository is in the code folder as well, with its git folder in a `.git`. A worktree whose main repository is outside the code folder, or is a bare repository, and a repository cloned with `--separate-git-dir` to outside it, or to a folder not in a `.git`, have their index and HEAD where nothing heard is taken as a change to them: a commit made in a terminal changes none of their files. So `TryGet` never counts one fresh, and it is read whenever its folder is, and when its tab or window comes back to the front, as where the code folder can't be watched.


## From stale to read again

A stale repository is not read on the spot. A commit, a pull or a build changes many files one after another, and reading means looking at every file. `GitCache` waits for the changes to settle, then raises `Stale` for the views.

- **Settle**: 1 second after the last change, so files saved one after another, by an editor or an agent say, are read once rather than once each.
- **Longest settle**: no later than 3 seconds after the first change, however long they go on.

One timer serves every repository: it is set for whichever is due first.

A view that isn't looking doesn't wait for the timer. Going to a folder calls `TryGet`, which finds the repository not fresh and reads it straight away.


### Backing off while nothing new is found

Some changes can't be filtered out and go on for a long time, a log file written into the repository say. Reading every 3 seconds would find the same state each time. So when a read of new changes finds exactly the state already cached, the repository is **held**: it counts as fresh, and is not read, for a while. The hold doubles each time, from 3 seconds up to a minute.

```mermaid
stateDiagram-v2
    [*] --> Fresh: first read
    Fresh --> Stale: a change
    Stale --> Stale: more changes
    Stale --> Reading: quiet for 1 s, or 3 s since the first
    Reading --> Fresh: found something new
    Reading --> Held: found nothing new
    Held --> Reading: hold ran out, or changes stopped for 3 s
    Held --> Stale: a change in .git, or Refresh
```

With a change every 100 ms for five minutes and nothing new to find, the repository is read at 3, 6, 12, 24, 48, 96, 156, 216 and 276 seconds: 9 reads rather than about 100.

The hold ends early when:

- a read finds something new, after which reads are as close together as at first
- the change is in `.git`: a commit, a stage or a pull is always read once it settles
- the changes stop for 3 seconds, so what a build leaves behind is soon shown
- Refresh is pressed


### Who is told

`Stale` is raised on a background thread with the repositories that are due. Every `FolderView` in every window hears it, but each checks first, on that thread, whether it is showing and whether it lists, or is inside, one of them. Only then does it post to its window's thread and read. A view that can't be seen reads what has gone stale once it shows.

`HistoryStale` follows it, with those of them whose history may have changed: a change in `.git` other than to the index, as a commit, a checkout, a branch or tag made, or a fetch writes there, or to the `.mailmap`, which authors are named by. The Changes pane reads its repository again on `Stale`, the History pane only on `HistoryStale`: a file saved, or staged, changes no commit, and History reads the commits again as far down as the list is scrolled, or the commit picked, every tag and the commits not pushed. History's next page, as the list nears its end, goes on from where the last stopped, rather than walking from HEAD past every commit listed again.


### One read between several views

Two views can show the same repository, the code folder open in two windows say, and both are told of a change. `GitCache.Read` lets the second wait for the first's read rather than do its own.

```mermaid
sequenceDiagram
    participant A as View A
    participant B as View B
    participant C as GitCache
    participant G as Reader
    C-->>A: Stale
    C-->>B: Stale
    A->>C: Read(repo)
    C->>G: read
    B->>C: Read(repo)
    Note over B,C: A read is under way, begun after<br/>the last change: B waits for it
    G-->>C: GitState
    C-->>A: GitState
    C-->>B: the same GitState
    A->>C: Store
    B->>C: Store
```

A read under way is not shared when:

- it began before the last change seen, as it may have missed that change
- the view that owns it let go of it, by going to another folder say, as it may have stopped short

In both cases the second view reads for itself.

`Store` is given the change count from when the read began. If a change arrived during the read, the count has moved on, so what was stored is not fresh and the repository is read again.


## When the watch loses track

The watcher's buffer can overflow when too many changes come at once, and a watch can fail and come back. Either way anything may have changed, so `AllChanged` makes every known repository in that code folder stale, ends every hold, and forgets what was learned of ignored folders.

The views are still told through the settle timer: 1 second after the last overflow, and no later than 3 seconds after the first. Overflows come again and again while whatever is causing them goes on, and reading every repository shown for each one would add to the load.


## Cost of a change

`GitCacheBenchmarks` in [src/Lode.Benchmarks](../src/Lode.Benchmarks) measures what `ChangedAt` does with one change. None of these allocate.

| Change | Time |
| --- | --- |
| In `.git/objects` | 24 ns |
| To `.git/index` | 167 ns |
| To a source file | 374 ns |
| In an ignored output folder | 481 ns |

Run them with:

```powershell
dotnet run -c Release --project src/Lode.Benchmarks
```


## Limits

- Nothing here applies outside the code folder.
- A code folder that wasn't there when it was first shown is not watched until Lode is restarted, or it is cleared in Options and chosen again.
- A repository is tracked only once a view has asked about it.
- A worktree whose main repository is outside the code folder, or is a bare repository, and a repository whose git folder is outside it, or not in a `.git`, are never fresh: each is read every time its folder is, and a commit in one made in a terminal shows only once it is gone back to, or its window comes back to the front.
- A repository pointed at another git folder after it was first read is not followed.
- A single ignored file, in a folder that isn't ignored, still makes its repository stale.
- A change to the index forgets every folder learned for that repository, so each is asked about again.
- Ahead and behind are as of the last fetch: reading a repository never fetches to work them out. The repositories open in tabs are fetched in the background, each an hour after it was last fetched unless Options says otherwise (see [Fetching in the background](git.md#background-fetch)), so between fetches they may not count what origin has had since. So is how far behind upstream a fork is: Fetch, the background fetch, and Sync fork fetch upstream too. A background fetch changes refs in the git folder, which makes the repository stale like any other change, and the windows read their repositories again as it ends, as they do once one of Lode's git actions has.
