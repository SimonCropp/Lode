/// <summary>
/// A later launch handing its folders to the running copy.
/// </summary>
public class SingleInstanceTests
{
    // A launch while the running copy is still starting up, two folders opened together, say,
    // hands over at once, rather than giving up after waiting and running beside it. What it
    // handed over is kept until the copy can open it. The mutex is the thread's that took it,
    // so everything up to letting it go happens on the one thread.
    [Test]
    public async Task HandsOverWhileTheRunningCopyStartsUp()
    {
        var name = $"Lode-Tests-{Guid.NewGuid()}";
        var opened = new List<string[]>();
        bool isFirst;
        bool secondIsFirst;
        bool handedOver;
        TimeSpan took;
        using (var running = new SingleInstance(name))
        {
            isFirst = running.IsFirst;
            running.Listen();

            using (var later = new SingleInstance(name))
            {
                secondIsFirst = later.IsFirst;
                var stopwatch = Stopwatch.StartNew();
                handedOver = later.TryHandOff([@"C:\Code\Lode", @"D:\Two Words"]);
                took = stopwatch.Elapsed;
            }

            // The window is up: what was kept is handed to it.
            var deadline = Stopwatch.StartNew();
            running.HandTo(opened.Add);
            while (opened.Count == 0 &&
                   deadline.Elapsed < TimeSpan.FromSeconds(5))
            {
                Thread.Sleep(10);
            }
        }

        await Assert.That(isFirst).IsTrue();
        await Assert.That(secondIsFirst).IsFalse();
        await Assert.That(handedOver).IsTrue();
        await Assert.That(took).IsLessThan(TimeSpan.FromSeconds(2));
        await Assert.That(opened.SelectMany(_ => _)).IsEquivalentTo(
            [@"C:\Code\Lode", @"D:\Two Words"],
            CollectionOrdering.Matching);
    }

    // A launch as the running copy exits, its windows closed and its loop ending, carries on
    // by itself: the copy says it took what was handed over only where it will open it. It
    // took the folders whenever it was still listening, and the launch quit, so a folder
    // opened just then never opened, and no Lode was left running.
    [Test]
    public async Task ALaunchAsTheRunningCopyExitsCarriesOnByItself()
    {
        var name = $"Lode-Tests-{Guid.NewGuid()}";
        var opened = new List<string[]>();
        bool handedOver;
        using (var running = new SingleInstance(name))
        {
            running.Listen();
            running.HandTo(opened.Add);
            running.StopTaking();

            using var later = new SingleInstance(name);
            handedOver = later.TryHandOff([@"C:\Code\Lode"]);
        }

        await Assert.That(handedOver).IsFalse();
        await Assert.That(opened).IsEmpty();
    }

    // Folders opened together, each a launch of its own, with the running copy's window busy:
    // each is taken as it comes, and answered once the window gets to it. One was taken at a
    // time, the next not let in until the window had answered the one before, and a launch
    // kept waiting three seconds gave up, and ran as a second Lode beside the first.
    [Test]
    public async Task LaunchesTogetherAreEachTakenWhileTheWindowIsBusy()
    {
        var name = $"Lode-Tests-{Guid.NewGuid()}";
        var opened = new ConcurrentQueue<string[]>();
        var window = new Busy();
        bool[] handedOver;
        var before = SynchronizationContext.Current;
        using (var running = new SingleInstance(name))
        {
            SynchronizationContext.SetSynchronizationContext(window);
            try
            {
                running.Listen();
                running.HandTo(opened.Enqueue);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(before);
            }

            var launches = new[] {@"C:\One", @"C:\Two"}
                .Select(
                    path => Task.Run(
                        () =>
                        {
                            using var later = new SingleInstance(name);
                            return later.TryHandOff([path]);
                        }))
                .ToList();
            Thread.Sleep(4000);
            window.Free();
            handedOver = Task.WhenAll(launches).GetAwaiter().GetResult();
        }

        await Assert.That(handedOver).IsEquivalentTo([true, true]);
        await Assert.That(opened.SelectMany(_ => _)).IsEquivalentTo([@"C:\One", @"C:\Two"]);
    }

    // A window's thread that runs nothing posted to it until it is free.
    sealed class Busy : SynchronizationContext
    {
        ManualResetEventSlim free = new();

        public void Free() =>
            free.Set();

        public override void Post(SendOrPostCallback callback, object? state) =>
            Task.Run(
                () =>
                {
                    free.Wait();
                    callback(state);
                });
    }
}
