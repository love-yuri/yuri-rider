using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Platform.Storage;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Services;

namespace Yuri.Rider.Views;

/// <summary>
/// The pickers and questions of a workspace, shown in a window: the platform's file picker for the project to open,
/// the app's own dialogs (<see cref="MessageDialog" />) for the questions, and the settings
/// (<see cref="SettingsWindow" />).
/// </summary>
/// <param name="owner">The window the pickers and dialogs are shown in.</param>
public sealed class WorkspaceDialogs(Func<TopLevel?> owner) : IWorkspaceDialogs {
    /// <inheritdoc />
    public async Task<string?> PickProjectAsync() {
        if (owner() is not { } top) {
            return null;
        }

        var options = new FilePickerOpenOptions {
            Title = AppText.OpenProject,
            AllowMultiple = false,
            FileTypeFilter = [
                new FilePickerFileType(AppText.Get(AppTextKind.OpenProjectFileTypes)) {
                    Patterns = ["*.sln", "*.slnx", "*.csproj"]
                }
            ]
        };
        IReadOnlyList<IStorageFile> files = await top.StorageProvider.OpenFilePickerAsync(options);
        return files.Count == 1 ? files[0].TryGetLocalPath() : null;
    }

    /// <inheritdoc />
    public async Task<UnsavedChangesChoice> ConfirmSaveChangesAsync(string documentName) {
        if (owner() is not { } top) {
            return UnsavedChangesChoice.Cancel;
        }

        // As Arc's dialog has them: the safe answers first, the chosen one (the primary button) last.
        object? choice = await MessageDialog.ShowAsync(top, AppText.Get(AppTextKind.UnsavedChangesTitle),
            AppText.Get(AppTextKind.UnsavedChangesMessage, documentName),
            new MessageDialog.DialogButton(AppText.Get(AppTextKind.Cancel), UnsavedChangesChoice.Cancel),
            new MessageDialog.DialogButton(AppText.Get(AppTextKind.Discard), UnsavedChangesChoice.Discard),
            new MessageDialog.DialogButton(AppText.Get(AppTextKind.Save), UnsavedChangesChoice.Save, IsDefault: true));
        // Escape and a press on the dialog's X close it without a choice: the document then stays open.
        return choice is UnsavedChangesChoice chosen ? chosen : UnsavedChangesChoice.Cancel;
    }

    /// <inheritdoc />
    public Task NotifyAsync(string title, string message) {
        return owner() is { } top
            ? MessageDialog.ShowAsync(top, title, message, new MessageDialog.DialogButton(AppText.Close, null, IsDefault: true))
            : Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ShowSettingsAsync() {
        // The settings look as the window they float over does.
        return owner() is Window window ? new SettingsWindow { RequestedThemeVariant = window.ActualThemeVariant }.ShowDialog(window) : Task.CompletedTask;
    }
}
