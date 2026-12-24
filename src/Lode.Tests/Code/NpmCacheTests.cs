/// <summary>
/// Purge npm cache and where the cache is, and the npm registry's answers. npm is never run for
/// real here, which would clear this machine's cache: it is replaced with what it would say.
/// </summary>
[NotInParallel("npm")]
public class NpmCacheTests
{
    // npm cache clean --force, in the temp folder. What npm said is the details, less its
    // warning that --force turns its protections off, which is what was asked for. The summary
    // says how much the cache shrank.
    [Test]
    public async Task RunsNpmCacheCleanForce()
    {
        var run = Npm.Run;
        var find = Npm.Find;
        var measured = NpmCache.Measured;
        using var scratch = new CodeCommandsTests.Scratch();
        NpmCache.Measured = () => scratch.Root;
        ProcessStartInfo? started = null;
        Npm.Find = _ => @"C:\Program Files\nodejs\npm.cmd";
        var cached = scratch.At("_cacache", "content");
        Directory.CreateDirectory(cached);
        await File.WriteAllBytesAsync(Path.Combine(cached, "a"), new byte[1536 * 1024]);
        Npm.Run = startInfo =>
        {
            started = startInfo;
            File.Delete(Path.Combine(cached, "a"));
            return (0, "npm warn using --force Recommended protections disabled.");
        };
        try
        {
            var outcome = await NpmCache.Purge();
            var again = await NpmCache.Purge();

            await Assert.That(outcome).IsEqualTo(new(true, "Cleared 1.50 MB", ""));
            await Assert.That(again).IsEqualTo(new(true, "Cleared", ""));
            await Assert.That(started!.FileName).IsEqualTo(@"C:\Program Files\nodejs\npm.cmd");
            await Assert.That(started.ArgumentList).IsEquivalentTo(["cache", "clean", "--force"], CollectionOrdering.Matching);
            await Assert.That(started.WorkingDirectory).IsEqualTo(Path.GetTempPath());
            await Assert.That(started.CreateNoWindow).IsTrue();
        }
        finally
        {
            Npm.Run = run;
            Npm.Find = find;
            NpmCache.Measured = measured;
        }
    }

    // Without npm, it says to install Node.js; a clean that fails says what npm said.
    [Test]
    public async Task Failures()
    {
        var run = Npm.Run;
        var find = Npm.Find;
        var measured = NpmCache.Measured;
        using var scratch = new CodeCommandsTests.Scratch();
        NpmCache.Measured = () => scratch.Root;
        try
        {
            Npm.Find = _ => null;
            var missing = await NpmCache.Purge();
            Npm.Find = _ => @"C:\Program Files\nodejs\npm.cmd";
            Npm.Run = _ => (1, "npm warn using --force Recommended protections disabled.\r\nnpm error code EBUSY\r\nnpm error syscall rmdir");
            var failed = await NpmCache.Purge();

            await Assert.That(missing).IsEqualTo(new(false, "Failed", "npm isn't installed. Install Node.js from https://nodejs.org."));
            await Assert.That(failed).IsEqualTo(new(false, "Failed", "npm error code EBUSY\nnpm error syscall rmdir"));
        }
        finally
        {
            Npm.Run = run;
            Npm.Find = find;
            NpmCache.Measured = measured;
        }
    }

    // npm that can't be started, deleted since it was found say, fails saying why, and lets an
    // update or another purge go ahead after it.
    [Test]
    public async Task NpmThatCanNotBeStartedSaysWhy()
    {
        var run = Npm.Run;
        var find = Npm.Find;
        var measured = NpmCache.Measured;
        using var scratch = new CodeCommandsTests.Scratch();
        NpmCache.Measured = () => scratch.Root;
        Npm.Find = _ => @"C:\Program Files\nodejs\npm.cmd";
        Npm.Run = _ => throw new System.ComponentModel.Win32Exception(2, "The system cannot find the file specified.");
        try
        {
            var outcome = await NpmCache.Purge();

            await Assert.That(outcome).IsEqualTo(new(false, "Failed", "The system cannot find the file specified."));
            await Assert.That(NpmUpdate.Gate.CurrentCount).IsEqualTo(1);
        }
        finally
        {
            Npm.Run = run;
            Npm.Find = find;
            NpmCache.Measured = measured;
        }
    }

    // An update installs from the cache, so the purge waits for it to finish, saying so.
    [Test]
    public async Task WaitsForAnUpdate()
    {
        var run = Npm.Run;
        var find = Npm.Find;
        var measured = NpmCache.Measured;
        using var scratch = new CodeCommandsTests.Scratch();
        NpmCache.Measured = () => scratch.Root;
        var ran = false;
        var reports = new List<string>();
        Npm.Find = _ => @"C:\Program Files\nodejs\npm.cmd";
        Npm.Run = _ =>
        {
            ran = true;
            return (0, "");
        };
        try
        {
            Task<ActionLog.Outcome> purging;
            await NpmUpdate.Gate.WaitAsync();
            try
            {
                purging = NpmCache.Purge(new Reports(reports));
                await Task.Delay(100);

                await Assert.That(ran).IsFalse();
                await Assert.That(reports).IsEquivalentTo(["Waiting for Update npm packages to finish"]);
            }
            finally
            {
                NpmUpdate.Gate.Release();
            }

            var outcome = await purging;

            await Assert.That(ran).IsTrue();
            await Assert.That(outcome.Summary).IsEqualTo("Cleared");
        }
        finally
        {
            Npm.Run = run;
            Npm.Find = find;
            NpmCache.Measured = measured;
        }
    }

    // The cache line of an .npmrc, the last one, past comments.
    [Test]
    public async Task TheCacheInAnNpmrc()
    {
        await Assert.That(NpmCache.FromNpmrc(["registry=https://registry.npmjs.org/", "; cache=C:\\old", "cache = D:\\npm-cache", "cache=\"E:\\npm cache\""])).IsEqualTo(@"E:\npm cache");
        await Assert.That(NpmCache.FromNpmrc(["# cache=C:\\old", "save-exact=true"])).IsNull();
    }

    // Where the cache is: the environment's npm_config_cache, then the cache line of the user's
    // .npmrc, then npm's own default. An empty npm_config_cache, an .npmrc with no cache line,
    // and one that can't be read, being open elsewhere say, are each passed over.
    [Test]
    public async Task WhereTheCacheIs()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var withCache = scratch.At("withCache");
        Directory.CreateDirectory(withCache);
        await File.WriteAllTextAsync(Path.Combine(withCache, ".npmrc"), "cache=D:\\npm-cache");
        var withoutCache = scratch.At("withoutCache");
        Directory.CreateDirectory(withoutCache);
        await File.WriteAllTextAsync(Path.Combine(withoutCache, ".npmrc"), "save-exact=true");
        var unreadable = scratch.At("unreadable");
        Directory.CreateDirectory(unreadable);
        var locked = Path.Combine(unreadable, ".npmrc");
        await File.WriteAllTextAsync(locked, "cache=D:\\npm-cache");
        var none = scratch.At("none");
        Directory.CreateDirectory(none);
        var local = scratch.At("local");
        (string Where, string? Environment, string Profile)[] places =
        [
            ("npm_config_cache set", @"E:\from-environment", withCache),
            ("npm_config_cache empty, an .npmrc with a cache line", "", withCache),
            ("an .npmrc with a cache line", null, withCache),
            ("an .npmrc with no cache line", null, withoutCache),
            ("no .npmrc", null, none)
        ];
        var folders = places.ToDictionary(_ => _.Where, _ => NpmCache.Folder(_.Environment, _.Profile, local));
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            folders["an .npmrc that can't be read"] = NpmCache.Folder(null, unreadable, local);
        }

        await Verify(folders)
            .DontSortDictionaries()
            .ScrubLinesWithReplace(scratch.Scrub)
            .Snapshot(
                """
                {
                  npm_config_cache set: E:\from-environment,
                  npm_config_cache empty, an .npmrc with a cache line: D:\npm-cache,
                  an .npmrc with a cache line: D:\npm-cache,
                  an .npmrc with no cache line: {Code}\local\npm-cache,
                  no .npmrc: {Code}\local\npm-cache,
                  an .npmrc that can't be read: {Code}\local\npm-cache
                }
                """);
    }

    // A scoped package's slash is escaped, as npm asks for it, and the answer is its latest tag.
    [Test]
    public async Task TheRegistrysLatestTag()
    {
        using var document = JsonDocument.Parse("""{"name": "react", "dist-tags": {"latest": "19.1.0", "next": "19.2.0-canary.1"}}""");
        using var none = JsonDocument.Parse("""{"name": "react"}""");
        using var list = JsonDocument.Parse("""["not", "a", "package"]""");
        string[] packages = ["@types/node", "react"];

        // What answers for a registry may send something that is no package's document: asked
        // for its dist-tags, a list threw.
        await Assert.That(NpmRegistry.Latest(list)).IsNull();

        await Verify(
                new
                {
                    urls = packages.ToDictionary(_ => _, NpmRegistry.Url),
                    latest = NpmRegistry.Latest(document),
                    latestWithNoTags = NpmRegistry.Latest(none) ?? "(none)"
                })
            .Snapshot(
                """
                {
                  urls: {
                    @types/node: https://registry.npmjs.org/@types%2fnode,
                    react: https://registry.npmjs.org/react
                  },
                  latest: 19.1.0,
                  latestWithNoTags: (none)
                }
                """);
    }

    sealed class Reports(List<string> lines) : IProgress<string>
    {
        public void Report(string value) =>
            lines.Add(value);
    }
}
