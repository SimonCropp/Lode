/// <summary>
/// The window's collection once Lode has been behind other apps' windows a while, with timers
/// that go off only when a test says, as IdleCollectionTests has them.
/// </summary>
public class BackgroundCollectionTests
{
    // Behind another app's window: a collection once the time is up, and each time after it
    // stays there.
    [Test]
    public async Task CollectsBehindAWhile()
    {
        var timers = new IdleCollectionTests.ManualTimers();
        var collected = 0;
        using var collection = new BackgroundCollection(timers, () => BackgroundCollection.Enough, () => collected++);
        var timer = timers.Made.Single();

        collection.Activated(front: false);
        await Assert.That(timer.Due).IsEqualTo(BackgroundCollection.After);
        await Assert.That(timer.Period).IsEqualTo(BackgroundCollection.After);
        timer.GoOff();
        timer.GoOff();

        await Assert.That(collected).IsEqualTo(2);
    }

    // Each window is told Lode has gone behind: the wait starts with the first, and isn't put
    // off by the rest. The timer never goes off, so nothing is collected.
    [Test]
    public async Task TheWaitStartsWithTheFirstWindowTold()
    {
        var timers = new IdleCollectionTests.ManualTimers();
        using var collection = new BackgroundCollection(timers);
        var timer = timers.Made.Single();

        collection.Activated(front: false);
        collection.Activated(front: false);

        await Assert.That(timer.Changes).IsEqualTo(1);
    }

    // Back in front, the wait stops, and the timer going off just as Lode came back collects
    // nothing.
    [Test]
    public async Task NotOnceBackInFront()
    {
        var timers = new IdleCollectionTests.ManualTimers();
        var collected = 0;
        using var collection = new BackgroundCollection(timers, () => BackgroundCollection.Enough, () => collected++);
        var timer = timers.Made.Single();

        collection.Activated(front: false);
        collection.Activated(front: true);
        await Assert.That(timer.Due).IsEqualTo(Timeout.InfiniteTimeSpan);
        timer.GoOff();

        await Assert.That(collected).IsEqualTo(0);
    }

    // Too little allocated since the last collection for another to give much back: none, until
    // there has been enough.
    [Test]
    public async Task NotUntilEnoughHasBeenAllocated()
    {
        var timers = new IdleCollectionTests.ManualTimers();
        var collected = 0;
        var allocated = BackgroundCollection.Enough - 1;
        using var collection = new BackgroundCollection(timers, () => allocated, () => collected++);
        var timer = timers.Made.Single();

        collection.Activated(front: false);
        timer.GoOff();
        var withTooLittle = collected;
        allocated = BackgroundCollection.Enough;
        timer.GoOff();

        await Assert.That(withTooLittle).IsEqualTo(0);
        await Assert.That(collected).IsEqualTo(1);
    }
}
