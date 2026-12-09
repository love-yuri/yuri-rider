using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Yuri.Rider.Controls;
using Yuri.Rider.Platform;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;
using Yuri.Rider.Views;

namespace Yuri.Rider;

/// <summary>
/// The application. Arc needs nothing here: no base class, no App.axaml and no styles. UseArcApp() (AppSetup.cs)
/// registers the themes, and Arc's base theme styles the window and the Avalonia controls Arc's templates use.
/// </summary>
public class App : Application {
    /// <summary>Creates the window and its view model once Avalonia is ready.</summary>
    public override void OnFrameworkInitializationCompleted()
    {
        // The Explorer's tree finds its control theme here (Controls/TreeTheme.axaml), by its type key.
        Resources.MergedDictionaries.Add(new TreeTheme());
        // The cursors are those of the session's compositor (Platform/SystemCursorTheme.cs); the platform is ready by now.
        SystemCursors? cursors = SystemCursorTheme.Install();
        // Every theme change (the top bar's switch, the Settings page, your own ArcTheme.Apply calls) is saved.
        AppSettings.Current.TrackTheme();
        switch (ApplicationLifetime) {
            // A desktop window.
            case IClassicDesktopStyleApplicationLifetime desktop: {
                var window = new MainWindow();
                // The pickers and dialogs the workspace needs are shown in the window.
                window.DataContext = new MainViewModel(new WorkspaceDialogs(() => window));
                desktop.MainWindow = window;
                // Once the window is the main window: the cursors are drawn at its scaling.
                cursors?.Attach(window);
                break;
            }
            // A browser page or a phone screen: the content without a window.
            case ISingleViewApplicationLifetime singleView: {
                var view = new MainView();
                view.DataContext = new MainViewModel(new WorkspaceDialogs(() => TopLevel.GetTopLevel(view)));
                singleView.MainView = view;
                break;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
