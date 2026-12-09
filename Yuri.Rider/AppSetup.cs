using Avalonia;
using Yuri.Rider.Localization;
using Yuri.Rider.Settings;
using TKCode.Arc;
using TKCode.Arc.Fonts;
using TKCode.Arc.Generated.YuriRider;

namespace Yuri.Rider;

/// <summary>
/// How the app sets up Avalonia and Arc, in one place: every host (the desktop Program.cs, a browser or test host)
/// starts from <c>AppBuilder.Configure&lt;App&gt;()</c>, picks its platform and calls <see cref="UseArcApp" />.
/// </summary>
public static class AppSetup {
    /// <summary>Fonts, Arc's packages and the theme of the first frame.</summary>
    public static AppBuilder UseArcApp(this AppBuilder builder)
    {
        return builder.WithInterFont() // Inter for body text (Avalonia.Fonts.Inter)
            .WithArcFonts() // Geist for display text, Geist Mono for code (TKCode.Arc.Fonts)
            .UseArc(arc => arc
                // The languages and the one to start in (Localization/AppLanguages.cs); ArcLanguage.Set switches.
                .UseLanguages(AppLanguages.Initial, AppLanguages.Supported)
                .UseArcBlocks() // Arc's controls and the page-level blocks (Sidebar); registers UseArcControls() too
                // The code editor (CodeEditor) and its theme.
                .UseArcCodeEditor()
                // The app's own package: its text (Localization/) and any Arc controls you add (dotnet new tkcode-arc-control).
                .UsePackage("Yuri.Rider", static p => ArcGeneratedAssets.AddTo(p))
                // The theme of the first frame: the appearance and accent saved last time (Settings/AppSettings.cs).
                // Change it at run time with ArcTheme.Apply(t => t.Appearance(...).Accent(...)); the change is saved.
                .WithTheme(AppSettings.Current.ApplyTheme));
    }
}
