using System.Reflection;
using System.Text.Encodings.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

/// <summary>
/// The MCP server, <c>lode --mcp</c>, over stdin and stdout, for an AI assistant to read where
/// the user's repositories stand, as the Git column does (<see cref="RepositoryTools"/>), and to
/// clean up branches as Clean up branches does (<see cref="BranchTools"/>). An assistant starts
/// one for each of its sessions. It opens no window, and asks nothing of a Lode running, as the
/// tools read git themselves, so they work whether Lode is running or not. Stdout is the protocol, so every
/// log line goes to stderr, which an assistant keeps in its own log.
/// </summary>
static class McpHost
{
    /// <summary>
    /// What the tools' arguments and results are marshalled with, and what their output schemas
    /// are generated from. The SDK's defaults leave a null member out of the JSON, while the
    /// schema it generates from the same record lists every constructor parameter as required,
    /// nullable or not: a client validating a result against its schema would reject the whole
    /// call for a branch with no remote branch to delete. So nulls are written. Nor are
    /// apostrophes and the like escaped, as the JSON is what the assistant reads: "isn\u0027t
    /// pushed" said less, in more tokens.
    /// </summary>
    public static JsonSerializerOptions ToolSerializerOptions { get; } =
        new(McpJsonUtilities.DefaultOptions)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

    /// <summary>
    /// Who the server says it is when an assistant connects.
    /// </summary>
    public static Implementation ServerInfo { get; } = new()
    {
        Name = "Lode",
        Title = "Lode",
        Version = typeof(McpHost).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0"
    };

    /// <summary>
    /// Serves until the assistant closes stdin. The options are read at each call, not once
    /// here, so a code folder or Stale after changed in Lode holds from the next call on, and
    /// never written.
    /// </summary>
    public static async Task<int> Run(Cancel cancel)
    {
        var (input, output) = TakeStandardStreams();
        await using (input)
        await using (output)
        {
            using var host = Build(
                new(() => Settings.ReadQuietly(Settings.DefaultPath), TimeProvider.System),
                _ => _.WithStreamServerTransport(input, output));
            await host.RunAsync(cancel);
        }

        return 0;
    }

    // Kept open for as long as the process runs, as its standard input and output.
    static SafeFileHandle? nul;

    /// <summary>
    /// Stdin and stdout as streams for the protocol alone, and the process's standard handles
    /// pointed at NUL from then on, for git and whatever else the tools start. A process started
    /// with the stdin the transport was waiting to read from was held up till that read came
    /// back, at the assistant's next message, which, waiting on the answer, it never sent: every
    /// call hung. A process writing to the stdout it was started with would write into the
    /// protocol. Nor are the protocol's handles inherited, so a process git leaves running can't
    /// keep the assistant from seeing the server go.
    /// </summary>
    static (Stream Input, Stream Output) TakeStandardStreams()
    {
        var input = Console.OpenStandardInput();
        var output = Console.OpenStandardOutput();
        foreach (var which in (int[]) [StandardInputHandle, StandardOutputHandle])
        {
            SetHandleInformation(GetStdHandle(which), HandleFlagInherit, 0);
        }

        nul = File.OpenHandle("NUL", FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Inheritable);
        SetStdHandle(StandardInputHandle, nul.DangerousGetHandle());
        SetStdHandle(StandardOutputHandle, nul.DangerousGetHandle());
        return (input, output);
    }

    /// <summary>
    /// The server, on the transport <paramref name="transport"/> adds, which a test gives as
    /// streams of its own. Empty of the defaults a host otherwise has: those read appsettings.json
    /// from the folder the assistant started the server in, a repository say, and watch it for
    /// changes, for as long as the session lasts.
    /// </summary>
    internal static IHost Build(ToolContext context, Action<IMcpServerBuilder> transport)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new());
        builder.Logging.AddConsole(_ => _.LogToStandardErrorThreshold = LogLevel.Trace);
        builder.Services.AddSingleton(context);
        builder.Services.AddSingleton(_ => new IdleCollection(context.Time));
        var server = builder.Services.AddMcpServer(_ =>
        {
            _.ServerInfo = ServerInfo;
            _.ServerInstructions = McpInstructions.Text;
        });
        transport(server);
        server
            .WithRequestFilters(_ => _.AddCallToolFilter(CollectOnceIdle))
            .WithTools<RepositoryTools>(ToolSerializerOptions)
            .WithTools<BranchTools>(ToolSerializerOptions);
        return builder.Build();
    }

    // Each call told to the IdleCollection, as it begins and once it is done, however it ends.
    static McpRequestHandler<CallToolRequestParams, CallToolResult> CollectOnceIdle(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancel) =>
        {
            var idle = request.Services!.GetRequiredService<IdleCollection>();
            idle.Started();
            try
            {
                return await next(request, cancel);
            }
            finally
            {
                idle.Finished();
            }
        };
}
