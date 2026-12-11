using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Yuri.Rider.Platform;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;
using Yuri.Rider.Views;

namespace Yuri.Rider;

/// <summary>The application: the window and its view model. The styles and the accent are in App.axaml.</summary>
public partial class App : Application {
    /// <summary>Creates the window and its view model once Avalonia is ready.</summary>
    public override void OnFrameworkInitializationCompleted() {
        base.OnFrameworkInitializationCompleted();
        // The cursors are those of the session's compositor (Platform/SystemCursorTheme.cs); the platform is ready by now.
        SystemCursors? cursors = SystemCursorTheme.Install();
        // What the editors show their text in is the person's setting, from the first editor on.
        EditorSettings editorSettings = AppSettings.Current.Editor;
        EditorAppearance.Attach(editorSettings);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) {
            var window = new MainWindow();
            // The pickers and dialogs the workspace needs are shown in the window.
            window.DataContext = new MainViewModel(new WorkspaceDialogs(() => window), editorSettings);
            desktop.MainWindow = window;
            // Once the window is the main window: the cursors are drawn at its scaling.
            cursors?.Attach(window);
        }
    }
}
