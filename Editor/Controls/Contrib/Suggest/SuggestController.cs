// Ported from vscode (src/vs/editor/contrib/suggest/browser/suggestModel.ts: SuggestModel, when completions are asked
// for, refiltered and cancelled, and how an item is accepted; src/vs/editor/contrib/suggest/browser/
// suggestController.ts: the actions; suggest.ts: the keybindings of the list; commit b57d5c9e), MIT license.
// Differences from upstream:
//  - the list is the editor's SuggestWidget, placed by the editor's overlay (upstream's widget and its content widget
//    positioner are DOM);
//  - there are no word-based suggestions and no snippet sessions: an item's insert text goes in as it is, followed by
//    its tail where it has one (the parentheses of a call, an event's handler), which puts the cursor inside it. A
//    character typed to accept the item keeps the tail only by the tail's own commit characters, and the cursor then
//    ends after everything that went in, for the character there;
//  - a request goes out with the first character typed (upstream waits its quickSuggestionsDelay of 10 ms and starts
//    with the word-based and snippet providers); what the user typed meanwhile is not waited for again: the answer is
//    filtered by the word of the moment;
//  - the providers are asked again, as for a list of its own, once the user stops typing for a moment, while their
//    list was incomplete or the word is no longer the one it was asked for (upstream asks again with every keystroke,
//    as a retrigger);
//  - a commit character typed while such a list is not the word's yet waits for the list of the word, and what is
//    typed after it waits with it: a server that cuts a long list short may not know the keyword the word means;
//  - once the providers serve the editor that has the focus they are asked for nothing, so that a server loads what
//    a completion needs before the first letter is typed (Roslyn's takes a quarter of a second for the first);
//  - space accepts only a keyword, or an item the provider marked as preselected (Roslyn's server names space a
//    commit character for every item, and means it for a keyword such as "public" after "pub");
//  - "{" asks the providers only where it opens the hole of an interpolated string ($"…{): Roslyn names it a trigger
//    character and answers a list of a thousand items wherever a brace is typed, where nothing is being completed;
//  - a list of nothing typed (after a trigger character, or after Ctrl+Space) selects no item until the person
//    chooses one: Enter is a line break, and a character typed does not put an item in. Upstream selects the first
//    item, so Enter after "." or " " puts it in. Such a list also ends when the text before it changes (the "{"
//    after "if (x) "), not only when the caret leaves it;
//  - the states, the telemetry and the interplay with inline suggestions are not ported.

using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Engine.Commands;
using Yuri.Rider.Editor.Engine.Contrib.Suggest;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Engine.Platform;
using Yuri.Rider.Editor.Engine.ViewModel;
using EditorViewModel = Yuri.Rider.Editor.Engine.ViewModel.ViewModel;

namespace Yuri.Rider.Editor;

/// <summary>
/// Shows the completions of the model's language while the user types or on Ctrl+Space, and puts the chosen one in
/// (upstream's SuggestModel and SuggestController).
/// </summary>
internal sealed class SuggestController : ICodeEditorContribution
{
    public const string Id = "editor.contrib.suggestController";

    /// <summary>What shows when the providers have nothing (upstream's "NoSuggestions").</summary>
    private const string NoSuggestions = "No suggestions.";

    /// <summary>How long a request may take before the widget says it is loading.</summary>
    private const int LoadingDelayMs = 120;

    /// <summary>How long after the last keystroke a list that is not complete is asked for again.</summary>
    private const int RefetchDelayMs = 50;

    /// <summary>How long a commit character waits for the list of its word; past that, it is typed as it is.</summary>
    private const int HoldWaitMs = 200;

    /// <summary>How long accepting an item waits for what resolving it adds (the import of a type not imported yet).</summary>
    private const int ResolveWaitMs = 1500;

    /// <summary>How far into the document the positions to warm the providers up with are looked for.</summary>
    private const int WarmUpLineLimit = 200;

    /// <summary>The keybinding weight of the list's keys: above the other contributions', below linked editing's.</summary>
    private const int KeyWeight = KeybindingWeight.EditorContrib + 1;

    /// <summary>The characters that accept an item when a provider names none.</summary>
    private static readonly char[] s_defaultCommitCharacters = ['.', ',', ';', '('];

    private static readonly ContextKeyExpression? CanTrigger = ContextKeyExpr.And(
        EditorContextKeys.EditorTextFocus, CodeEditorContextKeys.SuggestWidgetVisible.ToNegated(), EditorContextKeys.HasCompletionItemProvider);

    private static readonly ContextKeyExpression? Visible = ContextKeyExpr.And(
        CodeEditorContextKeys.SuggestWidgetVisible, EditorContextKeys.EditorTextFocus);

    private static readonly ContextKeyExpression? ManyVisible = ContextKeyExpr.And(
        CodeEditorContextKeys.SuggestWidgetVisible, CodeEditorContextKeys.SuggestWidgetMultipleSuggestions);

    private static readonly ContextKeyExpression? Acceptable = ContextKeyExpr.And(
        CodeEditorContextKeys.SuggestWidgetVisible, CodeEditorContextKeys.SuggestWidgetMakesTextEdit);

    private static readonly ContextKeyExpression? WritableWithProvider = ContextKeyExpr.And(
        EditorContextKeys.Writable, EditorContextKeys.HasCompletionItemProvider);

    /// <summary>Asks for the completions at the cursor (Ctrl+Space).</summary>
    public static readonly EditorCommand TriggerSuggestCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "editor.action.triggerSuggest",
        WritableWithProvider,
        static (controller, _) => controller.Trigger(auto: false),
        new EditorKeybinding(KeyMod.CtrlCmd | (int)KeyCode.Space) { Weight = KeyWeight, When = CanTrigger });

    /// <summary>Shows or hides the documentation of the selected item (Ctrl+Space while the list shows).</summary>
    public static readonly EditorCommand ToggleDetailsCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "editor.action.toggleSuggestionDetails",
        null,
        static (controller, _) => controller._editor.SuggestWidget?.ToggleDetails(),
        new EditorKeybinding(KeyMod.CtrlCmd | (int)KeyCode.Space) { Weight = KeyWeight, When = Visible });

    /// <summary>Selects the next item (Down).</summary>
    public static readonly EditorCommand SelectNextSuggestionCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "selectNextSuggestion",
        null,
        static (controller, _) => controller.Select(1),
        new EditorKeybinding((int)KeyCode.DownArrow) { Weight = KeyWeight, When = ManyVisible });

    /// <summary>Selects the previous item (Up).</summary>
    public static readonly EditorCommand SelectPreviousSuggestionCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "selectPreviousSuggestion",
        null,
        static (controller, _) => controller.Select(-1),
        new EditorKeybinding((int)KeyCode.UpArrow) { Weight = KeyWeight, When = ManyVisible });

    /// <summary>Selects the first item of the page below (Page Down).</summary>
    public static readonly EditorCommand SelectNextPageSuggestionCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "selectNextPageSuggestion",
        null,
        static (controller, _) => controller.Select(SuggestWidget.MaxVisibleRows),
        new EditorKeybinding((int)KeyCode.PageDown) { Weight = KeyWeight, When = ManyVisible });

    /// <summary>Selects the first item of the page above (Page Up).</summary>
    public static readonly EditorCommand SelectPreviousPageSuggestionCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "selectPreviousPageSuggestion",
        null,
        static (controller, _) => controller.Select(-SuggestWidget.MaxVisibleRows),
        new EditorKeybinding((int)KeyCode.PageUp) { Weight = KeyWeight, When = ManyVisible });

    /// <summary>Puts the selected item in (Enter, Tab).</summary>
    public static readonly EditorCommand AcceptSelectedSuggestionCommand = EditorCommand.Create(
        "acceptSelectedSuggestion",
        null,
        static async (editor, _) =>
        {
            if (editor.GetContribution<SuggestController>(Id) is { } controller)
            {
                await controller.AcceptSelectedSuggestionAsync();
            }
        },
        new EditorKeybinding((int)KeyCode.Enter) { Weight = KeyWeight, When = Acceptable },
        new EditorKeybinding((int)KeyCode.Tab) { Weight = KeyWeight, When = Acceptable });

    /// <summary>Closes the list (Escape).</summary>
    public static readonly EditorCommand HideSuggestWidgetCommand = EditorCommand.BindToContribution<SuggestController>(
        Id,
        "hideSuggestWidget",
        null,
        static (controller, _) => controller.Cancel(),
        new EditorKeybinding((int)KeyCode.Escape) { Weight = KeyWeight, When = Visible });

    /// <summary>The contribution of an editor.</summary>
    public static readonly EditorContributionDescription Description =
        new(Id, editor => new SuggestController(editor), EditorContributionInstantiation.Eager);

    private readonly CodeEditor _editor;
    private readonly IContextKey<bool> _visibleKey;
    private readonly IContextKey<bool> _makesTextEditKey;
    private readonly IContextKey<bool> _hasMultipleSuggestionsKey;
    private readonly HashSet<char> _triggerCharacters = [];
    private readonly HashSet<char> _commitCharacters = [];
    private readonly DispatcherTimer _loadingTimer;
    private readonly DispatcherTimer _refetchTimer;
    private readonly StringBuilder _held = new();
    private ProvidedCompletions? _provided;
    private CompletionModel? _completionModel;
    private int _selectedIndex = -1;

    /// <summary>
    /// Whether the user chose the item (the arrows, the wheel, a click): it stays selected while it matches. What is
    /// selected by default is the first item, which follows what is typed.
    /// </summary>
    private bool _selectionChosen;

    private bool _active;
    private bool _shown;
    private bool _warmedUp;
    private bool _auto;
    private bool _triggeredByCharacter;

    /// <summary>Whether the list is also where the caret is when nothing is typed (after a trigger character, or after Ctrl+Space).</summary>
    private bool _emptyWordAllowed;
    private bool _loading;
    private bool _holding;
    private bool _typingHeld;
    private TextPosition _anchor;

    /// <summary>The text before <see cref="_anchor"/> when the list was asked for: a list of nothing typed applies while it is as it was.</summary>
    private string _anchorPrefix = string.Empty;

    private string _requestedWord = string.Empty;

    /// <summary>The word of the request that is on its way, to not ask for it twice.</summary>
    private string _askingWord = string.Empty;

    private int _requestId;
    private CancellationTokenSource? _requestCancellation;
    private Task? _requestTask;
    private Task<CompletionItem?>? _resolveTask;
    private CancellationTokenSource? _resolveCancellation;
    private CompletionItem? _resolvingItem;

    /// <summary>
    /// What resolving an item came to: the item it was asked for, and the copy of it the provider made with what that
    /// added (the documentation, the edits elsewhere, the tail) — looked up by the item it was made of.
    /// </summary>
    private (CompletionItem Item, CompletionItem Resolved)? _resolved;

    private SuggestController(CodeEditor editor)
    {
        _editor = editor;
        _visibleKey = editor.CreateContextKey(CodeEditorContextKeys.SuggestWidgetVisible);
        _makesTextEditKey = editor.CreateContextKey(CodeEditorContextKeys.SuggestWidgetMakesTextEdit);
        _hasMultipleSuggestionsKey = editor.CreateContextKey(CodeEditorContextKeys.SuggestWidgetMultipleSuggestions);
        _loadingTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(LoadingDelayMs), DispatcherPriority.Background, (_, _) => ShowLoading());
        _refetchTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(RefetchDelayMs), DispatcherPriority.Background, (_, _) => Refetch());
        editor.WillType += OnWillType;
        editor.DidType += OnDidType;
        editor.DidChangeCursorSelection += OnCursorChanged;
        editor.DidChangeModelContent += OnContentChanged;
        editor.DidChangeTextFocus += OnFocusChanged;
        editor.DidScrollChange += OnScrollChanged;
        editor.DidLayoutChange += OnSizeChanged;
        editor.DidChangeViewModel += OnViewModelChanged;
        editor.LanguageFeatures.CompletionProvider.DidChange += OnProvidersChanged;
        ReadTriggerCharacters();
        if (editor.SuggestWidget is { } widget)
        {
            widget.ItemInvoked += OnItemInvoked;
            widget.SelectionMoved += OnSelectionMoved;
        }
    }

    /// <summary>Whether a list was asked for and is not closed yet (for tests).</summary>
    internal bool IsActive => _active;

    /// <summary>The selected item, or null when no list shows (for tests).</summary>
    internal CompletionItem? SelectedItem => _completionModel is null || _selectedIndex < 0 ? null : _completionModel.Items[_selectedIndex];

    /// <summary>The item the list shows at an index, or null (for tests).</summary>
    internal CompletionItem? GetItem(int index) =>
        _completionModel is null || index < 0 || index >= _completionModel.Items.Count ? null : _completionModel.Items[index];

    /// <summary>How many items the list shows (for tests).</summary>
    internal int ItemCount => _completionModel?.Items.Count ?? 0;

    public void Dispose()
    {
        Cancel();
        _loadingTimer.Stop();
        _refetchTimer.Stop();
        _editor.WillType -= OnWillType;
        _editor.DidType -= OnDidType;
        _editor.DidChangeCursorSelection -= OnCursorChanged;
        _editor.DidChangeModelContent -= OnContentChanged;
        _editor.DidChangeTextFocus -= OnFocusChanged;
        _editor.DidScrollChange -= OnScrollChanged;
        _editor.DidLayoutChange -= OnSizeChanged;
        _editor.DidChangeViewModel -= OnViewModelChanged;
        _editor.LanguageFeatures.CompletionProvider.DidChange -= OnProvidersChanged;
        if (_editor.SuggestWidget is { } widget)
        {
            widget.ItemInvoked -= OnItemInvoked;
            widget.SelectionMoved -= OnSelectionMoved;
        }
    }

    // ---- asking ----

    /// <summary>
    /// Asks the providers for the completions at the cursor: of typing (<paramref name="auto"/>), or of Ctrl+Space.
    /// Nothing is asked while a request is on its way or a list shows: the list follows what is typed.
    /// </summary>
    private void Trigger(bool auto)
    {
        if (_active || !CanAsk || _editor.GetPosition() is not { } caret)
        {
            return;
        }

        var (word, start) = WordAtCaret(caret);
        // A trigger character starts a word of its own: what is before the caret is one of a provider's.
        var line = _editor.Model.GetLineContent(caret.LineNumber);
        var before = word.Length == 0 && start > 1 && start - 1 <= line.Length ? line[start - 2] : (char?)null;
        var triggerCharacter = before is { } character && _triggerCharacters.Contains(character) && IsTriggerWanted(character, caret)
            ? character.ToString()
            : null;

        _active = true;
        _auto = auto;
        _triggeredByCharacter = triggerCharacter is not null;
        _emptyWordAllowed = _triggeredByCharacter || !auto;
        _anchor = new TextPosition(caret.LineNumber, start);
        _anchorPrefix = line[..Math.Min(start - 1, line.Length)];
        _selectedIndex = -1;
        _loading = false;
        _loadingTimer.Stop();
        _refetchTimer.Stop();
        _loadingTimer.Start();
        Ask(word, triggerCharacter, triggerCharacter is null ? CompletionTriggerKind.Invoke : CompletionTriggerKind.TriggerCharacter);
    }

    /// <summary>Sends the request for <paramref name="word"/>; the one on its way, if any, is dropped.</summary>
    private void Ask(string word, string? triggerCharacter, CompletionTriggerKind kind)
    {
        var requestId = ++_requestId;
        _askingWord = word;
        _requestTask = RequestAsync(word, triggerCharacter, kind, requestId);
    }

    private async Task RequestAsync(string word, string? triggerCharacter, CompletionTriggerKind kind, int requestId)
    {
        if (_editor.GetPosition() is not { } caret)
        {
            return;
        }

        var model = _editor.Model;
        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        var cancellation = _requestCancellation = new CancellationTokenSource();
        ProvidedCompletions? provided;
        try
        {
            provided = await SuggestSupport.ProvideSuggestionItems(
                _editor.LanguageFeatures.CompletionProvider, model, caret, new CompletionContext(kind, triggerCharacter), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (requestId != _requestId || _editor.Model != model || model.IsDisposed())
        {
            // the list was closed, or asked again
            return;
        }

        _loadingTimer.Stop();
        _loading = false;
        if (provided is null)
        {
            if (_provided is not { } shown)
            {
                if (_auto)
                {
                    Cancel();
                }
                else
                {
                    ShowNotice(NoSuggestions);
                }

                return;
            }

            // Asked again while a list shows and the providers have no other: that one stays, as it is.
            _provided = new ProvidedCompletions(shown.Items, IsIncomplete: false);
            _requestedWord = word;
            Refilter();
            return;
        }

        _provided = provided;
        _requestedWord = word;
        // An item that says not what it replaces takes the word that was typed (nothing after a trigger character).
        foreach (var item in provided.Items)
        {
            if (item.Range.EndLineNumber != caret.LineNumber || item.Range.EndColumn != caret.Column)
            {
                item.Range = new TextRange(caret.LineNumber, _anchor.Column, caret.LineNumber, caret.Column);
            }
        }

        Refilter();
    }

    /// <summary>
    /// Filters the providers' items by the word at the caret and shows what matches: nothing left closes the list (a
    /// list asked for says so instead). The caret must still be where the list applies.
    /// </summary>
    private void Refilter()
    {
        if (!_active || !IsCaretInWord(out var word, out var caret))
        {
            Cancel();
            return;
        }

        var provided = _provided!;
        var model = new CompletionModel(provided.Items, word, provided.IsIncomplete);
        if (model.Items.Count == 0)
        {
            if (_auto)
            {
                Cancel();
            }
            else
            {
                _completionModel = model;
                ShowNotice(NoSuggestions);
            }

            return;
        }

        // every item replaces up to the caret, however much was typed since it came
        foreach (var item in model.RawItems)
        {
            if (item.Range.StartLineNumber == caret.LineNumber && item.Range.StartColumn <= caret.Column && item.Range.EndLineNumber == caret.LineNumber)
            {
                item.Range = new TextRange(caret.LineNumber, item.Range.StartColumn, caret.LineNumber, caret.Column);
            }
        }

        // An item the user chose stays selected while it matches, the same item of a new list (by its label) too;
        // else an item the provider preselects, else the first.
        var previous = SelectedItem;
        var selected = _selectionChosen ? Find(model.Items, previous) : -1;
        if (selected < 0)
        {
            _selectionChosen = false;
            for (var i = 0; i < model.Items.Count; i++)
            {
                if (model.Items[i].Preselect)
                {
                    selected = i;
                    break;
                }
            }
        }

        _completionModel = model;
        // Nothing typed: no item is selected, as none is the completion of anything, until the person chooses one or
        // the provider preselects one; what was typed selects its first match.
        _selectedIndex = selected >= 0 ? selected : word.Length > 0 ? 0 : -1;
        if (!ReferenceEquals(previous, SelectedItem))
        {
            _resolved = null;
        }

        ShowList();
        UpdateContextKeys(word);
        ResolveSelected();

        // The list is asked for again in a moment when the word outgrew what it was asked for, or when it is not
        // complete: what is typed until then narrows the list here at once.
        if (IsListStale(word))
        {
            _refetchTimer.Stop();
            _refetchTimer.Start();
        }
    }

    /// <summary>Whether the providers were asked for another word than <paramref name="word"/>, and may have more for it: an incomplete list, or one that was cut to a word this one no longer extends.</summary>
    private bool IsListStale(string word) =>
        _provided is { IsIncomplete: true } && word != _requestedWord || !word.StartsWith(_requestedWord, StringComparison.Ordinal);

    /// <summary>Asks for the list of the word at the caret (the refetch timer's tick), if it still is not what was asked for.</summary>
    private void Refetch()
    {
        if (!_active || !IsCaretInWord(out var word, out _) || !IsListStale(word))
        {
            return;
        }

        // (the caret moving within the word asks for the list it shows already)
        if (_requestTask is { IsCompleted: false } && _askingWord == word)
        {
            return;
        }

        // As a list of its own, not as the continuation of the last: a server may refuse a retrigger that names no
        // trigger character (Roslyn's does).
        Ask(word, null, CompletionTriggerKind.Invoke);
    }

    /// <summary>The index of <paramref name="item"/> in <paramref name="items"/>: the item, else the first with its label; -1 for none.</summary>
    private static int Find(IReadOnlyList<CompletionItem> items, CompletionItem? item)
    {
        if (item is null)
        {
            return -1;
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], item))
            {
                return i;
            }
        }

        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Label == item.Label && items[i].Kind == item.Kind)
            {
                return i;
            }
        }

        return -1;
    }

    // ---- what the user does ----

    private void OnDidType(string text)
    {
        if (_active || text.Length == 0 || !CanAsk || _editor.GetPosition() is not { } caret)
        {
            return;
        }

        var last = text[^1];
        var trigger = _triggerCharacters.Contains(last) && IsTriggerWanted(last, caret);
        var (word, _) = WordAtCaret(caret);
        if (!trigger && (word.Length == 0 || char.IsDigit(word[0])))
        {
            // nothing that completes ends here (a number neither)
            return;
        }

        Trigger(auto: true);
    }

    private void OnWillType(CodeEditorTypeEventArgs e)
    {
        if (_typingHeld)
        {
            return;
        }

        if (_holding)
        {
            // typed while a character waits for the list of its word: it follows that character
            _held.Append(e.Text);
            e.Handled = true;
            return;
        }

        if (!IsCaretInWord(out var word, out _) || e.Text.Length != 1 || SelectedItem is not { } item)
        {
            return;
        }

        var character = e.Text[0];
        if (item.InsertText == word && TailKeptBy(item, character) is null)
        {
            // the item would leave the text as it is: the character is typed
            return;
        }

        if (IsCommitCharacter(character, item))
        {
            e.Handled = true;
            _ = AcceptAndTypeAsync(character);
            return;
        }

        if (_commitCharacters.Contains(character) && IsListStale(word))
        {
            // The character could accept an item the list does not know yet (the keyword of a list a server cut
            // short): it waits for the list of the word.
            e.Handled = true;
            _ = DecideAsync(character);
        }
    }

    /// <summary>
    /// Puts the selected item in once the list is the word's, if the character accepts it, then types the character
    /// and what was typed after it while it waited.
    /// </summary>
    private async Task DecideAsync(char character)
    {
        var model = _editor.Model;
        _holding = true;
        try
        {
            _refetchTimer.Stop();
            var deadline = Environment.TickCount64 + HoldWaitMs;

            // An answer may be for a shorter word than the one typed meanwhile: then the list of the word is asked
            // for again. A server that is warm answers in a few milliseconds; one that does not is not waited for.
            while (IsCaretInWord(out var word, out _) && IsListStale(word))
            {
                if (_requestTask is not { IsCompleted: false })
                {
                    Ask(word, null, CompletionTriggerKind.Invoke);
                }

                var remaining = deadline - Environment.TickCount64;
                if (_requestTask is not { IsCompleted: false } request || remaining <= 0)
                {
                    break;
                }

                await Task.WhenAny(request, Task.Delay((int)remaining));
                if (!request.IsCompleted)
                {
                    break;
                }
            }

            var followed = _held.ToString();
            _held.Clear();
            if (!model.IsDisposed() && _editor.Model == model && IsCaretInWord(out var current, out _)
                && SelectedItem is { } item && (item.InsertText != current || TailKeptBy(item, character) is not null)
                && IsCommitCharacter(character, item))
            {
                await AcceptAndTypeAsync(character);
                followed += _held.ToString();
                _held.Clear();
            }
            else
            {
                TypeHeld(character.ToString());
            }

            if (!model.IsDisposed() && _editor.Model == model)
            {
                TypeHeld(followed);
            }
        }
        finally
        {
            _held.Clear();
            _holding = false;
        }
    }

    /// <summary>Types text as the keyboard would, without holding it again.</summary>
    private void TypeHeld(string text)
    {
        _typingHeld = true;
        try
        {
            _editor.TypeText("keyboard", text);
        }
        finally
        {
            _typingHeld = false;
        }
    }

    /// <summary>
    /// Whether <paramref name="character"/> accepts <paramref name="item"/> when typed: one of the item's commit
    /// characters, else of its provider's, else of the default ones. Space takes a keyword only (or a preselected item).
    /// </summary>
    private static bool IsCommitCharacter(char character, CompletionItem item)
    {
        if (item.CommitCharacters is { } own)
        {
            return Contains(own, character);
        }

        if (item.Provider?.CommitCharacters is not { } characters)
        {
            return Array.IndexOf(s_defaultCommitCharacters, character) >= 0;
        }

        return Contains(characters, character) && (character != ' ' || item.Preselect || item.Kind == CompletionItemKind.Keyword);
    }

    private static bool Contains(IReadOnlyList<string> characters, char character)
    {
        foreach (var text in characters)
        {
            if (text.Length == 1 && text[0] == character)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The tail of <paramref name="item"/> that <paramref name="character"/>, typed to accept the item, keeps; null
    /// when it takes the item's text alone.
    /// </summary>
    private static CompletionItemTail? TailKeptBy(CompletionItem item, char character) =>
        item.Tail is { CommitCharacters.Length: > 0 } tail && tail.CommitCharacters.IndexOf(character) >= 0 ? tail : null;

    /// <summary>Puts the selected item in, then types the character that accepted it: the two are one undo step.</summary>
    private async Task AcceptAndTypeAsync(char character)
    {
        var model = _editor.Model;
        await AcceptSelectedSuggestionAsync(character);
        if (_editor.Model != model || model.IsDisposed() || _editor.ViewModel is not { } viewModel)
        {
            return;
        }

        TypeHeld(character.ToString());
        if (_editor.ViewModel != viewModel)
        {
            return;
        }

        // The typed character joins the undo step of what was accepted, which is then closed: what is typed next is
        // a step of its own.
        model.PopStackElement();
        model.PushStackElement();
    }

    /// <summary>
    /// Puts the selected item in: its text where its range is, then its tail, and the edits elsewhere it comes with.
    /// </summary>
    /// <param name="typed">
    /// The character typed that accepted the item, or null for Enter, Tab or a click: a character keeps the item's tail
    /// only by the tail's own commit characters, and the cursor then ends after everything that went in, for the
    /// character to be typed there.
    /// </param>
    private async Task AcceptSelectedSuggestionAsync(char? typed = null)
    {
        var item = SelectedItem;
        if (item is null)
        {
            return;
        }

        // what resolving the item adds may still be on its way
        if (_resolveTask is { IsCompleted: false } pending)
        {
            await Task.WhenAny(pending, Task.Delay(ResolveWaitMs));
        }

        if (!ReferenceEquals(SelectedItem, item) || _editor.GetPosition() is not { } caret)
        {
            return;
        }

        var resolved = ResolvedCopy(item) ?? item;
        // The range is the item's as the list holds it now: it follows what is typed since, where the range of the
        // resolved copy stayed where it was when the item was resolved.
        var range = item.Range;
        var tail = typed is { } character ? TailKeptBy(resolved, character) : resolved.Tail;
        var text = resolved.InsertText + (tail?.Text ?? string.Empty);
        var edits = new List<SingleEditOperation> { EditOperation.Replace(range, text) };
        IReadOnlyList<TextEdit>? additional = null;
        if (resolved.AdditionalTextEdits is { Count: > 0 } elsewhere)
        {
            additional = elsewhere;
            foreach (var edit in elsewhere)
            {
                edits.Add(EditOperation.Replace(edit.Range, edit.Text));
            }
        }

        // the cursor ends after what was inserted, or where a tail puts it (between the parentheses of a call, in the
        // body of a handler) when nothing was typed to accept the item
        var offset = tail is null || typed is not null ? text.Length : resolved.InsertText.Length + tail.CaretOffset;
        var end = PositionAt(range.StartLineNumber, range.StartColumn, text, offset);
        // An edit elsewhere before the item (a using to add above it) moves where that is
        if (additional is not null)
        {
            foreach (var edit in additional)
            {
                end = MovedBy(end, edit);
            }
        }

        var model = _editor.Model;
        Cancel();
        if (_editor.Model != model || model.IsDisposed())
        {
            return;
        }

        _editor.PushUndoStop();
        _editor.ExecuteEdits("suggest", edits, [new TextSelection(end.LineNumber, end.Column, end.LineNumber, end.Column)]);
        _editor.PushUndoStop();
        _editor.Focus();
    }

    /// <summary>
    /// Where the offset <paramref name="offset"/> of <paramref name="text"/> is once the text starts at
    /// <paramref name="line"/> and <paramref name="column"/> (counting from 1).
    /// </summary>
    private static TextPosition PositionAt(int line, int column, string text, int offset)
    {
        int lineBreaks = 0;
        int lastLineStart = 0;
        for (var i = 0; i < offset; i++)
        {
            if (text[i] == '\n')
            {
                lineBreaks++;
                lastLineStart = i + 1;
            }
        }

        return new TextPosition(line + lineBreaks, lineBreaks == 0 ? column + offset : offset - lastLineStart + 1);
    }

    /// <summary>
    /// Where <paramref name="position"/> is once <paramref name="edit"/> went in before it: an edit that ends on an
    /// earlier line moves it by the lines the edit adds; one that ends on its own line, by what the edit adds there
    /// (on its last line, where what followed the edit starts over). The position itself where the edit is not
    /// before it.
    /// </summary>
    private static TextPosition MovedBy(TextPosition position, TextEdit edit)
    {
        var range = edit.Range;
        int lastLineStart = edit.Text.LastIndexOf('\n') + 1;
        if (range.EndLineNumber < position.LineNumber)
        {
            return new TextPosition(position.LineNumber + LineBreaks(edit.Text) - (range.EndLineNumber - range.StartLineNumber), position.Column);
        }

        if (range.EndLineNumber != position.LineNumber || range.EndColumn > position.Column)
        {
            return position;
        }

        int lines = LineBreaks(edit.Text) - (range.EndLineNumber - range.StartLineNumber);
        int lastLine = edit.Text.Length - lastLineStart;
        return new TextPosition(position.LineNumber + lines,
            position.Column + (lastLineStart == 0 ? range.StartColumn - range.EndColumn + edit.Text.Length : 1 - range.EndColumn + lastLine));
    }

    private static int LineBreaks(string text)
    {
        int lineBreaks = 0;
        foreach (var c in text)
        {
            if (c == '\n')
            {
                lineBreaks++;
            }
        }

        return lineBreaks;
    }

    private void Select(int step)
    {
        var items = _completionModel?.Items;
        if (items is null || items.Count == 0)
        {
            return;
        }

        // From no selection (nothing typed): Down takes the first item, Up the last one.
        int index = _selectedIndex < 0 ? (step > 0 ? 0 : items.Count - 1)
            : items.Count == 1 ? _selectedIndex
            : (_selectedIndex + step + (2 * items.Count)) % items.Count;
        SelectIndex(index);
    }

    private void SelectIndex(int index)
    {
        if (_completionModel is null || index < 0 || index >= _completionModel.Items.Count)
        {
            return;
        }

        _selectedIndex = index;
        _selectionChosen = true;
        _resolved = null;
        _editor.SuggestWidget?.Select(index);
        _editor.RaiseSuggestWidgetChanged(selectionOnly: true);
        IsCaretInWord(out var word, out _);
        UpdateContextKeys(word);
        ResolveSelected();
    }

    private void OnItemInvoked(int index)
    {
        SelectIndex(index);
        _ = AcceptSelectedSuggestionAsync();
    }

    private void OnSelectionMoved(int index) => SelectIndex(index);

    private void OnCursorChanged(CursorStateChangedEvent e) => FollowCaret();

    private void OnContentChanged(ModelContentChangedEvent e) => FollowCaret();

    /// <summary>After the caret or the text moved: the list follows the word at the caret, or closes when the caret left it.</summary>
    private void FollowCaret()
    {
        if (!_active)
        {
            return;
        }

        if (!IsCaretInWord(out _, out _))
        {
            Cancel();
        }
        else if (_provided is not null)
        {
            Refilter();
        }
    }

    private void OnFocusChanged(bool focused)
    {
        if (focused)
        {
            _ = WarmUpAsync();
        }
        else
        {
            Cancel();
        }
    }

    private void OnScrollChanged(ScrollChangedEvent e) => PlaceWidget();

    private void OnSizeChanged(Size size)
    {
        _ = WarmUpAsync();
        PlaceWidget();
    }

    private void OnViewModelChanged(EditorViewModel viewModel)
    {
        Cancel();
        _ = WarmUpAsync();
    }

    private void OnProvidersChanged(int count)
    {
        ReadTriggerCharacters();
        if (_active && !_editor.LanguageFeatures.CompletionProvider.Has(_editor.Model))
        {
            Cancel();
        }

        _ = WarmUpAsync();
    }

    private void ReadTriggerCharacters()
    {
        _triggerCharacters.Clear();
        _commitCharacters.Clear();
        foreach (var character in s_defaultCommitCharacters)
        {
            _commitCharacters.Add(character);
        }

        foreach (var provider in _editor.LanguageFeatures.CompletionProvider.All(_editor.Model))
        {
            foreach (var character in provider.TriggerCharacters)
            {
                if (character.Length == 1)
                {
                    _triggerCharacters.Add(character[0]);
                }
            }

            if (provider.CommitCharacters is { } commit)
            {
                _commitCharacters.Clear();
                foreach (var character in commit)
                {
                    if (character.Length == 1)
                    {
                        _commitCharacters.Add(character[0]);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Asks the providers once for nothing when they first serve the editor that has the focus: a language server
    /// does what a completion needs with its first requests (Roslyn's takes a quarter of a second for the first list
    /// of a document, the first member access and the first item it resolves), so that what is typed first is
    /// answered as fast as the rest. The list's own first layout is had here too.
    /// </summary>
    private async Task WarmUpAsync()
    {
        if (_warmedUp || !_editor.IsKeyboardFocusWithin || !_editor.LanguageFeatures.CompletionProvider.Has(_editor.Model)
            || _editor.GetPosition() is null || _editor.ViewModel is null)
        {
            return;
        }

        _warmedUp = true;
        var registry = _editor.LanguageFeatures.CompletionProvider;
        var model = _editor.Model;
        _editor.SuggestWidget?.WarmUp();
        try
        {
            var (statement, memberAccess) = WarmUpPositions(model);
            var list = statement is { } at
                ? SuggestSupport.ProvideSuggestionItems(registry, model, at, new CompletionContext(CompletionTriggerKind.Invoke, null), CancellationToken.None)
                : null;
            var members = memberAccess is { } access
                ? SuggestSupport.ProvideSuggestionItems(registry, model, access, new CompletionContext(CompletionTriggerKind.TriggerCharacter, "."), CancellationToken.None)
                : null;
            if (list is not null && await list.ConfigureAwait(true) is { Items.Count: > 0 } completions
                && completions.Items[0] is { Provider: { SupportsResolveCompletionItem: true } provider } first)
            {
                await provider.ResolveCompletionItem(first, CancellationToken.None).ConfigureAwait(true);
            }

            if (members is not null)
            {
                await members.ConfigureAwait(true);
            }
        }
        catch (Exception e)
        {
            // nothing shows a warm-up
            UnexpectedErrors.Report(e);
        }
    }

    /// <summary>
    /// Where a completion in <paramref name="model"/> is the kind that takes a server the longest to answer the first
    /// time: the end of the first statement inside a block, and the member access of the first statement that has one.
    /// </summary>
    private static (TextPosition? Statement, TextPosition? MemberAccess) WarmUpPositions(TextModel model)
    {
        TextPosition? statement = null;
        TextPosition? memberAccess = null;
        var lines = Math.Min(model.GetLineCount(), WarmUpLineLimit);
        for (var lineNumber = 1; lineNumber <= lines && (statement is null || memberAccess is null); lineNumber++)
        {
            var line = model.GetLineContent(lineNumber);
            // a statement inside a block: indented, ending in a semicolon
            if (line.Length > 2 && char.IsWhiteSpace(line[0]) && line[^1] == ';')
            {
                statement ??= new TextPosition(lineNumber, line.Length + 1);
                for (var i = 2; i + 2 < line.Length && memberAccess is null; i++)
                {
                    if (line[i] == '.' && IsIdentifierCharacter(line[i - 1]) && IsIdentifierCharacter(line[i + 1]))
                    {
                        // right after the dot, as when it was just typed
                        memberAccess = new TextPosition(lineNumber, i + 2);
                    }
                }
            }
        }

        return (statement, memberAccess);
    }

    // ---- showing ----

    private void ShowLoading()
    {
        _loadingTimer.Stop();
        if (_active && !_loading && _provided is null)
        {
            _loading = true;
            ShowNotice(SuggestWidget.LoadingNotice);
        }
    }

    private void ShowNotice(string notice)
    {
        var widget = _editor.SuggestWidget;
        if (widget is null)
        {
            return;
        }

        _makesTextEditKey.Set(false);
        _hasMultipleSuggestionsKey.Set(false);
        widget.ShowNotice(notice);
        ShowWidget();
    }

    private void ShowList()
    {
        var widget = _editor.SuggestWidget;
        if (widget is null)
        {
            return;
        }

        if (_editor.View is { } view)
        {
            widget.RowHeight = view.LineHeight;
        }

        widget.Show(_completionModel!.Items, _selectedIndex);
        ShowWidget();
    }

    /// <summary>Shows the widget with what it was given, where the word it is for is.</summary>
    private void ShowWidget()
    {
        var widget = _editor.SuggestWidget!;
        _shown = true;
        _visibleKey.Set(true);
        widget.IsVisible = true;
        PlaceWidget();
        _editor.RaiseSuggestWidgetChanged(selectionOnly: false);
    }

    /// <summary>Puts the widget below the word the list is for, or closes the list when that word scrolled away.</summary>
    private void PlaceWidget()
    {
        var widget = _editor.SuggestWidget;
        if (widget is null || !_shown)
        {
            return;
        }

        if (_editor.GetScrolledVisiblePosition(_anchor) is not { } anchor)
        {
            Cancel();
            return;
        }

        var view = _editor.GetLayoutSize();
        var size = widget.MeasureFor(view.Width - (2 * SuggestWidget.EdgeMargin));
        var place = SuggestWidget.Place(anchor, size, view);
        Canvas.SetLeft(widget, place.X);
        Canvas.SetTop(widget, place.Y);
    }

    /// <summary>Closes the list and forgets the request in flight.</summary>
    private void Cancel()
    {
        _requestId++;
        _requestTask = null;
        _requestCancellation?.Cancel();
        _requestCancellation?.Dispose();
        _requestCancellation = null;
        _resolveCancellation?.Cancel();
        _resolveCancellation?.Dispose();
        _resolveCancellation = null;
        _resolveTask = null;
        _resolvingItem = null;
        _resolved = null;
        _provided = null;
        _completionModel = null;
        _selectedIndex = -1;
        _selectionChosen = false;
        _active = false;
        _loading = false;
        _loadingTimer.Stop();
        _refetchTimer.Stop();
        _visibleKey.Set(false);
        _hasMultipleSuggestionsKey.Set(false);
        _makesTextEditKey.Set(true);
        if (_shown && _editor.SuggestWidget is { } widget)
        {
            _shown = false;
            widget.Clear();
            widget.IsVisible = false;
            _editor.RaiseSuggestWidgetChanged(selectionOnly: false);
        }
    }

    private void UpdateContextKeys(string word)
    {
        var count = _completionModel?.Items.Count ?? 0;
        // The arrows choose an item while there are several, and while none is selected (a list of nothing typed).
        _hasMultipleSuggestionsKey.Set(count > 1 || _selectedIndex < 0);
        var item = SelectedItem;
        var resolved = item is not null ? ResolvedCopy(item) : null;
        // An item's tail goes in when Enter, Tab or a click accepts the item: the item makes an edit then, even where
        // its own text is what was typed.
        var source = resolved ?? item;
        _makesTextEditKey.Set(source is not null && (source.InsertText != word || source.Tail is not null || resolved?.AdditionalTextEdits is { Count: > 0 }));
    }

    // ---- resolving ----

    /// <summary>
    /// The copy of <paramref name="item"/> its provider made when it resolved it, with what that added; null while
    /// that is on its way, or when nothing was.
    /// </summary>
    private CompletionItem? ResolvedCopy(CompletionItem item) =>
        _resolved is { Item: var source, Resolved: var done } && ReferenceEquals(source, item) ? done : null;

    /// <summary>Asks the provider to complete the selected item in the background, for the details and the edits it comes with.</summary>
    private void ResolveSelected()
    {
        var item = SelectedItem;
        if (item is null)
        {
            // nothing is selected: what the item chosen before showed goes
            _editor.SuggestWidget?.SetDetails(null, null);
            return;
        }

        var resolved = ResolvedCopy(item);
        _editor.SuggestWidget?.SetDetails((resolved ?? item).Documentation?.Content, item.Detail);
        if (ReferenceEquals(_resolvingItem, item) && _resolveTask is { IsCompleted: false })
        {
            return;
        }

        if (item.Provider is not { SupportsResolveCompletionItem: true } provider || (resolved ?? item).Documentation is not null)
        {
            return;
        }

        _resolveCancellation?.Cancel();
        _resolveCancellation?.Dispose();
        _resolveCancellation = new CancellationTokenSource();
        _resolvingItem = item;
        _resolveTask = ResolveAsync(provider, item, _resolveCancellation.Token);
    }

    private async Task<CompletionItem?> ResolveAsync(ICompletionProvider provider, CompletionItem item, CancellationToken token)
    {
        try
        {
            var resolved = await provider.ResolveCompletionItem(item, token);
            if (resolved is not null && !token.IsCancellationRequested && ReferenceEquals(SelectedItem, item))
            {
                _resolved = (item, resolved);
                _editor.SuggestWidget?.SetDetails(resolved.Documentation?.Content, resolved.Detail);
                IsCaretInWord(out var word, out _);
                UpdateContextKeys(word);
            }

            return resolved;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e)
        {
            // the item shows as it is
            UnexpectedErrors.Report(e);
            return null;
        }
    }

    // ---- where the caret is ----

    /// <summary>Whether a list can be asked for: a writable editor with one cursor and nothing selected.</summary>
    private bool CanAsk =>
        !_editor.IsReadOnly && _editor.ViewModel is { } viewModel && viewModel.GetCursorStates().Count == 1 && viewModel.GetSelection().IsEmpty;

    /// <summary>
    /// Whether the caret is where the list applies (at the end of the word that starts where the list starts, right
    /// after the character that triggered it, or where Ctrl+Space asked), and gives that word.
    /// </summary>
    private bool IsCaretInWord(out string word, out TextPosition caret)
    {
        caret = default;
        word = string.Empty;
        if (_editor.GetPosition() is not { } position)
        {
            return false;
        }

        caret = position;
        var (text, start) = WordAtCaret(position);
        word = text;
        if (!CanAsk || position.LineNumber != _anchor.LineNumber || start != _anchor.Column)
        {
            return false;
        }

        // A word that was typed keeps the list where it is. Nothing typed leaves it where it was asked for only
        // while what is before it is as it was then: a character typed there ends it (the "{" after "if (x) ", the
        // ";" after a member list).
        var line = _editor.Model.GetLineContent(position.LineNumber);
        return text.Length > 0 || _emptyWordAllowed && line.AsSpan(0, Math.Min(line.Length, _anchorPrefix.Length)).SequenceEqual(_anchorPrefix);
    }

    /// <summary>
    /// Whether the trigger character <paramref name="character" /> typed just before <paramref name="caret" /> is one
    /// to ask the providers about. "{" is, only where it opens the hole of an interpolated string (<c>$"…{</c>),
    /// where a symbol is what comes next: a brace that opens a block or an object initializer is followed by a line
    /// of its own, and Roslyn answers it a list of a thousand items wherever it is typed.
    /// </summary>
    private bool IsTriggerWanted(char character, TextPosition caret)
    {
        if (character != '{')
        {
            return true;
        }

        // What comes before the brace: the line's text up to it or, when the brace is the first on its line (a
        // multi-line raw string), that of the line above.
        var lineNumber = caret.LineNumber;
        var before = _editor.Model.GetLineContent(lineNumber)[..Math.Max(0, caret.Column - 2)].TrimEnd();
        while (before.Length == 0 && lineNumber > 1)
        {
            before = _editor.Model.GetLineContent(--lineNumber).TrimEnd();
        }

        return before.Length > 0 && OpensInterpolatedString(before);
    }

    /// <summary>
    /// Whether <paramref name="text" /> ends with the opening quote of an interpolated string: one or more <c>$</c>,
    /// an <c>@</c> before or after them (a verbatim one), and one to three quotes.
    /// </summary>
    private static bool OpensInterpolatedString(string text)
    {
        int end = text.Length;
        int quotes = 0;
        while (end > 0 && text[end - 1] == '"')
        {
            quotes++;
            end--;
        }

        if (quotes is < 1 or > 3)
        {
            return false;
        }

        if (end > 0 && text[end - 1] == '@')
        {
            end--;
        }

        return end > 0 && text[end - 1] == '$';
    }

    /// <summary>The identifier the caret is at the end of: its text (empty when there is none) and the column it starts at.</summary>
    private (string Text, int StartColumn) WordAtCaret(TextPosition caret)
    {
        if (caret.LineNumber < 1 || caret.LineNumber > _editor.Model.GetLineCount())
        {
            return (string.Empty, caret.Column);
        }

        var line = _editor.Model.GetLineContent(caret.LineNumber);
        var end = Math.Min(line.Length, caret.Column - 1);
        var start = end;
        while (start > 0 && IsIdentifierCharacter(line[start - 1]))
        {
            start--;
        }

        return (line[start..end], start + 1);
    }

    private static bool IsIdentifierCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';
}
