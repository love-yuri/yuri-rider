// Ported from vscode (src/vs/editor/browser/widget/codeEditor/codeEditorWidget.ts: EditorModeContext, commit b57d5c9e),
// MIT license. Differences from upstream: no model-swap event (the editor's model is fixed), the language event comes
// from the model; isInEmbeddedEditor is not set (there is no embedded editor yet); the update is synchronous (upstream
// batches it with bufferChangeEvents); only the keys of the features the editor has are kept.

using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform;

namespace Yuri.Rider.Editor;

/// <summary>
/// Keeps the context keys that say which language features the editor's model has (<c>editorLangId</c>,
/// <c>editorHasInlayHintsProvider</c>, ...) up to date as providers register and the language changes, so that keybindings
/// and actions can depend on them.
/// </summary>
internal sealed class CodeEditorModeContext : IDisposable
{
    private readonly TextModel _model;
    private readonly LanguageFeatures _features;
    private readonly List<Action> _unsubscribe = new();
    private readonly IContextKey<string> _langId;
    private readonly IContextKey<bool> _hasDocumentHighlightProvider;
    private readonly IContextKey<bool> _hasDocumentFormattingProvider;
    private readonly IContextKey<bool> _hasDocumentSelectionFormattingProvider;
    private readonly IContextKey<bool> _hasMultipleDocumentFormattingProvider;
    private readonly IContextKey<bool> _hasMultipleDocumentSelectionFormattingProvider;
    private readonly IContextKey<bool> _hasInlayHintsProvider;
    private readonly IContextKey<bool> _hasCompletionItemProvider;
    private readonly IContextKey<bool> _hasDefinitionProvider;

    public CodeEditorModeContext(TextModel model, IContextKeyService contextKeyService, LanguageFeatures features)
    {
        _model = model;
        _features = features;
        _langId = EditorContextKeys.LanguageId.BindTo(contextKeyService);
        _hasDocumentHighlightProvider = EditorContextKeys.HasDocumentHighlightProvider.BindTo(contextKeyService);
        _hasInlayHintsProvider = EditorContextKeys.HasInlayHintsProvider.BindTo(contextKeyService);
        _hasDocumentFormattingProvider = EditorContextKeys.HasDocumentFormattingProvider.BindTo(contextKeyService);
        _hasDocumentSelectionFormattingProvider = EditorContextKeys.HasDocumentSelectionFormattingProvider.BindTo(contextKeyService);
        _hasMultipleDocumentFormattingProvider = EditorContextKeys.HasMultipleDocumentFormattingProvider.BindTo(contextKeyService);
        _hasMultipleDocumentSelectionFormattingProvider = EditorContextKeys.HasMultipleDocumentSelectionFormattingProvider.BindTo(contextKeyService);
        _hasCompletionItemProvider = EditorContextKeys.HasCompletionItemProvider.BindTo(contextKeyService);
        _hasDefinitionProvider = EditorContextKeys.HasDefinitionProvider.BindTo(contextKeyService);

        // update when the language changes
        Action<ModelLanguageChangedEvent> onLanguage = _ => Update();
        model.DidChangeLanguage += onLanguage;
        _unsubscribe.Add(() => model.DidChangeLanguage -= onLanguage);

        // update when registries change
        Watch(features.DocumentHighlightProvider);
        Watch(features.DocumentFormattingEditProvider);
        Watch(features.DocumentRangeFormattingEditProvider);
        Watch(features.InlayHintsProvider);
        Watch(features.CompletionProvider);
        Watch(features.DefinitionProvider);

        Update();
    }

    public void Dispose()
    {
        foreach (var unsubscribe in _unsubscribe)
        {
            unsubscribe();
        }

        _unsubscribe.Clear();
    }

    private void Watch<T>(LanguageFeatureRegistry<T> registry)
        where T : class
    {
        Action<int> onChange = _ => Update();
        registry.DidChange += onChange;
        _unsubscribe.Add(() => registry.DidChange -= onChange);
    }

    private void Update()
    {
        if (_model.IsDisposed())
        {
            Reset();
            return;
        }

        var model = _model;
        _langId.Set(model.GetLanguageId());
        _hasDocumentHighlightProvider.Set(_features.DocumentHighlightProvider.Has(model));
        _hasInlayHintsProvider.Set(_features.InlayHintsProvider.Has(model));
        _hasDocumentFormattingProvider.Set(_features.DocumentFormattingEditProvider.Has(model) || _features.DocumentRangeFormattingEditProvider.Has(model));
        _hasDocumentSelectionFormattingProvider.Set(_features.DocumentRangeFormattingEditProvider.Has(model));
        _hasMultipleDocumentFormattingProvider.Set(_features.DocumentFormattingEditProvider.All(model).Count + _features.DocumentRangeFormattingEditProvider.All(model).Count > 1);
        _hasMultipleDocumentSelectionFormattingProvider.Set(_features.DocumentRangeFormattingEditProvider.All(model).Count > 1);
        _hasCompletionItemProvider.Set(_features.CompletionProvider.Has(model));
        _hasDefinitionProvider.Set(_features.DefinitionProvider.Has(model));
    }

    private void Reset()
    {
        _langId.Reset();
        _hasDocumentHighlightProvider.Reset();
        _hasDocumentFormattingProvider.Reset();
        _hasDocumentSelectionFormattingProvider.Reset();
        _hasMultipleDocumentFormattingProvider.Reset();
        _hasMultipleDocumentSelectionFormattingProvider.Reset();
        _hasInlayHintsProvider.Reset();
        _hasCompletionItemProvider.Reset();
        _hasDefinitionProvider.Reset();
    }
}
