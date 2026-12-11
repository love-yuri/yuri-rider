// The options of the editor features of phase 6 (formatting, linked editing), with
// Monaco's names and defaults (src/vs/editor/common/config/editorOptions.ts, commit b57d5c9e: stickyScroll.enabled,
// formatOnType, formatOnPaste, linkedEditing). The features' contributions
// read them and follow their changes (PropertyChanged).

using Avalonia;

namespace Yuri.Rider.Editor;

public sealed partial class CodeEditor
{
    /// <summary>Whether the language's on-type formatter formats the line after typing one of its trigger characters, as
    /// Monaco's <c>formatOnType</c> option (default false).</summary>
    public static readonly StyledProperty<bool> FormatOnTypeProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(FormatOnType));

    /// <summary>Whether pasted text is formatted by the language's range formatter, as Monaco's <c>formatOnPaste</c>
    /// option (default false).</summary>
    public static readonly StyledProperty<bool> FormatOnPasteProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(FormatOnPaste));

    /// <summary>Whether ranges the language links (an HTML tag's name in its start and end tag) change together while
    /// typing, as Monaco's <c>linkedEditing</c> option (default false).</summary>
    public static readonly StyledProperty<bool> LinkedEditingProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(LinkedEditing));

    /// <summary>Whether semantic tokens from language providers (such as a connected language server) are highlighted
    /// over syntax tokens, as Monaco's <c>semanticHighlighting.enabled</c> option (default true).</summary>
    public static readonly StyledProperty<bool> SemanticHighlightingProperty =
        AvaloniaProperty.Register<CodeEditor, bool>(nameof(SemanticHighlighting), true);

    /// <summary>Whether the language's on-type formatter formats the line after typing one of its trigger characters.</summary>
    public bool FormatOnType
    {
        get => GetValue(FormatOnTypeProperty);
        set => SetValue(FormatOnTypeProperty, value);
    }

    /// <summary>Whether pasted text is formatted by the language's range formatter.</summary>
    public bool FormatOnPaste
    {
        get => GetValue(FormatOnPasteProperty);
        set => SetValue(FormatOnPasteProperty, value);
    }

    /// <summary>Whether ranges the language links change together while typing.</summary>
    public bool LinkedEditing
    {
        get => GetValue(LinkedEditingProperty);
        set => SetValue(LinkedEditingProperty, value);
    }

    /// <summary>Whether semantic tokens from language providers (such as a connected language server) are highlighted over syntax tokens.</summary>
    public bool SemanticHighlighting
    {
        get => GetValue(SemanticHighlightingProperty);
        set => SetValue(SemanticHighlightingProperty, value);
    }
}
