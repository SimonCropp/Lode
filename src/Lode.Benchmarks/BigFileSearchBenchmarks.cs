/// <summary>
/// Find in Files searching big files, each over the 4 MB a worker keeps buffers for, and each
/// holding what is looked for, once, near its start, so each is read whole: eight of 30 MB, of
/// lines of code, each in a folder of its own with 63 small files, as many as a worker is handed
/// at a time, so each is a different worker's, as big files scattered through a code folder are.
/// What the search holds while it runs, and after, is what changes with how big files are read
/// (Peak and Held, <see cref="HeldMemory"/>), more than how long it takes. The folder is in no
/// repository, so git isn't asked what to leave out. It is made once, in the temp folder, and
/// kept for the next run.
/// </summary>
[MemoryDiagnoser]
[Config(typeof(HeldMemory.Config))]
[WarmupCount(2)]
[IterationCount(10)]
public class BigFileSearchBenchmarks
{
    const int fileCount = 8;
    const int fileSize = 30 * 1024 * 1024;

    static readonly string folder = Path.Combine(Path.GetTempPath(), "LodeBenchmarks", "BigFiles");

    string searched = "";

    [GlobalSetup]
    public void Setup()
    {
        Create();
        searched = folder;
        HeldMemory.Measure(typeof(BigFileSearchBenchmarks), nameof(Search), () => Search().GetAwaiter().GetResult());
    }

    // How many matches, so the search is used.
    [Benchmark]
    public async Task<int> Search()
    {
        var query = new FindQuery("Directory", "");
        var where = SearchWhere.Parse(query.Where, searched, [], out _)!;
        var matcher = Matcher.Create(query, out _)!;
        var found = new ConcurrentQueue<FileResult>();
        var counts = new ContentSearch.Counts();
        await ContentSearch.Run(query, where, matcher, null, _ => null, found, counts, new(), Cancel.None);
        if (counts.Matches != fileCount)
        {
            throw new($"Found {counts.Matches} in the big files, not one in each");
        }

        return counts.Matches;
    }

    static void Create()
    {
        var ready = Path.Combine(folder, "ready");
        if (File.Exists(ready))
        {
            return;
        }

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, true);
        }

        Directory.CreateDirectory(folder);
        string[] lines =
        [
            "    public static IEnumerable<string> Files(string folder) =>\r\n",
            "        Paths.EnumerateFiles(folder, \"*\", SearchOption.AllDirectories);\r\n",
            "    // What is kept of each, read once, and let go of once it is done with.\r\n",
            "    var options = new EnumerationOptions { IgnoreInaccessible = true };\r\n"
        ];
        for (var index = 0; index < fileCount; index++)
        {
            var each = Path.Combine(folder, $"Folder{index}");
            Directory.CreateDirectory(each);
            for (var small = 0; small < 63; small++)
            {
                File.WriteAllText(Path.Combine(each, $"Small{small:00}.cs"), lines[small % lines.Length]);
            }

            using var writer = new StreamWriter(Path.Combine(each, "Big.cs"));
            writer.Write("// Directory\r\n");
            var written = 0;
            var line = 0;
            while (written < fileSize)
            {
                var text = lines[line++ % lines.Length];
                writer.Write(text);
                written += text.Length;
            }
        }

        File.WriteAllText(ready, "");
    }
}
