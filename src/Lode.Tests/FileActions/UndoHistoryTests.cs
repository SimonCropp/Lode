/// <summary>
/// Undo and redo: what each kind of change does to undo and redo it, against a made-up file
/// system, and a rename and a move undone on disk.
/// </summary>
[WindowThread]
public class UndoHistoryTests
{
    // Records what it was asked to do, and does it on paper.
    sealed class FakeActions : UndoHistory.IFileActions
    {
        public List<string> Calls { get; } = [];
        public List<string> MissingFromBin { get; } = [];

        // Still in the Recycle Bin when asked to restore: skipped at the shell's prompt for
        // something of the same name where it goes back to.
        public List<string> SkippedInBin { get; } = [];

        // No longer there: deleted since, behind Lode's back.
        public List<string> Gone { get; } = [];

        // Still there, but left as they are when asked: Windows' dialog cancelled, say.
        public List<string> Refused { get; } = [];
        int binCounter;

        // Run in the middle of a rename, for something recorded while an undo is going on.
        public Action? DuringRename { get; set; }

        public string? Rename(IntPtr owner, string path, string newName)
        {
            Calls.Add($"rename {path} to {newName}");
            DuringRename?.Invoke();
            if (Refused.Contains(path))
            {
                return null;
            }

            return Path.Combine(Path.GetDirectoryName(path)!, newName);
        }

        public IReadOnlyList<(string From, string To)> Move(IntPtr owner, IReadOnlyList<(string From, string Folder, string Name)> items)
        {
            foreach (var item in items)
            {
                Calls.Add($"move {item.From} to {Path.Combine(item.Folder, item.Name)}");
            }

            return items
                .Where(_ => !Refused.Contains(_.From))
                .Select(_ => (_.From, Path.Combine(_.Folder, _.Name)))
                .ToList();
        }

        // On a drive with no Recycle Bin: deleted outright when sent there.
        public List<string> NoRecycleBin { get; } = [];

        public IReadOnlyList<(string Original, string? InBin)> Recycle(IntPtr owner, IReadOnlyList<string> paths)
        {
            Calls.Add($"recycle {string.Join(", ", paths)}");
            return paths
                .Where(_ => !Refused.Contains(_))
                .Select(_ => (_, NoRecycleBin.Contains(_) ? null : $@"C:\$Recycle.Bin\$R{++binCounter}"))
                .ToList();
        }

        public IReadOnlyCollection<string> Restore(IntPtr owner, IReadOnlyList<string> inBin)
        {
            Calls.Add($"restore {string.Join(", ", inBin)}");
            return inBin.Where(_ => MissingFromBin.Contains(_) || SkippedInBin.Contains(_)).ToList();
        }

        public bool Exists(string path) =>
            !Gone.Contains(path) &&
            !MissingFromBin.Contains(path);

        public void CreateFolder(string path)
        {
            Calls.Add($"create {path}");
            Gone.Remove(path);
        }

        public void DeleteIfEmpty(string path) =>
            Calls.Add($"delete if empty {path}");
    }

    [Test]
    public async Task EachKindOfChange()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        var labels = new List<string>();

        history.RecordRename(@"C:\Work\old.txt", @"C:\Work\new.txt");
        history.RecordMove([(@"C:\Work\a.txt", @"C:\Archive\a.txt")]);
        history.RecordCreated("copy", [@"C:\Work\b - Copy.txt"]);
        history.RecordDelete([(@"C:\Work\c.txt", @"C:\$Recycle.Bin\$RC")]);
        history.RecordCreated("new folder", [@"C:\Work\New folder"]);

        // Undo all five, newest first, then redo them, oldest first.
        for (var step = 0; step < 5; step++)
        {
            labels.Add(history.UndoText);
            await history.Undo(IntPtr.Zero);
        }

        for (var step = 0; step < 5; step++)
        {
            labels.Add(history.RedoText);
            await history.Redo(IntPtr.Zero);
        }

        await Verify(
            new
            {
                labels,
                actions.Calls,
                afterwards = new
                {
                    undo = history.UndoText,
                    redo = history.RedoText
                }
            })
            .Snapshot(
                """
                {
                  labels: [
                    Undo new folder,
                    Undo delete,
                    Undo copy,
                    Undo move,
                    Undo rename,
                    Redo rename,
                    Redo move,
                    Redo copy,
                    Redo delete,
                    Redo new folder
                  ],
                  Calls: [
                    recycle C:\Work\New folder,
                    restore C:\$Recycle.Bin\$RC,
                    recycle C:\Work\b - Copy.txt,
                    move C:\Archive\a.txt to C:\Work\a.txt,
                    rename C:\Work\new.txt to old.txt,
                    rename C:\Work\old.txt to new.txt,
                    move C:\Work\a.txt to C:\Archive\a.txt,
                    restore C:\$Recycle.Bin\$R2,
                    recycle C:\Work\c.txt,
                    restore C:\$Recycle.Bin\$R1
                  ],
                  afterwards: {
                    undo: Undo new folder,
                    redo: Redo
                  }
                }
                """);
    }

    // A copy of two folders of one name, from different folders, as a search finds them: the
    // first is copied whole, and what is in the second item by item, into it. Undone, the
    // folder goes to the Recycle Bin, and takes with it what was copied into it: those are not
    // sent after it, gone already, for "Lode deleted 1 of 3 items" to be said of a copy
    // undone whole.
    [Test]
    public async Task ACopyUndoneSendsNothingAfterTheFolderItIsIn()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordCreated("copy", [@"C:\Work\A\two.txt", @"C:\Work\A", @"C:\Work\A\Sub", @"C:\Work\AB.txt"]);

        var undo = await history.Undo(IntPtr.Zero);

        await Assert.That(undo).IsNull();
        await Assert.That(actions.Calls).IsEquivalentTo([@"recycle C:\Work\A, C:\Work\AB.txt"]);
    }

    // What was made, less what is inside a folder among it, in the order it was made: inside by
    // whole names, in any case, so a folder whose name another's starts with, A and AB, holds
    // only what is in it, and what is two folders down, the one between not among them, is
    // inside all the same. The same as asking, of each, whether any other is a folder above
    // it, which for the ten thousand items of an archive extracted was a hundred million
    // times.
    [Test]
    public async Task OutermostLeavesOutWhatIsInsideAFolderMade()
    {
        string[] created =
        [
            @"C:\Work\A\two.txt",
            @"C:\Work\A",
            @"C:\Work\AB",
            @"C:\Work\AB\three.txt",
            @"C:\Work\A\Sub",
            @"C:\Work\a\sub\deep\four.txt",
            @"C:\Work\ABC.txt",
            @"C:\Work\B\C\five.txt",
            @"C:\Work\B\C",
            @"C:\Work\B\CD",
            @"C:\Work\B\c\D\E",
            @"C:\Work\A",
            @"C:\Other\A\six.txt",
            @"\\server\share\Folder",
            @"\\server\share\Folder\seven.txt"
        ];

        // Whether any of them is a folder above the path, asked of each in turn.
        bool IsInside(string path) =>
            created.Any(_ => path.Length > _.Length &&
                             path[_.Length] == Path.DirectorySeparatorChar &&
                             path.StartsWith(_, StringComparison.OrdinalIgnoreCase));

        var outermost = UndoHistory.Outermost(created);

        await Assert.That(outermost).IsEquivalentTo(created.Where(_ => !IsInside(_)), CollectionOrdering.Matching);
        await Assert.That(outermost).IsEquivalentTo(
            [
                @"C:\Work\A",
                @"C:\Work\AB",
                @"C:\Work\ABC.txt",
                @"C:\Work\B\C",
                @"C:\Work\B\CD",
                @"C:\Work\A",
                @"C:\Other\A\six.txt",
                @"\\server\share\Folder"
            ],
            CollectionOrdering.Matching);
    }

    // Something new clears what could be redone.
    [Test]
    public async Task SomethingNewClearsRedo()
    {
        var history = new UndoHistory(new FakeActions());
        history.RecordRename(@"C:\Work\a.txt", @"C:\Work\b.txt");
        await history.Undo(IntPtr.Zero);
        var canRedo = history.CanRedo;

        history.RecordCreated("new folder", [@"C:\Work\New folder"]);

        await Verify(
            new
            {
                canRedoBefore = canRedo,
                canRedoAfter = history.CanRedo,
                undo = history.UndoText
            })
            .Snapshot(
                """
                {
                  canRedoBefore: true,
                  canRedoAfter: false,
                  undo: Undo new folder
                }
                """);
    }

    // A change made while an undo is going on, in another window say, clears redo as any does:
    // the undo, once done, doesn't put back what it undid to be redone. One that could not be
    // done goes back to be undone after the newer change.
    [Test]
    public async Task SomethingNewDuringAnUndoClearsRedo()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordRename(@"C:\Work\a.txt", @"C:\Work\b.txt");
        actions.DuringRename = () => history.RecordCreated("new folder", [@"C:\Work\New folder"]);
        await history.Undo(IntPtr.Zero);
        var done = (history.CanRedo, history.UndoText);

        history.RecordRename(@"C:\Work\c.txt", @"C:\Work\d.txt");
        actions.Refused.Add(@"C:\Work\d.txt");
        actions.DuringRename = () => history.RecordCreated("new file", [@"C:\Work\New file.txt"]);
        await history.Undo(IntPtr.Zero);
        actions.DuringRename = null;
        var waiting = (history.CanRedo, history.UndoText);
        await history.Undo(IntPtr.Zero);

        await Assert.That(done).IsEqualTo((false, "Undo new folder"));
        await Assert.That(waiting).IsEqualTo((false, "Undo new file"));
        await Assert.That(history.UndoText).IsEqualTo("Undo rename");
    }

    // A delete whose item has gone from the Recycle Bin can't be undone, and never can be. It
    // is let go, so the rename before it can still be undone.
    [Test]
    public async Task EmptiedRecycleBin()
    {
        var actions = new FakeActions();
        actions.MissingFromBin.Add(@"C:\$Recycle.Bin\$RC");
        var history = new UndoHistory(actions);
        history.RecordRename(@"C:\Work\old.txt", @"C:\Work\new.txt");
        history.RecordDelete([(@"C:\Work\c.txt", @"C:\$Recycle.Bin\$RC")]);

        var failure = await history.Undo(IntPtr.Zero);

        await Verify(
            new
            {
                failure,
                undo = history.UndoText,
                canRedo = history.CanRedo
            })
            .Snapshot(
                """
                {
                  failure: 1 of 1 items are no longer in the Recycle Bin, so can't be restored.,
                  undo: Undo rename,
                  canRedo: false
                }
                """);
    }

    // A delete whose item was skipped at the shell's prompt, as something of the same name has
    // been made where it goes back to, is not undone: it stays to be undone, not to be redone,
    // which would send the other item to the Recycle Bin.
    [Test]
    public async Task ARestoreSkippedIsNotUndone()
    {
        var actions = new FakeActions();
        actions.SkippedInBin.Add(@"C:\$Recycle.Bin\$RA");
        var history = new UndoHistory(actions);
        history.RecordDelete([(@"C:\Work\a.txt", @"C:\$Recycle.Bin\$RA")]);

        var failure = await history.Undo(IntPtr.Zero);

        await Assert.That(failure).IsEqualTo("Lode restored 0 of 1 items.");
        await Assert.That((history.UndoText, history.CanRedo)).IsEqualTo(("Undo delete", false));
    }

    // On disk: an item sent to the Recycle Bin is back once restored, and counted so, as the
    // shell's undelete is done by the time it returns.
    [Test]
    public async Task RestoredFromTheRecycleBinOnDisk()
    {
        using var fixture = Fixture.Create();
        var outcome = ShellFileOperation.Run(
            IntPtr.Zero,
            ShellFileOperation.Kind.Delete,
            [fixture.At("notes.aleph")],
            null,
            ShellFileOperation.AllowUndo | ShellFileOperation.RecycleOnDelete | ShellFileOperation.NoConfirmation);
        var inBin = outcome.Changes.Single().Result!;

        var notRestored = RecycleBin.Restore(IntPtr.Zero, [inBin]);

        await Assert.That(notRestored).IsEmpty();
        await Assert.That(File.Exists(fixture.At("notes.aleph"))).IsTrue();
        await Assert.That(Path.Exists(inBin)).IsFalse();
    }

    // On disk: files and folders deleted together are restored in one go of the Recycle Bin's
    // Restore, given all of them, as Explorer's is on them all selected, rather than one for
    // each, every one back where it was, with what it held.
    [Test]
    public async Task ADeleteOfSeveralIsUndoneInOneGo()
    {
        using var fixture = Fixture.Create();
        var before = fixture.Tree();
        var outcome = ShellFileOperation.Run(
            IntPtr.Zero,
            ShellFileOperation.Kind.Delete,
            [fixture.At("notes.aleph"), fixture.At("report2.beta"), fixture.At("Docs"), fixture.At("Source")],
            null,
            ShellFileOperation.AllowUndo | ShellFileOperation.RecycleOnDelete | ShellFileOperation.NoConfirmation);
        List<(string Original, string InBin)> deleted = outcome.Changes
            .Select(_ => (_.Source, _.Result!))
            .ToList();
        var undeletes = new List<IReadOnlyList<string>>();
        var history = new UndoHistory(
            new UndoHistory.ShellFileActions
            {
                Undelete = (owner, binPaths) =>
                {
                    undeletes.Add(binPaths);
                    RecycleBin.Undelete(owner, binPaths);
                }
            });
        history.RecordDelete(deleted);
        var whileDeleted = fixture.Tree();
        string? failure;
        try
        {
            failure = await history.Undo(IntPtr.Zero);
        }
        finally
        {
            // Nothing this put in the Recycle Bin is left there, whatever the undo did.
            RecycleBin.Restore(IntPtr.Zero, deleted.Select(_ => _.InBin).Where(Path.Exists).ToList());
        }

        await Assert.That(failure).IsNull();
        await Assert.That(whileDeleted.Count).IsEqualTo(before.Count - 8);
        await Assert.That(undeletes.Count).IsEqualTo(1);
        await Assert.That(undeletes[0]).IsEquivalentTo(deleted.Select(_ => _.InBin));
        await Assert.That(fixture.Tree()).IsEquivalentTo(before, CollectionOrdering.Matching);
        await Assert.That(deleted.Any(_ => Path.Exists(_.InBin))).IsFalse();
        await Assert.That(history.RedoText).IsEqualTo("Redo delete");
    }

    // Nor can a change to something that has gone since: a new folder deleted behind Lode's
    // back. Left to be tried again it would fail the same way each time, in the way of what
    // was done before it. Windows is not asked to delete what is not there.
    [Test]
    public async Task AChangeToWhatHasGoneIsLetGo()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordRename(@"C:\Work\old.txt", @"C:\Work\new.txt");
        history.RecordCreated("new folder", [@"C:\Work\New folder"]);
        actions.Gone.Add(@"C:\Work\New folder");

        var failure = await history.Undo(IntPtr.Zero);

        await Assert.That(failure).IsEqualTo("1 of 1 items are no longer there, so can't be sent to the Recycle Bin.");
        await Assert.That(actions.Calls).IsEmpty();
        await Assert.That(history.UndoText).IsEqualTo("Undo rename");
        await Assert.That(history.CanRedo).IsFalse();
    }

    // Undone on a drive with no Recycle Bin, a copy is deleted outright, which Windows asks
    // about. That is undone, not waiting to be: nothing is said, and it is let go, as there is
    // nothing in the Recycle Bin to redo it from. Where some went to the Recycle Bin, those can
    // be redone.
    [Test]
    public async Task UndoneWithoutARecycleBin()
    {
        var actions = new FakeActions();
        actions.NoRecycleBin.Add(@"E:\Copied.txt");
        var history = new UndoHistory(actions);
        history.RecordRename(@"C:\Work\old.txt", @"C:\Work\new.txt");
        history.RecordCreated("copy", [@"E:\Copied.txt"]);

        var allGone = await history.Undo(IntPtr.Zero);
        var afterAllGone = (history.UndoText, history.CanRedo);

        history.RecordCreated("copy", [@"E:\Copied.txt", @"C:\Work\b - Copy.txt"]);
        var someGone = await history.Undo(IntPtr.Zero);
        actions.Calls.Clear();
        await history.Redo(IntPtr.Zero);

        await Assert.That(allGone).IsNull();
        await Assert.That(afterAllGone).IsEqualTo(("Undo rename", false));
        await Assert.That(someGone).IsNull();
        await Assert.That(actions.Calls).IsEquivalentTo([@"restore C:\$Recycle.Bin\$R1"]);
    }

    // One that was not undone, though what it was done to is still there, stays to be tried
    // again: Windows' dialog was cancelled, say.
    [Test]
    public async Task AChangeNotUndoneStaysToBeTriedAgain()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordMove([(@"C:\Work\a.txt", @"C:\Archive\a.txt")]);
        actions.Refused.Add(@"C:\Archive\a.txt");

        var failure = await history.Undo(IntPtr.Zero);
        var afterFailing = (history.UndoText, history.CanRedo);
        actions.Refused.Clear();
        var retried = await history.Undo(IntPtr.Zero);

        await Assert.That(failure).IsEqualTo("Lode moved 0 of 1 items back.");
        await Assert.That(afterFailing).IsEqualTo(("Undo move", false));
        await Assert.That(retried).IsNull();
        await Assert.That(history.RedoText).IsEqualTo("Redo move");
    }

    // Not undone a second time running, access denied say, a change may never be: it is let go,
    // so the change before it can be undone.
    [Test]
    public async Task AChangeNotUndoneTwiceRunningIsLetGo()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordRename(@"C:\Work\old.txt", @"C:\Work\new.txt");
        history.RecordMove([(@"C:\Work\a.txt", @"C:\Archive\a.txt")]);
        actions.Refused.Add(@"C:\Archive\a.txt");

        await history.Undo(IntPtr.Zero);
        var afterOnce = history.UndoText;
        var failure = await history.Undo(IntPtr.Zero);

        await Assert.That(afterOnce).IsEqualTo("Undo move");
        await Assert.That(failure).IsEqualTo("Lode moved 0 of 1 items back. Not done twice running, it is let go.");
        await Assert.That((history.UndoText, history.CanRedo)).IsEqualTo(("Undo rename", false));
    }

    // Undone in part, a change becomes what was undone, which can be redone. The rest is let
    // go: tried again whole, it would fail for the part already back where it was.
    [Test]
    public async Task AChangeUndoneInPartIsWhatWasUndone()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordMove(
        [
            (@"C:\Work\a.txt", @"C:\Archive\a.txt"),
            (@"C:\Work\b.txt", @"C:\Archive\b.txt"),
            (@"C:\Work\c.txt", @"C:\Archive\c.txt")
        ]);
        actions.Gone.Add(@"C:\Archive\b.txt");
        actions.Refused.Add(@"C:\Archive\c.txt");

        var undone = await history.Undo(IntPtr.Zero);
        var canUndo = history.CanUndo;
        actions.Calls.Clear();
        var redone = await history.Redo(IntPtr.Zero);

        await Assert.That(undone).IsEqualTo("Lode moved 1 of 3 items back.");
        await Assert.That(canUndo).IsFalse();
        await Assert.That(redone).IsNull();
        await Assert.That(actions.Calls).IsEquivalentTo([@"move C:\Work\a.txt to C:\Archive\a.txt"]);
    }

    // Redone in part, it says so, as it does when undone in part.
    [Test]
    public async Task AChangeRedoneInPartSaysSo()
    {
        var actions = new FakeActions();
        var history = new UndoHistory(actions);
        history.RecordMove(
        [
            (@"C:\Work\a.txt", @"C:\Archive\a.txt"),
            (@"C:\Work\b.txt", @"C:\Archive\b.txt")
        ]);
        await history.Undo(IntPtr.Zero);
        actions.Refused.Add(@"C:\Work\b.txt");

        var redone = await history.Redo(IntPtr.Zero);

        await Assert.That(redone).IsEqualTo("Lode moved 1 of 2 items again.");
        await Assert.That(history.UndoText).IsEqualTo("Undo move");
        await Assert.That(history.CanRedo).IsFalse();
    }

    // On disk: rename and move undone and redone through Windows' copy engine.
    [Test]
    public async Task RenameAndMoveOnDisk()
    {
        using var fixture = Fixture.Create();
        var history = new UndoHistory(new UndoHistory.ShellFileActions());

        File.Move(fixture.At("notes.aleph"), fixture.At("renamed.aleph"));
        history.RecordRename(fixture.At("notes.aleph"), fixture.At("renamed.aleph"));
        File.Move(fixture.At("report2.beta"), fixture.At("Archive", "report2.beta"));
        history.RecordMove([(fixture.At("report2.beta"), fixture.At("Archive", "report2.beta"))]);

        var undoMove = await history.Undo(IntPtr.Zero);
        var undoRename = await history.Undo(IntPtr.Zero);
        var undone = fixture.Tree();
        var redoRename = await history.Redo(IntPtr.Zero);
        var redoMove = await history.Redo(IntPtr.Zero);

        await Verify(
            new
            {
                failures = new[] { undoMove, undoRename, redoRename, redoMove }.Where(_ => _ != null),
                undone,
                redone = fixture.Tree()
            })
            .Snapshot(
                """
                {
                  failures: [],
                  undone: [
                    Projects/Archive/,
                    Projects/Cache/,
                    Projects/Docs/,
                    Projects/Docs/guide.aleph (900 bytes),
                    Projects/Report1.beta (1,500,000 bytes),
                    Projects/Source/,
                    Projects/Source/Deep/,
                    Projects/Source/Deep/leaf.aleph (40 bytes),
                    Projects/Source/main.aleph (5,000 bytes),
                    Projects/hidden.aleph (64 bytes),
                    Projects/notes.aleph (12 bytes),
                    Projects/report10.beta (300,000 bytes),
                    Projects/report2.beta (2,048 bytes),
                    Projects/summary.gamma (0 bytes)
                  ],
                  redone: [
                    Projects/Archive/,
                    Projects/Archive/report2.beta (2,048 bytes),
                    Projects/Cache/,
                    Projects/Docs/,
                    Projects/Docs/guide.aleph (900 bytes),
                    Projects/Report1.beta (1,500,000 bytes),
                    Projects/Source/,
                    Projects/Source/Deep/,
                    Projects/Source/Deep/leaf.aleph (40 bytes),
                    Projects/Source/main.aleph (5,000 bytes),
                    Projects/hidden.aleph (64 bytes),
                    Projects/renamed.aleph (12 bytes),
                    Projects/report10.beta (300,000 bytes),
                    Projects/summary.gamma (0 bytes)
                  ]
                }
                """);
    }

    // On disk: a folder moved into one of the same name already there. Windows merges the two,
    // moving what is in the one item by item, then deletes it. Undo moves only those back, into
    // the folder made again, empty folders included, and leaves what was there before. Redo
    // merges them again.
    [Test]
    public async Task MergingMoveOnDisk()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Archive", "Source", "Deep"));
        await File.WriteAllTextAsync(fixture.At("Archive", "Source", "existing.aleph"), "there before");
        await File.WriteAllTextAsync(fixture.At("Archive", "Source", "Deep", "existing.aleph"), "there before");
        Directory.CreateDirectory(fixture.At("Source", "Empty"));
        Directory.CreateDirectory(fixture.At("Archive", "Source", "Empty"));
        var history = new UndoHistory(new UndoHistory.ShellFileActions());

        var outcome = ShellFileOperation.Run(
            IntPtr.Zero,
            ShellFileOperation.Kind.Move,
            [fixture.At("Source")],
            fixture.At("Archive"),
            ShellFileOperation.NoConfirmation);
        history.RecordMove(
            outcome.Changes.Select(_ => (_.Source, _.Result!)).ToList(),
            outcome.Merged.Select(_ => _.Source).ToList());
        var moved = fixture.Tree();
        var undo = await history.Undo(IntPtr.Zero);
        var undone = fixture.Tree();
        var redo = await history.Redo(IntPtr.Zero);

        await Verify(
            new
            {
                failures = new[] { undo, redo }.Where(_ => _ != null),
                moved,
                undone,
                redone = fixture.Tree()
            })
            .Snapshot(
                """
                {
                  failures: [],
                  moved: [
                    Projects/Archive/,
                    Projects/Archive/Source/,
                    Projects/Archive/Source/Deep/,
                    Projects/Archive/Source/Deep/existing.aleph (12 bytes),
                    Projects/Archive/Source/Deep/leaf.aleph (40 bytes),
                    Projects/Archive/Source/Empty/,
                    Projects/Archive/Source/existing.aleph (12 bytes),
                    Projects/Archive/Source/main.aleph (5,000 bytes),
                    Projects/Cache/,
                    Projects/Docs/,
                    Projects/Docs/guide.aleph (900 bytes),
                    Projects/Report1.beta (1,500,000 bytes),
                    Projects/hidden.aleph (64 bytes),
                    Projects/notes.aleph (12 bytes),
                    Projects/report10.beta (300,000 bytes),
                    Projects/report2.beta (2,048 bytes),
                    Projects/summary.gamma (0 bytes)
                  ],
                  undone: [
                    Projects/Archive/,
                    Projects/Archive/Source/,
                    Projects/Archive/Source/Deep/,
                    Projects/Archive/Source/Deep/existing.aleph (12 bytes),
                    Projects/Archive/Source/Empty/,
                    Projects/Archive/Source/existing.aleph (12 bytes),
                    Projects/Cache/,
                    Projects/Docs/,
                    Projects/Docs/guide.aleph (900 bytes),
                    Projects/Report1.beta (1,500,000 bytes),
                    Projects/Source/,
                    Projects/Source/Deep/,
                    Projects/Source/Deep/leaf.aleph (40 bytes),
                    Projects/Source/Empty/,
                    Projects/Source/main.aleph (5,000 bytes),
                    Projects/hidden.aleph (64 bytes),
                    Projects/notes.aleph (12 bytes),
                    Projects/report10.beta (300,000 bytes),
                    Projects/report2.beta (2,048 bytes),
                    Projects/summary.gamma (0 bytes)
                  ],
                  redone: [
                    Projects/Archive/,
                    Projects/Archive/Source/,
                    Projects/Archive/Source/Deep/,
                    Projects/Archive/Source/Deep/existing.aleph (12 bytes),
                    Projects/Archive/Source/Deep/leaf.aleph (40 bytes),
                    Projects/Archive/Source/Empty/,
                    Projects/Archive/Source/existing.aleph (12 bytes),
                    Projects/Archive/Source/main.aleph (5,000 bytes),
                    Projects/Cache/,
                    Projects/Docs/,
                    Projects/Docs/guide.aleph (900 bytes),
                    Projects/Report1.beta (1,500,000 bytes),
                    Projects/hidden.aleph (64 bytes),
                    Projects/notes.aleph (12 bytes),
                    Projects/report10.beta (300,000 bytes),
                    Projects/report2.beta (2,048 bytes),
                    Projects/summary.gamma (0 bytes)
                  ]
                }
                """);
    }

    // On disk: two folders of one name, from different folders, as a search finds them, moved
    // into a folder with none of that name. The first goes whole, and makes the folder the
    // second merges into: not there before the move, so the merge wasn't seen, and the second
    // was taken to have gone whole too, what was in it left out as inside the first. Undo then
    // moved everything back as the first, and the second never came back. It is a merge, what
    // was in the second moved item by item: Undo moves those back first, into the folder made
    // again, then the first, and Redo moves the first, then those into it.
    [Test]
    public async Task MovingTwoFoldersOfOneNameOnDisk()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Other", "Source", "Deep"));
        Directory.CreateDirectory(fixture.At("Other", "Source", "Empty"));
        await File.WriteAllTextAsync(fixture.At("Other", "Source", "other.aleph"), "other");
        await File.WriteAllTextAsync(fixture.At("Other", "Source", "Deep", "other.aleph"), "other");
        Directory.CreateDirectory(fixture.At("Archive"));
        var history = new UndoHistory(new UndoHistory.ShellFileActions());
        var before = fixture.Tree();

        var outcome = ShellFileOperation.Run(
            IntPtr.Zero,
            ShellFileOperation.Kind.Move,
            [fixture.At("Source"), fixture.At("Other", "Source")],
            fixture.At("Archive"),
            ShellFileOperation.NoConfirmation);
        history.RecordMove(
            outcome.Changes.Select(_ => (_.Source, _.Result!)).ToList(),
            outcome.Merged.Select(_ => _.Source).ToList());
        var moved = fixture.Tree();
        var undo = await history.Undo(IntPtr.Zero);
        var undone = fixture.Tree();
        var redo = await history.Redo(IntPtr.Zero);
        var redone = fixture.Tree();

        await Assert.That(outcome.Changes.Select(_ => $"{fixture.Relative(_.Source)} -> {fixture.Relative(_.Result!)}").Order(StringComparer.Ordinal)).IsEquivalentTo(
            [
                "Projects/Other/Source/Deep/other.aleph -> Projects/Archive/Source/Deep/other.aleph",
                "Projects/Other/Source/Empty -> Projects/Archive/Source/Empty",
                "Projects/Other/Source/other.aleph -> Projects/Archive/Source/other.aleph",
                "Projects/Source -> Projects/Archive/Source"
            ],
            CollectionOrdering.Matching);
        await Assert.That(outcome.Merged.Select(_ => $"{fixture.Relative(_.Source)} -> {fixture.Relative(_.Result!)}").Order(StringComparer.Ordinal)).IsEquivalentTo(
            [
                "Projects/Other/Source -> Projects/Archive/Source",
                "Projects/Other/Source/Deep -> Projects/Archive/Source/Deep"
            ],
            CollectionOrdering.Matching);
        await Assert.That(moved).Contains("Projects/Archive/Source/Deep/leaf.aleph (40 bytes)");
        await Assert.That(moved).Contains("Projects/Archive/Source/Deep/other.aleph (5 bytes)");
        await Assert.That(moved).DoesNotContain("Projects/Other/Source/");
        await Assert.That(undo).IsNull();
        await Assert.That(undone).IsEquivalentTo(before, CollectionOrdering.Matching);
        await Assert.That(redo).IsNull();
        await Assert.That(redone).IsEquivalentTo(moved, CollectionOrdering.Matching);
    }

    // On disk: a folder renamed back, by Undo, to a name a folder has taken since, a checkout
    // or a build having made it again, merges into that one. What it is now is the folder it
    // merged into: it was taken to be the first thing moved, a file in it, which Redo then
    // renamed to the folder's name, inside it; and with nothing in it, not to be renamed at all.
    [Test]
    public async Task ARenameThatMergesIsWhereItMergedTo()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Archive"));
        Directory.CreateDirectory(fixture.At("Empty"));

        var merged = ShellFileOperation.Run(IntPtr.Zero, ShellFileOperation.Kind.Rename, [fixture.At("Docs")], "Archive", ShellFileOperation.NoConfirmation);
        var empty = ShellFileOperation.Run(IntPtr.Zero, ShellFileOperation.Kind.Rename, [fixture.At("Empty")], "Archive", ShellFileOperation.NoConfirmation);
        var plain = ShellFileOperation.Run(IntPtr.Zero, ShellFileOperation.Kind.Rename, [fixture.At("notes.aleph")], "renamed.aleph", ShellFileOperation.NoConfirmation);
        var missing = ShellFileOperation.Run(IntPtr.Zero, ShellFileOperation.Kind.Rename, [fixture.At("missing.aleph")], "renamed.aleph", ShellFileOperation.NoConfirmation);

        string RenamedTo(ShellFileOperation.Outcome outcome)
        {
            if (UndoHistory.ShellFileActions.RenamedTo(outcome) is not { } path)
            {
                return "(none)";
            }

            return fixture.Relative(path);
        }

        await Assert.That(File.Exists(fixture.At("Archive", "guide.aleph"))).IsTrue();
        await Verify(
                new
                {
                    merged = RenamedTo(merged),
                    empty = RenamedTo(empty),
                    plain = RenamedTo(plain),
                    missing = RenamedTo(missing)
                })
            .Snapshot(
                """
                {
                  merged: Projects/Archive,
                  empty: Projects/Archive,
                  plain: Projects/renamed.aleph,
                  missing: (none)
                }
                """);
    }

    // On disk: a new folder deleted since. Windows' copy engine refuses everything it is asked
    // when one item is not there, so it is not asked, and the rename before is still undone.
    [Test]
    public async Task ANewFolderDeletedSinceOnDisk()
    {
        using var fixture = Fixture.Create();
        var history = new UndoHistory(new UndoHistory.ShellFileActions());
        File.Move(fixture.At("notes.aleph"), fixture.At("renamed.aleph"));
        history.RecordRename(fixture.At("notes.aleph"), fixture.At("renamed.aleph"));
        Directory.CreateDirectory(fixture.At("New folder"));
        history.RecordCreated("new folder", [fixture.At("New folder")]);
        Directory.Delete(fixture.At("New folder"));

        var undoFolder = await history.Undo(IntPtr.Zero);
        var undoRename = await history.Undo(IntPtr.Zero);

        await Assert.That(undoFolder).IsEqualTo("1 of 1 items are no longer there, so can't be sent to the Recycle Bin.");
        await Assert.That(undoRename).IsNull();
        await Assert.That(File.Exists(fixture.At("notes.aleph"))).IsTrue();
        await Assert.That(history.CanUndo).IsFalse();
    }
}
