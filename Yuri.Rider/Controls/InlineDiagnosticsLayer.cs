using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.VisualTree;
using Yuri.Rider.Models;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;
using TKCode.Arc;
using TKCode.Arc.DesignTokens;

namespace Yuri.Rider.Controls;

/// <summary>
/// The messages of a document's problems, drawn at the end of their lines over the editor, the way VS Code's Error
/// Lens extension draws them (the squiggly underline comes from the editor itself). The layer lies over one editor
/// and follows its scroll, its font and the document's text and diagnostics; the Settings page's "inline error
/// messages" turns it off. While the editor has folded lines the messages are not drawn: without the editor's own
/// layout the layer cannot know where the visible lines are, and a message on the wrong line is worse than none.
/// </summary>
public sealed class InlineDiagnosticsLayer : Canvas {
    /// <summary>How long a message gets before it is cut short with an ellipsis.</summary>
    private const int MaxMessageLength = 120;

    /// <summary>The editor whose lines are annotated; null while the layer is not attached.</summary>
    private CodeEditor? _editor;

    /// <summary>The document whose problems are shown; null while the layer is not attached.</summary>
    private DocumentViewModel? _document;

    /// <summary>The editor's vertical scroll bar, found in its template when the layer first needs it.</summary>
    private ScrollBar? _vertical;

    /// <summary>The editor's horizontal scroll bar, found in its template when the layer first needs it.</summary>
    private ScrollBar? _horizontal;

    /// <summary>Whether the scroll bars found have been followed for their scroll changes.</summary>
    private bool _scrollsWired;

    /// <summary>The size the layer last drew its messages for; a layout that changes nothing else draws nothing new.</summary>
    private Size _lastSize;

    /// <summary>The document's text as the lines below hold it; split again when the text changes.</summary>
    private string _splitText = "";

    /// <summary>The document's text, one entry per line.</summary>
    private string[] _lines = [];

    public InlineDiagnosticsLayer()
    {
        // The messages lie over the editor and take no pointer: they never stand between it and a click.
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    /// <summary>Shows the problems of <paramref name="document" /> over <paramref name="editor" /> from now on.</summary>
    /// <param name="editor">The editor to lie over.</param>
    /// <param name="document">The document the editor shows.</param>
    public void Attach(CodeEditor editor, DocumentViewModel document)
    {
        Detach();
        _editor = editor;
        _document = document;
        document.PropertyChanged += OnDocumentChanged;
        editor.PropertyChanged += OnEditorChanged;
        LayoutUpdated += OnLayoutChanged;
        AppSettings.Changed += OnSettingsChanged;
        Refresh();
    }

    /// <summary>Stops showing the problems: the editor and the document are left alone.</summary>
    public void Detach()
    {
        if (_document is { } document) {
            document.PropertyChanged -= OnDocumentChanged;
        }

        if (_editor is { } editor) {
            editor.PropertyChanged -= OnEditorChanged;
        }

        LayoutUpdated -= OnLayoutChanged;
        AppSettings.Changed -= OnSettingsChanged;
        UnwireScrolls();
        _editor = null;
        _document = null;
        Children.Clear();
    }

    /// <summary>Draws the messages again: the text moved, scrolled, or the problems changed.</summary>
    private void Refresh()
    {
        Children.Clear();
        if (_editor is not { } editor || _document is not { } document ||
            !AppSettings.Current.EditorInlineDiagnostics) {
            return;
        }

        FindScrolls(editor);
        if (_vertical is not { } vertical || _horizontal is not { } horizontal) {
            return;
        }

        double fontSize = editor.FontSize;
        var typeface = new Typeface(editor.FontFamily);
        double lineHeight = EditorGeometry.LineHeight(fontSize, AppSettings.Current.EditorLineSpacing);

        // A fold hides lines: what the scroll tells of and what the text has then differ, and the layer cannot tell
        // where the visible lines are any more.
        int visibleLines = (int)Math.Round((vertical.Maximum + lineHeight) / lineHeight);
        SplitLines(document.Text);
        if (visibleLines != _lines.Length) {
            return;
        }

        double gutter = horizontal.Margin.Left;
        double scrollTop = vertical.Value;
        double scrollLeft = horizontal.Value;
        double probeHeight = EditorGeometry.ProbeHeight(typeface, fontSize);
        var widths = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var line in Order(DiagnosticsByLine(document))) {
            if (line.Key < 1 || line.Key > _lines.Length) {
                continue;
            }

            double top = ((line.Key - 1) * lineHeight) - scrollTop;
            if (top < -lineHeight || top > Bounds.Height) {
                continue;
            }

            string text = _lines[line.Key - 1].TrimEnd('\r');
            if (!widths.TryGetValue(text, out double width)) {
                width = EditorGeometry.TextWidth(text, typeface, fontSize, editor.TabSize);
                widths[text] = width;
            }

            var label = new TextBlock {
                Text = MessageOf(line.Value),
                FontFamily = editor.FontFamily,
                FontSize = fontSize,
                FontWeight = FontWeight.Normal
            };
            ArcTokens.Bind(label, TextBlock.ForegroundProperty, TokenOf(line.Value));
            SetLeft(label, gutter + width - scrollLeft + EditorGeometry.MessageGap);
            SetTop(label, top + ((lineHeight - probeHeight) / 2));
            Children.Add(label);
        }
    }

    /// <summary>The document's problems by the line they are on.</summary>
    private static Dictionary<int, List<EditorDiagnostic>> DiagnosticsByLine(DocumentViewModel document)
    {
        var byLine = new Dictionary<int, List<EditorDiagnostic>>();
        foreach (EditorDiagnostic diagnostic in document.Diagnostics) {
            // A problem that covers lines shows on the first of them.
            if (!byLine.TryGetValue(diagnostic.Line, out var here)) {
                byLine[diagnostic.Line] = here = [];
            }

            here.Add(diagnostic);
        }

        return byLine;
    }

    /// <summary>The problems of the lines, in the order the lines come.</summary>
    private static IEnumerable<KeyValuePair<int, List<EditorDiagnostic>>> Order(Dictionary<int, List<EditorDiagnostic>> byLine)
    {
        return byLine.OrderBy(line => line.Key);
    }

    /// <summary>What one line's problems say: their messages, cut short when they run long.</summary>
    private static string MessageOf(List<EditorDiagnostic> diagnostics)
    {
        string message = string.Join("; ", diagnostics.Select(diagnostic => diagnostic.Message));
        return message.Length <= MaxMessageLength ? message : message[..(MaxMessageLength - 1)] + "…";
    }

    /// <summary>The colour of one line's problems: the colour of the most serious of them.</summary>
    private static ArcDesignTokenKind TokenOf(List<EditorDiagnostic> diagnostics)
    {
        DiagnosticSeverity severity = diagnostics.Min(diagnostic => diagnostic.Severity);
        return severity switch {
            DiagnosticSeverity.Error => ArcDesignTokenKind.Danger,
            DiagnosticSeverity.Warning => ArcDesignTokenKind.Warning,
            DiagnosticSeverity.Information => ArcDesignTokenKind.Accent,
            _ => ArcDesignTokenKind.TextMuted
        };
    }

    /// <summary>Keeps the document's text as lines for the messages to sit after.</summary>
    private void SplitLines(string text)
    {
        if (text == _splitText) {
            return;
        }

        _splitText = text;
        _lines = text.Split('\n');
    }

    /// <summary>Finds the editor's scroll bars once, and follows their scroll from then on.</summary>
    private void FindScrolls(CodeEditor editor)
    {
        _vertical ??= EditorGeometry.VerticalScrollBar(editor);
        _horizontal ??= EditorGeometry.HorizontalScrollBar(editor);
        if (!_scrollsWired && _vertical is not null && _horizontal is not null) {
            _vertical.ValueChanged += OnScrollChanged;
            _horizontal.ValueChanged += OnScrollChanged;
            _scrollsWired = true;
        }
    }

    /// <summary>Stops following the scroll bars.</summary>
    private void UnwireScrolls()
    {
        if (_scrollsWired) {
            _vertical!.ValueChanged -= OnScrollChanged;
            _horizontal!.ValueChanged -= OnScrollChanged;
        }

        _scrollsWired = false;
        _vertical = null;
        _horizontal = null;
    }

    /// <summary>Redraws the messages after the document's text or its problems changed.</summary>
    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentViewModel.Text) or nameof(DocumentViewModel.Diagnostics)) {
            Refresh();
        }
    }

    /// <summary>Redraws the messages after the editor's typeface changed (the Settings page's font).</summary>
    private void OnEditorChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == TextElement.FontSizeProperty || e.Property == TextElement.FontFamilyProperty) {
            Refresh();
        }
    }

    /// <summary>Redraws the messages after the editor or the layer changed size.</summary>
    private void OnLayoutChanged(object? sender, EventArgs e)
    {
        // Drawing is itself a layout change: only a new size, or a first draw that finds the scroll bars, draws again.
        if (Bounds.Size == _lastSize && _scrollsWired) {
            return;
        }

        _lastSize = Bounds.Size;
        Refresh();
    }

    /// <summary>Redraws the messages after the document scrolled.</summary>
    private void OnScrollChanged(object? sender, RangeBaseValueChangedEventArgs e)
    {
        Refresh();
    }

    /// <summary>Redraws the messages after a setting they read changed (the line spacing, the switch, the font).</summary>
    private void OnSettingsChanged(object? sender, EventArgs e)
    {
        Refresh();
    }
}
