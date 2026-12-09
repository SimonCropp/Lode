/// <summary>
/// Reading the error stream of a process started with it redirected, git's say, closing it once
/// it has been read. Process.Dispose leaves open a stream that has been read, as it can't know
/// nobody is reading it still. On .NET 11 each is a pipe opened to be read asynchronously, and
/// one an async read was made on, as ReadToEndAsync makes, is never finalized either: the
/// overlapped kept for its reads holds it. Every git Lode ran left a pipe open for as long as
/// Lode ran, 1,500 of them in one that had run a while. The output stream, read on the caller's
/// own thread, the caller closes itself, once it has read it.
/// </summary>
static class Redirected
{
    /// <summary>
    /// What was written to <paramref name="reader"/>, read off the caller's thread, which is free
    /// to read the output meanwhile, and the stream closed once it has been. Closed by whatever
    /// reads it, never under that read, so a caller returning before it ends, as one cancelled
    /// does, doesn't fail a read that nothing awaits. Ended off the caller's thread too: a
    /// window's thread waits on it for git's, and the read, ended on that thread, waited on the
    /// thread for ever.
    /// </summary>
    public static async Task<string> ReadToEndClosing(StreamReader reader)
    {
        using (reader)
        {
            return await reader.ReadToEndAsync(Cancel.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// As <see cref="ReadToEndClosing"/>, but read by <paramref name="read"/>, on a thread of its
    /// own: ReadReporting say, giving each line as it comes.
    /// </summary>
    public static Task<string> ReadClosing(StreamReader reader, Func<StreamReader, string> read) =>
        Task.Run(
            () =>
            {
                using (reader)
                {
                    return read(reader);
                }
            },
            Cancel.None);
}
