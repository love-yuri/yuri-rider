using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using Yuri.Rider.Editor;
using Yuri.Rider.Editor.Engine;
using Yuri.Rider.Editor.Lsp;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.ViewModels;
// The vendored tree (Controls/TreeView.cs) raises its own event-args type.
using TreeViewItemEventArgs = Yuri.Rider.Controls.TreeViewItemEventArgs;

namespace Yuri.Rider.Views;

/// <summary>
/// The workspace of the open project: the file tree, the documents' tabs, their editors and the status bar. The view
/// model holds the state; this view holds the editors, one per document, because an editor is a control: it keeps the
/// document's undo history, and the language server is attached to it.
/// </summary>
public partial class WorkspaceView : UserControl {
    /// <summary>
    /// What the editor says moved its caret when Back or Forward put it somewhere (<see cref="WorkspaceViewModel.History" />
    /// of the workspace): the place is where the person went, not one to remember again.
    /// </summary>
    private const string HistorySource = "navigate";

    /// <summary>The editor of each open document.</summary>
    private readonly Dictionary<DocumentViewModel, CodeEditor> _editors = [];

    /// <summary>What attaches each open C# document to the language server; disposed when the document or the server goes.</summary>
    private readonly Dictionary<DocumentViewModel, IDisposable> _attachments = [];

    /// <summary>The workspace shown; null while none is the data context.</summary>
    private WorkspaceViewModel? _workspace;

    /// <summary>Loads the view; it follows the workspace MainView gives it as its data context.</summary>
    public WorkspaceView() {
        InitializeComponent();
        // MainView gives the view the open workspace as its data context.
        DataContextChanged += (_, _) => Watch(DataContext as WorkspaceViewModel);
        // After the tabs took Enter themselves (they select the tab that has the focus).
        Tabs.AddHandler(KeyDownEvent, OnTabsKeyDown, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
    }

    /// <summary>Shows the workspace that became the data context: the editors of its documents, the active one, and the language server.</summary>
    private void Watch(WorkspaceViewModel? workspace) {
        if (ReferenceEquals(workspace, _workspace)) {
            return;
        }

        if (_workspace is not null) {
            _workspace.Documents.CollectionChanged -= OnDocumentsChanged;
            _workspace.Roots.CollectionChanged -= OnRootsChanged;
            _workspace.PropertyChanged -= OnWorkspacePropertyChanged;
            _workspace.LocationRequested -= OnLocationRequested;
        }

        TakeLanguageServerOff();
        // An editor that leaves the tree releases what it holds by itself.
        foreach (CodeEditor editor in _editors.Values) {
            Editors.Children.Remove(editor);
        }

        _editors.Clear();
        _workspace = workspace;
        if (_workspace is null) {
            return;
        }

        _workspace.Documents.CollectionChanged += OnDocumentsChanged;
        _workspace.Roots.CollectionChanged += OnRootsChanged;
        _workspace.PropertyChanged += OnWorkspacePropertyChanged;
        _workspace.LocationRequested += OnLocationRequested;
        foreach (DocumentViewModel document in _workspace.Documents) {
            AddEditor(document);
        }

        // A workspace whose files arrived before this view saw it.
        foreach (ExplorerNode root in _workspace.Roots) {
            ExplorerTree.Expand(root, animate: false);
        }

        ShowActive();
        AttachLanguageServer();
    }

    /// <summary>Follows the active document and the language server of the workspace.</summary>
    private void OnWorkspacePropertyChanged(object? sender, PropertyChangedEventArgs e) {
        switch (e.PropertyName) {
            case nameof(WorkspaceViewModel.ActiveDocument):
                // Another document is shown: where the caret was in the one before is remembered for Back.
                _workspace?.History.Flush();
                ShowActive();
                break;
            case nameof(WorkspaceViewModel.LanguageClient):
                // A server that came or went: every document is attached to the one there is now.
                AttachLanguageServer();
                break;
        }
    }

    /// <summary>Gives an opened document its editor, and takes a closed document's away.</summary>
    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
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

    /// <summary>Opens the first level of the tree whose root just arrived, without animation: this is the start of the project.</summary>
    private void OnRootsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        if (e.NewItems is not null) {
            foreach (ExplorerNode root in e.NewItems) {
                ExplorerTree.Expand(root, animate: false);
            }
        }
    }

    /// <summary>Opens the file of the tree row that was chosen; a folder only opens and closes.</summary>
    private void OnItemInvoked(object? sender, TreeViewItemEventArgs e) {
        if (e.Item is ExplorerNode node) {
            _workspace?.OpenNodeCommand.Execute(node);
        }
    }

    /// <summary>Opens every folder of the tree at once.</summary>
    private void OnExpandAllClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) {
        ExplorerTree.ExpandAll();
    }

    /// <summary>Closes every folder of the tree at once but the root: what lies under the project stays in sight, as in Rider.</summary>
    private void OnCollapseAllClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) {
        ExplorerTree.CollapseAll();
    }

    /// <summary>Opens an editor for <paramref name="document" /> that writes into it, and attaches the language server when there is one.</summary>
    private void AddEditor(DocumentViewModel document) {
        var editor = new CodeEditor {
            LanguageId = document.LanguageId,
            ShowMinimap = false,
            SmoothScrolling = true,
            // The language server colors types, methods and the rest over the plain syntax colors.
            SemanticHighlighting = true,
            // Code decompiled from an assembly is looked at (highlighted, navigated), not changed.
            IsReadOnly = document.IsDecompiled,
            Text = document.Text
        };
        // What the person types goes into the document, which knows whether that differs from the file.
        editor.TextChanged += (_, _) => document.Text = editor.Text;
        // The status bar says where the caret of the document shown is, and where the caret comes to rest is remembered
        // for Back and Forward (the history of the workspace). Only the document shown: the person cannot move the caret
        // in another, where it only moves as a program puts it somewhere.
        editor.CursorPositionChanged += (_, e) => {
            WorkspaceViewModel? workspace = _workspace;
            if (workspace is null || !ReferenceEquals(workspace.ActiveDocument, document)) {
                return;
            }

            ShowCaret(e.Position.LineNumber, e.Position.Column);
            if (e.Source == "gotoDefinition") {
                // The person jumped from where the caret was: that place is kept before the one it jumped to.
                workspace.History.Flush();
            }

            if (e.Source != HistorySource) {
                workspace.History.Note(new NavigationLocation(document.FullPath, e.Position.LineNumber, e.Position.Column));
            }
        };
        // The editor does not announce where its caret starts: the status bar reads it once the editor is laid out,
        // and a document that was opened is a place the person went to.
        bool caretShown = false;
        editor.LayoutUpdated += (_, _) => {
            if (!caretShown && editor.GetPosition() is { } position) {
                caretShown = true;
                if (ReferenceEquals(_workspace?.ActiveDocument, document)) {
                    ShowCaret(position.LineNumber, position.Column);
                }

                _workspace?.History.Note(new NavigationLocation(document.FullPath, position.LineNumber, position.Column));
            }
        };
        Editors.Children.Add(editor);
        // Go to definition in another file (Ctrl+click, F12): the workspace opens that file at what was found.
        editor.OpenLocationRequested += OnOpenLocationRequested;
        _editors[document] = editor;
        AttachLanguageServer(document);
    }

    /// <summary>
    /// Go to definition led to another file: the workspace opens it, the caret is put at what the language server
    /// named, then the document is shown with the range in the middle of the editor.
    /// </summary>
    private async void OnOpenLocationRequested(object? sender, CodeEditorLocationEventArgs e) {
        WorkspaceViewModel? workspace = _workspace;
        if (workspace is null || !e.Uri.IsFile) {
            return;
        }

        // The person jumped from where the caret was: that place is kept before the one it jumped to.
        workspace.History.Flush();
        string path = System.IO.Path.GetFullPath(e.Uri.LocalPath);
        // The caret is placed before the document is shown, which notes where its caret is: there it would be where it
        // was left in that document (its top, when the person only read it), not where the person goes.
        DocumentViewModel? document = await workspace.OpenFileAsync(path, show: false);
        // The document is open now, or the workspace could not open it (the editor asked all the same).
        if (!ReferenceEquals(workspace, _workspace) || document is null || !_editors.TryGetValue(document, out CodeEditor? editor)) {
            return;
        }

        editor.SetSelection(new TextSelection(e.Range.StartLineNumber, e.Range.StartColumn, e.Range.EndLineNumber, e.Range.EndColumn), "gotoDefinition");
        editor.RevealRangeInCenter(e.Range);
        workspace.ActiveDocument = document;
        editor.Focus();
    }

    /// <summary>Back or Forward (<see cref="HistorySource" />): the editor of the document puts its caret where the person was, in the middle of the view.</summary>
    private void OnLocationRequested(object? sender, NavigationLocation location) {
        if (_workspace?.FindDocument(location.DocumentPath) is { } document && _editors.TryGetValue(document, out CodeEditor? editor)) {
            editor.SetSelection(new TextSelection(location.Line, location.Column, location.Line, location.Column), HistorySource);
            editor.RevealRangeInCenter(new TextRange(location.Line, location.Column, location.Line, location.Column));
            editor.Focus();
        }
    }

    /// <summary>Closes the editor of <paramref name="document" />; the language server is told first.</summary>
    private void RemoveEditor(DocumentViewModel document) {
        if (_attachments.Remove(document, out IDisposable? attachment)) {
            attachment.Dispose();
        }

        if (_editors.Remove(document, out CodeEditor? editor)) {
            Editors.Children.Remove(editor);
        }
    }

    /// <summary>
    /// Enter on a tab: the editor of the document shown takes the keyboard focus back (the arrow keys leave it in the
    /// strip, see <see cref="ShowActive" />).
    /// </summary>
    private void OnTabsKeyDown(object? sender, KeyEventArgs e) {
        if (e.Key == Key.Enter && _workspace?.ActiveDocument is { } document &&
            _editors.TryGetValue(document, out CodeEditor? editor) && editor.IsAttachedToVisualTree()) {
            e.Handled = true;
            editor.Focus();
        }
    }

    /// <summary>Shows the active document's editor; the others stay in the tree, with their undo history.</summary>
    private void ShowActive() {
        foreach (var (document, editor) in _editors) {
            bool isActive = ReferenceEquals(document, _workspace?.ActiveDocument);
            editor.IsVisible = isActive;
            // The keyboard goes to the shown editor: typing lands where the person is looking. Not while they walk the
            // tabs with the arrow keys: the focus stays in the strip until Enter or a click.
            if (isActive) {
                if (editor.IsAttachedToVisualTree() && !Tabs.KeepsKeyboardFocus) {
                    editor.Focus();
                }

                if (editor.GetPosition() is { } position) {
                    ShowCaret(position.LineNumber, position.Column);
                    // Where the caret is in the document that is shown: a place the person went to.
                    _workspace?.History.Note(new NavigationLocation(document.FullPath, position.LineNumber, position.Column));
                }
            }
        }

        if (_workspace?.ActiveDocument is null) {
            CaretText.Text = "";
        }
    }

    /// <summary>Says in the status bar that the caret is at <paramref name="line" />, <paramref name="column" /> (counting from 1).</summary>
    private void ShowCaret(int line, int column) {
        CaretText.Text = AppText.Get(AppTextKind.CaretPosition, line, column);
    }

    /// <summary>Attaches every open C# document to the language server there is now, or to none when the server went away.</summary>
    private void AttachLanguageServer() {
        // A server that went away takes its features with it: the documents are closed on its side.
        TakeLanguageServerOff();
        if (_workspace is not null) {
            foreach (DocumentViewModel document in _workspace.Documents) {
                AttachLanguageServer(document);
            }
        }
    }

    /// <summary>Attaches <paramref name="document" /> to the running language server, once, when it is C#.</summary>
    private void AttachLanguageServer(DocumentViewModel document) {
        // The server serves C# only, and only while its session runs.
        if (document.IsCSharp && !_attachments.ContainsKey(document) && _editors.TryGetValue(document, out CodeEditor? editor) &&
            _workspace?.LanguageClient is { IsRunning: true } client) {
            _attachments[document] = editor.AttachLanguageClient(client, document.Uri, "csharp");
        }
    }

    /// <summary>Closes every document on the side of the language server, and takes its features from the editors.</summary>
    private void TakeLanguageServerOff() {
        foreach (IDisposable attachment in _attachments.Values) {
            attachment.Dispose();
        }

        _attachments.Clear();
    }
}
