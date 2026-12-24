/// <summary>
/// One running Lode per user session, and one more for launches as administrator. Lode stays in
/// the tray rather than exiting, so a later launch (a folder opened from Explorer, Win+E, the
/// command line) hands its folders to the copy already running and quits, instead of leaving
/// another copy behind.
/// </summary>
sealed class SingleInstance : IDisposable
{
    // Any process may take the foreground for a moment, so the running copy's window can come
    // to the front when this launch hands over. Windows only lets the process the user just
    // started do that.
    const int anyProcess = -1;

    // A Debug build is a copy of its own, so one started from an IDE runs beside the installed
    // Lode rather than handing its folders to it and quitting.
    const string buildSuffix =
#if DEBUG
        "-Debug";
#else
        "";
#endif

    Mutex mutex;
    string pipeName;
    CancelSource cancel = new();

    // What later launches handed over before there was anything to hand it to, and then what to
    // hand it to, and on which thread. Under the gate.
    Lock gate = new();
    List<string[]> waiting = [];
    Action<string[]>? launched;
    SynchronizationContext? context;
    bool stopped;

    public bool IsFirst { get; }

    public SingleInstance() :
        this(Name())
    {
    }

    internal SingleInstance(string name)
    {
        mutex = new(initiallyOwned: true, MutexName(name), out var createdNew);
        IsFirst = createdNew;
        pipeName = PipeName(name);
    }

    // In the session's namespace on Windows, which a user's copies of Lode share. Off Windows a
    // session is a terminal's, and each terminal Lode was started from would have a copy of its
    // own, so there it is every session's, and the name is the user's.
    static string MutexName(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            return $@"Local\{name}";
        }

        return $@"Global\{name}";
    }

    // Off Windows a pipe is a socket, a file, which .NET otherwise names from the pipe's name in
    // the temporary folder: named here, so that the one a copy of Lode that crashed left behind
    // can be told from one a copy running listens on, and removed (see Listen).
    static string PipeName(string name)
    {
        if (OperatingSystem.IsWindows())
        {
            return name;
        }

        return Path.Combine(Path.GetTempPath(), $"{name}.sock");
    }

    // A copy run as administrator is a copy of its own as well, beside the one that isn't:
    // Windows lets neither hand its folders to the other, the pipe being only for the same user
    // at the same elevation. Named as the other is, each launch as administrator found the
    // other's mutex, couldn't reach its pipe, and stayed: one more copy every time, none of
    // them able to listen for the next.
    internal static string Name()
    {
        var elevation = "";
        if (Environment.IsPrivilegedProcess)
        {
            elevation = "-Administrator";
        }

        if (!OperatingSystem.IsWindows())
        {
            return UnixName(Environment.UserName, elevation);
        }

        using var process = Process.GetCurrentProcess();
        return $"Lode-{Environment.UserDomainName}-{Environment.UserName}-{process.SessionId}{elevation}{buildSuffix}";
    }

    /// <summary>
    /// The name off Windows: the user's, whichever terminal or login the launch is from, and
    /// short. It names a socket, whose whole path macOS holds to 104 bytes, about half of which
    /// its temporary folder takes: a name with the machine and the user in it, as Windows' has,
    /// went past that for a long name of either, and no launch could then reach the copy running.
    /// </summary>
    internal static string UnixName(string user, string elevation)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{user}{elevation}{buildSuffix}"));
        return $"lode-{Convert.ToHexString(hash)[..16].ToLowerInvariant()}";
    }

    /// <summary>
    /// Sends the folders and files to open to the running copy. False when it could not be
    /// reached, in which case this launch should carry on by itself.
    /// </summary>
    public bool TryHandOff(IReadOnlyList<string> paths)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            client.Connect(3000);
            if (OperatingSystem.IsWindows())
            {
                AllowSetForegroundWindow(anyProcess);
            }

            // A line each: paths cannot contain line breaks. Then a line of nothing, for the
            // end, and the running copy's answer: that it took them, or, exiting, nothing.
            var writer = new StreamWriter(client);
            foreach (var path in paths)
            {
                writer.WriteLine(path);
            }

            writer.WriteLine();
            writer.Flush();
            using var reader = new StreamReader(client);
            using var patience = new CancelSource(answerWait + TimeSpan.FromSeconds(5));
            return reader.ReadLineAsync(patience.Token).AsTask().GetAwaiter().GetResult() == taken;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // What the running copy answers a launch whose paths it will open.
    const string taken = "taken";

    // How long the running copy's window is given to take what was handed over, before the
    // launch is left to carry on by itself.
    static readonly TimeSpan answerWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Takes later launches' paths from straight after this one became the running copy, so one
    /// made while Lode starts up hands them over, rather than giving up waiting and running
    /// beside it. They are kept until <see cref="HandTo"/>.
    /// </summary>
    public void Listen()
    {
        // The socket of a copy that ended without closing it, a crash say, is still there, and
        // would refuse this one its place: no launch could then hand over, and each ran beside
        // the last. This is the copy running, by the mutex, so whatever is there is nobody's.
        if (!OperatingSystem.IsWindows() &&
            IsFirst)
        {
            try
            {
                File.Delete(pipeName);
            }
            catch (Exception exception)
                when (
                    exception is
                        IOException or
                        UnauthorizedAccessException)
            {
            }
        }

        var token = cancel.Token;
        Task.Run(
            async () =>
            {
                while (!token.IsCancellationRequested)
                {
                    try
                    {
                        // As many at once as there are launches: each is answered only once
                        // the window gets to it, and the next is let in meanwhile, rather than
                        // kept waiting until it gives up and runs beside this copy.
                        var server = new NamedPipeServerStream(
                            pipeName,
                            PipeDirection.InOut,
                            NamedPipeServerStream.MaxAllowedServerInstances,
                            PipeTransmissionMode.Byte,
                            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                        try
                        {
                            await server.WaitForConnectionAsync(token);
                        }
                        catch
                        {
                            await server.DisposeAsync();
                            throw;
                        }

                        _ = Serve(server, token);
                    }
                    catch (Exception) when (token.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception)
                    {
                        // The other launch went away mid-message, or the pipe could not be made
                        // just then. Listening stops for nothing short of Lode closing, or a
                        // later launch would carry on by itself.
                        try
                        {
                            await Task.Delay(200, token);
                        }
                        catch (OperationCanceledException)
                        {
                            return;
                        }
                    }
                }
            },
            token);
    }

    // A launch's paths read, handed on, and the launch answered. One that went away
    // mid-message, or as Lode closes, is let go.
    async Task Serve(NamedPipeServerStream server, Cancel token)
    {
        await using (server)
        {
            try
            {
                using var reader = new StreamReader(server, leaveOpen: true);
                var paths = new List<string>();
                while (await reader.ReadLineAsync(token) is {Length: > 0} line)
                {
                    paths.Add(line);
                }

                if (await Received(paths.ToArray()))
                {
                    await Answer(server, token);
                }
            }
            catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
    }

    // Tells the launch its paths are taken. One that has gone meanwhile is told nothing.
    static async Task Answer(NamedPipeServerStream server, Cancel token)
    {
        try
        {
            await server.WriteAsync(Encoding.UTF8.GetBytes($"{taken}\n"), token);
            await server.FlushAsync(token);
        }
        catch (IOException)
        {
        }
    }

    // Whether the paths are taken: kept for the window to come, or handed to it, on its
    // thread, once it gets to them. Not once Lode is exiting, nor where the window never got to
    // them, and then it won't: the launch is left to carry on by itself.
    async Task<bool> Received(string[] paths)
    {
        Action<string[]> handTo;
        SynchronizationContext on;
        lock (gate)
        {
            if (stopped)
            {
                return false;
            }

            if (launched == null ||
                context == null)
            {
                waiting.Add(paths);
                return true;
            }

            handTo = launched;
            on = context;
        }

        // 0 while it waits for the window, 1 once handed over, 2 once given up on.
        var state = 0;
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        on.Post(
            _ =>
            {
                bool take;
                lock (gate)
                {
                    take = !stopped &&
                           Interlocked.CompareExchange(ref state, 1, 0) == 0;
                }

                answer.TrySetResult(take);
                if (take)
                {
                    handTo(paths);
                }
            },
            null);
        try
        {
            return await answer.Task.WaitAsync(answerWait);
        }
        catch (TimeoutException)
        {
            return Interlocked.CompareExchange(ref state, 2, 0) == 1;
        }
    }

    /// <summary>
    /// Takes nothing more from later launches, as Lode exits: a launch from then on is told
    /// nothing was taken, and carries on by itself, rather than handing its folders to a copy
    /// that is closing its windows and quitting, where they would never open.
    /// </summary>
    public void StopTaking()
    {
        lock (gate)
        {
            stopped = true;
        }
    }

    /// <summary>
    /// Hands each later launch's paths to <paramref name="launched"/>, on the calling (UI)
    /// thread: those that came while Lode was starting up straight away, the rest as they come.
    /// </summary>
    public void HandTo(Action<string[]> launched)
    {
        List<string[]> earlier;
        lock (gate)
        {
            context = SynchronizationContext.Current ?? new SynchronizationContext();
            this.launched = launched;
            earlier = waiting;
            waiting = [];
        }

        foreach (var paths in earlier)
        {
            launched(paths);
        }
    }

    public void Dispose()
    {
        cancel.Cancel();
        cancel.Dispose();
        if (IsFirst)
        {
            mutex.ReleaseMutex();
        }

        mutex.Dispose();
    }
}
