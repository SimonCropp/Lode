/// <summary>
/// Git Purge, over a repository made for the test: what git doesn't track found by the git
/// installed, asked about, and moved to the Trash or deleted for good, with what the settings
/// keep left where it is.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class PurgeTests
{
    [Test]
    public async Task PurgeAsksThenMovesWhatGitDoesNotTrackToTheTrash()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).IsEqualTo("ask: Git Purge");
        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Move to Trash | Delete Permanently | Cancel"]);
        await Assert.That(window.Head.Messages[0].Replace("\r\n", "\n")).IsEqualTo(
            """
                Delete 3 items, 18 bytes, that git doesn't track, ignored ones included, in work?

                    notes.txt
                    bin/
                    obj/

                Kept, as set in Settings: .env .env.* .vs/ .idea/ *.user
                """.Replace("\r\n", "\n"));
        await Assert.That(window.Head.Log.Skip(1).Order()).IsEquivalentTo(["trash: bin", "trash: notes.txt", "trash: obj"]);
        await Assert.That(await repo.Git("status", "--porcelain", "--ignored")).IsEqualTo("!! .env");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("3 items moved to the Trash");
        await Assert.That(window.Status).IsEqualTo("Git purge done");
    }

    [Test]
    public async Task DeletePermanentlyDeletesOutright()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Git Purge"]);
        await Assert.That(repo.Has("bin/app.dll")).IsFalse();
        await Assert.That(repo.Has("notes.txt")).IsFalse();
        await Assert.That(repo.Has(".env")).IsTrue();
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("3 items deleted");
    }

    [Test]
    public async Task CancelLeavesEverythingWhereItIs()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);
        window.Head.AskAnswers.Enqueue(2);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(repo.Has("bin/app.dll")).IsTrue();
        await Assert.That(repo.Has("notes.txt")).IsTrue();
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("Cancelled");
    }

    [Test]
    public async Task WhereTheSettingsPreferItDeletingForGoodIsOfferedFirst()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);
        window.Settings.PurgePermanently = true;

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(window.Head.Buttons).IsEquivalentTo(["Delete Permanently | Move to Trash | Cancel"]);
        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Git Purge"]);
        await Assert.That(repo.Has("notes.txt")).IsFalse();
    }

    [Test]
    public async Task WhatTheSettingsKeepIsLeft()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);
        window.Settings.PurgeKeeps = ["*.txt"];

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(repo.Has("notes.txt")).IsTrue();
        await Assert.That(repo.Has(".env")).IsFalse();
        await Assert.That(window.Head.Messages[0]).Contains("Kept, as set in Settings: *.txt");
    }

    [Test]
    public async Task WithNothingUntrackedNothingIsAsked()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("Nothing to purge");
    }

    [Test]
    public async Task InAFolderOfTheRepositoryOnlyThatFolderIsPurged()
    {
        using var window = TestWindow.Open();
        var repo = await Untracked(window);
        await repo.Write("src/obj/cache.bin", "cache");
        window.Run(Browser.Command.Refresh);
        window.Click("src", clicks: 2);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(repo.Has("src/obj/cache.bin")).IsFalse();
        await Assert.That(repo.Has("notes.txt")).IsTrue();
        await Assert.That(repo.Has("bin/app.dll")).IsTrue();
    }

    [Test]
    public async Task OutsideARepositoryItSaysThereIsNoneToPurge()
    {
        using var window = TestWindow.Open();
        window.ReadTheLog();
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.Purge);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: No git repositories in “docs”"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task InAFolderOfRepositoriesEveryOneIsPurged()
    {
        using var window = TestWindow.Open();
        var one = await TestRepo.Under(window, "code", "one");
        var two = await TestRepo.Under(window, "code", "two");
        await one.Write("stray.txt", "one");
        await two.Write("stray.txt", "two");
        window.Settings.CodeDirectory = Path.Combine(window.Root, "code");
        window.Browser.Open([Path.Combine(window.Root, "code")]);

        window.Run(Browser.Command.Purge);
        await window.GitDone();

        await Assert.That(window.Head.Messages[0]).StartsWith("Delete 2 items, 6 bytes, that git doesn't track, ignored ones included, in 2 repositories");
        await Assert.That(one.Has("stray.txt")).IsFalse();
        await Assert.That(two.Has("stray.txt")).IsFalse();
    }

    // Build output git ignores, a stray file it doesn't track, and a .env, which is kept.
    static async Task<TestRepo> Untracked(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Commit(".gitignore", "bin/\nobj/\n.env\n", "Ignore build output");
        await repo.Commit("src/app.cs", "class App;", "Add the app");
        await repo.Write("bin/app.dll", "binary");
        await repo.Write("obj/app.pdb", "symbols");
        await repo.Write("notes.txt", "notes");
        await repo.Write(".env", "SECRET=1");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
