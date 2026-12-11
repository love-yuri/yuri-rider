using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Yuri.Rider.Editor;

/// <summary>
/// The editor's font: Geist Mono (Regular and Medium), shipped with the control in Assets/Fonts/GeistMono as the font
/// collection <see cref="CollectionKey" />. It is added to the font manager when the first editor is created.
/// </summary>
internal static class EditorFonts
{
    /// <summary>The key the theme's font family names (the resource <c>EditorFontFamily</c>).</summary>
    public const string CollectionKey = "fonts:GeistMono";

    private static bool s_added;

    /// <summary>Adds the font collection to <see cref="FontManager.Current" />, once.</summary>
    public static void Register()
    {
        if (s_added)
        {
            return;
        }

        FontManager.Current.AddFontCollection(new GeistMonoFontCollection());
        s_added = true;
    }

    private sealed class GeistMonoFontCollection() : EmbeddedFontCollection(
        new Uri(CollectionKey, UriKind.Absolute),
        new Uri("avares://Yuri.Rider.Editor/Assets/Fonts/GeistMono", UriKind.Absolute));
}
