// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectMenuSizing.cs), MIT license. Differences from upstream: the room
// for the menu is the window's client area (the app has no viewport host such as Arc's phone preview), and the horizontal
// space the chrome takes is around a plain ScrollViewer, as before.

using Avalonia;
using Avalonia.Controls;

namespace Yuri.Rider.Controls;

/// <summary>
/// Sizing rule of the select's menu: as wide as the widest option needs, never narrower than the field or
/// <see cref="Select.MenuMinWidth" />, and never wider than <see cref="Select.MenuMaxWidth" /> or the space the window leaves.
/// </summary>
internal static class SelectMenuSizing
{
    /// <summary>Space kept free at the window edges.</summary>
    internal const double WindowMargin = 16;

    /// <summary>Options measured for the widest text; the rest of a longer list does not widen the menu.</summary>
    internal const int MeasuredOptions = 200;

    /// <summary>min(max(field, min, content), max, available).</summary>
    /// <param name="field">Width of the trigger.</param>
    /// <param name="min">Floor (<see cref="Select.MenuMinWidth" />); NaN for none.</param>
    /// <param name="max">Ceiling (<see cref="Select.MenuMaxWidth" />); NaN or not above zero for none.</param>
    /// <param name="content">Width the widest option needs with the menu's chrome.</param>
    /// <param name="available">Width the window leaves; infinity when unknown.</param>
    /// <returns>The width of the menu.</returns>
    public static double Resolve(double field, double min, double max, double content, double available)
    {
        var width = Math.Max(Math.Max(field, double.IsNaN(min) ? 0 : min), content);
        if (!double.IsNaN(max) && max > 0)
        {
            width = Math.Min(width, max);
        }

        if (double.IsFinite(available) && available > 0)
        {
            width = Math.Min(width, available);
        }

        return width;
    }

    /// <summary>
    /// Width the window has for the menu of <paramref name="visual" />, less the margin at each edge, or infinity when it is
    /// not in a window yet.
    /// </summary>
    /// <param name="visual">The control that opens the menu.</param>
    /// <returns>The available width.</returns>
    public static double Available(Visual? visual)
    {
        var width = visual is null ? 0 : TopLevel.GetTopLevel(visual)?.ClientSize.Width ?? 0;
        return width > 0 ? Math.Max(0, width - 2 * WindowMargin) : double.PositiveInfinity;
    }

    /// <summary>Horizontal space the surface and its scroll viewer take around the option list.</summary>
    /// <param name="surface">The menu's panel.</param>
    /// <param name="scroll">The scroll viewer of the list.</param>
    /// <returns>The width of the border, the padding and the scroll viewer's padding.</returns>
    public static double Chrome(Border? surface, ScrollViewer? scroll)
    {
        var chrome = 0.0;
        if (surface is not null)
        {
            chrome += surface.Padding.Left + surface.Padding.Right + surface.BorderThickness.Left + surface.BorderThickness.Right;
        }

        if (scroll is not null)
        {
            chrome += scroll.Padding.Left + scroll.Padding.Right;
        }

        return chrome;
    }
}
