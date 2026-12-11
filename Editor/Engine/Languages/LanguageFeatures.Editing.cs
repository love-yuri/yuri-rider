// Ported from vscode (src/vs/editor/common/languages.ts: DocumentFormattingEditProvider,
// DocumentRangeFormattingEditProvider, OnTypeFormattingProvider and their types, commit b57d5c9e), MIT license. The
// general differences are listed in LanguageFeatures.Types.cs.

using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Languages;

/// <summary>Options for formatting (upstream's FormattingOptions).</summary>
internal sealed record FormattingOptions(int TabSize, bool InsertSpaces);

/// <summary>Formats whole documents (upstream's DocumentFormattingEditProvider).</summary>
internal interface IDocumentFormattingEditProvider
{
    string? ExtensionId => null;

    string? DisplayName => null;

    Task<IReadOnlyList<TextEdit>?> ProvideDocumentFormattingEdits(TextModel model, FormattingOptions options, CancellationToken token);
}

/// <summary>Formats ranges (upstream's DocumentRangeFormattingEditProvider).</summary>
internal interface IDocumentRangeFormattingEditProvider
{
    string? ExtensionId => null;

    string? DisplayName => null;

    Task<IReadOnlyList<TextEdit>?> ProvideDocumentRangeFormattingEdits(TextModel model, TextRange range, FormattingOptions options, CancellationToken token);

    /// <summary>Whether <see cref="ProvideDocumentRangesFormattingEdits"/> is implemented.</summary>
    bool SupportsRangesFormatting => false;

    Task<IReadOnlyList<TextEdit>?> ProvideDocumentRangesFormattingEdits(TextModel model, IReadOnlyList<TextRange> ranges, FormattingOptions options, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<TextEdit>?>(null);
}

/// <summary>Formats as the user types (upstream's OnTypeFormattingEditProvider).</summary>
internal interface IOnTypeFormattingEditProvider
{
    string? ExtensionId => null;

    /// <summary>The characters that trigger formatting.</summary>
    IReadOnlyList<string> AutoFormatTriggerCharacters { get; }

    Task<IReadOnlyList<TextEdit>?> ProvideOnTypeFormattingEdits(TextModel model, TextPosition position, string ch, FormattingOptions options, CancellationToken token);
}
