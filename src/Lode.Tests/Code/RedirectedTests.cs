/// <summary>
/// A redirected stream of a process, git's error stream say, closed once it has been read, which
/// disposing the process doesn't do.
/// </summary>
public class RedirectedTests
{
    // Why Redirected is: the process disposed, its error stream, read to the end asynchronously,
    // is still open, and the overlapped kept for its reads holds it, so it is never finalized
    // either. Every git Lode ran left one open. Should this fail, .NET closes it now, and
    // Redirected may go.
    [Test]
    public async Task DisposingTheProcessLeavesAStreamItReadOpen()
    {
        var process = Process.Start(Git())!;
        var handle = HandleOf(process.StandardError);
        await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        process.Dispose();

        await Assert.That(handle.IsClosed).IsFalse();
        handle.Dispose();
    }

    [Test]
    public async Task ClosesTheStreamOnceRead()
    {
        using var process = Process.Start(Git())!;
        var handle = HandleOf(process.StandardError);

        var error = await Redirected.ReadToEndClosing(process.StandardError);
        await process.WaitForExitAsync();

        await Assert.That(error).Contains("not-a-command");
        await Assert.That(handle.IsClosed).IsTrue();
    }

    // Waited on by a window's thread, as git's error stream is, the read ends without it: ended
    // on that thread, it waited on the thread, which was waiting on it, for ever.
    [Test]
    public async Task EndsWithoutTheCallersThread()
    {
        using var process = Process.Start(Git())!;
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new NeverRuns());
        Task<string> reading;
        try
        {
            reading = Redirected.ReadToEndClosing(process.StandardError);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await Assert.That(reading.Wait(TimeSpan.FromSeconds(30))).IsTrue();
        await Assert.That(reading.Result).Contains("not-a-command");
    }

    // A thread that never gets round to what is posted to it, as a window's thread doesn't
    // while it waits.
    sealed class NeverRuns : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state)
        {
        }
    }

    // Read by what is given, ReadReporting say, on a thread of its own.
    [Test]
    public async Task ClosesTheStreamOnceReadByWhatIsGiven()
    {
        using var process = Process.Start(Git())!;
        var handle = HandleOf(process.StandardError);
        var lines = new List<string>();

        var error = await Redirected.ReadClosing(process.StandardError, _ => CodeCommands.ReadReporting(_, lines.Add));
        await process.WaitForExitAsync();

        await Assert.That(error).Contains("not-a-command");
        await Assert.That(lines).IsNotEmpty();
        await Assert.That(handle.IsClosed).IsTrue();
    }

    // Git asked for a command it hasn't got, which it says so of on its error stream.
    static ProcessStartInfo Git()
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = Path.GetTempPath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("not-a-command");
        return startInfo;
    }

    static Microsoft.Win32.SafeHandles.SafeFileHandle HandleOf(StreamReader reader) =>
        ((FileStream) reader.BaseStream).SafeFileHandle;
}
