/// <summary>
/// Lode.app, the app Lode makes of itself on a Mac: a copy of its head, with what it says of
/// itself to macOS, and how the lode command starts Lode through it. All of it is files and
/// command lines, so it is made, and looked at, on whichever system the tests run on.
/// </summary>
public class AppBundleTests
{
    // A head as a tool's store has one, and where the app made of it goes.
    sealed class Scratch : IDisposable
    {
        public string Root { get; }

        public string Head => Path.Combine(Root, "store", "heads", "osx-arm64");

        public AppBundle App => new(Path.Combine(Root, "Applications", "Lode.app"));

        public Scratch([CallerMemberName] string member = "")
        {
            Root = Path.Combine(Path.GetTempPath(), "LodeMacTests", $"AppBundleTests.{member}");
            if (Directory.Exists(Root))
            {
                Directory.Delete(Root, true);
            }

            Write(Head, "Lode", "program");
            Write(Head, "Lode.dll", "assembly");
            Write(Path.Combine(Head, "runtimes", "osx-arm64", "native"), "liblode_ui.dylib", "renderer");
        }

        public static void Write(string folder, string name, string text)
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name), text);
        }

        public string In(params string[] parts) =>
            Path.Combine([App.Location, .. parts]);

        public void Dispose() =>
            Directory.Delete(Root, true);
    }

    static AppBundle.Setup Setup(params string[] schemes) =>
        new(
            "1.2.3-beta.1",
            schemes,
            new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["DOTNET_ROOT"] = "/usr/local/share/dotnet",
                ["Lode_Shim"] = "/Users/alex/.dotnet/tools/lode",
                ["PATH"] = "/opt/homebrew/bin:/usr/bin:/bin"
            });

    [Test]
    public async Task TheAppIsACopyOfTheHeadWithAnIconAndANote()
    {
        using var scratch = new Scratch();
        var app = scratch.App;

        var problem = app.Make(scratch.Head, Setup());

        await Assert.That(problem).IsNull();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "MacOS", "Lode"))).IsEqualTo("program");
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "MacOS", "Lode.dll"))).IsEqualTo("assembly");

        // Where the head has it, which is where it is looked for.
        await Assert.That(File.Exists(scratch.In("Contents", "MacOS", "runtimes", "osx-arm64", "native", "liblode_ui.dylib"))).IsTrue();
        await Assert.That(File.Exists(scratch.In("Contents", "Resources", "Lode.icns"))).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "PkgInfo"))).IsEqualTo("APPL????");
        await Assert.That(app.IsLodes).IsTrue();
        await Assert.That(app.SourceHead()).IsEqualTo(scratch.Head);
        await Assert.That(app.IsCurrent(scratch.Head, Setup())).IsTrue();

        // Nothing of the making is left in it.
        await Assert.That(Directory.Exists(scratch.In("Contents.new"))).IsFalse();
        await Assert.That(Directory.Exists(scratch.In("Contents.old"))).IsFalse();
    }

    // The links it has been asked to take, the folders it can always be handed, and what it is
    // started with, which the Dock has none of.
    [Test]
    public Task WhatTheAppSaysOfItself() =>
        Verify(AppBundle.InfoPlist(Setup("git-client", "x-github-client")));

    // An app that says it opens a kind of link is handed it where nothing else does, asked or
    // not: it says so only once asked to take them. A folder it can always be handed, as an
    // alternative, which leaves Finder what opens one.
    [Test]
    public async Task ItSaysItOpensNoLinksUntilAskedTo()
    {
        var plist = AppBundle.InfoPlist(Setup());

        await Assert.That(plist).DoesNotContain("CFBundleURLTypes");
        await Assert.That(plist).Contains("<string>public.folder</string>");
        await Assert.That(plist).Contains("<string>Alternate</string>");
    }

    [Test]
    public async Task WhatWouldBreakTheFileIsEscaped()
    {
        var setup = new AppBundle.Setup(
            "1.0.0",
            [],
            new Dictionary<string, string>
            {
                ["PATH"] = "/Users/a&b/<bin>"
            });

        await Assert.That(AppBundle.InfoPlist(setup)).Contains("<string>/Users/a&amp;b/&lt;bin&gt;</string>");
    }

    [Test]
    public async Task ALodeAppThatLodeDidNotMakeIsLeftAsItIs()
    {
        using var scratch = new Scratch();
        Scratch.Write(scratch.In("Contents"), "Info.plist", "another's");

        var problem = scratch.App.Make(scratch.Head, Setup());
        var removed = scratch.App.Remove();

        await Assert.That(problem).IsNotNull();
        await Assert.That(removed).IsNull();
        await Assert.That(scratch.App.IsLodes).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "Info.plist"))).IsEqualTo("another's");
    }

    // A tool updated: the store has another head, with other files in it.
    [Test]
    public async Task TheHeadIsCopiedAgainOnceItHasChanged()
    {
        using var scratch = new Scratch();
        var app = scratch.App;
        Scratch.Write(scratch.Head, "Old.dll", "gone from the next version");
        app.Make(scratch.Head, Setup());

        File.Delete(Path.Combine(scratch.Head, "Old.dll"));
        Scratch.Write(scratch.Head, "Lode.dll", "a newer assembly");
        var current = app.IsCurrent(scratch.Head, Setup());
        var problem = app.Refresh(scratch.Head, Setup());

        await Assert.That(current).IsFalse();
        await Assert.That(problem).IsNull();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "MacOS", "Lode.dll"))).IsEqualTo("a newer assembly");
        await Assert.That(File.Exists(scratch.In("Contents", "MacOS", "Old.dll"))).IsFalse();
        await Assert.That(app.IsCurrent(scratch.Head, Setup())).IsTrue();
    }

    // A link taken or given back, or a terminal with another PATH: the head is not copied again.
    [Test]
    public async Task OnlyWhatItSaysIsWrittenWhileTheHeadIsTheSame()
    {
        using var scratch = new Scratch();
        var app = scratch.App;
        app.Make(scratch.Head, Setup());
        Scratch.Write(scratch.In("Contents", "MacOS"), "marker", "still here");

        var current = app.IsCurrent(scratch.Head, Setup("git-client"));
        var problem = app.Refresh(scratch.Head, Setup("git-client"));

        await Assert.That(current).IsFalse();
        await Assert.That(problem).IsNull();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "Info.plist"))).Contains("<string>git-client</string>");
        await Assert.That(File.Exists(scratch.In("Contents", "MacOS", "marker"))).IsTrue();
        await Assert.That(app.IsCurrent(scratch.Head, Setup("git-client"))).IsTrue();
    }

    [Test]
    public async Task WithNoProgramInTheHeadNothingIsMadeAndTheAppStaysAsItWas()
    {
        using var scratch = new Scratch();
        var app = scratch.App;
        app.Make(scratch.Head, Setup());
        var empty = Path.Combine(scratch.Root, "empty");
        Directory.CreateDirectory(empty);

        var problem = app.Make(empty, Setup());

        await Assert.That(problem).IsNotNull();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "MacOS", "Lode"))).IsEqualTo("program");
        await Assert.That(app.IsCurrent(scratch.Head, Setup())).IsTrue();
    }

    [Test]
    public async Task RemovingDeletesTheAppLodeMade()
    {
        using var scratch = new Scratch();
        var app = scratch.App;
        app.Make(scratch.Head, Setup());

        var problem = app.Remove();

        await Assert.That(problem).IsNull();
        await Assert.That(Directory.Exists(app.Location)).IsFalse();
    }

    // The file's own name and length, then the picture under the name of its size, 512 by 512.
    [Test]
    public async Task TheIconFileHoldsThePictureUnderItsSize()
    {
        byte[] png = [1, 2, 3, 4, 5];

        var icns = AppBundle.Icns(png);

        await Assert.That(Encoding.ASCII.GetString(icns, 0, 4)).IsEqualTo("icns");
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(4))).IsEqualTo((uint) icns.Length);
        await Assert.That(Encoding.ASCII.GetString(icns, 8, 4)).IsEqualTo("ic09");
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(12))).IsEqualTo(13u);
        await Assert.That(icns[16..]).IsEquivalentTo(png);
    }

    [Test]
    public async Task TheIconInTheAppIsLodes()
    {
        using var scratch = new Scratch();
        scratch.App.Make(scratch.Head, Setup());

        var icns = await File.ReadAllBytesAsync(scratch.In("Contents", "Resources", "Lode.icns"));

        // A PNG, after the two headers.
        await Assert.That(icns[16..24]).IsEquivalentTo(new byte[]
        {
            0x89,
            0x50,
            0x4E,
            0x47,
            0x0D,
            0x0A,
            0x1A,
            0x0A
        });
    }

    [Test]
    public async Task AnAppIsKnownByWhereItsProgramsAre()
    {
        var programs = Path.Combine("Users", "alex", "Applications", "Lode.app", "Contents", "MacOS");

        await Assert.That(AppBundle.Containing(programs)?.Location).IsEqualTo(Path.Combine("Users", "alex", "Applications", "Lode.app"));
        await Assert.That(AppBundle.Containing(programs + Path.DirectorySeparatorChar)?.Location).IsEqualTo(Path.Combine("Users", "alex", "Applications", "Lode.app"));

        // A tool's head, and a build's.
        await Assert.That(AppBundle.Containing(Path.Combine("Users", "alex", ".dotnet", "tools", ".store", "lode", "heads", "osx-arm64"))).IsNull();
        await Assert.That(AppBundle.Containing(Path.Combine("Code", "Lode", "Contents", "MacOS"))).IsNull();
    }

    [Test]
    public async Task WithNoAppTheHeadIsStartedAsItWas()
    {
        using var scratch = new Scratch();
        var started = new List<ProcessStartInfo>();

        var through = AppStart.ThroughApp(scratch.App, Path.Combine(scratch.Head, "Lode"), CommandLine.Parse([]), [], null, Start(started));

        await Assert.That(through).IsFalse();
        await Assert.That(started).IsEmpty();
        await Assert.That(Directory.Exists(scratch.App.Location)).IsFalse();
    }

    // What it is to open goes as the arguments of the app's program, a folder as its full path.
    [Test]
    public async Task WithAnAppLodeIsStartedThroughIt()
    {
        using var scratch = new Scratch();
        scratch.App.Make(scratch.Head, Setup());
        var started = new List<ProcessStartInfo>();
        var folder = Path.Combine(scratch.Root, "code");
        var link = "x-github-client://openRepo/https://github.com/SimonCropp/Lode";

        var through = AppStart.ThroughApp(scratch.App, Path.Combine(scratch.Head, "Lode"), CommandLine.Parse([folder, link]), [], null, Start(started));

        await Assert.That(through).IsTrue();
        await Assert.That(started[0].FileName).IsEqualTo("/usr/bin/open");
        await Assert.That(started[0].ArgumentList).IsEquivalentTo(["-n", "-a", scratch.App.Location, "--args", folder, link]);
    }

    [Test]
    public async Task WithNothingToOpenTheAppIsStartedWithNoArguments()
    {
        using var scratch = new Scratch();
        scratch.App.Make(scratch.Head, Setup());
        var started = new List<ProcessStartInfo>();

        AppStart.ThroughApp(scratch.App, Path.Combine(scratch.Head, "Lode"), CommandLine.Parse([]), [], null, Start(started));

        await Assert.That(started[0].ArgumentList).IsEquivalentTo(["-n", "-a", scratch.App.Location]);
    }

    // The tool updated since the app was made: the launch that finds it so makes it a copy of
    // the head the tool now has, and one that says it opens the links taken.
    [Test]
    public async Task AnAppOfAnOlderHeadIsMadeAgainBeforeItIsStarted()
    {
        using var scratch = new Scratch();
        scratch.App.Make(scratch.Head, Setup());
        Scratch.Write(scratch.Head, "Lode.dll", "a newer assembly");
        var started = new List<ProcessStartInfo>();

        var through = AppStart.ThroughApp(scratch.App, Path.Combine(scratch.Head, "Lode"), CommandLine.Parse([]), ["git-client"], null, Start(started));

        await Assert.That(through).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "MacOS", "Lode.dll"))).IsEqualTo("a newer assembly");
        await Assert.That(await File.ReadAllTextAsync(scratch.In("Contents", "Info.plist"))).Contains("<string>git-client</string>");
    }

    // Started from the Dock after an update made in a terminal: the head it is a copy of has
    // gone from the store, and the tool's command is there to start the new one.
    [Test]
    public async Task AnAppWhoseHeadHasGoneIsSuperseded()
    {
        using var scratch = new Scratch();
        scratch.App.Make(scratch.Head, Setup());
        var shim = Path.Combine(scratch.Root, "lode");
        await File.WriteAllTextAsync(shim, "shim");

        var whileThere = AppStart.IsSuperseded(scratch.App, shim);
        Directory.Delete(scratch.Head, true);
        var onceGone = AppStart.IsSuperseded(scratch.App, shim);

        // The tool removed too: the app carries on as the copy it is.
        File.Delete(shim);
        var withNoTool = AppStart.IsSuperseded(scratch.App, shim);

        await Assert.That(whileThere).IsFalse();
        await Assert.That(onceGone).IsTrue();
        await Assert.That(withNoTool).IsFalse();
        await Assert.That(AppStart.IsSuperseded(scratch.App, null)).IsFalse();
    }

    [Test]
    public async Task TheShellWaitsForLodeToGoThenDoesWhatItWasLeft()
    {
        var info = AppStart.AfterExit(4321, AppStart.OpenCommand("/Users/alex/Applications/Lode.app"));

        await Assert.That(info.FileName).IsEqualTo("/bin/sh");
        await Assert.That(info.ArgumentList[1]).IsEqualTo("trap '' HUP; waited=0; while kill -0 4321 2>/dev/null && [ $waited -lt 300 ]; do sleep 0.1; waited=$((waited + 1)); done; /usr/bin/open -n -a '/Users/alex/Applications/Lode.app'");
    }

    // A path with a quote in it is still one word of the shell's, and only an app is ever deleted.
    [Test]
    public async Task TheAppIsRemovedAsOneWordAndNothingButAnAppIs()
    {
        var removal = AppStart.RemoveCommand("/Users/o'neil/Applications/Lode.app", "/Users/o'neil/.dotnet/tools/lode");
        var withNoTool = AppStart.RemoveCommand("/Users/alex/Applications/Lode.app", null);

        await Assert.That(removal).IsEqualTo(@"rm -rf '/Users/o'\''neil/Applications/Lode.app'; nohup '/Users/o'\''neil/.dotnet/tools/lode' >/dev/null 2>&1 </dev/null &");
        await Assert.That(withNoTool).IsEqualTo("rm -rf '/Users/alex/Applications/Lode.app'");
        await Assert.That(() => AppStart.RemoveCommand("/Users/alex", null)).Throws<ArgumentException>();
    }

    static Func<ProcessStartInfo, bool> Start(List<ProcessStartInfo> started) =>
        info =>
        {
            started.Add(info);
            return true;
        };
}
