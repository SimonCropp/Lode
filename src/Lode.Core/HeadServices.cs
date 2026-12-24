/// <summary>
/// What Core asks of the head it runs under, which each head answers as it loads: the Windows
/// head with its message boxes, and the issue it offers for a bug. Until one has, and in the MCP
/// server, which has no window to show anything in, each is written to stderr, which an assistant
/// keeps in its own log.
/// </summary>
static class HeadServices
{
    /// <summary>
    /// Tells the person of something that went wrong and is not Lode's doing, a disk that is
    /// full say, and waits for them to have read it.
    /// </summary>
    public static Action<string> Warn { get; set; } =
        static message => Console.Error.WriteLine(message);

    /// <summary>
    /// Tells the person something they would want to know, which nothing went wrong to cause,
    /// and waits for them to have read it.
    /// </summary>
    public static Action<string> Tell { get; set; } =
        static message => Console.Error.WriteLine(message);

    /// <summary>
    /// Puts text on the clipboard. Nothing until a head has one to put it on.
    /// </summary>
    public static Action<string> CopyText { get; set; } =
        static _ =>
        {
        };

    /// <summary>
    /// An exception nothing expected, which is a bug: the head offers an issue for it, with what
    /// was being done as <c>message</c>.
    /// </summary>
    public static Action<string, Exception> Unexpected { get; set; } =
        static (message, exception) => Console.Error.WriteLine($"{message}{Environment.NewLine}{exception}");

    /// <summary>
    /// As <see cref="Unexpected"/>, from a thread that can't wait on the person, a callback
    /// Windows is waiting on say: the head asks from another.
    /// </summary>
    public static Action<string, Exception> UnexpectedLater { get; set; } =
        static (message, exception) => Console.Error.WriteLine($"{message}{Environment.NewLine}{exception}");
}
