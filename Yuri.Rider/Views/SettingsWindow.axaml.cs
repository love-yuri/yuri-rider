using Yuri.Rider.Controls;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;

namespace Yuri.Rider.Views;

/// <summary>
/// The settings of the editors (Views/SettingsWindow.axaml), a window floating in the middle of the main one, in the
/// app's own frame (a <see cref="ChromeWindow" /> with its title bar): the font of the editors, the height of their
/// lines, and whether they save by themselves, in the controls of Arc (its choice field, number field, switch and
/// buttons). What is changed applies to the editors at once; OK keeps it, everything else that closes the window puts
/// it back.
/// </summary>
public partial class SettingsWindow : ChromeWindow {
    /// <summary>Creates the window over the app's settings.</summary>
    public SettingsWindow() {
        InitializeComponent();
        var viewModel = new SettingsViewModel(Close, AppSettings.Current.Editor);
        DataContext = viewModel;
        // Closed by Cancel, Escape or its X: what was changed goes back (OK said so by now).
        Closing += (_, _) => viewModel.Restore();
        // The fonts of this computer take a moment to read: the list starts with the one that is set.
        Loaded += (_, _) => _ = viewModel.ReadFontsAsync();
    }
}
