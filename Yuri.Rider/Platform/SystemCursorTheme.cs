using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;

namespace Yuri.Rider.Platform;

/// <summary>
/// Makes the app's cursors the ones Hyprland shows everywhere else. Avalonia's Linux backends load their cursors from
/// an XCursor theme (the X11 backend asks the X server for its cursor font, and the Wayland backend loads a theme with
/// <c>wl_cursor_theme_load</c>; neither speaks the compositor's <c>wp_cursor_shape_v1</c>), so under Hyprland an app
/// shows the fallback XCursor theme rather than the hyprcursor theme the compositor is configured with. This renders
/// that theme's shapes through hyprcursor itself, the library Hyprland uses, and shows them instead of the standard
/// cursors: the same images at the same size.
/// </summary>
internal static class SystemCursorTheme {
    /// <summary>
    /// Loads the system cursor theme and makes every root that shows content ask for it; a window is attached by hand
    /// with <see cref="SystemCursors.Attach" /> as well, as it is the one root there is before any content. Call once the
    /// windowing platform is initialized. Null outside a Hyprland session, or where hyprcursor is not installed.
    /// </summary>
    public static SystemCursors? Install()
    {
        if (!IsHyprlandSession() || SystemCursors.TryCreate() is not { } cursors || Application.Current is not { } application) {
            return null;
        }

        // Menus, tooltips and the like open in popups, each with a root of its own that the app is not told about. A
        // root itself takes no application style, but the presenter it shows its content through does: the first style
        // reaches the presenter of every root, the popups' included, and it asks for the theme on its root.
        SetOn(application, selectors => selectors.OfType<ContentPresenter>());
        // Arc shows its popups as overlays of the window instead of in roots of their own. The host of such a popup
        // takes the popup's pointer events, and they stop there: the second style gives the host the theme's handlers.
        SetOn(application, selectors => selectors.OfType<OverlayPopupHost>());
        return cursors;
    }

    /// <summary>Adds an application style that enables the theme's attachment (SystemCursorAttachment) on what <paramref name="selectors" /> matches.</summary>
    private static void SetOn(Application application, Func<Selector?, Selector> selectors)
    {
        application.Styles.Add(new Style(selectors) {
            Setters = { new Setter(SystemCursorAttachment.EnabledProperty, true) }
        });
    }

    /// <summary>Whether this process runs inside Hyprland: Hyprland marks its session, or the theme is named for hyprcursor.</summary>
    private static bool IsHyprlandSession()
    {
        return OperatingSystem.IsLinux() &&
               (Environment.GetEnvironmentVariable("HYPRLAND_INSTANCE_SIGNATURE") is { Length: > 0 } ||
                Environment.GetEnvironmentVariable("HYPRCURSOR_THEME") is { Length: > 0 });
    }
}
