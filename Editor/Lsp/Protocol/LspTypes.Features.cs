// The Language Server Protocol's language feature structures (specification 3.17) this client sends or reads. The
// conventions are in LspTypes.cs.

using System.Text.Json;

namespace Yuri.Rider.Editor.Lsp.Protocol;

// ---- navigation ----

internal sealed class LspDocumentHighlight(LspRange range)
{
    public LspRange Range { get; } = range;

    public int? Kind { get; init; }
}

internal sealed class LspLinkedEditingRanges(LspRange[] ranges)
{
    public LspRange[] Ranges { get; } = ranges;

    public string? WordPattern { get; init; }
}

internal sealed class SelectionRangeParams(TextDocumentIdentifier textDocument, LspPosition[] positions)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspPosition[] Positions { get; } = positions;
}

internal sealed class LspSelectionRange(LspRange range)
{
    public LspRange Range { get; } = range;

    public LspSelectionRange? Parent { get; init; }
}

internal sealed class LspFoldingRange(int startLine, int endLine)
{
    public int StartLine { get; } = startLine;

    public int EndLine { get; } = endLine;

    public int? StartCharacter { get; init; }

    public int? EndCharacter { get; init; }

    public string? Kind { get; init; }
}

// ---- editing ----

internal sealed class LspFormattingOptions(int tabSize, bool insertSpaces)
{
    public int TabSize { get; } = tabSize;

    public bool InsertSpaces { get; } = insertSpaces;
}

internal sealed class DocumentFormattingParams(TextDocumentIdentifier textDocument, LspFormattingOptions options)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspFormattingOptions Options { get; } = options;
}

internal sealed class DocumentRangeFormattingParams(TextDocumentIdentifier textDocument, LspRange range, LspFormattingOptions options)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspRange Range { get; } = range;

    public LspFormattingOptions Options { get; } = options;
}

internal sealed class DocumentRangesFormattingParams(TextDocumentIdentifier textDocument, LspRange[] ranges, LspFormattingOptions options)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspRange[] Ranges { get; } = ranges;

    public LspFormattingOptions Options { get; } = options;
}

internal sealed class DocumentOnTypeFormattingParams(TextDocumentIdentifier textDocument, LspPosition position, string ch, LspFormattingOptions options)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspPosition Position { get; } = position;

    public string Ch { get; } = ch;

    public LspFormattingOptions Options { get; } = options;
}

// ---- completion, definition ----
// A completion result (CompletionItem[] | CompletionList) is too large for per-item copies of a DTO: it stays a
// JsonElement and LspConvert reads the items from it; completionItem/resolve sends an item's protocol value back.

internal sealed class LspCompletionContext(int triggerKind)
{
    public int TriggerKind { get; } = triggerKind;

    public string? TriggerCharacter { get; init; }
}

internal sealed class CompletionParams(TextDocumentIdentifier textDocument, LspPosition position)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspPosition Position { get; } = position;

    public LspCompletionContext? Context { get; init; }
}

// ---- symbols ----

/// <summary>Asks for the symbols of the workspace by name (<c>workspace/symbol</c>).</summary>
internal sealed class WorkspaceSymbolParams(string query)
{
    public string Query { get; } = query;
}

/// <summary>
/// Where a symbol of the workspace is declared (the specification's SymbolInformation; what this client reads of it).
/// </summary>
internal sealed class LspSymbolInformation(string name, int kind, LspLocation? location)
{
    public string Name { get; } = name;

    public int Kind { get; } = kind;

    public string? ContainerName { get; init; }

    /// <summary>Where the symbol is; null for a symbol the server only names (a WorkspaceSymbol of the specification may).</summary>
    public LspLocation? Location { get; } = location;
}

// ---- semantic tokens, inlay hints ----

internal sealed class SemanticTokensDeltaParams(TextDocumentIdentifier textDocument, string previousResultId)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public string PreviousResultId { get; } = previousResultId;
}

internal sealed class SemanticTokensRangeParams(TextDocumentIdentifier textDocument, LspRange range)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspRange Range { get; } = range;
}

internal sealed class LspSemanticTokens(uint[] data)
{
    public uint[] Data { get; } = data;

    public string? ResultId { get; init; }
}

internal sealed class LspSemanticTokensEdit(int start, int deleteCount)
{
    public int Start { get; } = start;

    public int DeleteCount { get; } = deleteCount;

    public uint[]? Data { get; init; }
}

internal sealed class LspSemanticTokensDelta(LspSemanticTokensEdit[] edits)
{
    public LspSemanticTokensEdit[] Edits { get; } = edits;

    public string? ResultId { get; init; }
}

internal sealed class InlayHintParams(TextDocumentIdentifier textDocument, LspRange range)
{
    public TextDocumentIdentifier TextDocument { get; } = textDocument;

    public LspRange Range { get; } = range;
}

internal sealed class LspInlayHintLabelPart(string value)
{
    public string Value { get; } = value;

    public LspStringOrMarkup? Tooltip { get; init; }

    public LspLocation? Location { get; init; }

    public LspCommand? Command { get; init; }
}

internal sealed class LspInlayHint(LspPosition position, LspInlayHintLabel label)
{
    public LspPosition Position { get; } = position;

    public LspInlayHintLabel Label { get; } = label;

    public int? Kind { get; init; }

    public LspTextEdit[]? TextEdits { get; init; }

    public LspStringOrMarkup? Tooltip { get; init; }

    public bool? PaddingLeft { get; init; }

    public bool? PaddingRight { get; init; }

    public JsonElement? Data { get; init; }
}
