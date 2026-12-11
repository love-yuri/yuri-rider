using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Yuri.Rider.Editor.Lsp;
using Yuri.Rider.Models;

namespace Yuri.Rider.Lsp;

/// <summary>
/// How the Roslyn language server is run where it was found (see <see cref="RoslynLanguageServerLocator.Locate" />).
/// </summary>
/// <param name="FileName">The program: the server's own executable, or <c>dotnet</c> for a server that has only a .dll.</param>
/// <param name="ProgramArguments">What follows the program: the server's .dll under dotnet, or nothing.</param>
/// <param name="Version">The program's version, as far as its file tells it; null when it tells none.</param>
public sealed record RoslynLanguageServerCommand(string FileName, IReadOnlyList<string> ProgramArguments, string? Version);

/// <summary>Finds the Roslyn language server in the folder next to the app's program.</summary>
public static class RoslynLanguageServerLocator {
    /// <summary>
    /// How deep below the folder's top level the server is looked for. A tool package dropped in unopened keeps its
    /// programs eight folders down (<c>.store/roslyn-language-server/&lt;version&gt;/&lt;package&gt;/&lt;version&gt;/tools/&lt;tfm&gt;/&lt;rid&gt;/</c>).
    /// </summary>
    private const int MaxDepth = 8;

    /// <summary>
    /// The server to start, or null when the folder is not there or holds none of its programs. The programs are the
    /// server itself (<c>Microsoft.CodeAnalysis.LanguageServer</c>, spoken to over its streams) and, failing that, the
    /// tool's thin client (<c>roslyn-language-server</c>, which starts the server); each as the platform's executable,
    /// then as a .dll run by dotnet. The folder's own files come first, then those of the folders below it.
    /// </summary>
    public static RoslynLanguageServerCommand? Locate() {
        string folder = Path.Combine(AppContext.BaseDirectory, RoslynLanguageServer.FolderName);
        if (!Directory.Exists(folder)) {
            return null;
        }

        var pending = new Queue<(string Folder, int Depth)>();
        pending.Enqueue((folder, 0));
        while (pending.Count > 0) {
            (string current, int depth) = pending.Dequeue();
            if (FindIn(current) is { } command) {
                return command;
            }

            if (depth < MaxDepth) {
                try {
                    foreach (string subfolder in Directory.EnumerateDirectories(current)) {
                        pending.Enqueue((subfolder, depth + 1));
                    }
                } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                    // A folder that cannot be read is skipped.
                }
            }
        }

        return null;
    }

    /// <summary>The server's program in the folder <paramref name="folder" />, in the order <see cref="Locate" /> takes them.</summary>
    private static RoslynLanguageServerCommand? FindIn(string folder) {
        string extension = OperatingSystem.IsWindows() ? ".exe" : "";
        foreach (string name in new[] { "Microsoft.CodeAnalysis.LanguageServer", "roslyn-language-server" }) {
            string program = Path.Combine(folder, name + extension);
            if (File.Exists(program)) {
                return new RoslynLanguageServerCommand(program, [], VersionOf(program));
            }

            string assembly = Path.Combine(folder, name + ".dll");
            if (File.Exists(assembly)) {
                return new RoslynLanguageServerCommand("dotnet", [assembly], null);
            }
        }

        return null;
    }

    /// <summary>The product version the program's file names, up to its build metadata; null when it names none.</summary>
    private static string? VersionOf(string program) {
        // A version such as "5.13.0-1.26514.10+d82b7f7d": what follows the plus is the commit it was built from.
        string? version = FileVersionInfo.GetVersionInfo(program).ProductVersion?.Split('+')[0];
        return version is { Length: > 0 } ? version : null;
    }
}

/// <summary>
/// The Roslyn language server the app started, and the client that speaks to it. Create it with
/// <see cref="StartAsync" />, attach its <see cref="Client" /> to the editors of the open C# files, and dispose it to
/// stop the server. The server is a process of its own, so nothing of Roslyn runs in this process and the app stays
/// NativeAOT compatible.
/// </summary>
public sealed class RoslynLanguageServer : IAsyncDisposable {
    /// <summary>The folder next to the app's program that holds the server (see <see cref="RoslynLanguageServerLocator" />).</summary>
    public const string FolderName = "RoslynLs";

    /// <summary>How many of the server's error-stream lines are kept.</summary>
    private const int MaxErrorLines = 40;

    /// <summary>The server's process; it ends with the session.</summary>
    private readonly Process _process;

    /// <summary>
    /// The server's last lines on its error stream, oldest first. They are kept for when it fails: a server says why
    /// there, while what it has to say while it runs comes through the protocol (window/logMessage).
    /// </summary>
    private readonly Queue<string> _errorLines = new();

    private RoslynLanguageServer(Process process, LanguageClient client) {
        _process = process;
        Client = client;
    }

    /// <summary>The client of the session: started, and to be attached to the editors.</summary>
    public LanguageClient Client { get; }

    /// <summary>The server's version, as far as its program's file tells it; null when it tells none.</summary>
    public string? Version { get; private init; }

    /// <summary>The server's last lines on its error stream, oldest first; shown when it fails or exits.</summary>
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
    /// speaks over its standard streams, sends no telemetry, ends by itself once this process is gone, and is told
    /// which solution or projects to load (<see cref="CodeProject.SolutionFile" />, <see cref="CodeProject.ProjectFiles" />).
    /// What it reports through the protocol goes to <paramref name="log" />, on any thread. When it cannot start, what
    /// it wrote to its error stream is in the message of the exception.
    /// </summary>
    public static async Task<RoslynLanguageServer> StartAsync(RoslynLanguageServerCommand command, CodeProject project,
        Action<string>? log = null, CancellationToken cancellationToken = default) {
        var start = new ProcessStartInfo(command.FileName) {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = project.RootDirectory
        };
        foreach (string argument in command.ProgramArguments) {
            start.ArgumentList.Add(argument);
        }

        foreach (string argument in new[] { "--stdio", "--clientProcessId", Environment.ProcessId.ToString(CultureInfo.InvariantCulture), "--telemetryLevel", "off" }) {
            start.ArgumentList.Add(argument);
        }

        Process process = Process.Start(start) ?? throw new InvalidOperationException($"{Path.GetFileName(command.FileName)} did not start.");
        bool loadsProjects = project.SolutionFile is not null || project.ProjectFiles.Count > 0;
        var client = new LanguageClient(new LanguageClientOptions {
            Name = "csharp",
            ClientName = "Yuri.Rider",
            RootUri = new Uri(project.RootDirectory + Path.DirectorySeparatorChar),
            // Opened before the solution is loaded, a file is taken for one that stands alone: no member completions.
            WaitForProjectInitialization = loadsProjects
        });
        var server = new RoslynLanguageServer(process, client) { Version = command.Version };
        if (log is not null) {
            client.LogMessage += (_, e) => log($"{Path.GetFileName(command.FileName)}: {e.Message}");
        }

        client.Disconnected += server.OnDisconnected;
        server.ReadErrors();

        try {
            // Messages from the server are handled on the synchronization context current here: start on the UI thread.
            await client.StartAsync(process.StandardOutput.BaseStream, process.StandardInput.BaseStream, cancellationToken);
            server.TellWhatToLoad(project);
        } catch (Exception e) when (e is not OperationCanceledException) {
            await server.DisposeAsync();
            throw new InvalidOperationException(e.Message + Environment.NewLine + server.RecentOutput, e);
        }

        return server;
    }

    /// <summary>Tells the running server what to load: the solution (<c>solution/open</c>), else the projects (<c>project/open</c>).</summary>
    private void TellWhatToLoad(CodeProject project) {
        if (project.SolutionFile is not null) {
            Client.SendNotification("solution/open", Notification("solution", [new Uri(project.SolutionFile).AbsoluteUri]));
        } else if (project.ProjectFiles.Count > 0) {
            Client.SendNotification("project/open", Notification("projects",
                [.. project.ProjectFiles.Select(file => new Uri(file).AbsoluteUri)]));
        }
    }

    /// <summary>A JSON object with <paramref name="name" />: the one URI given as a value, several as an array.</summary>
    private static string Notification(string name, IReadOnlyList<string> uris) {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) {
            writer.WriteStartObject();
            writer.WritePropertyName(name);
            if (uris.Count == 1) {
                writer.WriteStringValue(uris[0]);
            } else {
                writer.WriteStartArray();
                foreach (string uri in uris) {
                    writer.WriteStringValue(uri);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>Ends the session and stops the server; one the server already left, only its process is released.</summary>
    public async ValueTask DisposeAsync() {
        Exited = null;
        try {
            await Client.StopAsync();
        } catch (Exception e) when (e is InvalidOperationException or IOException or JsonException) {
            // The server is gone already.
        }

        Client.Dispose();
        try {
            // The server starts processes of its own (the MSBuild host); they go with it.
            if (!_process.HasExited) {
                _process.Kill(entireProcessTree: true);
            }
        } catch (Exception e) when (e is InvalidOperationException or Win32Exception) {
            // It exited in the meantime.
        }

        _process.Dispose();
    }

    /// <summary>Forwards the end of the connection as <see cref="Exited" />.</summary>
    private void OnDisconnected(object? sender, EventArgs e) {
        Exited?.Invoke();
    }

    /// <summary>Reads the server's error stream in the background and keeps its last lines (see <see cref="RecentOutput" />).</summary>
    private void ReadErrors() {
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
