// Ported from vscode (src/vs/editor/common/languages.ts: DocumentHighlightProvider, LinkedEditingRangeProvider,
// SelectionRangeProvider, FoldingRangeProvider, DefinitionProvider and their types, commit b57d5c9e), MIT license.
// The general differences are listed in LanguageFeatures.Types.cs. Here also:
//  - LinkedEditingRanges.wordPattern is a .NET Regex;
//  - a definition provider gives the locations it found (upstream's Definition: a location or an array of them, and
//    the null of "no definition"); LocationLink (a target range to select) is not ported.

using System.Text.RegularExpressions;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Languages;

/// <summary>A document highlight kind.</summary>
internal enum DocumentHighlightKind
{
    /// <summary>A textual occurrence.</summary>
    Text,

    /// <summary>Read-access of a symbol, like reading a variable.</summary>
    Read,

    /// <summary>Write-access of a symbol, like writing to a variable.</summary>
    Write,
}

/// <summary>A range to highlight, such as all occurrences of a variable (upstream's DocumentHighlight).</summary>
internal sealed record DocumentHighlight(TextRange Range)
{
    public DocumentHighlightKind? Kind { get; init; }
}

/// <summary>Provides the occurrences of the symbol at a position (upstream's DocumentHighlightProvider).</summary>
internal interface IDocumentHighlightProvider
{
    Task<IReadOnlyList<DocumentHighlight>?> ProvideDocumentHighlights(TextModel model, TextPosition position, CancellationToken token);
}

/// <summary>Ranges that are edited together and the word pattern they keep to (upstream's LinkedEditingRanges).</summary>
internal sealed class LinkedEditingRanges(IReadOnlyList<TextRange> ranges)
{
    public IReadOnlyList<TextRange> Ranges { get; } = ranges;

    public Regex? WordPattern { get; init; }
}

/// <summary>Provides ranges that change together (upstream's LinkedEditingRangeProvider).</summary>
internal interface ILinkedEditingRangeProvider
{
    Task<LinkedEditingRanges?> ProvideLinkedEditingRanges(TextModel model, TextPosition position, CancellationToken token);
}

/// <summary>A range smart selection grows to (upstream's SelectionRange).</summary>
internal sealed record SelectionRange(TextRange Range);

/// <summary>Provides the ranges smart selection grows through, for each position (upstream's SelectionRangeProvider).</summary>
internal interface ISelectionRangeProvider
{
    Task<IReadOnlyList<IReadOnlyList<SelectionRange>>?> ProvideSelectionRanges(TextModel model, IReadOnlyList<TextPosition> positions, CancellationToken token);
}

/// <summary>The context of a folding ranges request (upstream's FoldingContext: empty).</summary>
internal sealed record FoldingContext;

/// <summary>What a folding range is (upstream's FoldingRangeKind).</summary>
internal sealed record FoldingRangeKind(string Value)
{
    /// <summary>A comment.</summary>
    public static readonly FoldingRangeKind Comment = new("comment");

    /// <summary>Imports.</summary>
    public static readonly FoldingRangeKind Imports = new("imports");

    /// <summary>A region marked by #region / #endregion.</summary>
    public static readonly FoldingRangeKind Region = new("region");

    public static FoldingRangeKind FromValue(string value) => value switch
    {
        "comment" => Comment,
        "imports" => Imports,
        "region" => Region,
        _ => new FoldingRangeKind(value),
    };
}

/// <summary>Lines that fold together: <see cref="Start"/> stays visible (upstream's FoldingRange; 1-based lines).</summary>
internal sealed record FoldingRange(int Start, int End)
{
    public FoldingRangeKind? Kind { get; init; }
}

/// <summary>Provides folding ranges (upstream's FoldingRangeProvider).</summary>
internal interface IFoldingRangeProvider
{
    /// <summary>An optional id, to tell providers apart.</summary>
    string? Id => null;

    /// <summary>Raised when the ranges should be asked for again.</summary>
    event Action<IFoldingRangeProvider>? DidChange
    {
        add
        {
        }

        remove
        {
        }
    }

    Task<IReadOnlyList<FoldingRange>?> ProvideFoldingRanges(TextModel model, FoldingContext context, CancellationToken token);
}

/// <summary>Provides where the symbol at a position is defined (upstream's DefinitionProvider).</summary>
internal interface IDefinitionProvider
{
    /// <summary>
    /// The locations of the definition of the symbol at <paramref name="position"/> (usually one), or null when there
    /// is none.
    /// </summary>
    Task<IReadOnlyList<Location>?> ProvideDefinition(TextModel model, TextPosition position, CancellationToken token);
}

