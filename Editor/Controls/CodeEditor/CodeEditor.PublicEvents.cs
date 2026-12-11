// The editor's public events: the cursor events (upstream's onDidChangeCursorPosition and onDidChangeCursorSelection
// in codeEditorWidget.ts, which the view model reports as one event here, see CodeEditor.Events.cs) and the undo and
// redo state (no upstream event: the host asks the model's undo stack, upstream's canUndo / canRedo).

using Avalonia;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.ViewModel;

namespace Yuri.Rider.Editor;

public sealed partial class CodeEditor
{
    /// <summary>Identifies the <see cref="CanUndo"/> property.</summary>
    public static readonly DirectProperty<CodeEditor, bool> CanUndoProperty =
        AvaloniaProperty.RegisterDirect<CodeEditor, bool>(nameof(CanUndo), o => o.CanUndo);

    /// <summary>Identifies the <see cref="CanRedo"/> property.</summary>
    public static readonly DirectProperty<CodeEditor, bool> CanRedoProperty =
        AvaloniaProperty.RegisterDirect<CodeEditor, bool>(nameof(CanRedo), o => o.CanRedo);

    private bool _canUndo;
    private bool _canRedo;

    /// <summary>True when there is an edit to undo.</summary>
    public bool CanUndo
    {
        get => _canUndo;
        private set => SetAndRaise(CanUndoProperty, ref _canUndo, value);
    }

    /// <summary>True when there is an undone edit to redo.</summary>
    public bool CanRedo
    {
        get => _canRedo;
        private set => SetAndRaise(CanRedoProperty, ref _canRedo, value);
    }

    /// <summary>
    /// Raised once the answer of <see cref="CanUndo"/> or <see cref="CanRedo"/> has changed: after an edit, an undo, a
    /// redo, or the text being replaced (which clears the history).
    /// </summary>
    public event EventHandler? UndoRedoStateChanged;

    /// <summary>
    /// Whether the completion list shows: a list the suggest widget put up as the user typed or on Ctrl+Space.
    /// </summary>
    public bool IsSuggestWidgetVisible { get; private set; }

    /// <summary>
    /// The labels of the completion items the list shows, the selected one's first after <see cref="SelectedSuggestion"/>:
    /// what a host shows elsewhere, or checks.
    /// </summary>
    public IReadOnlyList<string> Suggestions { get; private set; } = [];

    /// <summary>The label of the completion item the list has selected; null when none is.</summary>
    public string? SelectedSuggestion { get; private set; }

    /// <summary>Raised when the completion list appears, changes what it shows or goes away (<see cref="IsSuggestWidgetVisible"/>).</summary>
    public event EventHandler? SuggestWidgetChanged;

    /// <summary>
    /// Raised when the editor is asked to show a location in another document (go to definition there, Ctrl+click or
    /// F12); the host opens the document at <see cref="CodeEditorLocationEventArgs.Range"/>.
    /// </summary>
    public event EventHandler<CodeEditorLocationEventArgs>? OpenLocationRequested;

    /// <summary>Goes to where the symbol at the cursor is defined, as F12 does; nothing moves when there is none.</summary>
    public Task GoToDefinitionAsync() => GoToDefinitionContribution.Get(this)?.GoToDefinitionAsync() ?? Task.CompletedTask;

    /// <summary>
    /// Tells what the completion list shows now: the visible items' labels (<see cref="Suggestions"/>), the selected
    /// one (<see cref="SelectedSuggestion"/>), or that it shows nothing.
    /// </summary>
    internal void RaiseSuggestWidgetChanged(bool selectionOnly)
    {
        var widget = _suggestWidget;
        var visible = widget is { IsVisible: true };
        IsSuggestWidgetVisible = visible;
        if (visible && widget!.HasItems)
        {
            var selected = widget.SelectedIndex;
            SelectedSuggestion = selected >= 0 ? widget.GetItem(selected)?.Label : null;
            if (!selectionOnly)
            {
                var labels = new string[widget.ItemCount];
                for (var i = 0; i < labels.Length; i++)
                {
                    labels[i] = widget.GetItem(i)?.Label ?? string.Empty;
                }

                Suggestions = labels;
            }
        }
        else
        {
            SelectedSuggestion = null;
            if (!selectionOnly)
            {
                Suggestions = [];
            }
        }

        SuggestWidgetChanged?.Invoke(this, EventArgs.Empty);
    }

    internal void RaiseOpenLocationRequested(CodeEditorLocationEventArgs e) => OpenLocationRequested?.Invoke(this, e);

    /// <summary>
    /// Raised when the cursor moved: the position of the primary cursor or of a secondary one changed (upstream's
    /// onDidChangeCursorPosition). It is raised once per change, whether the user typed, clicked or the code called
    /// <see cref="SetPosition"/>, and not when only the anchor of a selection moved.
    /// </summary>
    public event EventHandler<CodeEditorCursorPositionChangedEventArgs>? CursorPositionChanged;

    /// <summary>
    /// Raised when the selections changed (upstream's onDidChangeCursorSelection), including a plain cursor move: an
    /// empty selection is a cursor.
    /// </summary>
    public event EventHandler<CodeEditorCursorSelectionChangedEventArgs>? CursorSelectionChanged;

    private void RaiseCursorEvents(CursorStateChangedEvent e)
    {
        if (e.Selections.Count == 0)
        {
            return;
        }

        var reason = CodeEditorCursorPositionChangedEventArgs.Convert(e.Reason);
        if (CursorPositionChanged is { } positionChanged && PositionsChanged(e.OldSelections, e.Selections))
        {
            var secondary = new List<TextPosition>(e.Selections.Count - 1);
            for (var i = 1; i < e.Selections.Count; i++)
            {
                secondary.Add(e.Selections[i].Position);
            }

            positionChanged(this, new CodeEditorCursorPositionChangedEventArgs(e.Selections[0].Position, secondary, e.Source, reason));
        }

        if (CursorSelectionChanged is { } selectionChanged)
        {
            var secondary = new List<TextSelection>(e.Selections.Count - 1);
            for (var i = 1; i < e.Selections.Count; i++)
            {
                secondary.Add(e.Selections[i]);
            }

            selectionChanged(this, new CodeEditorCursorSelectionChangedEventArgs(e.Selections[0], secondary, e.OldSelections, e.Source, reason));
        }
    }

    private static bool PositionsChanged(IReadOnlyList<TextSelection>? oldSelections, IReadOnlyList<TextSelection> selections)
    {
        if (oldSelections is null || oldSelections.Count != selections.Count)
        {
            return true;
        }

        for (var i = 0; i < selections.Count; i++)
        {
            if (oldSelections[i].Position != selections[i].Position)
            {
                return true;
            }
        }

        return false;
    }

    // Reads the model's undo stack and raises UndoRedoStateChanged if an answer changed.
    private void UpdateUndoRedoState()
    {
        var canUndo = Model.CanUndo();
        var canRedo = Model.CanRedo();
        if (canUndo == _canUndo && canRedo == _canRedo)
        {
            return;
        }

        CanUndo = canUndo;
        CanRedo = canRedo;
        UndoRedoStateChanged?.Invoke(this, EventArgs.Empty);
    }
}
