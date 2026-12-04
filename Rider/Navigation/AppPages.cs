using Avalonia.Controls;
using Rider.Localization;
using Rider.Pages;
using Rider.ViewModels;

namespace Rider.Navigation;

/// <summary>
/// One page of the app: a stable key (what the navigation selects by), the title the top bar shows (a text of
/// Localization/, read in the current language) and how to create the view.
/// </summary>
public sealed record AppPage(string Key, AppLangResourceKind TitleText, Func<Control> Create) {
    /// <summary>The title in the current language.</summary>
    public string Title => AppLangResources.Get(TitleText);
}

/// <summary>
/// The pages of the app. The navigation (the sidebar in Views/MainView.axaml) names them by <see cref="AppPage.Key" />;
/// to add a page, create its view in Pages/ (dotnet new tkcode-arc-page), add it here and add a row with the same key to
/// the navigation.
/// Each entry also pairs the view with its view model: written out here, not looked up by type name, so the app has no
/// reflection and can be trimmed.
/// </summary>
public static class AppPages {
    public const string Home = "home";
    public const string Projects = "projects";
    public const string Settings = "settings";

    public static IReadOnlyList<AppPage> All { get; } = [
        new(Home, AppLangResourceKind.Home, () => new HomePage()),
        new(Projects, AppLangResourceKind.Projects,
            () => new ProjectsPage { DataContext = new ProjectsPageViewModel() }),
        new(Settings, AppLangResourceKind.Settings,
            () => new SettingsPage { DataContext = new SettingsPageViewModel() })
    ];

    public static AppPage? Find(string? key)
    {
        foreach (var page in All) {
            if (page.Key == key) {
                return page;
            }
        }

        return null;
    }
}
