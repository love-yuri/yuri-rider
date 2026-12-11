// Ported from vscode (src/vs/editor/contrib/gotoSymbol/browser/goToCommands.ts: DefinitionAction; goToDefinitionAtPosition.ts:
// GotoDefinitionAtPositionEditorContrib, the click with the modifier; link/clickLinkGesture.ts and link/linkGesture.ts:
// LinkGesture, the underline and the hand cursor over a symbol while the modifier is held; commit b57d5c9e), MIT
// license.
// Differences from upstream:
//  - only definition (F12, and a click with Ctrl, or Cmd on macOS): references, implementations, type definition,
//    declaration and the peek views are not ported, neither opening to the side;
//  - opening another document is the host's: the editor raises <see cref="CodeEditor.OpenLocationRequested"/> with the
//    location, and moves its cursor when the definition is in its own document (upstream opens editors itself);
//  - a click with the modifier puts the cursor where it was made before it goes to the definition: where the person
//    jumped from is then the symbol that was clicked, wherever the cursor stood before (upstream leaves the cursor
//    where it was, and its history keeps the editor's view instead);
//  - a symbol defined in several places goes to the first (upstream shows them in a peek).

using Avalonia.Input;
using Avalonia.Media;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.Contrib.GoToSymbol;
using Yuri.Rider.Editor.Engine.Contrib.WordHighlighter;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform;

namespace Yuri.Rider.Editor;

/// <summary>Goes to where a symbol is defined: F12, or a click with Ctrl held (upstream's gotoDefinition contributions).</summary>
internal sealed class GoToDefinitionContribution : ICodeEditorContribution
{
    public const string Id = "editor.contrib.gotodefinition";

    /// <summary>The class name of the underline under the symbol the pointer is on while the modifier is held (upstream's detected-link-line).</summary>
    public const string LinkDecorationClassName = "detected-link-line";

    private static readonly Cursor s_handCursor = new(StandardCursorType.Hand);

    /// <summary>The modifier that makes a click go to a definition: Ctrl, or Cmd on macOS.</summary>
    private static readonly KeyModifiers s_definitionModifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;

    public static readonly EditorContributionDescription Description =
        new(Id, editor => new GoToDefinitionContribution(editor), EditorContributionInstantiation.Eager);

    /// <summary>Goes to where the symbol at the cursor is defined (F12).</summary>
    public static readonly EditorAction GoToDefinitionAction = EditorAction.Create(
        "editor.action.goToDefinition",
        "Go to Definition",
        null,
        async (editor, _) =>
        {
            if (editor.GetContribution<GoToDefinitionContribution>(Id) is { } contribution)
            {
                await contribution.GoToDefinitionAsync();
            }
        },
        new EditorKeybinding((int)KeyCode.F12) { When = EditorContextKeys.HasDefinitionProvider });

    private static readonly ModelDecorationOptions LinkDecoration = new("detected-link") { ClassName = LinkDecorationClassName };

    private readonly CodeEditor _editor;
    private readonly IDisposable _style;
    private string[] _linkDecorations = [];
    private TextRange? _linkRange;
    private bool _modifierHeld;
    private TextPosition? _hovered;

    private GoToDefinitionContribution(CodeEditor editor)
    {
        _editor = editor;
        _style = editor.DecorationStyles.Register(LinkDecorationClassName, new CodeEditorDecorationStyle
        {
            Underline = DecorationUnderlineKind.Solid,
            UnderlineBrush = CodeEditorThemeColor.Link,
        });
        editor.MouseDown += OnMouseDown;
        editor.MouseMove += OnMouseMove;
        editor.MouseLeave += OnMouseLeave;
        editor.EditorKeyDown += OnKeyDown;
        editor.EditorKeyUp += OnKeyUp;
        editor.DidChangeTextFocus += OnFocusChanged;
        editor.DidChangeModelContent += OnContentChanged;
    }

    public static GoToDefinitionContribution? Get(CodeEditor editor) => editor.GetContribution<GoToDefinitionContribution>(Id);

    /// <summary>The range the link underlines; null while there is none (for tests).</summary>
    internal TextRange? LinkRange => _linkRange;

    public void Dispose()
    {
        ClearLink();
        _style.Dispose();
        _editor.MouseDown -= OnMouseDown;
        _editor.MouseMove -= OnMouseMove;
        _editor.MouseLeave -= OnMouseLeave;
        _editor.EditorKeyDown -= OnKeyDown;
        _editor.EditorKeyUp -= OnKeyUp;
        _editor.DidChangeTextFocus -= OnFocusChanged;
        _editor.DidChangeModelContent -= OnContentChanged;
    }

    /// <summary>
    /// Goes to where the symbol at the cursor is defined; nothing moves when there is none.
    /// </summary>
    internal Task GoToDefinitionAsync() =>
        _editor.GetPosition() is { } position ? GoToDefinitionAtAsync(position) : Task.CompletedTask;

    /// <summary>
    /// Goes to where the symbol at <paramref name="position"/> is defined; nothing moves when there is none.
    /// <paramref name="clicked"/> says the position was clicked with the modifier: the cursor goes there before, so that
    /// the place the person jumped from is the symbol that was clicked, wherever the cursor stood before.
    /// </summary>
    private async Task GoToDefinitionAtAsync(TextPosition position, bool clicked = false)
    {
        IReadOnlyList<Location> locations;
        try
        {
            locations = await GoToSymbolSupport.GetDefinitionsAtPosition(_editor.LanguageFeatures.DefinitionProvider, _editor.Model, position, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (locations.Count > 0 && !_editor.Model.IsDisposed())
        {
            if (clicked)
            {
                _editor.SetSelection(new TextSelection(position.LineNumber, position.Column, position.LineNumber, position.Column), "gotoDefinition");
            }

            Reveal(locations[0]);
        }
    }

    /// <summary>Shows the definition: the cursor moves to it in this document, in the middle of the view, else the host is asked to open it.</summary>
    private void Reveal(Location location)
    {
        var model = _editor.Model;
        if (SameDocument(location.Uri, model.Uri))
        {
            var range = model.ValidateRange(location.Range);
            _editor.SetSelection(new TextSelection(range.StartLineNumber, range.StartColumn, range.EndLineNumber, range.EndColumn), "gotoDefinition");
            // In the middle of the view wherever it was: what was jumped to is seen at once (as JetBrains' editors do), not at the top edge or wherever it happened to be.
            _editor.RevealRangeInCenter(range);
            _editor.Focus();
            return;
        }

        _editor.RaiseOpenLocationRequested(new CodeEditorLocationEventArgs(location.Uri, location.Range));
    }

    /// <summary>Whether two URIs name one file: by their local path, apart from case.</summary>
    private static bool SameDocument(Uri a, Uri b) =>
        a.IsAbsoluteUri && b.IsAbsoluteUri && a.IsFile == b.IsFile
            ? a.IsFile && string.Equals(a.LocalPath, b.LocalPath, StringComparison.OrdinalIgnoreCase)
            : a == b;

    // ---- the click with the modifier (upstream's GotoDefinitionAtPositionEditorContrib.onEditorMouseDown) ----

    private void OnMouseDown(CodeEditorMouseEvent e)
    {
        // Not a double click, not another button (upstream checks the detail and the button for the same reason).
        if (e.Event is PointerPressedEventArgs { ClickCount: 1 } press
            && press.GetCurrentPoint(_editor).Properties.IsLeftButtonPressed
            && press.KeyModifiers.HasFlag(s_definitionModifier)
            && e.Target.Position is { } position
            && HasProvider())
        {
            // The click goes to the definition instead of only moving the cursor; where there is none, nothing moves (as
            // upstream: the cursor goes to the click only when the definition is found).
            e.Handled = true;
            ClearLink();
            _ = GoToDefinitionAtAsync(position, clicked: true);
        }
    }

    private bool HasProvider() => _editor.LanguageFeatures.DefinitionProvider.Has(_editor.Model);

    // ---- the link while the modifier is held (upstream's LinkGesture) ----

    private void OnKeyDown(KeyEventArgs e)
    {
        if (IsModifierKey(e.Key) && !_modifierHeld)
        {
            _modifierHeld = true;
            UpdateLink();
        }
    }

    private void OnKeyUp(KeyEventArgs e)
    {
        if (IsModifierKey(e.Key) && _modifierHeld)
        {
            _modifierHeld = false;
            ClearLink();
        }
    }

    private static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin;

    private void OnMouseMove(CodeEditorMouseEvent e)
    {
        _hovered = e.Target.Position;
        if (_modifierHeld)
        {
            UpdateLink();
        }
    }

    private void OnMouseLeave(PointerEventArgs e)
    {
        _hovered = null;
        ClearLink();
    }

    private void OnFocusChanged(bool focused)
    {
        if (!focused)
        {
            _modifierHeld = false;
            ClearLink();
        }
    }

    private void OnContentChanged(ModelContentChangedEvent e) => ClearLink();

    /// <summary>Underlines the word under the pointer, under a hand cursor, while the modifier is held.</summary>
    private void UpdateLink()
    {
        var model = _editor.Model;
        TextRange? range = null;
        if (_hovered is { } hovered && HasProvider()
            && WordHighlighterCore.GetWordAtPosition(model, hovered, _editor.LanguageConfigurationService) is { } word)
        {
            range = new TextRange(hovered.LineNumber, word.StartColumn, hovered.LineNumber, word.EndColumn);
        }

        if (range == _linkRange)
        {
            return;
        }

        ClearLink();
        if (range is { } link)
        {
            _linkRange = link;
            _linkDecorations = model.DeltaDecorations([], [new ModelDeltaDecoration(link, LinkDecoration)]);
            SetCursor(s_handCursor);
        }
    }

    /// <summary>Removes the underline and the hand cursor.</summary>
    private void ClearLink()
    {
        if (_linkDecorations.Length > 0 && !_editor.Model.IsDisposed())
        {
            _editor.Model.DeltaDecorations(_linkDecorations, []);
        }

        _linkDecorations = [];
        _linkRange = null;
        SetCursor(null);
    }

    private void SetCursor(Cursor? cursor)
    {
        if (_editor.View is { } view)
        {
            view.TextCursorOverride = cursor;
        }
    }
}
