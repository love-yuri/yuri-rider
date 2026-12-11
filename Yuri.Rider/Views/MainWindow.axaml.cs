using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Controls;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;

namespace Yuri.Rider.Views;

/// <summary>The desktop window around <see cref="MainView" />: a window with a title bar of its own (<see cref="ChromeWindow" />).</summary>
public partial class MainWindow : ChromeWindow {
    /// <summary>Creates the window with the main view and the title bar in it, at the placement it was last closed at.</summary>
    public MainWindow() {
        InitializeComponent();
        // Opens where it was last closed, at the same size, and remembers the placement when it closes.
        AppSettings.Current.TrackWindow(this);
        // The mouse's side buttons go Back and Forward through the history of the open project, as in a browser: on the
        // window's edge of the route, before the control under the pointer, which does not act on them.
        AddHandler(PointerPressedEvent, OnSideButtonPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        // Documents with unsaved changes are asked about first; the language server stops when the window really closes.
        Closing += OnClosing;
    }

    /// <summary>
    /// The pointer's side buttons: the first one goes Back, the second Forward (<see cref="WorkspaceViewModel.History" />).
    /// A press they answer ends there; one they cannot (no project, nothing to go to) goes on to the control under the pointer.
    /// </summary>
    private void OnSideButtonPressed(object? sender, RoutedEventArgs e) {
        if (e is not PointerPressedEventArgs press || DataContext is not MainViewModel { Workspace: { } workspace }) {
            return;
        }

        var properties = press.GetCurrentPoint(this).Properties;
        IAsyncRelayCommand? command = properties.IsXButton1Pressed ? workspace.GoBackCommand
            : properties.IsXButton2Pressed ? workspace.GoForwardCommand
            : null;
        if (command?.CanExecute(null) == true) {
            // only what Back or Forward does happens: the press does not reach the editor or the tree
            press.Handled = true;
            command.Execute(null);
        }
    }

    /// <summary>Asks about the unsaved documents before the window closes, and stops the language server when it does.</summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e) {
        if (DataContext is not MainViewModel { Workspace: { } workspace } main) {
            return;
        }

        if (workspace.HasDirtyDocuments) {
            // The window stays until every document is closed: closing it again ends here without the documents.
            e.Cancel = true;
            if (!await main.CloseAsync(workspace)) {
                return;
            }

            Close();
        }

        await workspace.DisposeAsync();
    }
}
