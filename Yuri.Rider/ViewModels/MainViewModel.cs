using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Services;
using Yuri.Rider.Settings;

namespace Yuri.Rider.ViewModels;

/// <summary>
/// The main window's view model: the home page (a button that opens a project) before a project is open, and the
/// project that is open after. One project is open at a time: another one takes its place from the main menu
/// (<see cref="OpenProjectCommand" />), after its unsaved documents are asked about. The menu opens the settings too
/// (<see cref="OpenSettingsCommand" />).
/// </summary>
public sealed partial class MainViewModel : ObservableObject {
    private readonly IWorkspaceDialogs _dialogs;

    /// <summary>The editor's settings: the workspace reads whether its documents save by themselves.</summary>
    private readonly EditorSettings _editorSettings;

    /// <summary>Creates the view model with the dialogs it opens.</summary>
    /// <param name="dialogs">The pickers, questions and the settings of its window.</param>
    /// <param name="editorSettings">The editor's settings; the app's own (AppSettings.Current.Editor) when null.</param>
    public MainViewModel(IWorkspaceDialogs dialogs, EditorSettings? editorSettings = null) {
        _dialogs = dialogs;
        _editorSettings = editorSettings ?? AppSettings.Current.Editor;
    }

    /// <summary>The project that is open, with its files, its documents and its language server; null while none is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWorkspace))]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial WorkspaceViewModel? Workspace { get; private set; }

    /// <summary>Whether a project is open: its workspace is shown then, and the home page is not.</summary>
    public bool HasWorkspace => Workspace is not null;

    /// <summary>What the window's title bar shows: the name of the project that is open, else the app's name.</summary>
    public string Title => Workspace?.Name ?? "Yuri.Rider";

    /// <summary>Whether a project is being opened: the home page says so in place of its button.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenProjectCommand))]
    public partial bool IsLoading { get; private set; }

    /// <summary>What the home page says while a project is being opened.</summary>
    [ObservableProperty]
    public partial string? LoadingText { get; private set; }

    /// <summary>Asks for a solution or project file and opens it, in place of the project that is open, if one is.</summary>
    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task OpenProjectAsync() {
        if (await _dialogs.PickProjectAsync() is { } path) {
            await OpenProjectPathAsync(path);
        }
    }

    /// <summary>Opens the settings of the editors: their font, the space between the lines, and the auto-save.</summary>
    [RelayCommand]
    private Task OpenSettingsAsync() {
        return _dialogs.ShowSettingsAsync();
    }

    /// <summary>Whether no project is being opened: another one can be opened then, in place of the one that is.</summary>
    private bool IsIdle() {
        return !IsLoading;
    }

    /// <summary>
    /// Opens the project of the solution or project file at <paramref name="path" />: its files go to the file tree,
    /// its language server is started, and the workspace replaces the home page, or the project that was open (whose
    /// unsaved documents are asked about first; when one is to stay, nothing changes).
    /// </summary>
    public async Task OpenProjectPathAsync(string path) {
        if (IsLoading) {
            return;
        }

        if (CodeProject.Open(path) is not { } project) {
            return;
        }

        IsLoading = true;
        try {
            if (Workspace is { } open && !await CloseAsync(open)) {
                return;
            }

            LoadingText = AppText.Get(AppTextKind.Loading, project.Name);
            Workspace = await WorkspaceViewModel.OpenAsync(project, _dialogs, _editorSettings);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) {
            await _dialogs.NotifyAsync(project.Name, AppText.Get(AppTextKind.OpenFailed, project.Name, e.Message));
        } finally {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Closes <paramref name="workspace" />: its unsaved documents are asked about, its language server stops, and
    /// it is not the open workspace any more. False when one of its documents is to stay open: then it stays open.
    /// </summary>
    public async Task<bool> CloseAsync(WorkspaceViewModel workspace) {
        if (!await workspace.CloseAsync()) {
            return false;
        }

        if (ReferenceEquals(Workspace, workspace)) {
            Workspace = null;
        }

        await workspace.DisposeAsync();
        return true;
    }
}
