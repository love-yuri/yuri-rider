// Completions (and their resolve) and definitions from a language server. A completion answer can hold a thousand
// items: it is read and converted where the answer arrives, off the editor's thread, so that the editor's thread only
// filters and shows.

using System.Collections.Concurrent;
using System.Text.Json;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.JsonRpc;
using Yuri.Rider.Editor.Lsp.Protocol;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Lsp;

internal sealed partial class LspProviders : ICompletionProvider, IDefinitionProvider
{
    /// <summary>
    /// The parameters a handler takes for a delegate of the solution's source, by the type the event's signature names
    /// it by: workspace/symbol is asked once for a delegate in a session.
    /// </summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _sourceParameters = new(StringComparer.Ordinal);

    IReadOnlyList<string> ICompletionProvider.TriggerCharacters => _capabilities.CompletionTriggerCharacters;

    IReadOnlyList<string>? ICompletionProvider.CommitCharacters => _capabilities.CompletionCommitCharacters;

    bool ICompletionProvider.SupportsResolveCompletionItem => _capabilities.CompletionResolve;

    public async Task<CompletionList?> ProvideCompletionItems(TextModel model, TextPosition position, CompletionContext context, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new CompletionParams(document.Identifier, LspConvert.FromPosition(position))
        {
            Context = new LspCompletionContext((int)context.TriggerKind) { TriggerCharacter = context.TriggerCharacter },
        };
        // What accepting an item puts in for C# depends on where on its line it stands: the line is read here, on the
        // editor's thread (CSharpCompletion).
        var line = model.GetLineContent(position.LineNumber);
        var before = line.AsSpan(0, Math.Min(line.Length, Math.Max(0, position.Column - 1))).ToString();
        if (await Answer(connection.SendRequest("textDocument/completion", parameters, s_json.CompletionParams, token), "textDocument/completion") is not { } result)
        {
            return null;
        }

        // Still off the editor's thread: nothing was awaited since the answer came.
        return LspConvert.ToCompletionList(result, before, position);
    }

    public async Task<CompletionItem?> ResolveCompletionItem(CompletionItem item, CancellationToken token)
    {
        if (!_capabilities.CompletionResolve || item.Data is not RawCompletionItem { Value.ValueKind: JsonValueKind.Object } raw
            || _client.Connection is not { IsClosed: false } connection)
        {
            return null;
        }
        var resolved = await Answer(connection.SendRequest("completionItem/resolve", writer => raw.Value.WriteTo(writer), token), "completionItem/resolve");
        if (resolved is not { ValueKind: JsonValueKind.Object } element)
        {
            return null;
        }

        var completion = LspConvert.ToResolvedCompletionItem(item, element);
        // An event that accepting it subscribes to: what resolving the item added names its delegate, whose parameters the
        // handler takes.
        if (raw.Subscription && completion is { Kind: CompletionItemKind.Event } && await SubscriptionAsync(completion, token) is { } subscription)
        {
            return completion.Resolved(null, null, null, subscription);
        }

        return completion;
    }

    /// <summary>
    /// The subscription of the event <paramref name="item"/> names, now that resolving it told what its delegate is
    /// (see CSharpCompletion); null when that was not to be read.
    /// </summary>
    private async Task<CompletionItemTail?> SubscriptionAsync(CompletionItem item, CancellationToken token)
    {
        if (CSharpCompletion.EventType(item.Documentation) is not { } type || _client.Connection is not { IsClosed: false } connection)
        {
            return null;
        }

        if (CSharpCompletion.KnownParameters(type) is { } known)
        {
            return CSharpCompletion.Subscription(known);
        }

        if (!_sourceParameters.TryGetValue(type, out var parameters))
        {
            // A delegate that is not known by sight: where the server says the solution's source declares it. It finds
            // none in an assembly, whose parameters are assumed.
            var answer = await Answer(connection.SendRequest("workspace/symbol", new WorkspaceSymbolParams(CSharpCompletion.SymbolName(type)), s_json.WorkspaceSymbolParams, token), "workspace/symbol");
            var symbols = answer is { ValueKind: JsonValueKind.Array } found ? Read(found, s_json.LspSymbolInformationArray) : null;
            foreach (var symbol in symbols ?? [])
            {
                if (symbol.Location is { } location && LspConvert.ToUri(location.Uri) is { IsFile: true } file
                    && await DeclaredParametersAsync(file.LocalPath, location.Range) is { } declared)
                {
                    parameters = _sourceParameters.GetOrAdd(type, declared);
                    break;
                }
            }
        }

        return CSharpCompletion.Subscription(parameters ?? CSharpCompletion.AssumedParameters);
    }

    /// <summary>
    /// The parameters of the delegate declared at <paramref name="range"/> in the file, read where the file is on disk;
    /// null when it cannot be read or the text there is not a delegate's declaration.
    /// </summary>
    private static async Task<IReadOnlyList<string>?> DeclaredParametersAsync(string path, LspRange range)
    {
        try
        {
            return CSharpCompletion.SourceParameters(await File.ReadAllTextAsync(path).ConfigureAwait(true), range);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// textDocument/definition's result (Location | Location[] | LocationLink[]): where the symbol at the position is
    /// defined, or null when the server has nothing there.
    /// </summary>
    public async Task<IReadOnlyList<Location>?> ProvideDefinition(TextModel model, TextPosition position, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        if (await Request(connection, "textDocument/definition", PositionParams(document, position), s_json.TextDocumentPositionParams, token) is not { } result)
        {
            return null;
        }
        return LspConvert.ToLocations(result);
    }

    /// <summary>
    /// A request's result as <see cref="Request{T}"/> gives it, but continuing off the synchronization context the
    /// request was sent from: the caller converts the answer where it arrives.
    /// </summary>
    private async Task<JsonElement?> Answer(Task<JsonElement> request, string method)
    {
        try
        {
            var result = await request.ConfigureAwait(false);
            return LspConvert.IsNull(result) ? null : result;
        }
        catch (JsonRpcException e) when (e.IsCancellation)
        {
            return null;
        }
        catch (JsonRpcException e)
        {
            _client.Log(LanguageClientMessageType.Error, $"Request {method} failed: {e.Message}");
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }
}
