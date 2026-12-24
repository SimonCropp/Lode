/// <summary>
/// A folder Windows would not move, rename or delete, as another program has it open, is asked
/// about by what has it, and done once that has let go. What Windows made of it, what has it
/// open, and the answer, are stood in for: Windows' own "Folder In Use" would wait for a click,
/// and nothing is ended. They take turns, with each other and with the tests that stand in for
/// ending a build's processes.
/// </summary>
[NotInParallel("windows")]
public class FolderInUseTests
{
    static readonly DateTime started = new(2026, 1, 2, 3, 4, 5);
    static readonly InUse.Holder editor = new(1, started, "Sublime Text", false);
    static readonly InUse.Holder msBuild = new(2, started, "MSBuild", true);
    static readonly InUse.Holder compiler = new(3, started, "VBCSCompiler", true);

    static readonly ShellFileOperation.Outcome notDone = new(false, []);
    static readonly ShellFileOperation.Outcome allDone = new(true, []);
    static readonly ShellFileOperation.Outcome stopped = new(false, []) { Cancelled = true };

    // Done first time, nothing is looked into, so nothing waits on the looking.
    [Test]
    public async Task DoneIsNotLookedInto()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[editor]], FileOperations.InUseAnswer.Cancel);

        var (succeeded, runs) = Run(ShellFileOperation.Kind.Delete, fixture.At("Docs"), allDone);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(runs).IsEqualTo(1);
        await Assert.That(stood.Looked).IsEqualTo(0);
    }

    // Not done, and nothing has it open: something else stopped it, or it was cancelled, and it
    // is left at that.
    [Test]
    public async Task NotDoneWithNothingHavingItOpen()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[]], FileOperations.InUseAnswer.TryAgain);

        var (succeeded, runs) = Run(ShellFileOperation.Kind.Delete, fixture.At("Docs"), notDone);

        await Assert.That(succeeded).IsFalse();
        await Assert.That(runs).IsEqualTo(1);
        await Assert.That(stood.Asked).IsEmpty();
    }

    // Stopped by the user, No to Windows asking whether to delete or its progress cancelled, it
    // is left at that, whatever has the folder open. It was asked about as in use, where
    // something had it open, ending what a build left, or trying again, offered first: an Enter
    // away from deleting what was just declined.
    [Test]
    public async Task StoppedByTheUserIsNotLookedInto()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[editor, msBuild], []], FileOperations.InUseAnswer.End);
        var runs = 0;

        var succeeded = FileOperations.Report(
            IntPtr.Zero,
            ShellFileOperation.Kind.Delete,
            () =>
            {
                if (runs++ == 0)
                {
                    return stopped;
                }

                // Run again, it is deleted, as Windows deletes it once nothing has it open.
                Directory.Delete(fixture.At("Docs"), true);
                return allDone;
            },
            _ => { },
            [fixture.At("Docs")]);

        await Assert.That(succeeded).IsFalse();
        await Assert.That(runs).IsEqualTo(1);
        await Assert.That(stood.Looked).IsEqualTo(0);
        await Assert.That(stood.Asked).IsEmpty();
        await Assert.That(stood.Ended).IsEmpty();
        await Assert.That(Directory.Exists(fixture.At("Docs"))).IsTrue();
    }

    // What Windows fails with says the user stopped it only where nothing was in its way. No to
    // its asking whether to delete, and Cancel on its Folder In Use, fail alike, but only the
    // second has an item reported as not done, and that one is still looked into. Cancelled
    // from its progress, it fails with a result of its own.
    [Test]
    public async Task WhatWindowsFailsWithWhenStopped()
    {
        const int userCancelled = unchecked((int) 0x80270000);
        const int progressCancelled = unchecked((int) 0x800704C7);
        const int accessDenied = unchecked((int) 0x80070005);
        var sink = new ShellFileOperation.ProgressSink([]);
        sink.PostDeleteItem(0, null, 0, null);
        var refusedOnceDone = sink.Refused;
        sink.PostDeleteItem(0, null, userCancelled, null);

        await Assert.That(refusedOnceDone).IsFalse();
        await Assert.That(sink.Refused).IsTrue();
        await Assert.That(ShellFileOperation.IsCancelled(userCancelled, refused: false)).IsTrue();
        await Assert.That(ShellFileOperation.IsCancelled(userCancelled, refused: true)).IsFalse();
        await Assert.That(ShellFileOperation.IsCancelled(progressCancelled, refused: false)).IsTrue();
        await Assert.That(ShellFileOperation.IsCancelled(progressCancelled, refused: true)).IsTrue();
        await Assert.That(ShellFileOperation.IsCancelled(accessDenied, refused: false)).IsFalse();
    }

    // An item Windows skipped, or put off, it reports as no failure, and is no change made: nor
    // is one it failed at. Its other results that aren't failures are of items done.
    [Test]
    public async Task AnItemSkippedOrPutOffIsNotDone()
    {
        const int done = 0;
        const int merged = 0x00270006;
        const int skipped = 0x00270005;
        const int putOff = 0x0027000B;
        const int accessDenied = unchecked((int) 0x80070005);

        await Assert.That(ShellFileOperation.IsDone(done)).IsTrue();
        await Assert.That(ShellFileOperation.IsDone(merged)).IsTrue();
        await Assert.That(ShellFileOperation.IsDone(skipped)).IsFalse();
        await Assert.That(ShellFileOperation.IsDone(putOff)).IsFalse();
        await Assert.That(ShellFileOperation.IsDone(accessDenied)).IsFalse();
    }

    // Left alone, it is not run again.
    [Test]
    public async Task CancelledLeavesIt()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[editor]], FileOperations.InUseAnswer.Cancel);

        var (succeeded, runs) = Run(ShellFileOperation.Kind.Rename, fixture.At("Docs"), notDone);

        await Assert.That(succeeded).IsFalse();
        await Assert.That(runs).IsEqualTo(1);
        await Assert.That(stood.Asked).IsEquivalentTo(["Rename Docs: Sublime Text"]);
    }

    // Tried again while the program still has it, it is asked about again rather than given to
    // Windows; once it has let go, it is run again.
    [Test]
    public async Task RunAgainOnceItIsLetGo()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[editor], [editor], []], FileOperations.InUseAnswer.TryAgain);

        var (succeeded, runs) = Run(ShellFileOperation.Kind.Delete, fixture.At("Docs"), notDone, allDone);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(runs).IsEqualTo(2);
        await Assert.That(stood.Asked.Count).IsEqualTo(2);
    }

    // Run again, what each run did is given as one, so it is undone as one: given each run's,
    // what the run again did was a change of its own, which one Ctrl+Z undid apart from the
    // rest. What wasn't there is what the first run found missing, not what it took.
    [Test]
    public async Task WhatEachRunDidIsGivenAsOne()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.Root, [[editor], []], FileOperations.InUseAnswer.TryAgain);
        ShellFileOperation.Outcome[] outcomes =
        [
            new(false, [new(fixture.At("notes.aleph"), @"C:\$Recycle.Bin\1")], [], []),
            new(true, [new(fixture.At("Docs"), @"C:\$Recycle.Bin\2")], [], [fixture.At("notes.aleph")])
        ];
        var runs = 0;
        var given = new List<ShellFileOperation.Outcome>();

        var succeeded = FileOperations.Report(
            IntPtr.Zero,
            ShellFileOperation.Kind.Delete,
            () => outcomes[runs++],
            given.Add,
            [fixture.At("notes.aleph"), fixture.At("Docs")]);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(runs).IsEqualTo(2);
        await Assert.That(given.Count).IsEqualTo(1);
        await Assert.That(given[0].Changes.Select(_ => _.Source)).IsEquivalentTo([fixture.At("notes.aleph"), fixture.At("Docs")], CollectionOrdering.Matching);
        await Assert.That(given[0].Missing).IsEmpty();
    }

    // Those a build left are ended, and not the editor, which is asked about again.
    [Test]
    public async Task EndsWhatABuildLeft()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.At("Docs"), [[editor, msBuild, compiler], [editor], []], FileOperations.InUseAnswer.End, FileOperations.InUseAnswer.TryAgain);

        var (succeeded, runs) = Run(ShellFileOperation.Kind.Move, fixture.At("Docs"), notDone, allDone);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(runs).IsEqualTo(2);
        await Assert.That(stood.Ended).IsEquivalentTo([2, 3]);
        await Assert.That(stood.Asked).IsEquivalentTo(
            [
                "Move Docs: MSBuild, Sublime Text, VBCSCompiler",
                "Move Docs: Sublime Text"
            ],
            CollectionOrdering.Matching);
    }

    // A file is not looked into: Windows names what has a file open itself. Nor is a copy,
    // which leaves the folder where it is, nor a folder that has gone, which was done.
    [Test]
    public async Task OnlyFoldersStillThereAreLookedInto()
    {
        using var fixture = Fixture.Create();
        using var stood = new StandIn(fixture.Root, [[editor]], FileOperations.InUseAnswer.TryAgain);

        var (file, _) = Run(ShellFileOperation.Kind.Delete, fixture.At("notes.aleph"), notDone);
        var (copy, _) = Run(ShellFileOperation.Kind.Copy, fixture.At("Docs"), notDone);
        var (gone, _) = Run(ShellFileOperation.Kind.Delete, fixture.At("Not there"), notDone);

        await Assert.That(file).IsFalse();
        await Assert.That(copy).IsFalse();
        await Assert.That(gone).IsFalse();
        await Assert.That(stood.Looked).IsEqualTo(0);
    }

    [Test]
    public async Task WhatTheQuestionSays()
    {
        await Assert.That(FileOperations.InUseHeading(ShellFileOperation.Kind.Delete, [@"D:\Code\MudBlazor"])).IsEqualTo("MudBlazor is in use");
        await Assert.That(FileOperations.InUseHeading(ShellFileOperation.Kind.Move, [@"D:\Code\One", @"D:\Code\Two"])).IsEqualTo("Folders to move are in use");
        await Assert.That(FileOperations.InUseText(ShellFileOperation.Kind.Delete, [editor]))
            .IsEqualTo("Open in: Sublime Text.\n\nWindows can't delete a folder while a program has it, or anything in it, open. Close it there, then try again.");
        await Assert.That(FileOperations.InUseText(ShellFileOperation.Kind.Rename, [msBuild, msBuild, compiler]))
            .IsEqualTo("Open in: MSBuild (2), VBCSCompiler.\n\nWindows can't rename a folder while a program has it, or anything in it, open. A build left these running for the next one, so they can be ended.");
        await Assert.That(FileOperations.InUseText(ShellFileOperation.Kind.Move, [editor, msBuild]))
            .IsEqualTo("Open in: MSBuild, Sublime Text.\n\nWindows can't move a folder while a program has it, or anything in it, open. A build left MSBuild running for the next one, so those can be ended. Close it in the rest, then try again.");
    }

    // The operation on one item, Windows making of it each of these in turn, the last from then
    // on. Gives whether it was done, and how many times it was run.
    static (bool Succeeded, int Runs) Run(ShellFileOperation.Kind kind, string path, params ShellFileOperation.Outcome[] outcomes)
    {
        var runs = 0;
        var succeeded = FileOperations.Report(
            IntPtr.Zero,
            kind,
            () => outcomes[Math.Min(runs++, outcomes.Length - 1)],
            _ => { },
            [path]);
        return (succeeded, runs);
    }

    // What has anything at or beneath a folder open, each time it is looked into, the last from
    // then on, and the answers given in turn, the last from then on. Folders elsewhere, other
    // tests', have nothing open.
    sealed class StandIn : IDisposable
    {
        Func<IReadOnlyCollection<string>, IReadOnlyList<InUse.Holder>> find = InUse.Find;
        Func<IntPtr, ShellFileOperation.Kind, IReadOnlyList<string>, IReadOnlyList<InUse.Holder>, FileOperations.InUseAnswer> ask = FileOperations.AskInUse;
        Action<IReadOnlyList<BuildProcesses.Running>> end = BuildProcesses.End;

        public List<string> Asked { get; } = [];
        public List<int> Ended { get; } = [];
        public int Looked { get; private set; }

        public StandIn(string beneath, InUse.Holder[][] holders, params FileOperations.InUseAnswer[] answers)
        {
            InUse.Find = folders =>
            {
                if (!folders.Any(_ => Locations.IsWithin(_, beneath)))
                {
                    return [];
                }

                return holders[Math.Min(Looked++, holders.Length - 1)];
            };
            FileOperations.AskInUse = (_, kind, folders, found) =>
            {
                Asked.Add($"{kind} {string.Join(", ", folders.Select(Path.GetFileName))}: {InUse.Describe(found)}");
                return answers[Math.Min(Asked.Count - 1, answers.Length - 1)];
            };
            BuildProcesses.End = running => Ended.AddRange(running.Select(_ => _.Id));
        }

        public void Dispose()
        {
            InUse.Find = find;
            FileOperations.AskInUse = ask;
            BuildProcesses.End = end;
        }
    }
}
