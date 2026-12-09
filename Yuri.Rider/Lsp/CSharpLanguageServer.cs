using System.Diagnostics;
using Yuri.Rider.Models;
using TKCode.Arc.Editor.Lsp;

namespace Yuri.Rider.Lsp;

/// <summary>
/// A C# language server the app can start: the program to run and how its command line goes. The server is a process
/// the app talks to over its standard streams, so nothing of Roslyn runs in this process and the app stays NativeAOT
/// compatible.
/// </summary>
/// <param name="FileName">The program: a path, or a name the system finds on PATH.</param>
/// <param name="Arguments">The arguments in front of the ones the workspace adds (the solution).</param>
/// <param name="IsOmniSharp">Whether the server is OmniSharp, whose LSP mode is <c>-lsp</c> and takes the solution as
/// a plain argument; csharp-ls speaks over its streams by default and takes <c>--solution</c>.</param>
public sealed record LanguageServerCommand(string FileName, IReadOnlyList<string> Arguments, bool IsOmniSharp) {
    /// <summary>The program's name, for the status bar and the output.</summary>
    public string DisplayName => Path.GetFileName(FileName);
}

/// <summary>Finds the C# language server to start.</summary>
public static class CSharpLanguageServerLocator {
    /// <summary>Where <c>dotnet tool install</c> puts tools, searched before PATH.</summary>
    private static readonly string DotNetTools =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "tools");

    /// <summary>
    /// The language server to start, or null when there is none. <paramref name="setting" /> is the text of the
    /// Settings page: the program and its arguments. Left empty, a csharp-ls on PATH or in the .NET tools folder is
    /// used, and failing that an OmniSharp there.
    /// </summary>
    public static LanguageServerCommand? Locate(string? setting)
    {
        if (SplitCommand(setting) is [string program, .. var arguments]) {
            return new LanguageServerCommand(program, arguments, program.Contains("omnisharp", StringComparison.OrdinalIgnoreCase));
        }

        string? csharpLs = FindProgram("csharp-ls");
        // csharp-ls speaks over its standard streams by default (recent versions take no option for it at all).
        if (csharpLs is not null) {
            return new LanguageServerCommand(csharpLs, [], false);
        }

        string? omniSharp = FindProgram("OmniSharp");
        return omniSharp is not null ? new LanguageServerCommand(omniSharp, ["-lsp"], true) : null;
    }

    /// <summary>
    /// The first program of <paramref name="name" /> on the .NET tools folder and PATH; a name with a folder in it is
    /// taken as a path. Null when there is no such program.
    /// </summary>
    private static string? FindProgram(string name)
    {
        string fileName = Path.GetFileName(name);
        if (fileName != name) {
            return File.Exists(name) ? Path.GetFullPath(name) : null;
        }

        foreach (string folder in SearchFolders()) {
            string candidate = Path.Combine(folder, fileName);
            if (File.Exists(candidate)) {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>The folders a program is looked up in: the .NET tools folder, then those of PATH.</summary>
    private static IEnumerable<string> SearchFolders()
    {
        yield return DotNetTools;
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (path is null) {
            yield break;
        }

        foreach (string folder in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)) {
            yield return folder;
        }
    }

    /// <summary>Splits a command line into its words: spaces separate them, and quotes keep the ones inside a path.</summary>
    private static string[] SplitCommand(string? text)
    {
        var words = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) {
            return [];
        }

        var word = new System.Text.StringBuilder();
        char? quote = null;
        foreach (char character in text) {
            if (quote is not null) {
                if (character == quote) {
                    quote = null;
                } else {
                    word.Append(character);
                }
            } else if (character is '"' or '\'') {
                quote = character;
            } else if (char.IsWhiteSpace(character)) {
                if (word.Length > 0) {
                    words.Add(word.ToString());
                    word.Clear();
                }
            } else {
                word.Append(character);
            }
        }

        if (word.Length > 0) {
            words.Add(word.ToString());
        }

        return words.ToArray();
    }
}

/// <summary>
/// A C# language server the app started, and the client that speaks to it. Create it with <see cref="StartAsync" />,
/// attach its <see cref="Client" /> to the editors of the open C# files, and dispose it to stop the server.
/// </summary>
public sealed class CSharpLanguageServer : IAsyncDisposable {
    /// <summary>How many of the server's error-stream lines are kept.</summary>
    private const int MaxErrorLines = 40;

    /// <summary>The server's process; it ends with the session.</summary>
    private readonly Process _process;

    /// <summary>
    /// The server's last lines on its error stream, oldest first. They are kept for when it fails: a server says why
    /// there, while what it has to say while it runs comes through the protocol (window/logMessage).
    /// </summary>
    private readonly Queue<string> _errorLines = new();

    private CSharpLanguageServer(Process process, LanguageClient client, LspChannel channel)
    {
        _process = process;
        Client = client;
        Channel = channel;
    }

    /// <summary>The client of the session: started, and to be attached to the editors.</summary>
    public LanguageClient Client { get; }

    /// <summary>
    /// The tap on the session's wires: the diagnostics it publishes and the navigation answers of Ctrl+click and F12
    /// (see <see cref="LspChannel" />).
    /// </summary>
    public LspChannel Channel { get; }

    /// <summary>The program's name, for the status bar and the output.</summary>
    public string DisplayName { get; private init; } = "";

    /// <summary>The server's last lines on its error stream, oldest first; for the Output when it fails or exits.</summary>
    public string RecentOutput {
        get {
            lock (_errorLines) {
                return string.Join('\n', _errorLines);
            }
        }
    }

    /// <summary>Raised on the UI thread when the connection ends without a stop: the server exited, or a stream failed.</summary>
    public event Action? Exited;

    /// <summary>
    /// Starts <paramref name="command" /> for <paramref name="project" /> and initializes the session. The server
    /// gets the project's solution to load (see <see cref="CodeProject.FindSolution" />); what it reports through the
    /// protocol goes to <paramref name="log" />, on any thread. When it cannot start, what it wrote to its error
    /// stream is in the message of the exception.
    /// </summary>
    public static async Task<CSharpLanguageServer> StartAsync(LanguageServerCommand command, CodeProject project, Action<string> log,
        CancellationToken cancellationToken = default)
    {
        List<string> arguments = [.. command.Arguments];
        if (IsCSharpLs(command) && !command.Arguments.Any(argument => argument is "--features" or "-f")) {
            // csharp-ls names a library symbol's definition as a metadata URI only with its metadata-uris feature,
            // and answers the csharp/metadata request with the decompiled source (LspChannel follows jumps there).
            arguments.AddRange(["--features", "metadata-uris"]);
        }

        if (project.FindSolution() is { } solution) {
            if (command.IsOmniSharp) {
                arguments.Add(solution);
            } else {
                arguments.AddRange(["--solution", solution]);
            }
        }

        var start = new ProcessStartInfo(command.FileName) {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = project.RootDirectory
        };
        foreach (string argument in arguments) {
            start.ArgumentList.Add(argument);
        }

        Process process = Process.Start(start) ?? throw new InvalidOperationException($"{command.DisplayName} did not start.");
        // The tap sits between the client and the server's streams: it keeps the diagnostics and answers the app's
        // own navigation questions (see LspChannel).
        var channel = new LspChannel(process.StandardInput.BaseStream, process.StandardOutput.BaseStream);
        var client = new LanguageClient(new LanguageClientOptions {
            Name = "csharp",
            ClientName = "Yuri.Rider",
            RootUri = new Uri(project.RootDirectory + Path.DirectorySeparatorChar)
        });
        var server = new CSharpLanguageServer(process, client, channel) { DisplayName = command.DisplayName };
        client.LogMessage += (_, e) => log($"{command.DisplayName}: {e.Message}");
        client.Disconnected += server.OnDisconnected;
        server.ReadErrors();

        try {
            // Messages from the server are handled on the synchronization context current here: start on the UI thread.
            await client.StartAsync(channel.ClientInput, channel.ClientOutput, cancellationToken);
        } catch (Exception e) {
            await server.DisposeAsync();
            throw new InvalidOperationException(e.Message + Environment.NewLine + server.RecentOutput, e);
        }

        return server;
    }

    /// <summary>Ends the session and stops the server; one the server already left, only its process is released.</summary>
    public async ValueTask DisposeAsync()
    {
        Exited = null;
        try {
            await Client.StopAsync();
        } catch (Exception e) when (e is InvalidOperationException or IOException or System.Text.Json.JsonException) {
            // The server is gone already.
        }

        Channel.Dispose();
        Client.Dispose();
        try {
            if (!_process.HasExited) {
                _process.Kill(entireProcessTree: true);
            }
        } catch (InvalidOperationException) {
            // It exited in the meantime.
        }

        _process.Dispose();
    }

    /// <summary>Forwards the end of the connection as <see cref="Exited" />.</summary>
    private void OnDisconnected(object? sender, EventArgs e)
    {
        Exited?.Invoke();
    }

    /// <summary>Whether the server to start is csharp-ls (its optional features are its own command line).</summary>
    private static bool IsCSharpLs(LanguageServerCommand command)
    {
        return Path.GetFileName(command.FileName).Contains("csharp-ls", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reads the server's error stream in the background and keeps its last lines (see <see cref="RecentOutput" />).</summary>
    private void ReadErrors()
    {
        Task.Run(async () => {
            try {
                while (await _process.StandardError.ReadLineAsync() is { } line) {
                    lock (_errorLines) {
                        _errorLines.Enqueue(line);
                        while (_errorLines.Count > MaxErrorLines) {
                            _errorLines.Dequeue();
                        }
                    }
                }
            } catch (Exception e) when (e is IOException or ObjectDisposedException) {
                // The server is gone.
            }
        });
    }
}
