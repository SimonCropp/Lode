/// <summary>
/// Config read in process as git reads it, git config itself the oracle: what each file says,
/// what it includes, and what the environment adds.
/// </summary>
public class GitConfigTests
{
    // The user's config and the repository's, as GIT_CONFIG_GLOBAL and the git folder name them,
    // the system's left out, then keys the environment gives, all in the order git lists them.
    static Dictionary<string, string> Environment(string global, params (string Key, string Value)[] keys)
    {
        var environment = new Dictionary<string, string>
        {
            ["GIT_CONFIG_NOSYSTEM"] = "1",
            ["GIT_CONFIG_GLOBAL"] = global,
            ["GIT_CONFIG_COUNT"] = keys.Length.ToString(CultureInfo.InvariantCulture)
        };
        for (var index = 0; index < keys.Length; index++)
        {
            environment[$"GIT_CONFIG_KEY_{index}"] = keys[index].Key;
            environment[$"GIT_CONFIG_VALUE_{index}"] = keys[index].Value;
        }

        return environment;
    }

    static GitConfig Read(string repo, Dictionary<string, string> environment, string? branch = "main")
    {
        var gitDir = Path.Combine(repo, ".git");
        return GitConfig.Read(gitDir, gitDir, branch, environment.GetValueOrDefault);
    }

    // git config --list -z: each key, then a line break and its value where it has one, then a
    // NUL.
    static List<string> GitList(string repo, Dictionary<string, string> environment)
    {
        var result = GitRun.Run(repo, environment, null, "config", "--list", "--includes", "-z");
        if (!result.Succeeded)
        {
            throw new($"git config --list failed: {result.Error}");
        }

        // A value may have line breaks of its own: only the first follows the key.
        return result.Output
            .Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Select(_ => string.Join('=', _.Split('\n', 2)))
            .ToList();
    }

    static List<string> Listed(GitConfig config) =>
        config
            .List()
            .Select(Line)
            .ToList();

    static string Line((string Key, string? Value) entry)
    {
        if (entry.Value == null)
        {
            return entry.Key;
        }

        return $"{entry.Key}={entry.Value}";
    }

    // Comments, sections old and new, a key on its section's line, subsections with quotes and
    // backslashes, values quoted, escaped, carried onto the next line, with comments after and
    // whitespace before, between and after, keys without values, CRLF lines and a BOM, a key set
    // twice, an include beside it and one by ~ that isn't there, and a backslash at the very end,
    // which goes on to nothing.
    [Test]
    public async Task ListsWhatGitLists()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        var text = string.Join(
            "\r\n",
            "before = any section",
            "# A comment",
            "; Another",
            "[core]",
            "\tbare = false",
            "[Section \"Sub \\\"Quoted\\\" \\\\ Name\"]",
            "\tKey = \"quoted ; not # a comment\" ; a comment",
            "\tescaped = tab\\there\\nnewline \\\"quote\\\" back\\\\slash bell\\b",
            "\tcontinued = first \\",
            "second",
            "\tspaced =   leading and   inner \t spaces   ",
            "\tFlag",
            "\tempty =",
            "\temptyQuoted = \"\"",
            "\tmixed = a\"b c\"d",
            "[old.Style]",
            "\tkey = value # comment",
            "[multi] value = one",
            "\tvalue = two",
            "[include]",
            "\tpath = included.config",
            "\tpath = ~/LodeNotThere.config",
            "[nospace]key=value",
            "[end]",
            "\tlast-key",
            "\ttrailing = at the very end \\");
        await File.WriteAllTextAsync(global, (char)0xFEFF + text);
        await File.WriteAllTextAsync(scratch.At("included.config"), "[included]\n\tvalue = from the include\n[spaced    \"sub\"]\n\tkey = after spaces\n# A comment at the very end");
        var environment = Environment(global, ("lode.FromEnvironment", "given"), ("lode.sub.Name", "sub"));

        var config = Read(repo, environment);

        await Assert.That(Listed(config)).IsEquivalentTo(GitList(repo, environment), CollectionOrdering.Matching);
        await Assert.That(config.Get("multi.value")).IsEqualTo("two");
        await Assert.That(config.GetAll("multi.value")).IsEquivalentTo(["one", "two"], CollectionOrdering.Matching);
        await Assert.That(config.Get("section.Sub \"Quoted\" \\ Name.flag")).IsNull();
        await Assert.That(config.IsSet("section.Sub \"Quoted\" \\ Name.flag")).IsTrue();
        await Assert.That(config.GetLocal("lode.fromenvironment")).IsNull();
        await Assert.That(config.Get("lode.fromenvironment")).IsEqualTo("given");
    }

    // A file git refuses, which can't be read here either.
    [Test]
    [Arguments("[unfinished")]
    [Arguments("[bad!name]")]
    [Arguments("[section \"unfinished]")]
    [Arguments("[section \"line\nbreak\"]")]
    [Arguments("[section \"escape at the end\\")]
    [Arguments("[section \"escaped\\\nline\"]")]
    [Arguments("[section unquoted]")]
    [Arguments("[section \"sub\" after]")]
    [Arguments("[section \"sub\"")]
    [Arguments("[section]\n1key = value")]
    [Arguments("[section]\nkey junk")]
    [Arguments("[section]\nkey = \"unfinished")]
    [Arguments("[section]\nkey = \"line\nbreak\"")]
    [Arguments("[section]\nkey = bad \\q escape")]
    [Arguments("[section]\nkey = \"quoted escape at the end\\")]
    public async Task RefusesWhatGitRefuses(string text)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, text);
        var environment = Environment(global);

        await Assert.That(GitRun.Run(repo, environment, null, "config", "--list").Succeeded).IsFalse();
        await Assert.That(() => Read(repo, environment)).Throws<GitFilesException>();
    }

    // One that includes itself goes on until git gives up, as here.
    [Test]
    public async Task RefusesIncludesWithoutEnd()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, "[include]\n\tpath = global.config\n");
        var environment = Environment(global);

        await Assert.That(GitRun.Run(repo, environment, null, "config", "--list", "--includes").Succeeded).IsFalse();
        await Assert.That(() => Read(repo, environment)).Throws<GitFilesException>();
    }

    // A key the environment gives with no section is one git refuses, as is a count with keys
    // missing, or one that isn't a count. An empty count is none.
    [Test]
    public async Task RefusesKeysTheEnvironmentGivesBadly()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, "");
        var noSection = Environment(global, ("nosection", "value"));
        var missing = Environment(global);
        missing["GIT_CONFIG_COUNT"] = "1";
        var notANumber = Environment(global);
        notANumber["GIT_CONFIG_COUNT"] = "many";
        var empty = Environment(global);
        empty["GIT_CONFIG_COUNT"] = "";

        foreach (var refused in new[] { noSection, missing, notANumber })
        {
            await Assert.That(GitRun.Run(repo, refused, null, "config", "--list").Succeeded).IsFalse();
            await Assert.That(() => Read(repo, refused)).Throws<GitFilesException>();
        }

        await Assert.That(Listed(Read(repo, empty))).IsEquivalentTo(GitList(repo, empty), CollectionOrdering.Matching);
    }

    // As git takes a boolean, or a number with a k, m or g: what isn't one is the fallback here,
    // where git would refuse it, as it would one too big for an int, such as a rename limit is.
    [Test]
    public async Task ReadsBooleansAndNumbersAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        string[] booleans = ["true", "YES", "on", "false", "No", "OFF", "1", "0", "7", "", "maybe"];
        string[] numbers = ["10", "2k", "1M", "1g", "-3", " 7 ", "x", "k", "99999999999"];
        var text = new StringBuilder("[flags]\n\tnone\n");
        for (var index = 0; index < booleans.Length; index++)
        {
            text.Append($"\tb{index} = \"{booleans[index]}\"\n");
        }

        text.Append("[numbers]\n");
        for (var index = 0; index < numbers.Length; index++)
        {
            text.Append($"\tn{index} = \"{numbers[index]}\"\n");
        }

        await File.WriteAllTextAsync(global, text.ToString());
        var environment = Environment(global);
        var config = Read(repo, environment);

        for (var index = 0; index < booleans.Length; index++)
        {
            var git = GitRun.Run(repo, environment, null, "config", "--type=bool", $"flags.b{index}");
            var expected = git.Succeeded ? git.Output.Trim() == "true" : (bool?)null;
            await Assert.That(GitConfig.ParseBool(booleans[index])).IsEqualTo(expected);
            await Assert.That(config.GetBool($"flags.b{index}", true)).IsEqualTo(expected ?? true);
        }

        for (var index = 0; index < numbers.Length; index++)
        {
            var git = GitRun.Run(repo, environment, null, "config", "--type=int", $"numbers.n{index}");
            var expected = -1;
            if (git.Succeeded &&
                int.TryParse(git.Output.Trim(), CultureInfo.InvariantCulture, out var number))
            {
                expected = number;
            }

            await Assert.That(config.GetInt($"numbers.n{index}", -1)).IsEqualTo(expected);
        }

        await Assert.That(config.GetBool("flags.none", false)).IsTrue();
        await Assert.That(config.GetBool("flags.missing", true)).IsTrue();
        await Assert.That(config.GetInt("numbers.missing", 5)).IsEqualTo(5);
    }

    // Included on a condition: the git folder by its path, relative or absolute, a trailing slash
    // for what is under one, ./ from the including file, ~ for the home folder, whatever the case
    // with gitdir/i, and the branch checked out. What git includes, and only that.
    [Test]
    public async Task IncludesOnConditionsAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, "");
        var gitDir = Path.Combine(repo, ".git").Replace('\\', '/');
        var conditions = new[]
        {
            $"gitdir:{gitDir}",
            $"gitdir:{gitDir}/",
            "gitdir:Repo/",
            "gitdir:Repo/.git",
            "gitdir:Other/",
            $"gitdir:{gitDir.ToUpperInvariant()}",
            $"gitdir/i:{gitDir.ToUpperInvariant()}",
            "gitdir/i:REPO/",
            "gitdir:./",
            "gitdir:./other/",
            "gitdir:~/LodeNowhere/",
            "gitdir:**/Re?o/**",
            "onbranch:main",
            "onbranch:ma*",
            "onbranch:feature/",
            "onbranch:other"
        };
        var local = new StringBuilder();
        for (var index = 0; index < conditions.Length; index++)
        {
            await File.WriteAllTextAsync(scratch.At($"condition{index}.config"), $"[conditions]\n\tc{index} = included\n");
            local.Append($"[includeIf \"{conditions[index]}\"]\n\tpath = {scratch.At($"condition{index}.config").Replace('\\', '/')}\n");
        }

        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), local.ToString());
        var environment = Environment(global);

        var config = Read(repo, environment);
        var detached = Read(repo, environment, branch: null);

        await Assert.That(Listed(config)).IsEquivalentTo(GitList(repo, environment), CollectionOrdering.Matching);
        await Assert.That(config.Uncertain).IsFalse();
        await Assert.That(detached.IsSet("conditions.c12")).IsFalse();

        CodeCommandsTests.Scratch.Git(repo, "switch", "-q", "-c", "feature/one");
        await Assert.That(Listed(Read(repo, environment, "feature/one"))).IsEquivalentTo(GitList(repo, environment), CollectionOrdering.Matching);
    }

    // gitdir: is matched to the git folder's real path, as git matches it: a repository
    // opened through a junction, or by its path in another case, is the one the condition
    // names by where it really is, and not one named by the junction. And a condition written
    // with backslashes matches nothing, the backslash escaping the character after it.
    [Test]
    public async Task MatchesGitDirByTheRealPathAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, "");
        var link = scratch.At("Link");
        using (var mklink = Process.Start(
                   new ProcessStartInfo("cmd")
                   {
                       UseShellExecute = false,
                       CreateNoWindow = true,
                       RedirectStandardOutput = true,
                       ArgumentList =
                       {
                           "/c",
                           "mklink",
                           "/J",
                           link,
                           repo
                       }
                   })!)
        {
            await mklink.StandardOutput.ReadToEndAsync();
            await mklink.WaitForExitAsync();
        }

        var gitDir = Path.Combine(repo, ".git").Replace('\\', '/');
        var conditions = new[]
        {
            $"gitdir:{gitDir}",
            $"gitdir:{Path.Combine(link, ".git").Replace('\\', '/')}",
            $"gitdir:{gitDir.Replace("/", @"\\")}",
            $"gitdir/i:{gitDir.Replace("/", @"\\")}\\\\"
        };
        var local = new StringBuilder();
        for (var index = 0; index < conditions.Length; index++)
        {
            await File.WriteAllTextAsync(scratch.At($"condition{index}.config"), $"[conditions]\n\tc{index} = included\n");
            local.Append($"[includeIf \"{conditions[index]}\"]\n\tpath = {scratch.At($"condition{index}.config").Replace('\\', '/')}\n");
        }

        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), local.ToString());
        var environment = Environment(global);

        foreach (var opened in new[] {repo, link, repo.ToLowerInvariant()})
        {
            await Assert.That(Listed(Read(opened, environment))).IsEquivalentTo(GitList(opened, environment), CollectionOrdering.Matching);
        }

        await Assert.That(Read(link, environment).IsSet("conditions.c0")).IsTrue();
        await Assert.That(Read(link, environment).IsSet("conditions.c1")).IsFalse();
        await Assert.That(Read(repo, environment).IsSet("conditions.c2")).IsFalse();
    }

    // A condition this doesn't know, one a git newer than this may, on another key of the config
    // say, can't be told here, so the repository is left to git.
    [Test]
    [Arguments("hasconfig:user.name:Lode")]
    [Arguments("newer:anything")]
    public async Task LeavesConditionsItCantTellToGit(string condition)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), $"[includeIf \"{condition}\"]\n\tpath = remote.config\n");

        await Assert.That(Read(repo, Environment(scratch.At("none.config"))).Uncertain).IsTrue();
        await GitRun.LeftToGit(repo);
    }

    // Included on the remotes' urls, as git includes them: each pattern globbed as git globs a
    // path, ** across slashes and * not, whatever the case not, against the url of every remote
    // the config has, wherever it is, the repository's where the include is the user's, one a
    // plain include gives and one the environment gives, after the include as much as before;
    // a pushurl isn't one. What git includes, and only that, as git config --get says too. Such
    // an include in the repository's own config, it is read here, as git status reads it.
    [Test]
    public async Task IncludesOnRemoteUrlsAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "remote", "add", "work", "https://github.com/work/repo.git");
        CodeCommandsTests.Scratch.Git(repo, "remote", "add", "ssh", "git@github.com:team/tool.git");
        CodeCommandsTests.Scratch.Git(repo, "config", "remote.ssh.pushurl", "https://push.example.com/team/tool.git");
        var global = scratch.At("global.config");
        var remotes = scratch.At("remotes.config").Replace('\\', '/');
        await File.WriteAllTextAsync(remotes, "[remote \"included\"]\n\turl = https://included.example.com/a/b/c.git\n");
        var patterns = new[]
        {
            "https://github.com/work/**",
            "https://github.com/work/*",
            "https://github.com/*",
            "https://github.com/**",
            "**/work/**",
            "**/repo.git",
            "https://*/work/repo.git",
            "git@github.com:team/**",
            "git@github.com:*/tool.git",
            "*@github.com:team/tool.git",
            "**github.com**",
            "https://github.com/WORK/**",
            "https://github.com/[wx]ork/repo.gi?",
            "https://github.com/other/**",
            "https://push.example.com/**",
            "https://included.example.com/**",
            "https://included.example.com/*/c.git",
            "https://included.example.com/**/c.git",
            "https://environment.example.com/**",
            ""
        };
        var text = new StringBuilder();
        for (var index = 0; index < patterns.Length; index++)
        {
            var file = scratch.At($"condition{index}.config").Replace('\\', '/');
            await File.WriteAllTextAsync(file, $"[conditions]\n\tc{index} = included\n");
            text.Append($"[includeIf \"hasconfig:remote.*.url:{patterns[index]}\"]\n\tpath = {file}\n");
        }

        text.Append($"[include]\n\tpath = {remotes}\n");
        await File.WriteAllTextAsync(global, text.ToString());
        var environment = Environment(global, ("remote.environment.url", "https://environment.example.com/x.git"));

        var config = Read(repo, environment);

        await Assert.That(Listed(config)).IsEquivalentTo(GitList(repo, environment), CollectionOrdering.Matching);
        await Assert.That(config.Uncertain).IsFalse();
        for (var index = 0; index < patterns.Length; index++)
        {
            var git = GitRun.Run(repo, environment, null, "config", "--get", $"conditions.c{index}");
            string? expected = null;
            if (git.Succeeded)
            {
                expected = git.Output.Trim();
            }

            await Assert.That((patterns[index], config.Get($"conditions.c{index}"))).IsEqualTo((patterns[index], expected));
        }

        await File.WriteAllTextAsync(scratch.At("work.config"), "[status]\n\tshowUntrackedFiles = no\n");
        await File.AppendAllTextAsync(Path.Combine(repo, ".git", "config"), $"[includeIf \"hasconfig:remote.*.url:https://github.com/work/**\"]\n\tpath = {scratch.At("work.config").Replace('\\', '/')}\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "untracked");
        var state = await GitRun.Agree(repo);
        await Assert.That(state.Changes).IsEqualTo(0);
    }

    // Git reads a remote's url from no file an includeIf includes, however far down, where the
    // config has a hasconfig:remote.*.url: include anywhere, as such a url could have that
    // include be taken or not: it refuses the config, as it does a url without a value then. So
    // it is refused here too, and the repository left to git. A plain include may give one.
    [Test]
    [Arguments("hasconfig")]
    [Arguments("nested")]
    [Arguments("gitdir")]
    [Arguments("onbranch")]
    [Arguments("novalue")]
    public async Task RefusesRemoteUrlsWhereGitDoes(string including)
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var setsUrl = scratch.At("sets.config").Replace('\\', '/');
        var nested = scratch.At("nested.config").Replace('\\', '/');
        await File.WriteAllTextAsync(setsUrl, "[remote \"extra\"]\n\turl = https://github.com/extra/repo.git\n");
        await File.WriteAllTextAsync(nested, $"[include]\n\tpath = {setsUrl}\n");
        var gitDir = Path.Combine(repo, ".git").Replace('\\', '/');
        var elsewhere = "[includeIf \"hasconfig:remote.*.url:https://nowhere.example.com/**\"]\n\tpath = none.config\n";
        var text = including switch
        {
            "hasconfig" => $"[includeIf \"hasconfig:remote.*.url:https://nowhere.example.com/**\"]\n\tpath = {setsUrl}\n",
            "nested" => $"[includeIf \"hasconfig:remote.*.url:**\"]\n\tpath = {nested}\n",
            "gitdir" => $"[includeIf \"gitdir:{gitDir}\"]\n\tpath = {setsUrl}\n{elsewhere}",
            "onbranch" => $"[includeIf \"onbranch:main\"]\n\tpath = {setsUrl}\n{elsewhere}",
            _ => $"[remote \"novalue\"]\n\turl\n{elsewhere}"
        };
        var config = Path.Combine(gitDir, "config");
        var before = await File.ReadAllTextAsync(config);
        await File.WriteAllTextAsync(config, before + text);
        var environment = Environment(scratch.At("none.config"));

        await Assert.That(GitRun.Run(repo, environment, null, "config", "--list", "--includes").Succeeded).IsFalse();
        await Assert.That(() => Read(repo, environment)).Throws<GitFilesException>();
        await GitRun.LeftToGit(repo);

        // Without one on the remotes' urls, the same include may give one.
        if (including is "gitdir" or "onbranch")
        {
            await File.WriteAllTextAsync(config, before + text.Replace(elsewhere, ""));
            await Assert.That(Listed(Read(repo, environment))).IsEquivalentTo(GitList(repo, environment), CollectionOrdering.Matching);
        }
    }

    // The system's config as GIT_CONFIG_SYSTEM names it, or none with GIT_CONFIG_NOSYSTEM, and
    // the user's in their home and XDG folders without GIT_CONFIG_GLOBAL.
    [Test]
    public async Task ReadsTheFilesTheEnvironmentNames()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var system = scratch.At("system.config");
        await File.WriteAllTextAsync(system, "[system]\n\tkey = system\n");
        var global = scratch.At("global.config");
        await File.WriteAllTextAsync(global, "[global]\n\tkey = global\n");
        var named = new Dictionary<string, string>
        {
            ["GIT_CONFIG_SYSTEM"] = system,
            ["GIT_CONFIG_GLOBAL"] = global,
            ["GIT_CONFIG_COUNT"] = "0"
        };
        var falseNoSystem = new Dictionary<string, string>(named)
        {
            ["GIT_CONFIG_NOSYSTEM"] = "false"
        };

        await Assert.That(Listed(Read(repo, named))).IsEquivalentTo(GitList(repo, named), CollectionOrdering.Matching);
        await Assert.That(Listed(Read(repo, falseNoSystem))).IsEquivalentTo(GitList(repo, falseNoSystem), CollectionOrdering.Matching);

        // As Lode runs git, with the user's own files: some keys of theirs, the same keys git has.
        var users = Read(repo, UsersEnvironment);
        await Assert.That(users.Get("remote.origin.url")).IsEqualTo(GitRun.Output(repo, "config", "remote.origin.url"));

        // The process's own, but for keys another test may have given its git meanwhile.
        static string? UsersEnvironment(string name)
        {
            if (name == "GIT_CONFIG_COUNT")
            {
                return null;
            }

            return System.Environment.GetEnvironmentVariable(name);
        }
    }

    static GitConfig Read(string repo, Func<string, string?> environment)
    {
        var gitDir = Path.Combine(repo, ".git");
        return GitConfig.Read(gitDir, gitDir, "main", environment);
    }

    // A config in ProgramData's Git folder, which Git for Windows read till 2.24 and its
    // installer wrote, is not the system's any more: one left there, an old core.autocrlf in
    // it say, was read beneath the system's, where git reads none of it.
    [Test]
    public async Task ReadsNoConfigFromProgramData()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var programData = scratch.At("ProgramData");
        Directory.CreateDirectory(Path.Combine(programData, "Git"));
        await File.WriteAllTextAsync(Path.Combine(programData, "Git", "config"), "[left]\n\tbehind = yes\n");
        var environment = new Dictionary<string, string>
        {
            ["PROGRAMDATA"] = programData,
            ["GIT_CONFIG_GLOBAL"] = scratch.At("none")
        };

        var config = Read(repo, environment);

        await Assert.That(config.Get("left.behind")).IsNull();
        await Assert.That(GitList(repo, environment)).DoesNotContain("left.behind\nyes");
    }

    // Git found on the path as Windows finds it: in its cmd or bin, or in mingw64's bin, quoted
    // or not, nothing that isn't a folder of git taken for one.
    [Test]
    public async Task FindsTheGitInstalled()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        foreach (var folder in new[] { "Cmd/cmd", "Mingw/mingw64/bin", "Ucrt/ucrt64/bin", "Usr/usr/bin", "Bin/bin" })
        {
            Directory.CreateDirectory(scratch.At(folder));
            await File.WriteAllTextAsync(Path.Combine(scratch.At(folder), "git.exe"), "");
        }

        Directory.CreateDirectory(scratch.At("Empty"));
        var separator = Path.PathSeparator;
        string[] paths =
        [
            $"{scratch.At("Empty")}{separator}\"{scratch.At("Cmd", "cmd")}\"",
            $"{separator}{separator}  {separator}{scratch.At("Mingw", "mingw64", "bin")}\\",
            $"bad|folder{separator}{scratch.At("Usr", "usr", "bin")}",
            scratch.At("Ucrt", "ucrt64", "bin"),
            scratch.At("Bin", "bin"),
            scratch.At("Empty"),
            ""
        ];

        await Verify(paths.ToDictionary(_ => $"[{_}]", _ => GitConfig.FindSystemDirectory(_) ?? "(none)"))
            .DontSortDictionaries()
            .ScrubLinesWithReplace(scratch.Scrub)
            .Snapshot(
                """
                {
                  [{Code}\Empty;"{Code}\Cmd\cmd"]: {Code}\Cmd\etc,
                  [;;  ;{Code}\Mingw\mingw64\bin\]: {Code}\Mingw\etc,
                  [bad|folder;{Code}\Usr\usr\bin]: {Code}\Usr\etc,
                  [{Code}\Ucrt\ucrt64\bin]: {Code}\Ucrt\etc,
                  [{Code}\Bin\bin]: {Code}\Bin\etc,
                  [{Code}\Empty]: (none),
                  []: (none)
                }
                """);
    }

    // The system's files where git var says the git on the path reads them, not the etc beside
    // that git.exe, which for Scoop's is a shim in scoop\shims running the git in scoop\apps,
    // whose etc has core.autocrlf, core.symlinks and the LFS filter. Where git can't say, not
    // run or older than 2.42 or giving a path in its own MSYS2 root, /etc/gitconfig, the etc
    // beside the git on the path, as Git for Windows lays it out.
    [Test]
    public async Task FindsTheSystemFilesWhereGitSays()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var shims = scratch.At("scoop", "shims");
        var cmd = scratch.At("Git", "cmd");
        foreach (var folder in new[] { shims, cmd })
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "git.exe"), "");
        }

        Directory.CreateDirectory(scratch.At("Empty"));
        var etc = scratch.At("scoop", "apps", "git", "current", "etc");
        var answers = new Dictionary<string, string>
        {
            ["GIT_CONFIG_SYSTEM"] = Path.Combine(etc, "gitconfig").Replace('\\', '/') + "\n",
            ["GIT_ATTR_SYSTEM"] = Path.Combine(etc, "gitattributes").Replace('\\', '/') + "\n"
        };
        (string Git, Func<string, string?> Answer, string Path)[] gits =
        [
            ("Scoop's, saying where", answers.GetValueOrDefault, shims),
            ("not run", _ => null, cmd),
            ("in its own MSYS2 root", _ => "/etc/gitconfig\n", cmd),
            ("saying nothing", _ => "", cmd),
            ("none on the path", _ => null, scratch.At("Empty"))
        ];

        await Verify(gits.ToDictionary(_ => _.Git, _ => Found(_.Answer, _.Path)))
            .DontSortDictionaries()
            .ScrubLinesWithReplace(scratch.Scrub)
            .Snapshot(
                """
                {
                  Scoop's, saying where: {
                    config: {Code}\scoop\apps\git\current\etc\gitconfig,
                    attributes: {Code}\scoop\apps\git\current\etc\gitattributes
                  },
                  not run: {
                    config: {Code}\Git\etc\gitconfig,
                    attributes: {Code}\Git\etc\gitattributes
                  },
                  in its own MSYS2 root: {
                    config: {Code}\Git\etc\gitconfig,
                    attributes: {Code}\Git\etc\gitattributes
                  },
                  saying nothing: {
                    config: {Code}\Git\etc\gitconfig,
                    attributes: {Code}\Git\etc\gitattributes
                  },
                  none on the path: {
                    config: (none),
                    attributes: (none)
                  }
                }
                """);

        static object Found(Func<string, string?> answer, string path)
        {
            var (config, attributes) = GitConfig.FindSystemFiles(answer, path);
            return new
            {
                config = config ?? "(none)",
                attributes = attributes ?? "(none)"
            };
        }
    }

    // The system's config is the one the git on the path reads, as git config --system says,
    // whichever of its folders the path has first, or a shim; its gitattributes beside it, as
    // Git for Windows keeps them.
    [Test]
    public async Task FindsTheSystemConfigGitReads()
    {
        var listed = GitRun.Run(Path.GetTempPath(), "config", "--system", "--list", "--show-origin");
        var origin = listed.Output.Split('\n').FirstOrDefault(_ => _.StartsWith("file:", StringComparison.Ordinal));
        if (origin == null)
        {
            return;
        }

        var file = Path.GetFullPath(origin["file:".Length..origin.IndexOf('\t')]);

        await Assert.That(GitConfig.SystemConfig).IsEqualTo(file);
        await Assert.That(GitConfig.SystemAttributes).IsEqualTo(Path.Combine(Path.GetDirectoryName(file)!, "gitattributes"));
    }

    // The home folder as Git for Windows works it out, git itself the oracle, told the same, as
    // git var says where it reads the user's config: HOME where set, even to nothing; where it
    // isn't, HOMEDRIVE and HOMEPATH together where that is a folder, a home share connected say,
    // and isn't System32, as a service's is; otherwise the profile. The user's config is read
    // from there, as git reads it, but for HOME set to nothing, which has git read /.gitconfig
    // at the top of the drive it is run in, so the repository is left to git.
    [Test]
    public async Task FindsTheHomeAsGitForWindowsDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var home = scratch.At("home");
        var share = scratch.At("share");
        var profile = scratch.At("profile");
        foreach (var folder in new[] { home, share, profile })
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, ".gitconfig"), $"[home]\n\tis = {Path.GetFileName(folder)}\n");
        }

        var system = System.Environment.SystemDirectory;
        var drive = share[..2];
        var cases = new Dictionary<string, Dictionary<string, string>>
        {
            ["HOME"] = new()
            {
                ["HOME"] = home,
                ["HOMEDRIVE"] = drive,
                ["HOMEPATH"] = share[2..],
                ["USERPROFILE"] = profile
            },
            ["the home share"] = new()
            {
                ["HOMEDRIVE"] = drive,
                ["HOMEPATH"] = share[2..],
                ["USERPROFILE"] = profile
            },
            ["a home share not there"] = new()
            {
                ["HOMEDRIVE"] = drive,
                ["HOMEPATH"] = scratch.At("disconnected")[2..],
                ["USERPROFILE"] = profile
            },
            ["System32"] = new()
            {
                ["HOMEDRIVE"] = system[..2],
                ["HOMEPATH"] = system[2..],
                ["USERPROFILE"] = profile
            },
            ["a drive alone"] = new()
            {
                ["HOMEDRIVE"] = drive,
                ["USERPROFILE"] = profile
            },
            ["the profile alone"] = new()
            {
                ["USERPROFILE"] = profile
            },
            ["HOME set to nothing"] = new()
            {
                ["HOME"] = "",
                ["HOMEDRIVE"] = drive,
                ["HOMEPATH"] = share[2..],
                ["USERPROFILE"] = profile
            }
        };

        string[] unset = ["HOME", "HOMEDRIVE", "HOMEPATH", "USERPROFILE", "XDG_CONFIG_HOME", "GIT_CONFIG_GLOBAL"];
        foreach (var (name, environment) in cases)
        {
            environment["GIT_CONFIG_NOSYSTEM"] = "1";
            var said = GitRun.RunWithout(repo, unset, environment, null, "var", "GIT_CONFIG_GLOBAL");
            var user = said.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Last();
            var gits = user[..^"/.gitconfig".Length];
            var gitsIs = GitRun.RunWithout(repo, unset, environment, null, "config", "home.is").Output.Trim();

            var found = GitConfig.FindHome(environment.GetValueOrDefault, Directory.Exists, system);
            var config = Read(repo, environment);

            await Assert.That((name, found.Replace('\\', '/'))).IsEqualTo((name, gits));
            if (found.Length == 0)
            {
                await Assert.That((name, config.Uncertain)).IsEqualTo((name, true));
                continue;
            }

            await Assert.That((name, config.Get("home.is"))).IsEqualTo((name, gitsIs));
            await Assert.That((name, config.Uncertain)).IsEqualTo((name, false));
        }
    }

    // Git for Windows reads the user's config, ignore and attributes from %APPDATA%\Git where
    // the file is there, rather than from .config/git in the home folder, even where that
    // has one too; XDG_CONFIG_HOME, set, comes before both. Only the home folder's was read,
    // so what was set, or ignored, in %APPDATA%\Git wasn't known.
    [Test]
    public async Task ReadsTheUsersConfigFromAppDataAsGitDoes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        var home = scratch.At("home");
        var appData = scratch.At("appdata");
        var xdg = scratch.At("xdg");
        foreach (var (folder, name) in new[] {(Path.Combine(home, ".config", "git"), "home"), (Path.Combine(appData, "Git"), "appdata"), (Path.Combine(xdg, "git"), "xdg")})
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "config"), $"[where]\n\tis = {name}\n");
        }

        var cases = new Dictionary<string, Dictionary<string, string>>
        {
            ["both"] = new()
            {
                ["HOME"] = home,
                ["APPDATA"] = appData
            },
            ["no file in AppData"] = new()
            {
                ["HOME"] = home,
                ["APPDATA"] = scratch.At("empty")
            },
            ["XDG_CONFIG_HOME set"] = new()
            {
                ["HOME"] = home,
                ["APPDATA"] = appData,
                ["XDG_CONFIG_HOME"] = xdg
            }
        };
        string[] unset = ["HOME", "HOMEDRIVE", "HOMEPATH", "USERPROFILE", "APPDATA", "XDG_CONFIG_HOME", "GIT_CONFIG_GLOBAL"];
        foreach (var (name, environment) in cases)
        {
            environment["GIT_CONFIG_NOSYSTEM"] = "1";
            var gits = GitRun.RunWithout(repo, unset, environment, null, "config", "where.is").Output.Trim();

            var config = Read(repo, environment);

            await Assert.That((name, config.Get("where.is"))).IsEqualTo((name, gits));
        }

        await Assert.That(Read(repo, cases["both"]).Get("where.is")).IsEqualTo("appdata");
    }

    // ~ is the home folder, by itself or before a slash either way; nothing else is expanded.
    [Test]
    public Task ExpandsTheHomeFolder()
    {
        string[] paths = ["~", "~/a/b", @"~\a", "~user/a", "a/~"];

        return Verify(paths.ToDictionary(_ => _, _ => GitConfig.ExpandPath(_)))
            .ScrubLinesWithReplace(_ => _.Replace(GitConfig.Home, "{Home}"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  ~: {Home},
                  ~/a/b: {Home}\a/b,
                  ~\a: {Home}\a,
                  ~user/a: ~user/a,
                  a/~: a/~
                }
                """);
    }
}
