// Ported from TKCode.Arc (src/TKCode.Arc/Navigation: Tabs/TabsListPanel.cs and FluidTabControl/FluidTabListPanel.cs,
// which are the same panel in both), MIT license. Differences from upstream: none but the name.

using Avalonia;
using Avalonia.Controls;

namespace Yuri.Rider.Controls;

/// <summary>
/// Hosts gliding indicators and the tab triggers of <see cref="DocumentTabs"/> or <see cref="FluidTabControl"/> in one
/// coordinate space (the indicators scroll with the list). After every arrange it tells the control, so the indicators
/// follow passive layout changes.
/// </summary>
internal sealed class TabListPanel : Panel
{
    /// <summary>Called after every arrange.</summary>
    public Action? Arranged { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = 0.0;
        var height = 0.0;
        foreach (var child in Children)
        {
            child.Measure(availableSize);
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        foreach (var child in Children)
        {
            child.Arrange(rect);
        }
        Arranged?.Invoke();
        return finalSize;
    }
}
