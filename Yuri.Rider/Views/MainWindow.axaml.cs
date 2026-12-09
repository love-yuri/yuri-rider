using Avalonia.Controls;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;

namespace Yuri.Rider.Views;

/// <summary>The desktop window around <see cref="MainView" />.</summary>
public partial class MainWindow : Window {
    public MainWindow()
    {
        InitializeComponent();
        // Opens where it was last closed, at the same size, and remembers the placement when it closes.
        AppSettings.Current.TrackWindow(this);
        // Documents with unsaved changes are asked about first; the language server stops when the window really closes.
        Closing += OnClosing;
    }

    /// <summary>Asks about the unsaved documents before the window closes, and stops the language server when it does.</summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is not MainViewModel { Workspace: { } workspace }) {
            return;
        }

        if (workspace.HasDirtyDocuments) {
            // The window stays until every document is closed: closing it again ends here without the documents.
            e.Cancel = true;
            if (!await workspace.CloseAsync()) {
                return;
            }

            Close();
        }

        await workspace.DisposeAsync();
    }
}
