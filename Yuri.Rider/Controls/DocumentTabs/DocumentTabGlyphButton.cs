// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/Tabs/TabGlyphButton.cs), MIT license.
// Differences from upstream: only the close button (the strip has no add button), and it takes no keyboard focus at all
// (Delete on the focused tab closes it), so there is no focus ring here.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Yuri.Rider.Controls;

/// <summary>
/// The small glyph button that closes a document's tab. Its own type, so the tabs build one only when the tab is
/// closable, and the theme sizes it (Controls/DocumentTabs/DocumentTabsTheme.axaml).
/// </summary>
internal sealed class DocumentTabGlyphButton : Button
{
    public const string CloseClass = "close";

    public static readonly StyledProperty<Geometry?> GlyphProperty =
        AvaloniaProperty.Register<DocumentTabGlyphButton, Geometry?>(nameof(Glyph));

    public static readonly StyledProperty<double> GlyphSizeProperty =
        AvaloniaProperty.Register<DocumentTabGlyphButton, double>(nameof(GlyphSize), 12);

    /// <summary>The outline the button draws (Controls/Icons.cs).</summary>
    public Geometry? Glyph
    {
        get => GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    /// <summary>The width and the height of the glyph.</summary>
    public double GlyphSize
    {
        get => GetValue(GlyphSizeProperty);
        set => SetValue(GlyphSizeProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(DocumentTabGlyphButton);
}
