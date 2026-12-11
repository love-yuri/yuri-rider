using System.Globalization;
using Avalonia;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.Platform.Markers;

namespace Yuri.Rider.Editor;

// The document's problems, written after the lines they are on (the look of VS Code's Error Lens): the markers of the
// editor's model (MarkerService: what a language server publishes), read by the decorations layer for the lines it
// draws. A line that is folded away shows nothing; a wrapped line shows its message after its last part.
internal sealed partial class CodeEditorView
{
    /// <summary>How long a line's message gets before it is cut short with an ellipsis.</summary>
    private const int MaxInlineDiagnosticLength = 120;

    /// <summary>The space between the end of a line's text and its message.</summary>
    private const double InlineDiagnosticGap = 8;

    /// <summary>One line's problems: the most serious of them, and what each says.</summary>
    private sealed class InlineDiagnostic
    {
        public InlineDiagnostic(MarkerSeverity severity)
        {
            Severity = severity;
            Messages = [];
        }

        /// <summary>The most serious problem of the line.</summary>
        public MarkerSeverity Severity { get; set; }

        /// <summary>What each problem of the line says.</summary>
        public List<string> Messages { get; }
    }

    private void RenderInlineDiagnostics(DrawingContext context, int startLine, int endLine)
    {
        if (_editor is not { ShowInlineDiagnostics: true } editor || _metrics is not { } metrics)
        {
            return;
        }

        var byLine = new Dictionary<int, InlineDiagnostic>();
        foreach (var marker in editor.MarkerService.Read(new MarkerReadOptions { Resource = editor.Model.Uri }))
        {
            // A problem that covers lines shows on the first of them.
            if (!byLine.TryGetValue(marker.StartLineNumber, out var line))
            {
                line = new InlineDiagnostic(marker.Severity);
                byLine[marker.StartLineNumber] = line;
            }
            else if ((int)marker.Severity > (int)line.Severity)
            {
                line.Severity = marker.Severity;
            }

            line.Messages.Add(marker.Message);
        }

        if (byLine.Count == 0)
        {
            return;
        }

        var viewModel = _viewModel!;
        for (var viewLine = startLine; viewLine <= endLine; viewLine++)
        {
            var modelLine = ModelLineOf(viewLine);
            if (!byLine.TryGetValue(modelLine, out var diagnostic))
            {
                continue;
            }

            // A wrapped line goes on below: its message follows its last part.
            if (viewLine < viewModel.GetLineCount() && ModelLineOf(viewLine + 1) == modelLine)
            {
                continue;
            }

            var text = new FormattedText(MessageOf(diagnostic.Messages), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                metrics.Typeface, metrics.FontSize, BrushOf(diagnostic.Severity));
            var x = GetX(viewLine, viewModel.GetLineMaxColumn(viewLine)) + InlineDiagnosticGap;
            var y = GetY(viewLine) + ((LineHeight - text.Height) / 2);
            context.DrawText(text, new Point(x, y));
        }
    }

    private int ModelLineOf(int viewLineNumber) =>
        _viewModel!.CoordinatesConverter.ConvertViewPositionToModelPosition(new TextPosition(viewLineNumber, 1)).LineNumber;

    /// <summary>What one line's problems say: their messages, cut short when they run long.</summary>
    private static string MessageOf(List<string> messages)
    {
        var message = string.Join("; ", messages);
        return message.Length <= MaxInlineDiagnosticLength ? message : message[..(MaxInlineDiagnosticLength - 1)] + "…";
    }

    /// <summary>The brush of the most serious problem of a line.</summary>
    private IBrush? BrushOf(MarkerSeverity severity) => severity switch
    {
        MarkerSeverity.Error => ErrorBrush,
        MarkerSeverity.Warning => WarningBrush,
        MarkerSeverity.Info => InfoBrush,
        _ => HintBrush,
    };
}
