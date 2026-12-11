// Ported from vscode (src/vs/editor/common/languages.ts: Command, TextEdit, Location and the types shared by the
// language feature providers, commit b57d5c9e), MIT license.
// Differences from upstream (they hold for every LanguageFeatures.*.cs file):
//  - the provider interfaces carry an I prefix (IInlayHintsProvider for upstream's InlayHintsProvider), as .NET interfaces do;
//  - ProviderResult<T> (T | undefined | null | Thenable) is Task<T?>: a provider without a result returns null, and every
//    provider takes a System.Threading.CancellationToken last;
//  - optional provider members (resolveInlayHint?, onDidChange?, ...) are default interface members: a resolve
//    that is not implemented returns null ("nothing to add"), an event that is not implemented never fires; a provider
//    that implements a resolve says so with the Supports* property next to it where upstream tests for the function;
//  - IRange / IPosition are TextRange / TextPosition, URI is System.Uri, IMarkdownString is MarkdownString;
//    `string | IMarkdownString` is StringOrMarkdown (implicit from either);
//  - languages.Command is LanguageCommand (Command is the platform's registered command in Yuri.Rider.Editor.Engine.Platform);
//  - data types are records with init properties; arrays are IReadOnlyList.

using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Languages;

/// <summary>Plain text or Markdown (upstream's <c>string | IMarkdownString</c>).</summary>
internal union StringOrMarkdown(string, MarkdownString)
{
    /// <summary>The plain text, or null when this is Markdown.</summary>
    public string? Text => this is string text ? text : null;

    /// <summary>The Markdown, or null when this is plain text.</summary>
    public MarkdownString? Markdown => this is MarkdownString markdown ? markdown : null;

    /// <summary>The text whichever form it has (the Markdown source for Markdown).</summary>
    public string Content => this switch
    {
        MarkdownString markdown => markdown.Value,
        string text => text,
        _ => string.Empty,
    };
}

/// <summary>A command a provider attaches to an item (upstream's languages.Command).</summary>
internal sealed record LanguageCommand(string Id, string Title)
{
    public string? Tooltip { get; init; }

    public IReadOnlyList<object?>? Arguments { get; init; }
}

/// <summary>A text edit (upstream's languages.TextEdit).</summary>
internal sealed record TextEdit(TextRange Range, string Text)
{
    public EndOfLineSequence? Eol { get; init; }
}

/// <summary>A range of a document (upstream's languages.Location).</summary>
internal sealed record Location(Uri Uri, TextRange Range);
