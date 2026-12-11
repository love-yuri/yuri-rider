// Ported from vscode (src/vs/editor/common/languages.ts: InlayHintsProvider, DocumentSemanticTokensProvider,
// DocumentRangeSemanticTokensProvider and their types, commit b57d5c9e), MIT license. The general differences are
// listed in LanguageFeatures.Types.cs. Here also:
//  - InlayHintList (upstream: IDisposable) carries an optional Dispose callback;
//  - semantic token data (Uint32Array) is uint[].

using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Languages;

internal enum InlayHintKind
{
    Type = 1,
    Parameter = 2,
}

/// <summary>A part of an inlay hint's label (upstream's InlayHintLabelPart).</summary>
internal sealed record InlayHintLabelPart(string Label)
{
    public StringOrMarkdown? Tooltip { get; init; }

    public LanguageCommand? Command { get; init; }

    public Location? Location { get; init; }
}

/// <summary>Text shown inline between characters (upstream's InlayHint).</summary>
internal sealed record InlayHint(TextPosition Position)
{
    /// <summary>The label as one string; null when <see cref="LabelParts"/> is set.</summary>
    public string? Label { get; init; }

    /// <summary>The label as parts with their own tooltips, commands and locations.</summary>
    public IReadOnlyList<InlayHintLabelPart>? LabelParts { get; init; }

    public StringOrMarkdown? Tooltip { get; init; }

    public IReadOnlyList<TextEdit>? TextEdits { get; init; }

    public InlayHintKind? Kind { get; init; }

    public bool PaddingLeft { get; init; }

    public bool PaddingRight { get; init; }
}

/// <summary>The inlay hints of a range (upstream's InlayHintList).</summary>
internal sealed class InlayHintList(IReadOnlyList<InlayHint> hints)
{
    public IReadOnlyList<InlayHint> Hints { get; } = hints;

    public Action? Dispose { get; init; }
}

/// <summary>Provides inlay hints (upstream's InlayHintsProvider).</summary>
internal interface IInlayHintsProvider
{
    string? DisplayName => null;

    /// <summary>Raised when the hints should be asked for again.</summary>
    event Action? DidChangeInlayHints
    {
        add
        {
        }

        remove
        {
        }
    }

    Task<InlayHintList?> ProvideInlayHints(TextModel model, TextRange range, CancellationToken token);

    /// <summary>Whether <see cref="ResolveInlayHint"/> is implemented.</summary>
    bool SupportsResolveInlayHint => false;

    Task<InlayHint?> ResolveInlayHint(InlayHint hint, CancellationToken token) => Task.FromResult<InlayHint?>(null);
}

/// <summary>The token types and modifiers semantic token data indexes (upstream's SemanticTokensLegend).</summary>
internal sealed class SemanticTokensLegend(IReadOnlyList<string> tokenTypes, IReadOnlyList<string> tokenModifiers)
{
    public IReadOnlyList<string> TokenTypes { get; } = tokenTypes;
    public IReadOnlyList<string> TokenModifiers { get; } = tokenModifiers;
}

/// <summary>
/// Semantic tokens: five numbers per token (delta line, delta start character, length, token type, modifier bits),
/// as upstream's SemanticTokens.
/// </summary>
internal sealed class SemanticTokens(uint[] data)
{
    public uint[] Data { get; } = data;

    public string? ResultId { get; init; }
}

/// <summary>A change of the previous result's data (upstream's SemanticTokensEdit).</summary>
internal sealed record SemanticTokensEdit(int Start, int DeleteCount)
{
    public uint[]? Data { get; init; }
}

/// <summary>Changes to the previous result (upstream's SemanticTokensEdits).</summary>
internal sealed class SemanticTokensEdits(IReadOnlyList<SemanticTokensEdit> edits)
{
    public IReadOnlyList<SemanticTokensEdit> Edits { get; } = edits;

    public string? ResultId { get; init; }
}

/// <summary>Semantic tokens or edits to the previous ones.</summary>
internal union SemanticTokensOrEdits(SemanticTokens, SemanticTokensEdits)
{
    public SemanticTokens? Tokens => this is SemanticTokens tokens ? tokens : null;

    public SemanticTokensEdits? Edits => this is SemanticTokensEdits edits ? edits : null;
}

/// <summary>Provides the semantic tokens of a whole document (upstream's DocumentSemanticTokensProvider).</summary>
internal interface IDocumentSemanticTokensProvider
{
    event Action? DidChange
    {
        add
        {
        }

        remove
        {
        }
    }

    SemanticTokensLegend GetLegend();

    Task<SemanticTokensOrEdits?> ProvideDocumentSemanticTokens(TextModel model, string? lastResultId, CancellationToken token);

    void ReleaseDocumentSemanticTokens(string? resultId);
}

/// <summary>Provides the semantic tokens of a range (upstream's DocumentRangeSemanticTokensProvider).</summary>
internal interface IDocumentRangeSemanticTokensProvider
{
    event Action? DidChange
    {
        add
        {
        }

        remove
        {
        }
    }

    SemanticTokensLegend GetLegend();

    Task<SemanticTokens?> ProvideDocumentRangeSemanticTokens(TextModel model, TextRange range, CancellationToken token);
}
