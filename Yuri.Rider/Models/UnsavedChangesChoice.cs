namespace Yuri.Rider.Models;

/// <summary>What to do with the unsaved changes of a document that is about to close.</summary>
public enum UnsavedChangesChoice {
    /// <summary>Write the file first.</summary>
    Save,
    /// <summary>Close it and lose the changes.</summary>
    Discard,
    /// <summary>Keep the document open.</summary>
    Cancel
}
