namespace Yuri.Rider.ViewModels;

/// <summary>
/// The place a document's editor is asked to show the caret at: where going back or forward in the editor's
/// navigation history arrived (see <c>Yuri.Rider/ViewModels/WorkspaceViewModel.cs</c>). A class and not a record on
/// purpose: the same place can be asked for twice in a row, and each time is a change the view is told about.
/// </summary>
public sealed class CaretRequest {
    /// <summary>The document whose editor shows the place.</summary>
    public required DocumentViewModel Document { get; init; }

    /// <summary>The caret's line in the document, counting from 1.</summary>
    public required int Line { get; init; }

    /// <summary>The caret's column in the document, counting from 1.</summary>
    public required int Column { get; init; }
}
