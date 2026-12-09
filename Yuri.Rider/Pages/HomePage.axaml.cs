using Avalonia.Controls;
using Avalonia.Interactivity;
using Yuri.Rider.Models;
using Yuri.Rider.ViewModels;

namespace Yuri.Rider.Pages;

/// <summary>The Home page: how to open a project, and the projects opened before.</summary>
public partial class HomePage : UserControl {
    public HomePage()
    {
        InitializeComponent();
    }

    /// <summary>Opens the project of the row that was chosen: its data context, given to the main view model's command.</summary>
    private void OnOpenProject(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ProjectEntry entry } && DataContext is MainViewModel main) {
            main.OpenProjectEntryCommand.Execute(entry);
        }
    }
}
