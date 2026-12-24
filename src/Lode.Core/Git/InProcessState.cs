/// <summary>
/// Reads a repository's state in Lode's own process, from the files git keeps, rather than by
/// running git: the same branch, changes, ahead and behind, how far behind upstream a fork is,
/// tag and version as <see cref="GitState.FromGit"/> finds. Where the repository has what isn't read
/// here as git would read it, a filter only git can run say, it is left to git.
/// </summary>
static class InProcessState
{
    /// <summary>
    /// Null where the repository can't be read here, or has nothing to read yet. None of its
    /// files stay open once this returns, as Windows would then not let them, or the folder, be
    /// deleted.
    /// </summary>
    public static GitState? FromFiles(string repo, Cancel cancel)
    {
        if (cancel.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            // Until git clone has fetched the repository and checked its branch out, HEAD names
            // refs/heads/.invalid, which no branch can be called: there is no branch, nor any
            // commit, to show yet. Git can't name it either.
            using var repository = GitRepository.Open(repo);
            if (repository == null ||
                repository.HeadRef == "refs/heads/.invalid")
            {
                return null;
            }

            var files = WorkingTree.Read(repository, cancel);
            var upstreamRef = UpstreamRef(repository);

            // Gone until there is something to count ahead and behind against, as git status
            // has it: the branch tracked there, and a commit checked out to count from.
            var state = new GitState(repository.Branch, repository.Head?.ToString(), 0, 0, files)
            {
                UpstreamName = upstreamRef == null ? null : ShortName(repository, upstreamRef),
                UpstreamGone = upstreamRef != null,
                Worktrees = GitWorktrees.CountIn(repository.CommonDir)
            };
            if (repository.Head is not { } head)
            {
                return state;
            }

            if (upstreamRef == null &&
                repository.Branch is { } branch)
            {
                state = state with
                {
                    Unpublished = GitState.IsUnpublished(_ => repository.Config.Get(_) is {Length: > 0}, branch)
                };
            }

            var commits = new Commits(repository);
            var headNode = commits.Node(head);
            if (upstreamRef != null &&
                repository.Resolve(upstreamRef) is { } upstream)
            {
                var (ahead, behind) = Count(repository, commits, headNode, upstream, upstreamCounted);
                state = state with
                {
                    Ahead = ahead,
                    Behind = behind,
                    UpstreamGone = false
                };
            }

            if (repository.Resolve("refs/remotes/upstream/HEAD") is { } fork)
            {
                var (_, forkBehind) = Count(repository, commits, headNode, fork, forkCounted);
                state = state with
                {
                    ForkBehind = forkBehind
                };
            }

            var (tag, version) = Tag(repository, commits, headNode);
            return state with
            {
                Tag = tag,
                Version = version
            };
        }
        catch (Exception exception)
            when (IsUnreadable(exception))
        {
            return null;
        }
    }

    /// <summary>
    /// Why a repository couldn't be read here: what isn't read as git would, a file gone part way,
    /// or cancelled. Any of those on threads, as folders are listed ahead, which come wrapped.
    /// </summary>
    internal static bool IsUnreadable(Exception exception) =>
        exception is
            GitFilesException or
            IOException or
            UnauthorizedAccessException or
            InvalidDataException or
            OperationCanceledException or
            ArgumentException or
            FormatException or
            OverflowException or
            IndexOutOfRangeException ||
        (exception is AggregateException aggregate &&
         aggregate.InnerExceptions.All(IsUnreadable));

    // As git status says # branch.upstream: the branch tracks one a refspec fetches, whether it
    // is there or has gone. None detached.
    static string? UpstreamRef(GitRepository repository)
    {
        if (repository.Branch is not { } branch)
        {
            return null;
        }

        return repository.Upstream(branch);
    }

    // The forms git takes a short name in, as it reads refs/remotes/origin/main for origin/main,
    // in the order it tries them.
    static (string Prefix, string Suffix)[] shortForms =
    [
        ("", ""),
        ("refs/", ""),
        ("refs/tags/", ""),
        ("refs/heads/", ""),
        ("refs/remotes/", ""),
        ("refs/remotes/", "/HEAD")
    ];

    /// <summary>
    /// A ref's name as git status gives the branch tracked: as short as it can be while git would
    /// read it back as that ref and no other, refs/remotes/origin/main as origin/main, and
    /// refs/heads/main as main, but as remotes/origin/main where a branch here is called
    /// origin/main too.
    /// </summary>
    static string ShortName(GitRepository repository, string name)
    {
        // The last form first, the one that takes the most off. The first form, the name as it
        // is, always fits, so is the name given where no other will do.
        for (var form = shortForms.Length - 1; form > 0; form--)
        {
            var (prefix, suffix) = shortForms[form];
            if (name.Length <= prefix.Length + suffix.Length ||
                !name.StartsWith(prefix, StringComparison.Ordinal) ||
                !name.EndsWith(suffix, StringComparison.Ordinal))
            {
                continue;
            }

            var shortName = name[prefix.Length..^suffix.Length];
            var ambiguous = false;
            for (var before = 0; before < form; before++)
            {
                var (beforePrefix, beforeSuffix) = shortForms[before];
                if (repository.Resolve(beforePrefix + shortName + beforeSuffix) != null)
                {
                    ambiguous = true;
                    break;
                }
            }

            if (!ambiguous)
            {
                return shortName;
            }
        }

        return name;
    }

    // The tag and version last found in each repository, by its folder, with what they were
    // found from: the commit checked out, where a shallow clone's history stops, and the tags'
    // files as they were before the tags were read. With what each tag whose ref doesn't say was
    // of.
    sealed record Described(
        ObjectId Head,
        HashSet<ObjectId>? Shallow,
        List<(string Name, long Written, long Length)> TagFiles,
        string? Tag,
        string? Version,
        Dictionary<ObjectId, ObjectId> Peeled);

    static Lock describing = new();
    static Dictionary<string, Described> described = new(StringComparer.OrdinalIgnoreCase);

    // How far the commit checked out and another were apart when last counted, and where a
    // shallow clone's history stopped then.
    sealed record Counted(ObjectId Head, ObjectId Other, HashSet<ObjectId>? Shallow, int HeadOnly, int OtherOnly);

    // Of each worktree, against the branch it tracks, and against upstream's default branch,
    // as a fork is.
    static Dictionary<string, Counted> upstreamCounted = new(StringComparer.OrdinalIgnoreCase);
    static Dictionary<string, Counted> forkCounted = new(StringComparer.OrdinalIgnoreCase);

    // How far head and other are apart, as they were last counted while neither has moved, and
    // where a shallow clone's history stops is as it was. Neither moves as files are saved,
    // and counted on every read that follows a save, a fork months behind upstream walked the
    // thousands of commits upstream has since on each.
    static (int HeadOnly, int OtherOnly) Count(GitRepository repository, Commits commits, int head, ObjectId other, Dictionary<string, Counted> last)
    {
        var headId = commits.IdOf(head);
        var shallow = repository.Shallow;
        lock (describing)
        {
            if (last.TryGetValue(repository.WorkTree, out var was) &&
                was.Head == headId &&
                was.Other == other &&
                SameShallow(was.Shallow, shallow))
            {
                return (was.HeadOnly, was.OtherOnly);
            }
        }

        var (headOnly, otherOnly) = commits.Divergence(head, commits.Node(other));
        commits.ClearFlags();
        lock (describing)
        {
            last[repository.WorkTree] = new(headId, other, shallow, headOnly.Count, otherOnly.Count);
        }

        return (headOnly.Count, otherOnly.Count);
    }

    /// <summary>
    /// Lets go of what was last found of each worktree within <paramref name="path"/>, deleted
    /// or moved: its tag, and how far it was from the branches it is counted against.
    /// </summary>
    public static void Gone(string path)
    {
        lock (describing)
        {
            Forget(described, path);
            Forget(upstreamCounted, path);
            Forget(forkCounted, path);
        }
    }

    // Removed as they are come to, which a dictionary allows, rather than gathered into a list
    // first: told of every file deleted, in no repository mostly, the lists made of none were
    // most of what was made while GitCache's gate was held.
    static void Forget<T>(Dictionary<string, T> cache, string path)
    {
        foreach (var worktree in cache.Keys)
        {
            if (Locations.IsWithin(worktree, path))
            {
                cache.Remove(worktree);
            }
        }
    }

    /// <summary>
    /// The tag, as <see cref="Commits.Describe"/> finds it from <paramref name="head"/>, the
    /// commit checked out, and the version, as <see cref="RepoVersion"/> reads it: the tag's own
    /// where it names one, else the tag found the same way among those that do. As it was last found while that is still checked out, where a shallow
    /// clone's history stops is as it was, and the tags' files are as they were: every read that
    /// follows a save would otherwise walk the history again, all of it where no tag is reached,
    /// and without a commit graph, as a fresh clone has none until gc writes one, each commit's
    /// object inflated.
    /// </summary>
    internal static (string? Tag, string? Version) Tag(GitRepository repository, Commits commits, int head)
    {
        // Read before the tags are, so a tag changed meanwhile has them read again next time.
        var tagFiles = repository.TagFiles();
        var headId = commits.IdOf(head);
        var shallow = repository.Shallow;
        Described? last;
        lock (describing)
        {
            described.TryGetValue(repository.WorkTree, out last);
        }

        if (last != null &&
            last.Head == headId &&
            SameShallow(last.Shallow, shallow) &&
            last.TagFiles.SequenceEqual(tagFiles))
        {
            return (last.Tag, last.Version);
        }

        var peeled = new Dictionary<ObjectId, ObjectId>();
        var names = TagNames(repository, last?.Peeled, peeled);
        var tag = commits.Describe(head, names);
        var version = VersionOf(repository, commits, head, peeled, tag);
        lock (describing)
        {
            described[repository.WorkTree] = new(headId, shallow, tagFiles, tag, version, peeled);
        }

        return (tag, version);
    }

    // As GitState.FromGit has it: the tag's own, where it names a version, else described again
    // among the tags that do.
    // Chosen from among those alone, as git describe --match chooses, so a version tag on a
    // commit that has another tag, annotated where it isn't, is still found.
    static string? VersionOf(GitRepository repository, Commits commits, int head, Dictionary<ObjectId, ObjectId> peeled, string? tag)
    {
        if (tag == null)
        {
            return null;
        }

        if (RepoVersion.IsVersion(tag))
        {
            return RepoVersion.Of(tag);
        }

        var versions = TagNames(repository, peeled, peeled, RepoVersion.IsVersion);
        commits.ClearFlags();
        return RepoVersion.Of(commits.Describe(head, versions));
    }

    static bool SameShallow(HashSet<ObjectId>? first, HashSet<ObjectId>? second)
    {
        if (first == null ||
            second == null)
        {
            return first == second;
        }

        return first.SetEquals(second);
    }

    /// <summary>
    /// The tags git describe --tags chooses from, by the commit each is of: of two on one
    /// commit, an annotated one over a light one, the one tagged later of two annotated, the first
    /// by name of two light. Each whose ref doesn't say what it is of, a loose one say, is peeled
    /// as <paramref name="peeledBefore"/> has it where it is there, as what an object is of never
    /// changes, and is given in <paramref name="peeled"/>. Only those <paramref name="include"/>
    /// takes, by name, where it is given.
    /// </summary>
    internal static Dictionary<ObjectId, (string Name, bool Annotated)> TagNames(
        GitRepository repository,
        IReadOnlyDictionary<ObjectId, ObjectId>? peeledBefore,
        Dictionary<ObjectId, ObjectId> peeled,
        Func<string, bool>? include = null)
    {
        var names = new Dictionary<ObjectId, (string Name, bool Annotated, ObjectId Tag)>();
        foreach (var (name, id, packedPeel, peelKnown) in repository.Tags())
        {
            var shortName = name["refs/tags/".Length..];
            if (include != null &&
                !include(shortName))
            {
                continue;
            }

            var target = id;
            if (packedPeel is { } known)
            {
                target = known;
            }
            else if (!peelKnown)
            {
                // Peeled before, by a read of the tags as they were, its object isn't read again.
                if (peeledBefore == null ||
                    !peeledBefore.TryGetValue(id, out target))
                {
                    target = repository.Peel(id).Id;
                }

                peeled[id] = target;
            }

            var annotated = target != id;
            if (!names.TryGetValue(target, out var existing) ||
                (annotated && !existing.Annotated) ||
                (annotated && existing.Annotated && TaggedBefore(repository, existing.Tag, id)))
            {
                names[target] = (shortName, annotated, id);
            }
        }

        return names.ToDictionary(_ => _.Key, _ => (_.Value.Name, _.Value.Annotated));
    }

    static bool TaggedBefore(GitRepository repository, ObjectId first, ObjectId second)
    {
        var firstDate = GitRepository.TagTarget(repository.Objects.Read(first, GitObjectType.Tag)).Date;
        var secondDate = GitRepository.TagTarget(repository.Objects.Read(second, GitObjectType.Tag)).Date;
        return firstDate < secondDate;
    }

    /// <summary>
    /// The repository read in process, however many files it has: listing a folder at a time
    /// beats git's look at every file, as well as saving git starting (GitStateBenchmarks). Git
    /// for one that can't be read here, of a format newer than is known say.
    /// </summary>
    public static GitState? FromFaster(string repo, Cancel cancel) =>
        FromFiles(repo, cancel) ?? GitState.FromGit(repo, cancel);

    /// <summary>
    /// Which of <paramref name="folders"/>, in the repository, git ignores, and of the folders
    /// each is in, down from the repository, as far as the first that it does: everything in
    /// that one is ignored with it, the folder asked of too. A folder ignored that holds a file
    /// git tracks all the same, one added by force say, is not given as ignored, as a change to
    /// that file is a change, but one in it holding none is. Each by its path. All as not
    /// ignored where the repository can't be read here.
    /// </summary>
    public static Dictionary<string, bool> Ignored(string repo, IReadOnlyCollection<string> folders)
    {
        var found = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var repository = GitRepository.Open(repo);
            if (repository == null)
            {
                return AllNotIgnored(found, folders);
            }

            var rules = new IgnoreRules(repository, repo);
            var entered = new Dictionary<string, IgnoreRules.Folder>(StringComparer.OrdinalIgnoreCase)
            {
                [repo] = rules.Top()
            };
            foreach (var folder in folders)
            {
                var current = repo;
                var parent = entered[repo];
                foreach (var part in Path.GetRelativePath(repo, folder).Split(Path.DirectorySeparatorChar))
                {
                    current = Path.Combine(current, part);
                    if (!entered.TryGetValue(current, out var child))
                    {
                        child = rules.Enter(parent, part);
                        entered[current] = child;
                    }

                    found[current] = child.Ignored;
                    if (child.Ignored)
                    {
                        // The folder asked of is given too, unless git tracks a file in it, as
                        // the index says below. Given only the first ignored, one that holds a
                        // tracked file and so isn't, a folder in it, bin\Debug in bin, was asked
                        // of again with each change in it.
                        found[folder] = true;
                        break;
                    }

                    parent = child;
                }
            }

            // Each given as ignored, the first ignored on the way down and the folder asked of in
            // it, isn't where the index has a file in it. Kept by how the paths in each start,
            // case aside, for the folders the index has files in to be looked up among them.
            var ignored = found
                .Where(_ => _.Value)
                .Select(_ => (Folder: _.Key, Prefix: Relative(repo, _.Key)))
                .Select(_ => (_.Folder, _.Prefix, Ascii: AsciiOf(_.Prefix)))
                .ToLookup(_ => _.Prefix, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(_ => _.Key, _ => _.ToList(), StringComparer.OrdinalIgnoreCase);
            if (ignored.Count == 0)
            {
                return found;
            }

            NotWhereTracked(IndexFile.Read(repository.GitDir), ignored, found);
        }
        catch (Exception exception)
            when (IsUnreadable(exception))
        {
            // Nor any folder found ignored on the way down to them, before the index couldn't be
            // read, as one of those may hold a file git tracks: given as ignored, changes there
            // went unheard.
            found.Clear();
            return AllNotIgnored(found, folders);
        }

        return found;
    }

    // Gives as not ignored each folder the index has a file in. The index has its paths in
    // order, those of a folder together, so each folder it has files in is looked at once, and
    // each folder that one is in is looked up among those ignored, by the start of the path as
    // far as it, case aside. What that finds, IsUnder still decides. Every path was compared
    // with every folder ignored instead: tens of millions of comparisons for a batch of folders
    // learned, in a large repository with a bin and an obj to each of its projects.
    static void NotWhereTracked(IndexFile index, Dictionary<string, List<(string Folder, string Prefix, byte[]? Ascii)>> ignored, Dictionary<string, bool> found)
    {
        var byPrefix = ignored.GetAlternateLookup<CharSpan>();
        Span<char> buffer = stackalloc char[256];
        var previous = ByteSpan.Empty;
        for (var entry = 0; entry < index.Entries.Length; entry++)
        {
            var path = index.PathOf(entry);
            var folder = path[..(path.LastIndexOf((byte)'/') + 1)];
            if (folder.IsEmpty ||
                folder.SequenceEqual(previous))
            {
                continue;
            }

            previous = folder;
            var characters = buffer;
            if (Encoding.UTF8.GetMaxCharCount(folder.Length) > characters.Length)
            {
                characters = new char[Encoding.UTF8.GetMaxCharCount(folder.Length)];
            }

            // A slash is a slash however the bytes around it read, so each folder the path is
            // in ends at one here as it does in the path.
            var text = characters[..Encoding.UTF8.GetChars(folder, characters)];
            for (var at = 0; at < text.Length; at++)
            {
                if (text[at] != '/' ||
                    !byPrefix.TryGetValue(text[..(at + 1)], out var under))
                {
                    continue;
                }

                foreach (var (ignoredFolder, prefix, ascii) in under)
                {
                    if (IsUnder(path, prefix, ascii))
                    {
                        found[ignoredFolder] = false;
                    }
                }
            }
        }
    }

    static Dictionary<string, bool> AllNotIgnored(Dictionary<string, bool> found, IReadOnlyCollection<string> folders)
    {
        foreach (var folder in folders)
        {
            found[folder] = false;
        }

        return found;
    }

    // As git has a folder's path: from the top of the repository, with forward slashes, and
    // one after it.
    static string Relative(string repo, string folder) =>
        Path.GetRelativePath(repo, folder).Replace('\\', '/') + '/';

    // Whether the path the index has is of what is in a folder, by the start of such paths, case
    // aside, as Windows has it: compared as bytes where that start is ASCII, as it mostly is.
    // Every path in the index made a string for it, for each batch of folders found ignored,
    // was hundreds of thousands of strings, each time, in a large repository.
    static bool IsUnder(ByteSpan path, string prefix, byte[]? ascii)
    {
        if (ascii == null)
        {
            return Encoding.UTF8.GetString(path).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        return path.Length >= ascii.Length &&
               Ascii.EqualsIgnoreCase(path[..ascii.Length], ascii);
    }

    // The text as bytes, where it is all ASCII. Null otherwise.
    static byte[]? AsciiOf(string text)
    {
        if (!Ascii.IsValid(text))
        {
            return null;
        }

        return Encoding.ASCII.GetBytes(text);
    }
}
