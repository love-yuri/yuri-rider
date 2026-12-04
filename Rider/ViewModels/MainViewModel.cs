using CommunityToolkit.Mvvm.ComponentModel;
using Rider.Navigation;
using TKCode.Arc.Localization;

namespace Rider.ViewModels;

/// <summary>
/// The main view: which page is shown. The navigation's selected key and the page host's Page are bound to it, so
/// navigating from code is setting <see cref="SelectedKey" />.
/// </summary>
public sealed partial class MainViewModel : ObservableObject {
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial AppPage? CurrentPage { get; set; }

    [ObservableProperty]
    public partial string? SelectedKey { get; set; }

    public MainViewModel()
    {
        SelectedKey = AppPages.Home;
        // The title is read in the current language: read it again when the language changes. The main view model lives
        // as long as the app, so the subscription does too.
        ArcLanguage.Changed += (_, _) => OnPropertyChanged(nameof(Title));
    }

    /// <summary>The shown page's title, for the top bar.</summary>
    public string? Title => CurrentPage?.Title;

    partial void OnSelectedKeyChanged(string? value)
    {
        // A key that names no page (a row without one) keeps the current page.
        if (AppPages.Find(value) is { } page) {
            CurrentPage = page;
        }
    }
}
