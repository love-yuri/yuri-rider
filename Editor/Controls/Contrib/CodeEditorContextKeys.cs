// Context keys of the editor features (upstream defines each in its contrib module; commit b57d5c9e, MIT license). The
// keys the editor itself sets are Yuri.Rider.Editor.Engine.EditorContextKeys (engine); these are the ones features set
// and read across each other. The ids and defaults are upstream's.
//
// ONE LINE PER KEY: a feature adds the keys it owns here (or keeps keys only it reads in its own file). Bind a key to
// an editor with CodeEditor.CreateContextKey(key) and set it as its state changes.

using Yuri.Rider.Editor.Engine.Platform;

namespace Yuri.Rider.Editor;

/// <summary>The context keys of the editor features (upstream's contrib RawContextKeys).</summary>
internal static class CodeEditorContextKeys
{
    public static readonly RawContextKey<bool> HasWordHighlights = new("hasWordHighlights", false);
    public static readonly RawContextKey<bool> FoldingEnabled = new("foldingEnabled", false);
    public static readonly RawContextKey<bool> SuggestWidgetVisible = new("suggestWidgetVisible", false);
    public static readonly RawContextKey<bool> SuggestWidgetMakesTextEdit = new("suggestWidgetMakesTextEdit", true);
    public static readonly RawContextKey<bool> SuggestWidgetMultipleSuggestions = new("suggestWidgetMultipleSuggestions", false);
}
