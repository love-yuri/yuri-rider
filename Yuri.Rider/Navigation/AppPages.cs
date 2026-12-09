using Avalonia.Controls;
using Yuri.Rider.Localization;
using Yuri.Rider.Pages;
using Yuri.Rider.ViewModels;
using Yuri.Rider.Views;

namespace Yuri.Rider.Navigation;

/// <summary>
/// One page of the app: a stable key (what the navigation selects by), the title the top bar shows (a text of
/// Localization/, read in the current language) and how to create the view.
/// </summary>
public sealed record AppPage(string Key, AppLangResourceKind TitleText, Func<Control> Create) {
    /// <summary>The title in the current language.</summary>
    public string Title => AppLangResources.Get(TitleText);
}

/// <summary>
/// The pages of the app. The icon bar (the sidebar in Views/MainView.axaml) names them by <see cref="AppPage.Key" />;
/// to add a page, create its view in Pages/ (dotnet new tkcode-arc-page), add it here and add a row with the same key to
/// the navigation.
/// A view bound to the main view model (Home, Projects, Editor) takes the data context it inherits; one with a view
/// model of its own is given it here. Neither is looked up by type name, so the app has no reflection and can be trimmed.
/// </summary>
public static class AppPages {
    public const string Home = "home";
    public const string Projects = "projects";
    public const string Editor = "editor";
    public const string Settings = "settings";

    /// <summary>The pages, in the order the icon bar shows them.</summary>
    public static IReadOnlyList<AppPage> All { get; } = [
        new(Home, AppLangResourceKind.Home, () => new HomePage()),
        new(Projects, AppLangResourceKind.Projects, () => new ProjectsPage()),
        new(Editor, AppLangResourceKind.Editor, () => new WorkspaceView()),
        new(Settings, AppLangResourceKind.Settings,
            () => new SettingsPage { DataContext = new SettingsPageViewModel() })
    ];

    /// <summary>The page a key names; null when the key names none.</summary>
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
