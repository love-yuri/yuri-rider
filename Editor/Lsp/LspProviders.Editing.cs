// Document, range and on-type formatting from a language server.

using System.Text.Json;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Lsp;

internal sealed partial class LspProviders :
    IDocumentFormattingEditProvider, IDocumentRangeFormattingEditProvider, IOnTypeFormattingEditProvider
{
    // ---- formatting ----

    string? IDocumentFormattingEditProvider.DisplayName => _client.ServerName;

    string? IDocumentRangeFormattingEditProvider.DisplayName => _client.ServerName;

    bool IDocumentRangeFormattingEditProvider.SupportsRangesFormatting => _capabilities.DocumentRangesFormatting;

    IReadOnlyList<string> IOnTypeFormattingEditProvider.AutoFormatTriggerCharacters => _capabilities.OnTypeFormattingTriggerCharacters ?? [];

    public async Task<IReadOnlyList<Languages.TextEdit>?> ProvideDocumentFormattingEdits(TextModel model, FormattingOptions options, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new DocumentFormattingParams(document.Identifier, new LspFormattingOptions(options.TabSize, options.InsertSpaces));
        return Edits(await Request(connection, "textDocument/formatting", parameters, s_json.DocumentFormattingParams, token));
    }

    public async Task<IReadOnlyList<Languages.TextEdit>?> ProvideDocumentRangeFormattingEdits(TextModel model, TextRange range, FormattingOptions options, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new DocumentRangeFormattingParams(document.Identifier, LspConvert.FromRange(range), new LspFormattingOptions(options.TabSize, options.InsertSpaces));
        return Edits(await Request(connection, "textDocument/rangeFormatting", parameters, s_json.DocumentRangeFormattingParams, token));
    }

    public async Task<IReadOnlyList<Languages.TextEdit>?> ProvideDocumentRangesFormattingEdits(TextModel model, IReadOnlyList<TextRange> ranges, FormattingOptions options, CancellationToken token)
    {
        if (!_capabilities.DocumentRangesFormatting || Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new DocumentRangesFormattingParams(document.Identifier, ranges.Select(LspConvert.FromRange).ToArray(), new LspFormattingOptions(options.TabSize, options.InsertSpaces));
        return Edits(await Request(connection, "textDocument/rangesFormatting", parameters, s_json.DocumentRangesFormattingParams, token));
    }

    public async Task<IReadOnlyList<Languages.TextEdit>?> ProvideOnTypeFormattingEdits(TextModel model, TextPosition position, string ch, FormattingOptions options, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new DocumentOnTypeFormattingParams(document.Identifier, LspConvert.FromPosition(position), ch, new LspFormattingOptions(options.TabSize, options.InsertSpaces));
        return Edits(await Request(connection, "textDocument/onTypeFormatting", parameters, s_json.DocumentOnTypeFormattingParams, token));
    }

    private static IReadOnlyList<Languages.TextEdit>? Edits(JsonElement? result) =>
        Read(result, s_json.LspTextEditArray) is { } edits ? LspConvert.ToTextEdits(edits) : null;
}
