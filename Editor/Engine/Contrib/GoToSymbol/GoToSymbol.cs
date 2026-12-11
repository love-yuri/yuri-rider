// Ported from vscode (src/vs/editor/contrib/gotoSymbol/browser/goToSymbol.ts: getDefinitionsAtPosition; commit
// b57d5c9e), MIT license.
// Differences from upstream: every provider is asked at once (upstream's mergeProviders; the answers are merged in
// provider order), and a provider that throws is reported to UnexpectedErrors (upstream's onUnexpectedExternalError,
// which cancellation is not reported to either).

using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Contrib.GoToSymbol;

/// <summary>Asks the navigation providers of a model (upstream's goToSymbol.ts free functions; definition only).</summary>
internal static class GoToSymbolSupport
{
    /// <summary>Where the symbol at <paramref name="position"/> is defined, by the definition providers of <paramref name="model"/>.</summary>
    public static async Task<IReadOnlyList<Location>> GetDefinitionsAtPosition(
        LanguageFeatureRegistry<IDefinitionProvider> registry,
        TextModel model,
        TextPosition position,
        CancellationToken token)
    {
        // start every provider first (they run concurrently), then collect in provider order
        var pending = new List<Task<IReadOnlyList<Location>?>?>();
        foreach (var provider in registry.Ordered(model))
        {
            try
            {
                pending.Add(provider.ProvideDefinition(model, position, token));
            }
            catch (Exception error)
            {
                UnexpectedErrors.Report(error);
                pending.Add(null);
            }
        }

        var locations = new List<Location>();
        foreach (var task in pending)
        {
            if (task is null)
            {
                continue;
            }

            try
            {
                if (await task.ConfigureAwait(true) is { } found)
                {
                    locations.AddRange(found);
                }
            }
            catch (Exception error)
            {
                UnexpectedErrors.Report(error);
            }
        }

        return locations;
    }
}
