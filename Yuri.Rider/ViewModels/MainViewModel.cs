using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Navigation;
using Yuri.Rider.Services;
using Yuri.Rider.Settings;
using TKCode.Arc.Localization;

namespace Yuri.Rider.ViewModels;

/// <summary>
/// The main view: which page is shown, the projects of the Projects page, and the project that is open. The
/// navigation's selected key and the page host's Page are bound to <see cref="SelectedKey" /> and <see cref="CurrentPage" />,
/// so navigating from code is setting <see cref="SelectedKey" />.
/// </summary>
public sealed partial class MainViewModel : ObservableObject {
    private readonly IWorkspaceDialogs _dialogs;

    /// <summary>None</summary>
    /// <summary>The page shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(NavigateBackCommand))]
    [NotifyCanExecuteChangedFor(nameof(NavigateForwardCommand))]
    public partial AppPage? CurrentPage { get; set; }

    /// <summary>The key of the page the icon bar selects; setting it shows that page.</summary>
    [ObservableProperty]
    public partial string? SelectedKey { get; set; }

    /// <summary>The project that is open, with its documents and its language server; null while none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(CloseProjectCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    [NotifyCanExecuteChangedFor(nameof(NavigateBackCommand))]
    [NotifyCanExecuteChangedFor(nameof(NavigateForwardCommand))]
    public partial WorkspaceViewModel? Workspace { get; private set; }

    public MainViewModel(IWorkspaceDialogs dialogs)
    {
        _dialogs = dialogs;
        SelectedKey = AppPages.Home;
        Projects.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasProjects));
        // The titles are read in the current language: read them again when the language changes. The main view model
        // lives as long as the app, so the subscription does too.
        ArcLanguage.Changed += (_, _) => OnPropertyChanged(nameof(Title));
    }

    /// <summary>
    /// The projects of the Projects page, most recent first. The entries are the ones the settings keep, so an
    /// entry's last-opened time is saved with them; the list itself is saved when a project is added or removed.
    /// </summary>
    public ObservableCollection<ProjectEntry> Projects { get; } = new(AppSettings.Current.Projects);

    /// <summary>Whether the Projects page has a project to show.</summary>
    public bool HasProjects => Projects.Count > 0;

    /// <summary>The top bar's text: the open project's name on the Editor page, else the page's title.</summary>
    public string? Title => (CurrentPage?.Key == AppPages.Editor ? Workspace?.Name : null) ?? CurrentPage?.Title;

    /// <summary>Asks for a solution or project file and opens it.</summary>
    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        if (await _dialogs.PickProjectAsync() is { } path) {
            await OpenProjectPathAsync(path);
        }
    }

    /// <summary>Asks for a folder and opens it.</summary>
    [RelayCommand]
    private async Task OpenFolderAsync()
    {
        if (await _dialogs.PickFolderAsync() is { } path) {
            await OpenProjectPathAsync(path);
        }
    }

    /// <summary>Opens a project of the Projects page, or of the recent ones on the Home page.</summary>
    [RelayCommand]
    private Task OpenProjectEntryAsync(ProjectEntry? entry)
    {
        return entry is null ? Task.CompletedTask : OpenProjectPathAsync(entry.Path);
    }

    /// <summary>Takes a project off the Projects page; its files are not touched.</summary>
    [RelayCommand]
    private void RemoveProject(ProjectEntry? entry)
    {
        if (entry is not null && Projects.Remove(entry)) {
            SaveProjects();
        }
    }

    [RelayCommand]
    /// <summary>Closes the open project and stops its language server, after asking about unsaved documents.</summary>
    private async Task CloseProjectAsync()
    {
        if (Workspace is not { } open) {
            return;
        }

        if (await open.CloseAsync()) {
            Workspace = null;
            await open.DisposeAsync();
        }
    }

    /// <summary>Writes the file of the document the editor shows.</summary>
    [RelayCommand(CanExecute = nameof(IsProjectOpen))]
    private Task SaveAsync()
    {
        return Workspace is { } workspace && workspace.ActiveDocument is { } document ? workspace.SaveDocumentAsync(document) : Task.CompletedTask;
    }

    /// <summary>Whether there is a project whose document can be saved.</summary>
    private bool IsProjectOpen()
    {
        return Workspace is not null;
    }

    /// <summary>Goes back to the place the editor was in before the current one.</summary>
    [RelayCommand(CanExecute = nameof(CanNavigateBack))]
    private void NavigateBack()
    {
        Workspace?.NavigateBackCommand.Execute(null);
    }

    /// <summary>Whether the editor can go back: its page shows an open project whose history has a place to go back to.</summary>
    private bool CanNavigateBack()
    {
        return CurrentPage?.Key == AppPages.Editor && Workspace is { CanGoBack: true };
    }

    /// <summary>Goes forward to the place the editor was in before going back from it.</summary>
    [RelayCommand(CanExecute = nameof(CanNavigateForward))]
    private void NavigateForward()
    {
        Workspace?.NavigateForwardCommand.Execute(null);
    }

    /// <summary>Whether the editor can go forward: its page shows an open project whose history has a place to go forward to.</summary>
    private bool CanNavigateForward()
    {
        return CurrentPage?.Key == AppPages.Editor && Workspace is { CanGoForward: true };
    }

    /// <summary>Shows the page a menu row names by its key.</summary>
    [RelayCommand]
    private void ShowPage(string? key)
    {
        if (AppPages.Find(key) is not null) {
            SelectedKey = key;
        }
    }

    /// <summary>Closes the project, asking about unsaved documents, and ends the app.</summary>
    [RelayCommand]
    private async Task ExitAsync()
    {
        if (Workspace is { } open) {
            if (!await open.CloseAsync()) {
                return;
            }

            Workspace = null;
            await open.DisposeAsync();
        }

        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }

    /// <summary>
    /// Opens the project at <paramref name="path" />: a solution or project file, or a folder. It replaces the project
    /// that is open, after asking about its unsaved documents, and the Editor page shows it.
    /// </summary>
    public async Task OpenProjectPathAsync(string path)
    {
        if (CodeProject.Open(path) is not { } project) {
            return;
        }

        if (Workspace is { } open) {
            if (IsSameProject(open.Project, project)) {
                SelectedKey = AppPages.Editor;
                return;
            }

            if (!await open.CloseAsync()) {
                return;
            }

            Workspace = null;
            await open.DisposeAsync();
        }

        Remember(project);
        try {
            Workspace = await WorkspaceViewModel.OpenAsync(project, _dialogs, AppSettings.Current.CSharpLanguageServer);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
            await _dialogs.NotifyAsync(project.Name, string.Format(AppLangResources.Get(AppLangResourceKind.OpenFailed),
                project.Name, e.Message));
            return;
        }

        SelectedKey = AppPages.Editor;
    }

    /// <summary>Whether the two describe the same folder and the same solution to load.</summary>
    private static bool IsSameProject(CodeProject first, CodeProject second)
    {
        return string.Equals(first.RootDirectory, second.RootDirectory, StringComparison.Ordinal) &&
               first.SolutionFile == second.SolutionFile;
    }

    /// <summary>Puts the project first among the imported ones, with the time it was opened, and saves the list.</summary>
    private void Remember(CodeProject project)
    {
        string path = project.SolutionFile ?? project.RootDirectory;
        if (Projects.FirstOrDefault(entry => entry.Path == path) is not { } entry) {
            entry = new ProjectEntry { Name = project.Name, Path = path };
            Projects.Add(entry);
        }

        entry.Name = project.Name;
        entry.LastOpened = DateTime.UtcNow;
        int index = Projects.IndexOf(entry);
        if (index > 0) {
            Projects.RemoveAt(index);
            Projects.Insert(0, entry);
        }

        SaveProjects();
    }

    /// <summary>Writes the projects into the settings and saves them.</summary>
    private void SaveProjects()
    {
        AppSettings.Current.Projects = [.. Projects];
        AppSettings.Current.Save();
        OnPropertyChanged(nameof(HasProjects));
    }

    partial void OnSelectedKeyChanged(string? value)
    {
        // A key that names no page (a row without one) keeps the current page.
        if (AppPages.Find(value) is { } page) {
            CurrentPage = page;
        }
    }

    /// <summary>Follows the project that opened or closed, for what its history lets the editor do.</summary>
    partial void OnWorkspaceChanged(WorkspaceViewModel? oldValue, WorkspaceViewModel? newValue)
    {
        if (oldValue is not null) {
            oldValue.PropertyChanged -= OnWorkspacePropertyChanged;
        }

        if (newValue is not null) {
            newValue.PropertyChanged += OnWorkspacePropertyChanged;
        }
    }

    /// <summary>Asks the editor's navigation again whether it can go back and forward: the history of the open project changed.</summary>
    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WorkspaceViewModel.CanGoBack) or nameof(WorkspaceViewModel.CanGoForward)) {
            NavigateBackCommand.NotifyCanExecuteChanged();
            NavigateForwardCommand.NotifyCanExecuteChanged();
        }
    }
}
