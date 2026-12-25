/// <summary>
/// Updates Lode on a Mac, installed as a dotnet tool, and starts it again, as
/// <see cref="ToolUpdate"/> does on Windows: a shell with no terminal waits for Lode to exit,
/// runs <c>dotnet tool update</c> by the tool path Lode is in, writes how that went to
/// <paramref name="outcome"/> for the Lode it starts to say (<see cref="ToolUpdateOutcome"/>),
/// and starts the shim, whether the update worked or not: a failed update should leave the old
/// version running, not no Lode at all.
/// <para>
/// Simpler than Windows's, as a Mac lets a file that is open be replaced: nothing that runs from
/// the store has to be stopped first, and a launch made while the update runs is not put off,
/// since it holds nothing the update needs.
/// </para>
/// </summary>
/// <param name="shim">
/// Lode's command, which <c>dotnet tool install</c> puts in the tool path and which stays the
/// same across updates. <see cref="ShimFor"/> finds it from a path under the store.
/// </param>
/// <param name="outcome">Where the shell writes how the update went.</param>
sealed class MacToolUpdate(string shim, string outcome) :
    IToolUpdate
{
    /// <summary>
    /// The command the package installs, whose shim has no extension on a Mac.
    /// </summary>
    const string command = "lode";

    /// <summary>
    /// How long the shell waits for Lode to exit before updating anyway, as Windows's does.
    /// </summary>
    const int waitSeconds = 30;

    public string Outcome => outcome;

    /// <summary>
    /// The folder the shim is in, which the update is told with <c>--tool-path</c>: the folder of
    /// a global install is a tool path too.
    /// </summary>
    public string ToolPath => Path.GetDirectoryName(shim) ?? "";

    /// <summary>
    /// The dotnet that runs this process, rather than whichever is first on the PATH, which for a
    /// Lode started from the Dock or at login may have none.
    /// </summary>
    public string Dotnet { get; init; } = DotnetMuxer.Running();

    public void Start()
    {
        using var process = Process.Start(StartInfo(Environment.ProcessId));
    }

    /// <summary>
    /// The shell, handed its script as one argument, in a folder the update doesn't replace, and
    /// with nothing of Lode's to write to: Lode's own output goes when Lode does.
    /// </summary>
    public ProcessStartInfo StartInfo(int processId) =>
        new("/bin/sh")
        {
            ArgumentList =
            {
                "-c",
                Script(processId)
            },
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetTempPath()
        };

    /// <summary>
    /// Lets go of the terminal Lode may have been started from, so closing it ends neither the
    /// update nor the Lode it starts. Waits for Lode to go, for so long at most, updates, writes
    /// the status line and what the tool said, and starts Lode again, with nothing of the
    /// shell's left open for it.
    /// </summary>
    public string Script(int processId)
    {
        var quotedShim = Quote(shim);
        var quotedOutcome = Quote(outcome);
        string[] steps =
        [
            "trap '' HUP",
            $"waited=0; while kill -0 {processId} 2>/dev/null && [ $waited -lt {waitSeconds * 10} ]; do sleep 0.1; waited=$((waited + 1)); done",
            $"output=$({Quote(Dotnet)} tool update {Updates.PackageId} --tool-path {Quote(ToolPath)} --prerelease 2>&1)",
            $"if [ $? -eq 0 ]; then status='{ToolUpdateOutcome.SucceededLine}'; else status='{ToolUpdateOutcome.FailedLine}'; fi",
            $"mkdir -p {Quote(Path.GetDirectoryName(outcome) ?? ".")}",
            $"printf '%s\\n%s\\n' \"$status\" \"$output\" > {quotedOutcome}",
            $"nohup {quotedShim} >/dev/null 2>&1 </dev/null &"
        ];
        return string.Join("; ", steps);
    }

    /// <summary>
    /// A value as one word of a POSIX shell: in single quotes, where nothing is special, each
    /// single quote of its own closed, escaped and opened again.
    /// </summary>
    internal static string Quote(string value) =>
        $"'{value.Replace("'", "'\\''")}'";

    /// <summary>
    /// Lode's shim, in the tool path whose store <paramref name="path"/> is under, or null for a
    /// path outside one, such as a build's output, with nothing to update.
    /// <c>dotnet tool install</c> puts a tool's files under <c>{tools}/.store/{package}/</c> and
    /// its command in <c>{tools}</c>, for <c>--global</c> and <c>--tool-path</c> alike.
    /// </summary>
    public static string? ShimFor(string path)
    {
        var segments = path.Split('/');
        var store = Array.IndexOf(segments, ".store");
        if (store <= 0)
        {
            return null;
        }

        return $"{string.Join('/', segments[..store])}/{command}";
    }

    /// <summary>
    /// The update for the tool whose store <paramref name="directory"/> is in, or null for a
    /// build's output, which is in none.
    /// </summary>
    public static MacToolUpdate? ForStore(string directory)
    {
        var shim = ShimFor(directory);
        if (shim == null)
        {
            return null;
        }

        return new(shim, Updates.OutcomePath);
    }

    /// <summary>
    /// The update for the copy of Lode this process is of. The head runs from the store on a
    /// Mac, and says so of itself. The app Lode makes of itself (<see cref="AppBundle"/>) is a
    /// copy of that head, at a path that names no store, and is started with the shim named
    /// (<see cref="Updates.ShimVariable"/>). Null for a build's output, which nothing updates.
    /// </summary>
    public static MacToolUpdate? ForThisCopy()
    {
        if (ShimForThisCopy() is { } shim)
        {
            return new(shim, Updates.OutcomePath);
        }

        return null;
    }

    /// <summary>
    /// The shim of the tool this process is a copy of, or null for a build's output.
    /// </summary>
    public static string? ShimForThisCopy()
    {
        var passed = Environment.GetEnvironmentVariable(Updates.ShimVariable);
        if (!string.IsNullOrWhiteSpace(passed))
        {
            return passed;
        }

        return ShimFor(AppContext.BaseDirectory);
    }
}
