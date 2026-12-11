// The built-in editor features (upstream: the registerEditorContribution / registerEditorAction /
// registerEditorCommand calls that run when editor.all.ts loads the contrib modules; src/vs/editor/browser/
// editorExtensions.ts, commit b57d5c9e, MIT license). Here nothing registers itself: every CodeEditor creates the
// contributions of Contributions and registers the commands of EditorCommands (actions included) into its own
// registries (CodeEditor.Contributions.cs).
//
// The editor draws code and takes editing; a feature that opens a surface of its own is not part of it, with one
// exception: the completion list (Contrib/Suggest), which is as much a part of typing as auto-closing pairs. Hover,
// find, code actions, rename, peek, code lens, parameter hints, color picker, sticky scroll and messages are not
// ported.
//
// ONE LINE PER ENTRY: a feature adds its own line, referring to a static member of its own file under
// Contrib/<Feature>/, e.g.
//     FoldingController.Description,
//     FoldingActions.Fold,
// Keep each list in upstream's editor.all.ts order where the order matters (contributions are created in list order
// within one instantiation kind; for keybindings with equal weight the later registration wins).

namespace Yuri.Rider.Editor;

/// <summary>The built-in contributions and editor commands every <see cref="CodeEditor"/> gets.</summary>
internal static class CodeEditorContributions
{
    /// <summary>The contributions (upstream's EditorExtensionsRegistry.getEditorContributions()).</summary>
    public static IReadOnlyList<EditorContributionDescription> Contributions { get; } =
    [
        SemanticTokensContribution.Description,
        InlayHintsController.Description,
        FormatOnTypeContribution.Description,
        FormatOnPasteContribution.Description,
        LinkedEditingContribution.Description,
        FoldingController.Description,
        ClipboardController.Description,
        WordHighlighterContribution.Description,
        MultiCursorContribution.Description,
        SelectionHighlighterContribution.Description,
        DragAndDropController.Description,
        SelectionAnchorController.Description,
        UnicodeHighlighterContribution.Description,
        CursorUndoRedoController.Description,
        BracketMatchingController.Description,
        AutoIndentOnPasteController.Description,
        SmartSelectController.Description,
        SuggestController.Description,
        GoToDefinitionContribution.Description,
    ];

    /// <summary>The editor commands and actions (upstream's getEditorCommands() and getEditorActions()).</summary>
    public static IReadOnlyList<EditorCommand> EditorCommands { get; } =
    [
        FormatActions.FormatDocumentAction,
        FormatActions.FormatSelectionAction,
        FormatActions.FormatCommand,
        LinkedEditingContribution.LinkedEditingAction,
        LinkedEditingContribution.CancelLinkedEditingInputCommand,
        ToggleTabFocusModeAction.Action,
        AnnounceCursorPositionAction.Action,
        FoldingActions.Unfold,
        FoldingActions.UnfoldRecursively,
        FoldingActions.Fold,
        FoldingActions.FoldRecursively,
        FoldingActions.ToggleFoldRecursively,
        FoldingActions.FoldAll,
        FoldingActions.UnfoldAll,
        FoldingActions.FoldAllBlockComments,
        FoldingActions.FoldAllRegions,
        FoldingActions.UnfoldAllRegions,
        FoldingActions.FoldAllExcept,
        FoldingActions.UnfoldAllExcept,
        FoldingActions.ToggleFold,
        FoldingActions.GotoParentFold,
        FoldingActions.GotoPreviousFold,
        FoldingActions.GotoNextFold,
        FoldingActions.FoldRangeFromSelection,
        FoldingActions.RemoveFoldRangeFromSelection,
        FoldingActions.ToggleImportFold,
        .. FoldingActions.FoldLevels,
        ClipboardController.CutCommand,
        ClipboardController.CopyCommand,
        ClipboardController.PasteCommand,
        WordHighlighterContribution.NextWordHighlightAction,
        WordHighlighterContribution.PrevWordHighlightAction,
        WordHighlighterContribution.TriggerWordHighlightAction,
        MultiCursorContribution.InsertCursorAbove,
        MultiCursorContribution.InsertCursorBelow,
        MultiCursorContribution.InsertCursorAtEndOfEachLineSelected,
        MultiCursorContribution.AddSelectionToNextFindMatch,
        MultiCursorContribution.AddSelectionToPreviousFindMatch,
        MultiCursorContribution.MoveSelectionToNextFindMatch,
        MultiCursorContribution.MoveSelectionToPreviousFindMatch,
        MultiCursorContribution.SelectHighlights,
        MultiCursorContribution.ChangeAll,
        MultiCursorContribution.AddCursorsToBottom,
        MultiCursorContribution.AddCursorsToTop,
        MultiCursorContribution.FocusNextCursor,
        MultiCursorContribution.FocusPreviousCursor,
        SelectionAnchorController.SetSelectionAnchorAction,
        SelectionAnchorController.GoToSelectionAnchorAction,
        SelectionAnchorController.SelectFromAnchorToCursorAction,
        SelectionAnchorController.CancelSelectionAnchorAction,
        CursorUndoRedoController.CursorUndoAction,
        CursorUndoRedoController.CursorRedoAction,
        BracketMatchingController.SelectToBracketAction,
        BracketMatchingController.JumpToBracketAction,
        BracketMatchingController.RemoveBracketsAction,
        .. EditingActions.All,
        SmartSelectController.GrowSelectionAction,
        SmartSelectController.GrowSelectionAlias,
        SmartSelectController.ShrinkSelectionAction,
        .. WordOperationsCommands.All,
        SuggestController.TriggerSuggestCommand,
        SuggestController.ToggleDetailsCommand,
        SuggestController.SelectNextSuggestionCommand,
        SuggestController.SelectPreviousSuggestionCommand,
        SuggestController.SelectNextPageSuggestionCommand,
        SuggestController.SelectPreviousPageSuggestionCommand,
        SuggestController.AcceptSelectedSuggestionCommand,
        SuggestController.HideSuggestWidgetCommand,
        GoToDefinitionContribution.GoToDefinitionAction,
    ];
}
