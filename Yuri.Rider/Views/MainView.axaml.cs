using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Yuri.Rider.ViewModels;
using TKCode.Arc;

namespace Yuri.Rider.Views;

/// <summary>
/// The app's content: the main window shows it on the desktop, and the page itself in a browser. It is the top bar
/// with the main menu, the arrows back and forward, the icon bar of the pages, and the page shown. The mouse's side
/// buttons go back and forward with the arrows.
/// </summary>
public partial class MainView : UserControl {
    /// <summary>Whether the mouse side button that was pressed last went to the arrows, so its release is theirs too.</summary>
    private bool _sideButtonTaken;

    public MainView()
    {
        InitializeComponent();
        // The sidebar is the icon bar and stays folded: its own shortcut (Ctrl+B inside it) must not unfold it.
        Nav.PropertyChanged += OnNavPropertyChanged;
        // The presses are seen before any control in them does (the tunnel route goes from here down): a side button
        // that goes back or forward is the arrows' and not the control's under the pointer.
        AddHandler(PointerPressedEvent, OnSideButtonPressed, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnSideButtonReleased, RoutingStrategies.Tunnel);
    }

    /// <summary>Folds the sidebar back when a shortcut unfolds it.</summary>
    private void OnNavPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == Sidebar.IsCollapsedProperty && !change.GetNewValue<bool>()) {
            Nav.IsCollapsed = true;
        }
    }

    /// <summary>
    /// Goes back and forward with the mouse's side buttons, wherever the pointer is over the app's content: the back
    /// button goes back and the forward button forward, as in a browser. Avalonia reports the buttons as presses of
    /// their own (<see cref="PointerPointProperties.IsXButton1Pressed" /> and
    /// <see cref="PointerPointProperties.IsXButton2Pressed" />). A press is taken only when there is somewhere to go
    /// (the commands say so; off the Editor page there is not).
    /// </summary>
    private void OnSideButtonPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainViewModel main) {
            return;
        }

        // A new press means the release of the one before is not coming any more.
        _sideButtonTaken = false;
        PointerPointProperties properties = e.GetCurrentPoint(this).Properties;
        ICommand? command = properties.IsXButton1Pressed ? main.NavigateBackCommand
            : properties.IsXButton2Pressed ? main.NavigateForwardCommand
            : null;
        // A command runs what it stands for even where it cannot: that is asked first.
        if (command is null || !command.CanExecute(null)) {
            return;
        }

        e.Handled = true;
        _sideButtonTaken = true;
        command.Execute(null);
    }

    /// <summary>
    /// Takes the release of a mouse side button whose press went to the arrows: no control under the pointer is
    /// waiting for that release. The release of a press that went nowhere goes on to the control like the press did.
    /// </summary>
    private void OnSideButtonReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton is not (MouseButton.XButton1 or MouseButton.XButton2)) {
            return;
        }

        bool taken = _sideButtonTaken;
        _sideButtonTaken = false;
        e.Handled = taken;
    }
}
