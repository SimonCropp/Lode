using System.Collections.Concurrent;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;

/// <summary>
/// What a benchmark's work holds, beside what it allocates, which is all BenchmarkDotNet's own
/// memory columns count. Peak is the most the GC heap grew by while it ran, garbage not yet
/// collected too, sampled every millisecond; Held is what it still held once done, after a full
/// collection. Measured once, before timing, the first time the work runs in the process, by
/// <see cref="Measure"/>, which a benchmark's setup calls, naming its own class, as what runs it
/// is made from it: it all runs in process, so the columns read what setup measured. Run a benchmark using them on its own, as what an earlier one left
/// held, a pool's buffers say, is then already there, and not counted.
/// </summary>
static class HeldMemory
{
    static ConcurrentDictionary<string, (long Peak, long Held)> measured = new();

    public static void Measure(Type benchmark, string method, Action work)
    {
        var before = GC.GetTotalMemory(true);
        var peak = before;
        var done = false;
        var sampler = new Thread(() =>
        {
            while (!Volatile.Read(ref done))
            {
                peak = Math.Max(peak, GC.GetTotalMemory(false));
                Thread.Sleep(1);
            }
        })
        {
            IsBackground = true
        };
        sampler.Start();
        work();
        Volatile.Write(ref done, true);
        sampler.Join();
        peak = Math.Max(peak, GC.GetTotalMemory(false));
        var held = GC.GetTotalMemory(true) - before;
        measured[Key(benchmark.Name, method)] = (peak - before, held);
    }

    static string Key(string type, string method) =>
        $"{type}.{method}";

    public sealed class Config : ManualConfig
    {
        public Config() =>
            AddColumn(
                new Column("Peak", "Most the GC heap grew by while the work first ran, uncollected garbage too", _ => _.Peak),
                new Column("Held", "What the work still held once it first ran, after a full collection", _ => _.Held));
    }

    sealed class Column(string name, string legend, Func<(long Peak, long Held), long> value) : IColumn
    {
        public string Id => $"{nameof(HeldMemory)}.{name}";
        public string ColumnName => name;
        public bool AlwaysShow => true;
        public ColumnCategory Category => ColumnCategory.Metric;
        public int PriorityInCategory => 0;
        public bool IsNumeric => true;
        public UnitType UnitType => UnitType.Size;
        public string Legend => legend;

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase) =>
            GetValue(summary, benchmarkCase, SummaryStyle.Default);

        public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
        {
            var descriptor = benchmarkCase.Descriptor;
            if (!measured.TryGetValue(Key(descriptor.Type.Name, descriptor.WorkloadMethod.Name), out var found))
            {
                return "-";
            }

            return $"{value(found) / 1024.0 / 1024.0:N1} MB";
        }

        public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) =>
            false;

        public bool IsAvailable(Summary summary) =>
            true;
    }
}
