using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using TKCode.Arc;

namespace Yuri.Rider.Controls;

/// <summary>
/// Where the code editor draws its lines and text — the numbers the inline error layer puts its messages on. They
/// are the editor's own: the width of a character is the width of "0000000000" over ten (what the editor measures
/// with), the distance between the lines is the font size times the line spacing of the Settings page (the editor's
/// line height ratio), and the text begins after the line numbers, where the editor's horizontal scroll bar starts
/// (the bar's margin is the gutter width). The editor's template holds two real scroll bars whose values are the
/// document's scroll.
/// </summary>
public static class EditorGeometry {
    /// <summary>The text the editor measures its character width with.</summary>
    private const string WidthProbe = "0000000000";

    /// <summary>The distance from the end of a line's text to the message shown after it.</summary>
    public const double MessageGap = 8;

    /// <summary>The width of one character of the editor's font, as the editor's own measure has it.</summary>
    /// <param name="typeface">The editor's typeface.</param>
    /// <param name="fontSize">The editor's font size.</param>
    public static double CharWidth(Typeface typeface, double fontSize)
    {
        using var probe = new TextLayout(WidthProbe, typeface, fontSize, null);
        return Math.Max(1, probe.WidthIncludingTrailingWhitespace / WidthProbe.Length);
    }

    /// <summary>The height of one line of the editor's font: where its text sits inside the line box.</summary>
    /// <param name="typeface">The editor's typeface.</param>
    /// <param name="fontSize">The editor's font size.</param>
    public static double ProbeHeight(Typeface typeface, double fontSize)
    {
        using var probe = new TextLayout(WidthProbe, typeface, fontSize, null);
        return probe.Height;
    }

    /// <summary>The distance between the lines: the font size times the ratio (the editor rounds it the same way).</summary>
    /// <param name="fontSize">The editor's font size.</param>
    /// <param name="ratio">The Settings page's line spacing.</param>
    public static double LineHeight(double fontSize, double ratio)
    {
        return Math.Max(1, Math.Round(fontSize * ratio));
    }

    /// <summary>How wide a line of text draws in the editor's font, with its tabs opened to their stops.</summary>
    /// <param name="text">The line's text.</param>
    /// <param name="typeface">The editor's typeface.</param>
    /// <param name="fontSize">The editor's font size.</param>
    /// <param name="tabSize">The editor's tab width.</param>
    public static double TextWidth(string text, Typeface typeface, double fontSize, int tabSize)
    {
        var open = new System.Text.StringBuilder(text.Length);
        int column = 0;
        foreach (char character in text) {
            if (character == '\t') {
                int spaces = Math.Max(1, tabSize) - (column % Math.Max(1, tabSize));
                open.Append(' ', spaces);
                column += spaces;
            } else {
                open.Append(character);
                column++;
            }
        }

        using var layout = new TextLayout(open.ToString(), typeface, fontSize, null);
        return layout.WidthIncludingTrailingWhitespace;
    }

    /// <summary>The editor's vertical scroll bar (the document's scroll from the top), or null when its template has none.</summary>
    /// <param name="editor">The editor.</param>
    public static ScrollBar? VerticalScrollBar(CodeEditor editor)
    {
        return editor.GetVisualDescendants().OfType<ScrollBar>().FirstOrDefault(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical);
    }

    /// <summary>The editor's horizontal scroll bar (the document's scroll from the left), or null when its template has none.</summary>
    /// <param name="editor">The editor.</param>
    public static ScrollBar? HorizontalScrollBar(CodeEditor editor)
    {
        return editor.GetVisualDescendants().OfType<ScrollBar>().FirstOrDefault(bar => bar.Orientation == Avalonia.Layout.Orientation.Horizontal);
    }
}
