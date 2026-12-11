// Ported from TKCode.Arc (src/TKCode.Arc/Overlays/Tooltip: TooltipText.cs and the TooltipTextTemplate of Tooltip.cs), MIT
// license. Differences from upstream: the bubble itself is Avalonia's ToolTip with the app's style (App.axaml), which
// gives it Arc's look, instead of Arc's own Tooltip control and its popup; this is only the text inside it.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Yuri.Rider.Controls;

/// <summary>
/// The text of a tooltip bubble. It takes its foreground from the <see cref="ToolTip" /> it sits in as a local value, so
/// neither a window's style for every <see cref="TextBlock" /> (a tooltip is a logical child of its trigger, so such a
/// style reaches it) nor a theme can turn it dark on the dark bubble.
/// </summary>
public sealed class TooltipText : TextBlock
{
    private IDisposable? _foreground;

    /// <summary>Styled as any text block.</summary>
    protected override Type StyleKeyOverride => typeof(TextBlock);

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _foreground?.Dispose();
        _foreground = null;
        if (this.FindAncestorOfType<ToolTip>() is { } bubble)
        {
            _foreground = Bind(ForegroundProperty, bubble.GetObservable(ToolTip.ForegroundProperty), BindingPriority.LocalValue);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _foreground?.Dispose();
        _foreground = null;
    }
}

/// <summary>
/// Builds the text of a tooltip whose tip is a string: it wraps inside Arc's bubble width (240 with its 16 px padding).
/// </summary>
public sealed class TooltipTextTemplate : IDataTemplate
{
    /// <summary>The widest the text gets before it wraps.</summary>
    public double MaxTextWidth { get; set; } = 206;

    /// <summary>Creates the tooltip's text, or gives back a tip that is a control of its own.</summary>
    public Control? Build(object? param) => param as Control ?? new TooltipText
    {
        Text = param as string ?? Convert.ToString(param, System.Globalization.CultureInfo.CurrentCulture),
        TextWrapping = TextWrapping.Wrap,
        MaxWidth = MaxTextWidth
    };

    /// <summary>Whether the template is for <paramref name="data" />: a string, a number or a control.</summary>
    public bool Match(object? data) => data is string or IFormattable or Control;
}
