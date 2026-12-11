// Conversions of the language feature results of the Language Server Protocol into the engine's languages.ts types.
// The basics (positions, markup, edits) are in LspConvert.cs.

using System.Text.Json;
using System.Text.RegularExpressions;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;

namespace Yuri.Rider.Editor.Lsp;

internal static partial class LspConvert
{
    // ---- document highlights, folding, selection ranges, linked editing ----

    public static Location ToLocation(LspLocation location) => new(ToUri(location.Uri), ToRange(location.Range));

    public static IReadOnlyList<DocumentHighlight> ToDocumentHighlights(LspDocumentHighlight[] highlights) =>
        highlights.Select(static highlight => new DocumentHighlight(ToRange(highlight.Range))
        {
            Kind = highlight.Kind switch
            {
                2 => DocumentHighlightKind.Read,
                3 => DocumentHighlightKind.Write,
                _ => DocumentHighlightKind.Text,
            },
        }).ToList();

    public static IReadOnlyList<FoldingRange> ToFoldingRanges(LspFoldingRange[] ranges) =>
        ranges
            .Where(static range => range.EndLine >= range.StartLine && range.StartLine >= 0)
            .Select(static range => new FoldingRange(range.StartLine + 1, range.EndLine + 1)
            {
                Kind = range.Kind is { } kind ? FoldingRangeKind.FromValue(kind) : null,
            })
            .ToList();

    /// <summary>One selection range chain per position, innermost first.</summary>
    public static IReadOnlyList<IReadOnlyList<SelectionRange>> ToSelectionRanges(LspSelectionRange[] ranges)
    {
        var result = new List<IReadOnlyList<SelectionRange>>(ranges.Length);
        foreach (var range in ranges)
        {
            var chain = new List<SelectionRange>();
            for (var current = range; current is not null; current = current.Parent)
            {
                chain.Add(new SelectionRange(ToRange(current.Range)));
            }
            result.Add(chain);
        }
        return result;
    }

    public static LinkedEditingRanges ToLinkedEditingRanges(LspLinkedEditingRanges ranges)
    {
        Regex? wordPattern = null;
        if (!string.IsNullOrEmpty(ranges.WordPattern))
        {
            try
            {
                wordPattern = new Regex(ranges.WordPattern, RegexOptions.CultureInvariant);
            }
            catch (ArgumentException)
            {
                // A JavaScript pattern .NET does not read: the language's word definition applies.
            }
        }
        return new LinkedEditingRanges(ranges.Ranges.Select(ToRange).ToList()) { WordPattern = wordPattern };
    }

    // ---- semantic tokens, inlay hints ----

    public static SemanticTokens ToSemanticTokens(LspSemanticTokens tokens) => new(tokens.Data) { ResultId = tokens.ResultId };

    public static SemanticTokensEdits ToSemanticTokensEdits(LspSemanticTokensDelta delta) =>
        new(delta.Edits.Select(static edit => new SemanticTokensEdit(edit.Start, edit.DeleteCount) { Data = edit.Data }).ToList())
        {
            ResultId = delta.ResultId,
        };

    public static InlayHint ToInlayHint(LspInlayHint hint)
    {
        string? label = null;
        IReadOnlyList<InlayHintLabelPart>? parts = null;
        switch (hint.Label)
        {
            case string text:
                label = text;
                break;
            case LspInlayHintLabelPart[] rawParts:
                parts = rawParts.Select(static part => new InlayHintLabelPart(part.Value)
                {
                    Tooltip = ToDocumentation(part.Tooltip),
                    Command = ToCommand(part.Command),
                    Location = part.Location is { } location ? ToLocation(location) : null,
                }).ToList();
                break;
        }
        return new InlayHint(ToPosition(hint.Position))
        {
            Label = label ?? (parts is null ? string.Empty : null),
            LabelParts = parts,
            Tooltip = ToDocumentation(hint.Tooltip),
            TextEdits = hint.TextEdits?.Select(ToTextEdit).ToList(),
            Kind = hint.Kind switch
            {
                1 => InlayHintKind.Type,
                2 => InlayHintKind.Parameter,
                _ => null,
            },
            PaddingLeft = hint.PaddingLeft == true,
            PaddingRight = hint.PaddingRight == true,
        };
    }
}
