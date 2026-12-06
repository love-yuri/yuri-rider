using Avalonia;
using Avalonia.Controls;
using TKCode.Arc;

namespace Rider.Views;

/// <summary>
/// The app's content: the main window shows it on the desktop, and the page itself in a browser. It is the top bar
/// with the main menu, the icon bar of the pages, and the page shown.
/// </summary>
public partial class MainView : UserControl {
    public MainView()
    {
        InitializeComponent();
        // The sidebar is the icon bar and stays folded: its own shortcut (Ctrl+B inside it) must not unfold it.
        Nav.PropertyChanged += OnNavPropertyChanged;
    }

    /// <summary>Folds the sidebar back when a shortcut unfolds it.</summary>
    private void OnNavPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Sidebar.IsCollapsedProperty && !change.GetNewValue<bool>()) {
            Nav.IsCollapsed = true;
        }
    }
}
