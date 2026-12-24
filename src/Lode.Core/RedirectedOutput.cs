/// <summary>
/// What a process Lode starts, git say, writes to an output or error stream it redirected.
/// </summary>
static class RedirectedOutput
{
    /// <summary>
    /// All that <paramref name="reader"/> gives, a process's error stream say, read without
    /// waiting on it, the reader closed once it is read. A process, disposed, closes a stream of
    /// its own only if nothing read it, or it was read a line at a time as it came, so one read
    /// any other way is the reader's to close. On Windows, read so, a stream's pipe is held by
    /// what reads it for as long as it is open, and so never finalized: left open, one leaked
    /// for each git Lode ran. Closed only once read to its end, which the process ending, or
    /// being stopped, comes to, as closing it while it was read would fail the read.
    /// </summary>
    public static async Task<string> ReadToEndAndClose(StreamReader reader)
    {
        using (reader)
        {
            // Not back on the thread that started it, which, the UI thread say, waits on what it
            // read, so never would take it back.
            return await reader.ReadToEndAsync(Cancel.None).ConfigureAwait(false);
        }
    }
}
