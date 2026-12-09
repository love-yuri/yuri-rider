using Yuri.Rider.Models;

namespace Yuri.Rider.Services;

/// <summary>The pickers and questions a workspace needs from its window.</summary>
public interface IWorkspaceDialogs {
    /// <summary>The solution or project file the person chose, or null when the picker was dismissed.</summary>
    Task<string?> PickProjectAsync();

    /// <summary>The folder the person chose, or null when the picker was dismissed.</summary>
    Task<string?> PickFolderAsync();

    /// <summary>What to do with the unsaved changes of a document named <paramref name="documentName" />.</summary>
    Task<UnsavedChangesChoice> ConfirmSaveChangesAsync(string documentName);

    /// <summary>Shows <paramref name="message" /> under <paramref name="title" />, with a button to close it.</summary>
    Task NotifyAsync(string title, string message);
}
