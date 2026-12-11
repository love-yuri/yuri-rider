// Ported from vscode (src/vs/editor/common/services/languageFeatures.ts and languageFeaturesService.ts, commit
// b57d5c9e), MIT license.
// Differences from upstream:
//  - an instance per LanguageServices (one per editor unless an application shares one), not a service from the
//    instantiation container: providers register on the instance their editor uses;
//  - only the registries of the features the editor has are kept: the editor opens no surface for hover, signature
//    help, the goto family beyond definition, references, document symbols, code actions, rename, code lenses, links,
//    inline completions or colors, so nothing asks for their providers; neither are those upstream lists as not ported
//    (documentPasteEditProvider, newSymbolNamesProvider, structuralDiffProvider, multiDocumentHighlightProvider,
//    inlineValuesProvider, evaluatableExpressionProvider, documentDropEditProvider).

namespace Yuri.Rider.Editor.Engine.Languages;

/// <summary>
/// The language feature providers (upstream's ILanguageFeaturesService): one <see cref="LanguageFeatureRegistry{T}"/>
/// per feature. Register a provider with a selector; the features ask the registry for the providers of their model.
/// </summary>
internal sealed class LanguageFeatures
{
    /// <summary>Providers of the edits that format a whole document.</summary>
    public LanguageFeatureRegistry<IDocumentFormattingEditProvider> DocumentFormattingEditProvider { get; } = new();

    /// <summary>Providers of the edits that format a range (or ranges) of a document.</summary>
    public LanguageFeatureRegistry<IDocumentRangeFormattingEditProvider> DocumentRangeFormattingEditProvider { get; } = new();

    /// <summary>Providers of the edits to make as the user types a trigger character.</summary>
    public LanguageFeatureRegistry<IOnTypeFormattingEditProvider> OnTypeFormattingEditProvider { get; } = new();

    /// <summary>Providers of the inlay hints of a range.</summary>
    public LanguageFeatureRegistry<IInlayHintsProvider> InlayHintsProvider { get; } = new();

    /// <summary>Providers of the occurrences of the symbol at a position.</summary>
    public LanguageFeatureRegistry<IDocumentHighlightProvider> DocumentHighlightProvider { get; } = new();

    /// <summary>Providers of the semantic tokens of a range.</summary>
    public LanguageFeatureRegistry<IDocumentRangeSemanticTokensProvider> DocumentRangeSemanticTokensProvider { get; } = new();

    /// <summary>Providers of the semantic tokens of a whole document.</summary>
    public LanguageFeatureRegistry<IDocumentSemanticTokensProvider> DocumentSemanticTokensProvider { get; } = new();

    /// <summary>Providers of the selection ranges around a position (growing and shrinking the selection).</summary>
    public LanguageFeatureRegistry<ISelectionRangeProvider> SelectionRangeProvider { get; } = new();

    /// <summary>Providers of the folding ranges of a document.</summary>
    public LanguageFeatureRegistry<IFoldingRangeProvider> FoldingRangeProvider { get; } = new();

    /// <summary>Providers of the ranges that change together with the one being edited.</summary>
    public LanguageFeatureRegistry<ILinkedEditingRangeProvider> LinkedEditingRangeProvider { get; } = new();

    /// <summary>Providers of the completions at a position.</summary>
    public LanguageFeatureRegistry<ICompletionProvider> CompletionProvider { get; } = new();

    /// <summary>Providers of where the symbol at a position is defined.</summary>
    public LanguageFeatureRegistry<IDefinitionProvider> DefinitionProvider { get; } = new();
}
