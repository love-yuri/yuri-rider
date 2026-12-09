using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Yuri.Rider.Models;
using TKCode.Arc.Editor;

namespace Yuri.Rider.Lsp;

/// <summary>
/// A tap on the wires of a language server session: it watches the messages the server and the Arc language client
/// exchange and takes what the app needs without disturbing the rest. It keeps the diagnostics the server publishes
/// (the inline error layer reads them), answers its own navigation requests (Ctrl+click go to definition), and empties
/// the code lens answers the editor cannot act on — a lens command has no host to run it, and each lens takes a row
/// that would push the editor's lines apart. Create it with the server's streams before the client starts, and give
/// the client <see cref="ClientInput" /> and <see cref="ClientOutput" /> in place of the raw streams.
/// </summary>
public sealed class LspChannel : IDisposable {
    /// <summary>The prefix of this channel's own message ids: the client never sees answers with it.</summary>
    private const string IdPrefix = "yuri.rider:";

    /// <summary>How long a navigation request waits for the server before it gives up.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Where a jump's answer is before it opens: a document URI, which may be a library symbol's metadata URI.</summary>
    /// <param name="Document">The document the symbol is in.</param>
    /// <param name="Line">The line, counting from 1.</param>
    /// <param name="Column">The column, counting from 1.</param>
    private sealed record RawLocation(Uri Document, int Line, int Column);

    /// <summary>The messages of this channel that wait for an answer, by id.</summary>
    private readonly ConcurrentDictionary<string, TaskCompletionSource<JsonElement?>> _pending = new();

    /// <summary>The request ids of the client's code lens requests, whose answers are emptied.</summary>
    private readonly ConcurrentDictionary<string, byte> _codeLensRequests = new();

    /// <summary>What serializes the writes of the client's message loop and this channel's own requests.</summary>
    private readonly object _writeLock = new();

    /// <summary>The answer id after <see cref="IdPrefix" />; ids count up and are unique per channel.</summary>
    private int _nextId;

    /// <summary>Whether the session is over and the messages are done with.</summary>
    private bool _disposed;

    /// <summary>Wires the channel into the streams of a language server session.</summary>
    /// <param name="toServer">The stream the client writes its messages to (the server's input).</param>
    /// <param name="fromServer">The stream the client reads the server's messages from (the server's output).</param>
    public LspChannel(Stream toServer, Stream fromServer)
    {
        ClientOutput = new ToServerStream(this, toServer);
        ClientInput = new FromServerStream(this, fromServer);
    }

    /// <summary>The stream the language client writes its messages to (the server's input).</summary>
    public Stream ClientOutput { get; }

    /// <summary>The stream the language client reads the server's messages from (the server's output).</summary>
    public Stream ClientInput { get; }

    /// <summary>
    /// Raised on the session's read thread when the server published a document's problems: the document's URI and
    /// its diagnostics, empty when it has none any more. Listeners on the UI thread marshal the change themselves.
    /// </summary>
    public event Action<Uri, IReadOnlyList<EditorDiagnostic>>? DiagnosticsChanged;

    /// <summary>
    /// Asks the server where the symbol at a document position is defined, and failing that where it is implemented
    /// (the jump Ctrl+click and F12 make). Lines and columns count from 1 like the editor's. A symbol of a library
    /// (a package, the framework) comes back as the decompiled source of its assembly, kept as a file of the metadata
    /// cache and known to the server by its <c>csharp:</c> URI, which the document keeps. <paramref name="document" />
    /// is the URI the server knows the asked document by, a <c>csharp:</c> URI included. Null when the server knows no
    /// such symbol, no server serves the document, or the answer does not come in time.
    /// </summary>
    public async Task<NavigationTarget?> RequestNavigationAsync(Uri document, int line, int column,
        CancellationToken cancellationToken = default)
    {
        foreach (string method in new[] { "textDocument/definition", "textDocument/implementation" }) {
            if (await RequestLocationsAsync(document, line - 1, column - 1, method, cancellationToken).ConfigureAwait(false) is
                [var first, ..]) {
                return await OpenLocationAsync(first, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    /// <summary>
    /// Where the document declares a member named <paramref name="name" />: asked of the server's outline of the
    /// document, the tree of its symbols. The first declaration that is not at <paramref name="line" /> :
    /// <paramref name="column" /> answers (a generic member is outlined as <c>Name&lt;T&gt;</c>, which counts for its
    /// name). A jump to a member of the same decompiled source needs this: the server places no location for a symbol
    /// declared in such a source (it is no file on disk), while its outline has the declaration. Null when the
    /// document declares no such member, no server serves it, or the answer does not come in time.
    /// </summary>
    /// <param name="document">The document's URI as the server knows it.</param>
    /// <param name="name">The name of the member, as the text spells it.</param>
    /// <param name="line">The line the jump starts from, counting from 1.</param>
    /// <param name="column">The column the jump starts from, counting from 1.</param>
    /// <param name="cancellationToken">What ends the wait for the answer.</param>
    public async Task<TextPosition?> RequestDeclarationAsync(Uri document, string name, int line, int column,
        CancellationToken cancellationToken = default)
    {
        JsonElement? answer = await RequestAsync("textDocument/documentSymbol", json => {
            json.WriteStartObject("textDocument");
            json.WriteString("uri", document.AbsoluteUri);
            json.WriteEndObject();
        }, cancellationToken).ConfigureAwait(false);

        return answer is { } symbols ? FindDeclaration(symbols, name, line - 1, column - 1) : null;
    }

    /// <summary>
    /// The first declaration of <paramref name="name" /> in a document-symbol answer, which is a tree (symbols with
    /// <c>children</c>) or a flat list (symbols with a <c>location</c>), skipping the one at the origin. Lines and
    /// characters count from 0 in the answer and from 1 in the result.
    /// </summary>
    private static TextPosition? FindDeclaration(JsonElement node, string name, int line, int character)
    {
        if (node.ValueKind == JsonValueKind.Array) {
            foreach (JsonElement child in node.EnumerateArray()) {
                if (FindDeclaration(child, name, line, character) is { } found) {
                    return found;
                }
            }

            return null;
        }

        if (node.ValueKind != JsonValueKind.Object) {
            return null;
        }

        if (node.TryGetProperty("name", out var symbolName) &&
            symbolName.GetString() is { } outlined &&
            (outlined == name || outlined.StartsWith(name + "<", StringComparison.Ordinal)) &&
            StartOf(node) is { } start &&
            (start.Line != line || start.Character != character)) {
            return new TextPosition(start.Line + 1, start.Character + 1);
        }

        if (node.TryGetProperty("children", out var children)) {
            foreach (JsonElement child in children.EnumerateArray()) {
                if (FindDeclaration(child, name, line, character) is { } found) {
                    return found;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The start of a symbol's range: the range it selects (the declaration's name), or else the range at its
    /// location. Null when the symbol names none.
    /// </summary>
    /// <summary>
    /// The start of a symbol's range: the range it selects (the declaration's name), or else the range at its
    /// location. Null when the symbol names none.
    /// </summary>
    private static (int Line, int Character)? StartOf(JsonElement symbol)
    {
        JsonElement range = symbol.TryGetProperty("selectionRange", out var selection) ? selection
            : symbol.TryGetProperty("range", out var own) ? own
            : symbol.TryGetProperty("location", out var located) && located.TryGetProperty("range", out var atLocation) ? atLocation
            : default;
        return range.ValueKind == JsonValueKind.Object &&
               range.TryGetProperty("start", out var start) &&
               start.TryGetProperty("line", out var line) &&
               start.TryGetProperty("character", out var character)
            ? (line.GetInt32(), character.GetInt32())
            : null;
    }

    /// <summary>
    /// Where a jump's answer opens: the file it names when it is a file of the project, or the decompiled source of a
    /// library symbol, asked of the server and kept in the metadata cache. A decompiled document keeps the server's
    /// <c>csharp:</c> URI as what the server knows it by (<see cref="NavigationTarget.ServerUri" />): the server holds
    /// that source in its workspace under that URI, so the language features work in the document that shows it, and
    /// a jump from there goes on from the same URI.
    /// </summary>
    private async Task<NavigationTarget?> OpenLocationAsync(RawLocation location, CancellationToken cancellationToken)
    {
        if (location.Document.IsFile) {
            return new NavigationTarget(location.Document.LocalPath, location.Line, location.Column);
        }

        JsonElement? answer = await RequestAsync("csharp/metadata", json => {
            json.WriteStartObject("textDocument");
            json.WriteString("uri", location.Document.AbsoluteUri);
            json.WriteEndObject();
        }, cancellationToken).ConfigureAwait(false);
        if (answer is not { } metadata ||
            !metadata.TryGetProperty("source", out var sourceValue) ||
            sourceValue.GetString() is not { Length: > 0 } source) {
            return null;
        }

        // The file is named after the symbol the server says the source is of, in the folder of its assembly.
        string symbol = metadata.TryGetProperty("symbolName", out var symbolValue) && symbolValue.GetString() is { Length: > 0 } name
            ? name
            : location.Document.Segments[^1];
        string? assembly = metadata.TryGetProperty("assemblyName", out var assemblyValue) ? assemblyValue.GetString() : null;
        return MetadataSource.Save(assembly, symbol, source) is { } path
            ? new NavigationTarget(path, location.Line, location.Column, location.Document)
            : null;
    }

    /// <summary>Ends the session for this channel: the pending questions are answered with nothing.</summary>
    public void Dispose()
    {
        _disposed = true;
        foreach (var answer in _pending.Values) {
            answer.TrySetResult(null);
        }

        _pending.Clear();
    }

    /// <summary>
    /// The places <paramref name="method" /> (a document position request) answers with, nearest first; empty when
    /// the server answers with none. <paramref name="line" /> and <paramref name="character" /> count from 0, as the
    /// protocol numbers them. A library symbol's document is a <c>csharp:/metadata/...</c> URI, not a file.
    /// </summary>
    private async Task<IReadOnlyList<RawLocation>> RequestLocationsAsync(Uri document, int line, int character,
        string method, CancellationToken cancellationToken)
    {
        if (_disposed) {
            return [];
        }

        string id = IdPrefix + Interlocked.Increment(ref _nextId);
        var answer = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        try {
            byte[] frame = FrameRequest(id, method, json => {
                json.WriteStartObject("textDocument");
                json.WriteString("uri", document.AbsoluteUri);
                json.WriteEndObject();
                json.WriteStartObject("position");
                json.WriteNumber("line", line);
                json.WriteNumber("character", character);
                json.WriteEndObject();
            });
            ClientOutput.Write(frame);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            await using var registration = timeout.Token.Register(() => answer.TrySetResult(null)).ConfigureAwait(false);
            JsonElement? result = await answer.Task.ConfigureAwait(false);
            return result is { } value ? ParseLocations(value) : [];
        } catch (OperationCanceledException) {
            return [];
        } finally {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>
    /// Sends one request of this channel and waits for its answer: the result the server answered with, or null when
    /// it answered with an error, the session ended, or the answer took too long. <paramref name="writeParams" />
    /// writes the request's params.
    /// </summary>
    private async Task<JsonElement?> RequestAsync(string method, Action<Utf8JsonWriter> writeParams,
        CancellationToken cancellationToken)
    {
        if (_disposed) {
            return null;
        }

        string id = IdPrefix + Interlocked.Increment(ref _nextId);
        var answer = new TaskCompletionSource<JsonElement?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[id] = answer;
        try {
            ClientOutput.Write(FrameRequest(id, method, writeParams));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(RequestTimeout);
            await using var registration = timeout.Token.Register(() => answer.TrySetResult(null)).ConfigureAwait(false);
            return await answer.Task.ConfigureAwait(false);
        } catch (OperationCanceledException) {
            return null;
        } finally {
            _pending.TryRemove(id, out _);
        }
    }

    /// <summary>The frame of one request of this channel: the header and the body as one buffer.</summary>
    private static byte[] FrameRequest(string id, string method, Action<Utf8JsonWriter> writeParams)
    {
        var body = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(body)) {
            json.WriteStartObject();
            json.WriteString("jsonrpc", "2.0");
            json.WriteString("id", id);
            json.WriteString("method", method);
            json.WriteStartObject("params");
            writeParams(json);
            json.WriteEndObject();
            json.WriteEndObject();
        }

        return Frame(body.WrittenSpan);
    }

    /// <summary>The header of a message and its body, in one buffer (as the client frames its own).</summary>
    private static byte[] Frame(ReadOnlySpan<byte> body)
    {
        byte[] header = Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n");
        var message = new byte[header.Length + body.Length];
        header.CopyTo(message, 0);
        body.CopyTo(message.AsSpan(header.Length));
        return message;
    }

    /// <summary>The frame of an answer whose result is an empty list, in place of the one it had.</summary>
    private static byte[] FrameEmptyResult(string id)
    {
        var body = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(body)) {
            json.WriteStartObject();
            json.WriteString("jsonrpc", "2.0");
            json.WriteString("id", id);
            json.WriteStartArray("result");
            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Frame(body.WrittenSpan);
    }

    /// <summary>The places a definition (or implementation) answer names: its first shape is a single location.</summary>
    private static List<RawLocation> ParseLocations(JsonElement result)
    {
        var targets = new List<RawLocation>();
        switch (result.ValueKind) {
            case JsonValueKind.Object:
                AddLocation(targets, result);
                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in result.EnumerateArray()) {
                    if (item.ValueKind == JsonValueKind.Object) {
                        AddLocation(targets, item);
                    }
                }
                break;
        }

        return targets;
    }

    /// <summary>Adds the place one answer item names: a location, or a link's target. Nothing usable is skipped.</summary>
    private static void AddLocation(List<RawLocation> targets, JsonElement item)
    {
        // A link names its target and the selection inside it; a location names its uri and range. Both put the
        // place to show in the range's start.
        if (!item.TryGetProperty("range", out var range) &&
            !item.TryGetProperty("targetSelectionRange", out range) &&
            !item.TryGetProperty("targetRange", out range)) {
            return;
        }

        if (!range.TryGetProperty("start", out var start) ||
            !start.TryGetProperty("line", out var line) ||
            !start.TryGetProperty("character", out var character)) {
            return;
        }

        JsonElement uriValue = item.TryGetProperty("uri", out var uri) ? uri
            : item.TryGetProperty("targetUri", out var targetUri) ? targetUri
            : default;
        if (uriValue.ValueKind != JsonValueKind.String ||
            uriValue.GetString() is not { } uriText ||
            !Uri.TryCreate(uriText, UriKind.Absolute, out Uri? document)) {
            return;
        }

        // Lines and columns count from 0 in the protocol and from 1 in the editor.
        targets.Add(new RawLocation(document, line.GetInt32() + 1, character.GetInt32() + 1));
    }

    /// <summary>Reads one message of the server on its way to the client, and takes what the app needs from it.</summary>
    private void OnServerMessage(byte[] frame, JsonElement root, List<byte> rewrite)
    {
        if (_disposed) {
            rewrite.AddRange(frame);
            return;
        }

        if (root.TryGetProperty("method", out var method)) {
            // A notification or a request from the server: publishDiagnostics is the one this channel reads; the
            // client takes the rest.
            if (method.GetString() == "textDocument/publishDiagnostics") {
                ReadDiagnostics(root);
            }

            rewrite.AddRange(frame);
            return;
        }

        if (!root.TryGetProperty("id", out var idValue) ||
            (!root.TryGetProperty("result", out _) && !root.TryGetProperty("error", out _))) {
            rewrite.AddRange(frame);
            return;
        }

        string id = idValue.ToString();
        if (id.StartsWith(IdPrefix, StringComparison.Ordinal)) {
            // This channel's own question: the answer goes to the one waiting for it, not to the client.
            if (_pending.TryRemove(id, out var answer)) {
                answer.TrySetResult(root.TryGetProperty("result", out var own) ? own.Clone() : null);
            }

            return;
        }

        if (_codeLensRequests.TryRemove(id, out _) && root.TryGetProperty("result", out _)) {
            rewrite.AddRange(FrameEmptyResult(id));
            return;
        }

        rewrite.AddRange(frame);
    }

    /// <summary>Reads what the server published for a document and raises <see cref="DiagnosticsChanged" />.</summary>
    private void ReadDiagnostics(JsonElement root)
    {
        if (!root.TryGetProperty("params", out var parameters) ||
            !parameters.TryGetProperty("uri", out var uriValue) ||
            uriValue.GetString() is not { } uriText ||
            !Uri.TryCreate(uriText, UriKind.Absolute, out Uri? document)) {
            return;
        }

        var diagnostics = new List<EditorDiagnostic>();
        if (parameters.TryGetProperty("diagnostics", out var items) && items.ValueKind == JsonValueKind.Array) {
            foreach (JsonElement item in items.EnumerateArray()) {
                if (ReadDiagnostic(item) is { } diagnostic) {
                    diagnostics.Add(diagnostic);
                }
            }
        }

        DiagnosticsChanged?.Invoke(document, diagnostics);
    }

    /// <summary>One published problem, or null when its message or place is missing.</summary>
    private static EditorDiagnostic? ReadDiagnostic(JsonElement item)
    {
        if (!item.TryGetProperty("message", out var messageValue) || messageValue.GetString() is not { } message ||
            !item.TryGetProperty("range", out var range) ||
            !range.TryGetProperty("start", out var start) ||
            !range.TryGetProperty("end", out var end) ||
            !start.TryGetProperty("line", out var startLine) ||
            !end.TryGetProperty("line", out var endLine)) {
            return null;
        }

        // The protocol counts severities from 1; a problem without one is an error.
        int severity = item.TryGetProperty("severity", out var severityValue) ? severityValue.GetInt32() : 1;
        return new EditorDiagnostic(startLine.GetInt32() + 1, endLine.GetInt32() + 1,
            (DiagnosticSeverity)Math.Clamp(severity - 1, 0, 3), message);
    }

    /// <summary>Notes a code lens request of the client, whose answer is emptied when it comes.</summary>
    private void OnClientMessage(ReadOnlySpan<byte> frame)
    {
        if (_disposed) {
            return;
        }

        // A write is a whole framed message: the header lines and the JSON body after the empty line.
        int headerEnd = frame.IndexOf("\r\n\r\n"u8);
        if (headerEnd < 0) {
            return;
        }

        try {
            using var message = JsonDocument.Parse(frame[(headerEnd + 4)..].ToArray());
            if (message.RootElement.TryGetProperty("id", out var id) &&
                message.RootElement.TryGetProperty("method", out var method) &&
                method.GetString() is "textDocument/codeLens" or "codeLens/resolve") {
                _codeLensRequests[id.ToString()] = 0;
            }
        } catch (JsonException) {
            // A message this channel cannot read is the client's to take.
        }
    }

    /// <summary>Watches the server's answers on their way to the client, and takes what the app needs from them.</summary>
    private sealed class FromServerStream : Stream {
        /// <summary>The bytes read but not watched whole yet: a message is inspected only once it has arrived.</summary>
        private readonly List<byte> _scan = [];

        /// <summary>The frames for the client, watched and possibly emptied of a result.</summary>
        private readonly Queue<byte[]> _ready = new();

        /// <summary>Where in the first ready frame the next byte goes.</summary>
        private int _readyOffset;

        private readonly LspChannel _channel;
        private readonly Stream _source;

        public FromServerStream(LspChannel channel, Stream source)
        {
            _channel = channel;
            _source = source;
        }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            while (!HasReady()) {
                // The source is the process's output: Read blocks until the server says something or it exits.
                byte[] chunk = new byte[16 * 1024];
                int read = _source.Read(chunk);
                if (read == 0) {
                    return 0;
                }

                Watch(chunk.AsSpan(0, read));
            }

            return Serve(buffer);
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            while (!HasReady()) {
                byte[] chunk = new byte[16 * 1024];
                int read = await _source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
                if (read == 0) {
                    return 0;
                }

                Watch(chunk.AsSpan(0, read));
            }

            return Serve(buffer.Span);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <summary>Whether a watched frame has bytes for the client.</summary>
        private bool HasReady()
        {
            while (_ready.Count > 0 && _readyOffset >= _ready.Peek().Length) {
                _ready.Dequeue();
                _readyOffset = 0;
            }

            return _ready.Count > 0;
        }

        /// <summary>Gives the client the next of the watched bytes.</summary>
        private int Serve(Span<byte> buffer)
        {
            byte[] head = _ready.Peek();
            int count = Math.Min(buffer.Length, head.Length - _readyOffset);
            head.AsSpan(_readyOffset, count).CopyTo(buffer);
            _readyOffset += count;
            return count;
        }

        /// <summary>Watches the bytes that just came: whole messages are inspected and kept for the client.</summary>
        private void Watch(ReadOnlySpan<byte> chunk)
        {
            _scan.AddRange(chunk);
            while (TryTakeFrame(out int frameEnd, out int bodyStart, out int bodyLength)) {
                var body = _scan.GetRange(bodyStart, bodyLength).ToArray();
                var frame = _scan.GetRange(0, frameEnd).ToArray();
                _scan.RemoveRange(0, frameEnd);

                var rewrite = new List<byte>();
                try {
                    using var message = JsonDocument.Parse(body);
                    _channel.OnServerMessage(frame, message.RootElement, rewrite);
                } catch (JsonException) {
                    // A message the channel cannot read goes to the client as it is.
                    rewrite.AddRange(frame);
                }

                if (rewrite.Count > 0) {
                    _ready.Enqueue(rewrite.ToArray());
                }
            }
        }

        /// <summary>
        /// The next whole message in the bytes watched: where its frame ends and where its body is (this is the LSP
        /// framing: "Content-Length: N" header lines, an empty line, then N body bytes). False while a message is
        /// still arriving; a head without a length is no message of this protocol and is dropped.
        /// </summary>
        private bool TryTakeFrame(out int frameEnd, out int bodyStart, out int bodyLength)
        {
            frameEnd = 0;
            bodyStart = 0;
            bodyLength = 0;
            var span = _scan.ToArray().AsSpan();
            int headerEnd = span.IndexOf("\r\n\r\n"u8);
            if (headerEnd < 0) {
                return false;
            }

            int length = -1;
            foreach (var line in Encoding.ASCII.GetString(span[..headerEnd]).Split("\r\n")) {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) {
                    length = int.Parse(line["Content-Length:".Length..].Trim());
                }
            }

            if (length < 0) {
                _scan.RemoveRange(0, headerEnd + 4);
                return TryTakeFrame(out frameEnd, out bodyStart, out bodyLength);
            }

            bodyStart = headerEnd + 4;
            if (span.Length < bodyStart + length) {
                return false;
            }

            bodyLength = length;
            frameEnd = bodyStart + length;
            return true;
        }
    }

    /// <summary>
    /// The client's messages on their way to the server: the client writes one whole message per call, and the lock
    /// keeps this channel's own requests out of the middle of one.
    /// </summary>
    private sealed class ToServerStream : Stream {
        private readonly LspChannel _channel;
        private readonly Stream _target;

        public ToServerStream(LspChannel channel, Stream target)
        {
            _channel = channel;
            _target = target;
        }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => _target.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            lock (_channel._writeLock) {
                _target.Write(buffer);
                _target.Flush();
                _channel.OnClientMessage(buffer);
            }
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            byte[] copy = buffer.ToArray();
            Write(copy);
            return ValueTask.CompletedTask;
        }
    }
}
