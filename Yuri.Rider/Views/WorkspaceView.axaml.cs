using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Yuri.Rider.Controls;
using Yuri.Rider.Models;
using Yuri.Rider.Settings;
using Yuri.Rider.ViewModels;
using TKCode.Arc;
using TKCode.Arc.Editor;
using TKCode.Arc.Editor.Lsp;
// The vendored Explorer tree (Controls/TreeView.cs) raises its own event-args type.
using TreeViewItemEventArgs = Yuri.Rider.Controls.TreeViewItemEventArgs;

namespace Yuri.Rider.Views;

/// <summary>
/// The Editor page: the Explorer, the open documents, the Output and the status bar of the project the main view model
/// has open (MainViewModel.Workspace). The view models hold the state; this view holds the editors, one per document,
/// because an editor is a control: it keeps the document's undo history, and the language server is attached to it.
/// Each editor lies in a grid with an inline error layer over it (Controls/InlineDiagnosticsLayer.cs), and Ctrl+click
/// and F12 jump to where the symbol under the cursor is defined (the jump the engine cannot make into another file).
/// </summary>
public partial class WorkspaceView : UserControl {
    /// <summary>How far a pointer may travel between its press and its release and still be a click, not a selection.</summary>
    private const double ClickSlop = 4;

    /// <summary>The editor of each open document.</summary>
    private readonly Dictionary<DocumentViewModel, CodeEditor> _editors = [];

    /// <summary>The grid that holds each document's editor and its inline error layer.</summary>
    private readonly Dictionary<DocumentViewModel, Grid> _hosts = [];

    /// <summary>What attaches each open C# document to the language server; disposed when the document or the server goes.</summary>
    private readonly Dictionary<DocumentViewModel, IDisposable> _attachments = [];

    /// <summary>The document a Ctrl+press started a jump in; a jump goes when the matching release comes.</summary>
    private DocumentViewModel? _jumpPending;

    /// <summary>Where the pointer was when the jump of <see cref="_jumpPending" /> was pressed.</summary>
    private Point _jumpPressAt;

    /// <summary>Whether the pointer is over an editor with Ctrl held: the gesture the hover card must stand clear of.</summary>
    private bool _gestureHeld;

    /// <summary>The main view model whose open project is shown; null before the data context is one.</summary>
    private MainViewModel? _main;

    /// <summary>The project shown; null while none is open.</summary>
    private WorkspaceViewModel? _workspace;

    public WorkspaceView()
    {
        InitializeComponent();
        // The page inherits the main view model as its data context.
        DataContextChanged += (_, _) => Watch(DataContext as MainViewModel);
        // Every editor draws with the font the Settings page chose; it re-reads it when the setting changes.
        AppSettings.Changed += (_, _) => ApplyFonts();
    }

    /// <summary>Follows the main view model's open project: the workspace shown is its <see cref="MainViewModel.Workspace" />.</summary>
    private void Watch(MainViewModel? main)
    {
        if (ReferenceEquals(main, _main)) {
            return;
        }

        if (_main is not null) {
            _main.PropertyChanged -= OnMainPropertyChanged;
        }

        _main = main;
        if (_main is not null) {
            _main.PropertyChanged += OnMainPropertyChanged;
        }

        SetWorkspace(main?.Workspace);
    }

    /// <summary>Shows the project the main view model just opened, or takes the one it closed away.</summary>
    private void OnMainPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.Workspace)) {
            SetWorkspace(_main?.Workspace);
        }
    }

    /// <summary>Shows <paramref name="workspace" />: the editors of its documents, the active one, and the language server.</summary>
    private void SetWorkspace(WorkspaceViewModel? workspace)
    {
        if (ReferenceEquals(workspace, _workspace)) {
            return;
        }

        if (_workspace is not null) {
            _workspace.Documents.CollectionChanged -= OnDocumentsChanged;
            _workspace.Output.CollectionChanged -= OnOutputChanged;
            _workspace.Roots.CollectionChanged -= OnRootsChanged;
            _workspace.PropertyChanged -= OnWorkspacePropertyChanged;
        }

        foreach (IDisposable attachment in _attachments.Values) {
            attachment.Dispose();
        }

        // An editor that leaves the tree releases what it holds by itself (Arc's CodeEditor does so on detach).
        foreach (Grid host in _hosts.Values) {
            Editors.Children.Remove(host);
        }

        _attachments.Clear();
        _editors.Clear();
        _hosts.Clear();
        _workspace = workspace;
        if (_workspace is null) {
            return;
        }

        _workspace.Documents.CollectionChanged += OnDocumentsChanged;
        _workspace.Output.CollectionChanged += OnOutputChanged;
        _workspace.Roots.CollectionChanged += OnRootsChanged;
        _workspace.PropertyChanged += OnWorkspacePropertyChanged;
        foreach (DocumentViewModel document in _workspace.Documents) {
            AddEditor(document);
        }

        // A workspace that finished loading before this view saw it (the tree keeps its own expansion state).
        foreach (ExplorerNode root in _workspace.Roots) {
            OpenFirstLevel(root);
        }

        ShowActive();
        AttachLanguageServer();
        SetPanelShown(EditorSplit, ExplorerPane, _workspace.IsExplorerVisible, 0);
        SetPanelShown(RootSplit, OutputPane, _workspace.IsOutputVisible, RootSplit.Panels.Count);
    }

    /// <summary>
    /// Shows or hides a panel of a group: a panel shown is in the group, a hidden one is not (its place goes to the
    /// others), which is how Arc's ResizablePanels takes a pane away at run time.
    /// </summary>
    private void SetPanelShown(ResizablePanels group, ResizablePanel pane, bool shown, int index)
    {
        if (shown == group.Panels.Contains(pane)) {
            return;
        }

        if (shown) {
            group.Panels.Insert(Math.Min(index, group.Panels.Count), pane);
        } else {
            group.Panels.Remove(pane);
        }
    }

    /// <summary>Follows the active document, the language server and the panels of the workspace.</summary>
    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_workspace is not { } workspace) {
            return;
        }

        switch (e.PropertyName) {
            case nameof(WorkspaceViewModel.ActiveDocument):
                ShowActive();
                break;
            case nameof(WorkspaceViewModel.RequestedCaret):
                // Going back or forward arrived at a caret place.
                ShowRequestedCaret();
                break;
            case nameof(WorkspaceViewModel.LanguageClient):
                // A server that came or went: every document is attached to the one there is now.
                AttachLanguageServer();
                break;
            case nameof(WorkspaceViewModel.IsExplorerVisible):
                // The Explorer is the first panel of its group.
                SetPanelShown(EditorSplit, ExplorerPane, workspace.IsExplorerVisible, 0);
                break;
            case nameof(WorkspaceViewModel.IsOutputVisible):
                // The Output is the last panel of its group.
                SetPanelShown(RootSplit, OutputPane, workspace.IsOutputVisible, RootSplit.Panels.Count);
                break;
        }
    }

    /// <summary>Gives an opened document its editor, and takes a closed document's away.</summary>
    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is not null) {
            foreach (DocumentViewModel document in e.OldItems) {
                RemoveEditor(document);
            }
        }

        if (e.NewItems is not null) {
            foreach (DocumentViewModel document in e.NewItems) {
                AddEditor(document);
            }
        }

        ShowActive();
    }

    /// <summary>Scrolls the Output to its newest line.</summary>
    private void OnOutputChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        // The newest line is the one to read.
        OutputScroll.ScrollToEnd();
    }

    /// <summary>Opens the file of the Explorer row that was chosen; a folder only opens and closes.</summary>
    private void OnItemInvoked(object? sender, TreeViewItemEventArgs e)
    {
        if (e.Item is ExplorerNode node) {
            _workspace?.OpenNodeCommand.Execute(node);
        }
    }

    /// <summary>Opens the first level of a workspace whose files just arrived in the Explorer.</summary>
    private void OnRootsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not null) {
            foreach (ExplorerNode root in e.NewItems) {
                OpenFirstLevel(root);
            }
        }
    }

    /// <summary>
    /// Opens <paramref name="root" /> so its first level of files and folders shows at once; the folders below it
    /// stay closed. The tree opens it without animation: this is the start of the project, not a click.
    /// </summary>
    private void OpenFirstLevel(ExplorerNode root)
    {
        ExplorerTree.Expand(root, animate: false);
    }

    /// <summary>Opens every folder of the Explorer at once.</summary>
    private void OnExpandAllClick(object? sender, RoutedEventArgs e)
    {
        ExplorerTree.ExpandAll();
    }

    /// <summary>Closes every folder of the Explorer at once.</summary>
    private void OnCollapseAllClick(object? sender, RoutedEventArgs e)
    {
        ExplorerTree.CollapseAll();
    }

    /// <summary>Opens an editor for <paramref name="document" /> that writes into it, and attaches the language server when there is one.</summary>
    private void AddEditor(DocumentViewModel document)
    {
        var editor = new CodeEditor {
            LanguageId = document.LanguageId,
            ShowMinimap = false,
            SmoothScrolling = true,
            // The language server colors types, methods and the rest over the plain syntax colors.
            SemanticHighlighting = true,
            Text = document.Text,
            IsReadOnly = document.IsReadOnly,
            // The pointer and key handlers find the document by their editor.
            Tag = document
        };
        ApplyFont(editor);
        // What the person types goes into the document, which knows whether that differs from the file.
        editor.TextChanged += (_, _) => document.Text = editor.Text;
        // Where the caret moves is told to the navigation history, which going back and forward go through.
        editor.CursorPositionChanged += (_, e) => OnEditorCursorPositionChanged(document, e);
        // Ctrl+click and F12 jump to where the symbol under the cursor is defined. The editor's own jump cannot
        // open another file, so this one reads the cursor it placed and asks the language server itself.
        editor.AddHandler(InputElement.PointerPressedEvent, OnEditorPointerPressed, RoutingStrategies.Tunnel,
            handledEventsToo: true);
        editor.AddHandler(InputElement.PointerReleasedEvent, OnEditorPointerReleased, RoutingStrategies.Tunnel,
            handledEventsToo: true);
        editor.AddHandler(InputElement.KeyDownEvent, OnEditorKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        editor.AddHandler(InputElement.KeyUpEvent, OnEditorKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        editor.AddHandler(InputElement.PointerMovedEvent, OnEditorPointerMoved, RoutingStrategies.Tunnel,
            handledEventsToo: true);
        editor.LayoutUpdated += OnEditorLayoutUpdated;

        // The editor with the inline error layer over it, in one grid; the active document's grid is the shown one.
        var layer = new InlineDiagnosticsLayer();
        var host = new Grid { IsVisible = false };
        host.Children.Add(editor);
        host.Children.Add(layer);
        Editors.Children.Add(host);
        _editors[document] = editor;
        _hosts[document] = host;
        layer.Attach(editor, document);
        AttachLanguageServer(document);
    }

    /// <summary>Gives every open editor the typeface the Settings page chose.</summary>
    private void ApplyFonts()
    {
        foreach (CodeEditor editor in _editors.Values) {
            ApplyFont(editor);
        }
    }

    /// <summary>
    /// Draws <paramref name="editor" /> with the settings' font: the weight is a property of its own (the editor's
    /// typeface follows it); an empty size falls back to the theme's code size.
    /// </summary>
    private static void ApplyFont(CodeEditor editor)
    {
        AppSettings settings = AppSettings.Current;
        editor.FontFamily = EditorTypography.FamilyFor(settings.EditorFontFamily);
        editor.FontWeight = EditorTypography.WeightFor(settings.EditorFontWeight);
        if (settings.EditorFontSize is { } size) {
            editor.FontSize = size;
        } else {
            editor.ClearValue(TextElement.FontSizeProperty);
        }
    }

    /// <summary>Closes the editor of <paramref name="document" />; the language server is told first.</summary>
    private void RemoveEditor(DocumentViewModel document)
    {
        if (_attachments.Remove(document, out IDisposable? attachment)) {
            attachment.Dispose();
        }

        if (_hosts.Remove(document, out Grid? host)) {
            Editors.Children.Remove(host);
            if (host.Children.OfType<InlineDiagnosticsLayer>().FirstOrDefault() is { } layer) {
                layer.Detach();
            }
        }

        _editors.Remove(document);
    }

    /// <summary>Shows the active document's editor; the others stay in the tree, with their undo history.</summary>
    private void ShowActive()
    {
        foreach (var (document, host) in _hosts) {
            bool isActive = ReferenceEquals(document, _workspace?.ActiveDocument);
            host.IsVisible = isActive;
            // The keyboard goes to the shown editor: F12 and typing land where the person is looking.
            if (isActive && host.Children.OfType<CodeEditor>().FirstOrDefault() is { } editor) {
                editor.Focus();
                // The document's place in the navigation history is where its caret is (an editor that has no view
                // yet has no caret place to tell: the first move of its caret tells it).
                if (_workspace is { } workspace && editor.GetPosition() is { } position) {
                    workspace.NoteCaret(document, position.LineNumber, position.Column);
                }
            }
        }
    }

    /// <summary>Attaches every open C# document to the language server there is now, or to none when the server went away.</summary>
    private void AttachLanguageServer()
    {
        // A server that went away takes its features with it: the documents are closed on its side.
        foreach (IDisposable attachment in _attachments.Values) {
            attachment.Dispose();
        }

        _attachments.Clear();
        if (_workspace is not null) {
            foreach (DocumentViewModel document in _workspace.Documents) {
                AttachLanguageServer(document);
            }
        }
    }

    /// <summary>Attaches <paramref name="document" /> to the running language server, once, when it is C#.</summary>
    private void AttachLanguageServer(DocumentViewModel document)
    {
        // The server serves C# only, and only while its session runs.
        if (document.IsCSharp && !_attachments.ContainsKey(document) && _editors.TryGetValue(document, out CodeEditor? editor) &&
            _workspace?.LanguageClient is { IsRunning: true } client) {
            _attachments[document] = editor.AttachLanguageClient(client, document.Uri, "csharp");
        }
    }

    /// <summary>Watches for the press of a Ctrl+click: its jump goes when the matching release comes.</summary>
    private void OnEditorPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _jumpPending = null;
        if (sender is CodeEditor editor && editor.Tag is DocumentViewModel document &&
            e.KeyModifiers.HasFlag(KeyModifiers.Control) &&
            e.GetCurrentPoint(editor).Properties.IsLeftButtonPressed) {
            _jumpPending = document;
            _jumpPressAt = e.GetPosition(editor);
        }
    }

    /// <summary>
    /// Makes the jump a Ctrl+press started (a pointer that traveled was a selection instead), once the editor has
    /// put its cursor where the press landed.
    /// </summary>
    private void OnEditorPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_jumpPending is not { } document || sender is not CodeEditor editor) {
            return;
        }

        _jumpPending = null;
        Point released = e.GetPosition(editor);
        if (Math.Abs(released.X - _jumpPressAt.X) > ClickSlop || Math.Abs(released.Y - _jumpPressAt.Y) > ClickSlop) {
            return;
        }

        Dispatcher.UIThread.Post(() => _ = JumpFromCursorAsync(document));
    }

    /// <summary>Makes the jump of F12: to where the symbol under the cursor is defined.</summary>
    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F12 && sender is CodeEditor editor && editor.Tag is DocumentViewModel document) {
            e.Handled = true;
            _ = JumpFromCursorAsync(document);
        }
    }

    /// <summary>Ends the Ctrl+click gesture when its key goes: the hover card takes its pointer back.</summary>
    private void OnEditorKeyUp(object? sender, KeyEventArgs e)
    {
        if (sender is CodeEditor editor && e.Key is Key.LeftCtrl or Key.RightCtrl) {
            _gestureHeld = false;
            SetHoverClickThrough(editor, false);
        }
    }

    /// <summary>Follows the Ctrl key over an editor: the hover card stands clear of the pointer while it is held.</summary>
    private void OnEditorPointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is CodeEditor editor) {
            _gestureHeld = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            SetHoverClickThrough(editor, _gestureHeld);
        }
    }

    /// <summary>
    /// Applies the gesture state after a layout: the hover card is made when the hover opens, which can be after the
    /// mouse has stopped.
    /// </summary>
    private void OnEditorLayoutUpdated(object? sender, EventArgs e)
    {
        if (sender is CodeEditor editor) {
            SetHoverClickThrough(editor, _gestureHeld);
        }
    }

    /// <summary>
    /// Makes the editor's hover card let the pointer through to the code, or gives the card its pointer back. The
    /// card draws just above the symbol's line and touches its row, so with the card's pointer in the way the
    /// go-to-definition gesture read the mouse as "not over the code" and dropped its underline and hand on every
    /// move: the cursor flickered between the gesture's hand and the normal one while the mouse crossed the card.
    /// Click-through keeps the pointer on the code, and lets the press through to the jump as well.
    /// </summary>
    private static void SetHoverClickThrough(CodeEditor editor, bool clickThrough)
    {
        // The card is the editor's hover widget; its type is internal to the editor package and its name is the only
        // handle the app has on it.
        foreach (Control card in editor.GetVisualDescendants().OfType<Control>()
                     .Where(control => control.GetType().Name == "CodeEditorHoverSurface")) {
            card.IsHitTestVisible = !clickThrough;
        }
    }

    /// <summary>
    /// Keeps the navigation history up with the caret of the document shown: that place is what going back to the
    /// document returns to. A place the workspace asked for (a jump, going back or forward) is where the history
    /// already is, and changes nothing there.
    /// </summary>
    private void OnEditorCursorPositionChanged(DocumentViewModel document, CodeEditorCursorPositionChangedEventArgs e)
    {
        if (_workspace is { } workspace && ReferenceEquals(workspace.ActiveDocument, document)) {
            workspace.NoteCaret(document, e.Position.LineNumber, e.Position.Column);
        }
    }

    /// <summary>Goes to where the symbol under <paramref name="document" />'s cursor is defined.</summary>
    private async Task JumpFromCursorAsync(DocumentViewModel document)
    {
        if (_workspace is not { } workspace || !_editors.TryGetValue(document, out CodeEditor? editor) ||
            editor.GetPosition() is not { } position) {
            return;
        }

        if (await workspace.FindJumpTargetAsync(document, position.LineNumber, position.Column) is { } target) {
            await JumpToAsync(target);
        }
    }

    /// <summary>
    /// Shows a jump's target: the workspace opens its document and puts the target among the places of its
    /// navigation history (the place the jump started from stays where it was), then the caret goes to the target.
    /// </summary>
    private async Task JumpToAsync(NavigationTarget target)
    {
        if (_workspace is not { } workspace || await workspace.OpenJumpTargetAsync(target) is not { } document ||
            !_editors.TryGetValue(document, out CodeEditor? editor)) {
            return;
        }

        ShowCaret(editor, new TextPosition(target.Line, target.Column));
    }

    /// <summary>Shows the caret place that going back or forward arrived at.</summary>
    private void ShowRequestedCaret()
    {
        if (_workspace?.RequestedCaret is { } request && _editors.TryGetValue(request.Document, out CodeEditor? editor)) {
            ShowCaret(editor, new TextPosition(request.Line, request.Column));
        }
    }

    /// <summary>
    /// Puts the editor's cursor on <paramref name="at" /> and shows the line around it, now and once more after the
    /// next layout: an editor that just opened shows its first frame after the call, and an early position is lost
    /// with it.
    /// </summary>
    private static void ShowCaret(CodeEditor editor, TextPosition at)
    {
        ShowPosition(editor, at);
        Dispatcher.UIThread.Post(() => ShowPosition(editor, at), DispatcherPriority.Loaded);
    }

    /// <summary>Puts the editor's cursor on a place and shows the line around it.</summary>
    private static void ShowPosition(CodeEditor editor, TextPosition at)
    {
        editor.SetPosition(at, "api");
        editor.RevealPositionInCenter(at);
        editor.Focus();
    }
}
