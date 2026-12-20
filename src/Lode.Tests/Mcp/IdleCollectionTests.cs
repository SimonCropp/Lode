using ModelContextProtocol.Protocol;

/// <summary>
/// The MCP server's collection once it has had no call running for a while, with timers that go
/// off only when a test says, so no test waits for one.
/// </summary>
public class IdleCollectionTests
{
    internal sealed class ManualTimers : TimeProvider
    {
        public List<ManualTimer> Made { get; } = [];

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(callback, state, dueTime, period);
            Made.Add(timer);
            return timer;
        }
    }

    // Says what it was last set to, and how many times it was, and goes off when told, as if
    // that time were up.
    internal sealed class ManualTimer(TimerCallback callback, object? state, TimeSpan due, TimeSpan period) : ITimer
    {
        public TimeSpan Due { get; private set; } = due;
        public TimeSpan Period { get; private set; } = period;
        public int Changes { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = dueTime;
            Period = period;
            Changes++;
            return true;
        }

        public void GoOff() =>
            callback(state);

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() =>
            default;
    }

    [Test]
    public async Task CollectsOnceQuietAfterACall()
    {
        var timers = new ManualTimers();
        var collected = 0;
        using var idle = new IdleCollection(timers, () => collected++);
        var timer = timers.Made.Single();

        idle.Started();
        await Assert.That(timer.Due).IsEqualTo(Timeout.InfiniteTimeSpan);
        idle.Finished();
        await Assert.That(timer.Due).IsEqualTo(IdleCollection.Quiet);
        timer.GoOff();

        await Assert.That(collected).IsEqualTo(1);
    }

    // Two calls at once: the wait starts once both are done.
    [Test]
    public async Task WaitsForEveryCallRunning()
    {
        var timers = new ManualTimers();
        using var idle = new IdleCollection(timers, () => { });
        var timer = timers.Made.Single();

        idle.Started();
        idle.Started();
        idle.Finished();
        await Assert.That(timer.Due).IsEqualTo(Timeout.InfiniteTimeSpan);
        idle.Finished();

        await Assert.That(timer.Due).IsEqualTo(IdleCollection.Quiet);
    }

    // A call begun just as the time was up, the timer already going off: no collection under
    // it, and the wait starts again once it is done.
    [Test]
    public async Task NotUnderACallBegunAsTheTimeRanOut()
    {
        var timers = new ManualTimers();
        var collected = 0;
        using var idle = new IdleCollection(timers, () => collected++);
        var timer = timers.Made.Single();

        idle.Started();
        idle.Finished();
        idle.Started();
        timer.GoOff();
        await Assert.That(collected).IsEqualTo(0);
        idle.Finished();

        await Assert.That(timer.Due).IsEqualTo(IdleCollection.Quiet);
    }

    // The server as built for an assistant, over pipes of its own: a call through it starts
    // the wait.
    [Test]
    public async Task ACallThroughTheServerStartsTheWait()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);
        using var timeout = new CancelSource(TimeSpan.FromMinutes(1));
        var timers = new ManualTimers();
        var toServer = new Pipe();
        var fromServer = new Pipe();
        using var host = McpHost.Build(
            new(() => new(), timers),
            _ => _.WithStreamServerTransport(toServer.Reader.AsStream(), fromServer.Writer.AsStream()));
        await host.StartAsync(timeout.Token);

        await using (var client = await McpClient.CreateAsync(new StreamClientTransport(toServer.Writer.AsStream(), fromServer.Reader.AsStream()), cancellationToken: timeout.Token))
        {
            var listed = await client.CallToolAsync(
                "list_repositories",
                new Dictionary<string, object?>
                {
                    ["folder"] = repo
                },
                cancellationToken: timeout.Token);
            await Assert.That(listed.IsError).IsNotEqualTo(true);
        }

        await Assert.That(timers.Made.Single().Due).IsEqualTo(IdleCollection.Quiet);
        await host.StopAsync(timeout.Token);
    }
}
