// Ported from vscode (src/vs/editor/contrib/suggest/browser/suggest.ts: provideSuggestionItems; commit b57d5c9e), MIT
// license.
// Differences from upstream:
//  - only the registered providers are asked: the word-based suggestions and the snippets of the core's providers are
//    not computed here;
//  - the items are not split into what is complete and what is not, and a huge result is not clipped;
//  - a provider that throws is reported to UnexpectedErrors (upstream's onUnexpectedExternalError).

using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Contrib.Suggest;

/// <summary>The completion items the providers of a model gave (upstream's ISuggestionItemSupport's result).</summary>
/// <param name="Items">The items of every provider that answered, in provider order.</param>
/// <param name="IsIncomplete">A provider's list was not complete: it is asked again as the user keeps typing.</param>
internal sealed record ProvidedCompletions(IReadOnlyList<CompletionItem> Items, bool IsIncomplete);

/// <summary>Asks the completion providers of a model (upstream's provideSuggestionItems).</summary>
internal static class SuggestSupport
{
    /// <summary>
    /// The completion items of the providers of <paramref name="model"/> at <paramref name="position"/>: those of
    /// every provider that answers, best provider first. A feature sets the range of an item that says not what it
    /// replaces. Null when no provider answers.
    /// </summary>
    public static async Task<ProvidedCompletions?> ProvideSuggestionItems(
        LanguageFeatureRegistry<ICompletionProvider> registry,
        TextModel model,
        TextPosition position,
        CompletionContext context,
        CancellationToken token)
    {
        List<CompletionItem>? items = null;
        var incomplete = false;
        foreach (var provider in registry.Ordered(model))
        {
            CompletionList? result;
            try
            {
                result = await provider.ProvideCompletionItems(model, position, context, token).ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception e)
            {
                UnexpectedErrors.Report(e);
                continue;
            }

            if (result is not { Items.Count: > 0 })
            {
                continue;
            }

            items ??= new List<CompletionItem>();
            foreach (var item in result.Items)
            {
                item.Provider = provider;
                items.Add(item);
            }

            incomplete |= result.IsIncomplete;
        }

        return items is null ? null : new ProvidedCompletions(items, incomplete);
    }

    /// <summary>
    /// The range an item that says not what it replaces takes: the typed word (<paramref name="word"/> at the line of
    /// <paramref name="position"/>, ending at the position), or nothing at the position.
    /// </summary>
    public static TextRange WordRange(TextPosition position, ReadOnlySpan<char> word)
    {
        var startColumn = Math.Max(1, position.Column - word.Length);
        return new TextRange(position.LineNumber, startColumn, position.LineNumber, position.Column);
    }
}
