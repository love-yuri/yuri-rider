// The source-generated serializer of the protocol types: no reflection, AOT and trimming safe.
// GenerationMode.Metadata emits reflection-free contract metadata for both reading and writing without duplicating
// per-type fast-path SerializeHandler methods for response-only types.

using System.Text.Json.Serialization;

namespace Yuri.Rider.Editor.Lsp.Protocol;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.Strict,
    AllowTrailingCommas = true)]
// base, lifecycle, sync, diagnostics, window
[JsonSerializable(typeof(LspRange))]
[JsonSerializable(typeof(LspLocation))]
[JsonSerializable(typeof(LspLocation[]))]
[JsonSerializable(typeof(LspTextEdit))]
[JsonSerializable(typeof(LspTextEdit[]))]
[JsonSerializable(typeof(LspCommand))]
[JsonSerializable(typeof(LspMarkupContent))]
[JsonSerializable(typeof(TextDocumentPositionParams))]
[JsonSerializable(typeof(TextDocumentParams))]
[JsonSerializable(typeof(InitializeParams))]
[JsonSerializable(typeof(InitializeResult))]
[JsonSerializable(typeof(InitializedParams))]
[JsonSerializable(typeof(DidOpenTextDocumentParams))]
[JsonSerializable(typeof(DidChangeTextDocumentParams))]
[JsonSerializable(typeof(DidCloseTextDocumentParams))]
[JsonSerializable(typeof(LspDiagnostic))]
[JsonSerializable(typeof(PublishDiagnosticsParams))]
[JsonSerializable(typeof(DocumentDiagnosticParams))]
[JsonSerializable(typeof(ShowMessageParams))]
[JsonSerializable(typeof(ShowMessageRequestParams))]
[JsonSerializable(typeof(MessageActionItem))]
// features
[JsonSerializable(typeof(CompletionParams))]
[JsonSerializable(typeof(WorkspaceSymbolParams))]
[JsonSerializable(typeof(LspSymbolInformation[]))]
[JsonSerializable(typeof(LspDocumentHighlight[]))]
[JsonSerializable(typeof(LspLinkedEditingRanges))]
[JsonSerializable(typeof(SelectionRangeParams))]
[JsonSerializable(typeof(LspSelectionRange[]))]
[JsonSerializable(typeof(LspFoldingRange[]))]
[JsonSerializable(typeof(DocumentFormattingParams))]
[JsonSerializable(typeof(DocumentRangeFormattingParams))]
[JsonSerializable(typeof(DocumentRangesFormattingParams))]
[JsonSerializable(typeof(DocumentOnTypeFormattingParams))]
[JsonSerializable(typeof(SemanticTokensDeltaParams))]
[JsonSerializable(typeof(SemanticTokensRangeParams))]
[JsonSerializable(typeof(LspSemanticTokens))]
[JsonSerializable(typeof(LspSemanticTokensDelta))]
[JsonSerializable(typeof(InlayHintParams))]
[JsonSerializable(typeof(LspInlayHint))]
[JsonSerializable(typeof(LspInlayHint[]))]
[JsonSerializable(typeof(LspInlayHintLabelPart[]))]
// unions read as root payloads
[JsonSerializable(typeof(LspStringOrMarkup))]
[JsonSerializable(typeof(LspSemanticTokensResult))]
internal sealed partial class LspJsonContext : JsonSerializerContext;
