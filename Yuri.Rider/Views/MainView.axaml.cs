using Avalonia.Controls;

namespace Yuri.Rider.Views;

/// <summary>
/// What the window shows: the home page while no project is open, and the workspace of the project that is open
/// (Views/WorkspaceView.axaml). The data context is the main view model.
/// </summary>
public partial class MainView : UserControl {
    /// <summary>Loads the view; it shows what its data context (the main view model) says.</summary>
    public MainView() {
        InitializeComponent();
    }
}
