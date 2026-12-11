// The server's features as language feature providers: one registration per registry set (an editor's
// LanguageFeatures) and language, shared by the attached documents that use it, registering only what the server's
// capabilities announce.

using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;

namespace Yuri.Rider.Editor.Lsp;

internal sealed class LspFeatureRegistration
{
    private readonly List<IDisposable> _registrations = new();
    private int _references;

    public LspFeatureRegistration(LanguageClient client, LanguageFeatures features, string languageId, LspServerCapabilities capabilities)
    {
        Features = features;
        LanguageId = languageId;
        Providers = new LspProviders(client, capabilities);
        LanguageSelector selector = languageId;
        var p = Providers;
        var c = capabilities;

        Add(c.DocumentHighlight, () => features.DocumentHighlightProvider.Register(selector, p));
        Add(c.DocumentFormatting, () => features.DocumentFormattingEditProvider.Register(selector, p));
        Add(c.DocumentRangeFormatting, () => features.DocumentRangeFormattingEditProvider.Register(selector, p));
        Add(c.OnTypeFormattingTriggerCharacters is { Count: > 0 }, () => features.OnTypeFormattingEditProvider.Register(selector, p));
        Add(c.FoldingRange, () => features.FoldingRangeProvider.Register(selector, p));
        Add(c.SelectionRange, () => features.SelectionRangeProvider.Register(selector, p));
        Add(c.SemanticTokensLegend is not null && c.SemanticTokensFull, () => features.DocumentSemanticTokensProvider.Register(selector, p));
        Add(c.SemanticTokensLegend is not null && c.SemanticTokensRange, () => features.DocumentRangeSemanticTokensProvider.Register(selector, p));
        Add(c.InlayHint, () => features.InlayHintsProvider.Register(selector, p));
        Add(c.LinkedEditingRange, () => features.LinkedEditingRangeProvider.Register(selector, p));
        Add(c.Completion, () => features.CompletionProvider.Register(selector, p));
        Add(c.Definition, () => features.DefinitionProvider.Register(selector, p));
    }

    public LanguageFeatures Features { get; }

    public string LanguageId { get; }

    public LspProviders Providers { get; }

    /// <summary>How many providers are registered (for tests).</summary>
    public int Count => _registrations.Count;

    public void AddReference() => _references++;

    /// <summary>Drops a reference; true (and the providers are unregistered) when it was the last.</summary>
    public bool Release()
    {
        if (--_references > 0)
        {
            return false;
        }
        for (var i = _registrations.Count - 1; i >= 0; i--)
        {
            _registrations[i].Dispose();
        }
        _registrations.Clear();
        return true;
    }

    private void Add(bool announced, Func<IDisposable> register)
    {
        if (announced)
        {
            _registrations.Add(register());
        }
    }
}
