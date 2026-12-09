using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform.Storage;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Services;
using TKCode.Arc;

namespace Yuri.Rider.Views;

/// <summary>
/// The pickers and questions of a workspace, shown in a window: the platform's file pickers for the project and folder
/// to open, and Arc dialogs for the questions.
/// </summary>
/// <param name="owner">The window the pickers and dialogs are shown in.</param>
public sealed class WorkspaceDialogs(Func<TopLevel?> owner) : IWorkspaceDialogs {
    /// <inheritdoc />
    public async Task<string?> PickProjectAsync()
    {
        if (owner() is not { } top) {
            return null;
        }

        var options = new FilePickerOpenOptions {
            Title = AppLangResources.Get(AppLangResourceKind.OpenProject),
            AllowMultiple = false,
            FileTypeFilter = [
                new FilePickerFileType(AppLangResources.Get(AppLangResourceKind.OpenProjectFileTypes)) {
                    Patterns = ["*.sln", "*.slnx", "*.csproj"]
                }
            ]
        };
        IReadOnlyList<IStorageFile> files = await top.StorageProvider.OpenFilePickerAsync(options);
        return files.Count == 1 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<string?> PickFolderAsync()
    {
        if (owner() is not { } top) {
            return null;
        }

        var options = new FolderPickerOpenOptions {
            Title = AppLangResources.Get(AppLangResourceKind.OpenFolder),
            AllowMultiple = false
        };
        IReadOnlyList<IStorageFolder> folders = await top.StorageProvider.OpenFolderPickerAsync(options);
        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<UnsavedChangesChoice> ConfirmSaveChangesAsync(string documentName)
    {
        if (owner() is not { } top) {
            return UnsavedChangesChoice.Cancel;
        }

        object? choice = await Dialog.ShowAsync(top, AppLangResources.Get(AppLangResourceKind.UnsavedChangesTitle), null,
            string.Format(AppLangResources.Get(AppLangResourceKind.UnsavedChangesMessage), documentName),
            new DialogAction(AppLangResources.Get(AppLangResourceKind.Save), UnsavedChangesChoice.Save, ButtonVariant.Primary),
            new DialogAction(AppLangResources.Get(AppLangResourceKind.Discard), UnsavedChangesChoice.Discard, ButtonVariant.Danger),
            new DialogAction(AppLangResources.Get(AppLangResourceKind.Cancel), UnsavedChangesChoice.Cancel));
        // Escape and a press on the scrim close the dialog without a choice: the document then stays open.
        return choice is UnsavedChangesChoice chosen ? chosen : UnsavedChangesChoice.Cancel;
    }

    /// <inheritdoc />
    public Task NotifyAsync(string title, string message)
    {
        return owner() is { } top
            ? Dialog.ShowAsync(top, title, null, message, new DialogAction(AppLangResources.Get(AppLangResourceKind.Close), null))
            : Task.CompletedTask;
    }
}
