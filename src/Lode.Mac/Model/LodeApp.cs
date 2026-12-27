/// <summary>
/// Lode's app in Applications (<see cref="AppBundle"/>), as the window sees it: where it is,
/// the head it is made a copy of, which apps macOS hands things to, and what can only be done
/// to it by a program that outlives this one.
/// </summary>
/// <param name="head">The folder of the head running, which the app is made a copy of. Null for
/// a Lode running from the app, which is that copy.</param>
sealed class LodeApp(AppBundle bundle, string? head, IDefaultApps defaults)
{
    public AppBundle Bundle => bundle;

    public string? Head => head;

    public IDefaultApps Defaults => defaults;

    /// <summary>
    /// Whether this Lode is the app's program: the one macOS hands folders and links to.
    /// </summary>
    public bool Running { get; init; }

    /// <summary>
    /// The tool's command, which starts Lode with the app gone, or null for a build's.
    /// </summary>
    public string? Shim { get; init; }

    /// <summary>
    /// Runs a shell command once this Lode has exited: starting it again, from the app just made
    /// say, or removing the app it is running from. Exiting is the caller's.
    /// </summary>
    public Action<string> AfterExit { get; init; } = static _ =>
    {
    };

    /// <summary>
    /// The shell command that starts Lode again as it was started: from the app, by the tool's
    /// command, or, for a build's head, which has neither, by its own program.
    /// </summary>
    public string StartCommand
    {
        get
        {
            if (head == null)
            {
                return AppStart.OpenCommand(bundle.Location);
            }

            return AppStart.StartCommand(Shim ?? Path.Combine(head, AppBundle.Program));
        }
    }

    /// <summary>
    /// What the app is made to say of itself, with <paramref name="schemes"/> the links it opens.
    /// </summary>
    public AppBundle.Setup Setup(IEnumerable<string> schemes) =>
        AppBundle.Setup.ForThisProcess(schemes, Shim);
}
