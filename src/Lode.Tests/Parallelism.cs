using TUnit.Core.Enums;

// TUnit gives every test, keyed or not, one of a fixed number of slots, twice the processors.
// A window test takes the windows key and only then queues for a slot, behind the parallel
// tests, which hold theirs for as long as they run, so the windows lane, which takes as long as
// the whole run, sat waiting between its tests while they ran. The slots are made too many to
// run out, and the tests outside the windows lane take turns at half as many as there are
// processors. Most of them run git, over and over, and with four times as many at once each took
// four times as long, so they were done no sooner, and the windows lane was held up meanwhile.
[assembly: OutsideTheWindowsLane]

static class Parallelism
{
    // More than there will be tests: a test waiting for its turn holds a slot meanwhile.
    [Before(TestDiscovery)]
    public static void EnoughSlots(BeforeTestDiscoveryContext context) =>
        context.Settings.Parallelism.MaximumParallelTests = 100_000;
}

[AttributeUsage(AttributeTargets.Assembly)]
sealed class OutsideTheWindowsLaneAttribute : Attribute, ITestRegisteredEventReceiver
{
    public ValueTask OnTestRegistered(TestRegisteredContext context)
    {
        var inLane = context.TestDetails
            .GetAttributes<NotInParallelAttribute>()
            .Any(_ => _.ConstraintKeys.Contains("windows"));
        if (!inLane)
        {
            context.SetParallelLimiter(new Turns());
        }

        return default;
    }

    sealed class Turns : IParallelLimit
    {
        public int Limit { get; } = Math.Max(4, Environment.ProcessorCount / 2);
    }
}

/// <summary>
/// For window tests that run git: last of the windows lane, once the tests outside it are done.
/// Run beside them, all running git too, each git took several times as long, every other window
/// test waiting meanwhile. The windows lane takes longer than the rest, so it has a stretch to
/// itself at its end, where these go.
/// </summary>
sealed class LastInTheWindowsLaneAttribute() :
    ExecutionPriorityAttribute(Priority.Low);
