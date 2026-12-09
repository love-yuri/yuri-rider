using Avalonia.Controls;
using Avalonia.Interactivity;
using Yuri.Rider.Models;
using Yuri.Rider.ViewModels;

namespace Yuri.Rider.Pages;

/// <summary>The Projects page: the imported projects, each to open again or to take off the list.</summary>
public partial class ProjectsPage : UserControl {
    public ProjectsPage()
    {
        InitializeComponent();
    }

    /// <summary>Opens the project of the row whose button was pressed.</summary>
    private void OnOpenProject(object? sender, RoutedEventArgs e)
    {
        if (RowProject(sender) is { } entry && DataContext is MainViewModel main) {
            main.OpenProjectEntryCommand.Execute(entry);
        }
    }

    /// <summary>Takes the project of the row whose button was pressed off the list.</summary>
    private void OnRemoveProject(object? sender, RoutedEventArgs e)
    {
        if (RowProject(sender) is { } entry && DataContext is MainViewModel main) {
            main.RemoveProjectCommand.Execute(entry);
        }
    }

    /// <summary>The project of the row a button is in: the data context of everything in the row.</summary>
    private static ProjectEntry? RowProject(object? button)
    {
        return (button as Control)?.DataContext as ProjectEntry;
    }
}
