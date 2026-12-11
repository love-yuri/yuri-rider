// Document highlights, folding ranges, selection ranges and linked editing ranges from a language server.

using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Lsp;

internal sealed partial class LspProviders :
    IDocumentHighlightProvider, IFoldingRangeProvider, ISelectionRangeProvider, ILinkedEditingRangeProvider
{
    private event Action<IFoldingRangeProvider>? FoldingRangesChanged;

    public async Task<IReadOnlyList<DocumentHighlight>?> ProvideDocumentHighlights(TextModel model, TextPosition position, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var result = Read(
            await Request(connection, "textDocument/documentHighlight", PositionParams(document, position), s_json.TextDocumentPositionParams, token),
            s_json.LspDocumentHighlightArray);
        return result is null ? null : LspConvert.ToDocumentHighlights(result);
    }

    string? IFoldingRangeProvider.Id => "lsp:" + _client.MarkerOwner;

    event Action<IFoldingRangeProvider>? IFoldingRangeProvider.DidChange
    {
        add => FoldingRangesChanged += value;
        remove => FoldingRangesChanged -= value;
    }

    /// <summary>The server asked for the folding ranges to be computed again (workspace/foldingRange/refresh).</summary>
    public void RefreshFoldingRanges() => FoldingRangesChanged?.Invoke(this);

    public async Task<IReadOnlyList<FoldingRange>?> ProvideFoldingRanges(TextModel model, FoldingContext context, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var result = Read(
            await Request(connection, "textDocument/foldingRange", new TextDocumentParams(document.Identifier), s_json.TextDocumentParams, token),
            s_json.LspFoldingRangeArray);
        return result is null ? null : LspConvert.ToFoldingRanges(result);
    }

    public async Task<IReadOnlyList<IReadOnlyList<SelectionRange>>?> ProvideSelectionRanges(TextModel model, IReadOnlyList<TextPosition> positions, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var parameters = new SelectionRangeParams(document.Identifier, positions.Select(LspConvert.FromPosition).ToArray());
        var result = Read(await Request(connection, "textDocument/selectionRange", parameters, s_json.SelectionRangeParams, token), s_json.LspSelectionRangeArray);
        return result is null ? null : LspConvert.ToSelectionRanges(result);
    }

    public async Task<LinkedEditingRanges?> ProvideLinkedEditingRanges(TextModel model, TextPosition position, CancellationToken token)
    {
        if (Target(model) is not ({ } document, { } connection))
        {
            return null;
        }
        var result = Read(
            await Request(connection, "textDocument/linkedEditingRange", PositionParams(document, position), s_json.TextDocumentPositionParams, token),
            s_json.LspLinkedEditingRanges);
        return result is null ? null : LspConvert.ToLinkedEditingRanges(result);
    }
}
