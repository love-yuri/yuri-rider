// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectMenuParts.cs), MIT license. Differences from upstream: the parts
// take the editor palette's brushes of the app (App.axaml, read as a resource that follows the theme) where Arc bound its
// design tokens, so Token is Resource here and takes a resource key; the surface carries Arc's SelectToken values directly
// (a 1 px border, 6 px of padding and the 20 px menu radius); the options list is the Select's own (its check grows in:
// SelectCheckMode is not a parameter). Arc's chevron-up glyph is here as a geometry, as the app's Icons has no chevron up,
// and the glyph helper is named CreateGlyph: inside this class a method named Glyph hid the app's Glyph type.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Yuri.Rider.Controls;

/// <summary>
/// Helpers for the select's menu, which the field builds on the first open instead of with every template (selects that
/// are never opened do not pay for their list). The values are those the theme and the tokens declared.
/// </summary>
internal static class SelectMenuParts
{
    private static Geometry? s_chevronUp;

    /// <summary>Arc's chevron-up glyph (Lucide): the scroll button above a list that has rows above.</summary>
    internal static Geometry ChevronUp => s_chevronUp ??= StreamGeometry.Parse("M18 15l-6-6-6 6");

    /// <summary>
    /// Binds a resource of the app, at template priority like a value declared in a template, so it follows the theme
    /// (the code form of <c>{DynamicResource}</c>).
    /// </summary>
    /// <typeparam name="T">The kind of control to bind on.</typeparam>
    /// <param name="target">The control that takes the resource.</param>
    /// <param name="property">The property the resource is the value of.</param>
    /// <param name="key">Key of the resource, for example a brush of App.axaml.</param>
    /// <returns>The control itself, to chain calls.</returns>
    public static T Resource<T>(this T target, AvaloniaProperty property, string key) where T : Control
    {
        target.Bind(property, target.GetResourceObservable(key), BindingPriority.Template);
        return target;
    }

    /// <summary>
    /// The raised panel around the menu: a 1 px border (Arc: 1 px), 6 px of padding (Arc: 6 px) and a 20 px corner radius
    /// (Arc: 20), in the palette's raised surface and border.
    /// </summary>
    /// <param name="child">What the panel holds.</param>
    /// <returns>The surface, as the popup's child.</returns>
    public static Border Surface(Control child) => new Border
    {
        Name = Select.SurfacePart,
        Child = child,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(6),
        CornerRadius = new CornerRadius(20)
    }
        .Resource(Border.BackgroundProperty, "EditorSurfaceRaised")
        .Resource(Border.BorderBrushProperty, "EditorBorder");

    /// <summary>
    /// The options list with the muted surface as its highlight and the text's color for its labels and its check.
    /// </summary>
    /// <returns>The list of options.</returns>
    public static SelectOptionView Options() => new SelectOptionView { Name = Select.OptionsPart }
        .Resource(SelectOptionView.HighlightBrushProperty, "EditorSurfaceMuted")
        .Resource(SelectOptionView.ForegroundProperty, "EditorForeground")
        .Resource(SelectOptionView.CheckForegroundProperty, "EditorForeground");

    /// <summary>Creates a centered 16 px glyph in the muted text color (the chevron of a scroll button).</summary>
    /// <param name="data">The glyph's outline.</param>
    /// <returns>The glyph.</returns>
    public static Glyph CreateGlyph(Geometry data) => new Glyph
    {
        Data = data,
        Size = 16,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    }.Resource(Glyph.ForegroundProperty, "EditorTextMuted");
}
