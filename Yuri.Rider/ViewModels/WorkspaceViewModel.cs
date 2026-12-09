using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Lsp;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Services;
using Yuri.Rider.Settings;
using TKCode.Arc.Editor.Lsp;
using TKCode.Arc.Localization;

namespace Yuri.Rider.ViewModels;

/// <summary>What the C# language server of a workspace is doing.</summary>
public enum LanguageServerState {
    /// <summary>The server has not been looked for yet.</summary>
    NotStarted,

    /// <summary>The server is starting and loading the solution.</summary>
    Starting,

    /// <summary>The server answers: completion, diagnostics and the rest work in the open C# files.</summary>
    Running,

    /// <summary>There was no language server to start.</summary>
    Missing,

    /// <summary>The server could not start, or it exited.</summary>
    Exited
}

/// <summary>
/// An open project: its files in the Explorer, the documents open in the editor, the C# language server that
/// serves them, and the navigation history of the editor (what going back and forward goes through).
/// </summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IAsyncDisposable {
    /// <summary>The most lines the Output keeps.</summary>
    private const int MaxOutputLines = 2000;

    /// <summary>The most places the editor's navigation history keeps; when it is full, the oldest place leaves.</summary>
    private const int MaxHistoryEntries = 200;

    /// <summary>
    /// How far the caret can move, in lines, and still be the same place of the navigation history: a move of this
    /// many lines or fewer stays in the current place, a longer one is a place of its own.
    /// </summary>
    private const int SamePlaceLines = 5;

    /// <summary>How long typing has to stop before an open document saves itself (the Settings page's auto save).</summary>
    private static readonly TimeSpan AutoSaveDelay = TimeSpan.FromSeconds(1);

    private readonly IWorkspaceDialogs _dialogs;
    private CSharpLanguageServer? _server;

    /// <summary>What stops each document's pending automatic save; typing again restarts the wait.</summary>
    private readonly Dictionary<DocumentViewModel, CancellationTokenSource> _autoSaveWaits = [];

    /// <summary>The places the editor went through, oldest first: what going back and forward goes through.</summary>
    private readonly List<HistoryEntry> _history = [];

    /// <summary>The navigation history's current place, as the number of its entry in the history; -1 while there is none.</summary>
    private int _historyIndex = -1;

    /// <summary>
    /// Whether the navigation history itself is changing the active document (going back or forward, a jump, the
    /// document next to one that closed): it records where that goes by itself, so it is not a new place.
    /// </summary>
    private bool _historyMoves;

    /// <summary>Whether the workspace was disposed of; a server still starting then is stopped once it has.</summary>
    private bool _disposed;

    /// <summary>
    /// The reading of each Explorer view's tree: while it goes on, and its result once it is done, so that two asks
    /// for a view share one reading.
    /// </summary>
    private readonly Dictionary<ExplorerViewKind, Task<ExplorerNode>> _trees = [];

    /// <summary>
    /// Whether the Explorer shows a tree already. Until then a change of view is not followed here:
    /// <see cref="LoadAsync" /> reads the tree of the view the project opens with.
    /// </summary>
    private bool _explorerShown;

    private WorkspaceViewModel(CodeProject project, IWorkspaceDialogs dialogs)
    {
        Project = project;
        _dialogs = dialogs;
        SolutionFile = project.SolutionFile ?? project.FindSolution();
        // A folder that has no solution has nothing for the solution view to show.
        if (SolutionFile is null) {
            ExplorerView = ExplorerViewKind.Files;
        }

        Documents.CollectionChanged += OnDocumentsChanged;
        // The texts of the status bar and the alert are read in the current language: read them again when it changes.
        ArcLanguage.Changed += OnLanguageChanged;
        Log(AppLangResources.Get(AppLangResourceKind.OutputReady));
    }

    /// <summary>The project: where its files are and which solution the language server loads.</summary>
    public CodeProject Project { get; }

    /// <summary>The project's name.</summary>
    public string Name => Project.Name;

    /// <summary>
    /// The solution whose projects the Explorer's solution view shows (a .sln, a .slnx, or a project file): the file
    /// the project was opened by, or the first one in its root folder. Null for a folder that has none, whose
    /// Explorer has the file view alone.
    /// </summary>
    public string? SolutionFile { get; }

    /// <summary>Whether the Explorer has a solution whose projects it can show: its view switch is there only then.</summary>
    public bool HasSolution => SolutionFile is not null;

    /// <summary>The root of the Explorer: the one node that holds the tree of the view it shows (<see cref="ExplorerView" />).</summary>
    public ObservableCollection<ExplorerNode> Roots { get; } = [];

    /// <summary>The documents open in the editor.</summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = [];

    /// <summary>The lines of the Output panel, oldest first.</summary>
    public ObservableCollection<string> Output { get; } = [];

    /// <summary>Whether a document is open.</summary>
    public bool HasDocuments => Documents.Count > 0;

    /// <summary>Whether a document has unsaved changes.</summary>
    public bool HasDirtyDocuments => Documents.Any(document => document.IsDirty);

    /// <summary>Whether the language server is not running and will not start again by itself.</summary>
    public bool IsServerUnavailable => ServerState is LanguageServerState.Missing or LanguageServerState.Exited;

    /// <summary>Why there is no language server, while there is none.</summary>
    public string ServerProblem => AppLangResources.Get(ServerState == LanguageServerState.Missing
        ? AppLangResourceKind.LanguageServerMissing
        : AppLangResourceKind.LanguageServerExited);

    /// <summary>What the status bar says of the language server; empty when there is nothing to say.</summary>
    public string StatusText => ServerState switch {
        LanguageServerState.Starting => AppLangResources.Get(AppLangResourceKind.LanguageServerStarting),
        LanguageServerState.Running => string.Format(AppLangResources.Get(AppLangResourceKind.LanguageServerRunning),
            _server?.DisplayName, _server?.Client.ServerVersion ?? "").TrimEnd(),
        _ => ""
    };

    /// <summary>The file or folder chosen in the Explorer.</summary>
    [ObservableProperty]
    public partial ExplorerNode? SelectedNode { get; set; }

    /// <summary>The document whose editor is shown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial DocumentViewModel? ActiveDocument { get; set; }

    /// <summary>What the language server is doing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    [NotifyPropertyChangedFor(nameof(IsServerUnavailable))]
    [NotifyPropertyChangedFor(nameof(ServerProblem))]
    public partial LanguageServerState ServerState { get; private set; }

    /// <summary>The client of the running language server, for the editors of the open C# files; null while none runs.</summary>
    [ObservableProperty]
    public partial LanguageClient? LanguageClient { get; private set; }

    /// <summary>Whether the Explorer panel is shown; the View menu's check follows it.</summary>
    [ObservableProperty]
    public partial bool IsExplorerVisible { get; set; } = true;

    /// <summary>What the Explorer shows: the projects of the solution, or every file of the root folder.</summary>
    [ObservableProperty]
    public partial ExplorerViewKind ExplorerView { get; set; } = ExplorerViewKind.Solution;

    /// <summary>Whether the Output panel is shown.</summary>
    [ObservableProperty]
    public partial bool IsOutputVisible { get; set; }

    /// <summary>Whether the editor's navigation history has a place to go back to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NavigateBackCommand))]
    public partial bool CanGoBack { get; private set; }

    /// <summary>Whether the editor's navigation history has a place to go forward to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NavigateForwardCommand))]
    public partial bool CanGoForward { get; private set; }

    /// <summary>
    /// Where going back or forward arrived, for the editor of that document to show the caret at; null before the
    /// first time.
    /// </summary>
    [ObservableProperty]
    public partial CaretRequest? RequestedCaret { get; private set; }

    /// <summary>
    /// Opens <paramref name="project" />: its files are read for the Explorer and its language server is started.
    /// </summary>
    /// <param name="project">The project to open.</param>
    /// <param name="dialogs">The pickers and questions of its window.</param>
    /// <param name="languageServer">The language server the Settings page names, or null for the one found on the system.</param>
    public static async Task<WorkspaceViewModel> OpenAsync(CodeProject project, IWorkspaceDialogs dialogs, string? languageServer)
    {
        var workspace = new WorkspaceViewModel(project, dialogs);
        await workspace.LoadAsync(languageServer);
        return workspace;
    }

    /// <summary>Reads the Explorer's tree for the view the project opens with, then starts the language server.</summary>
    private async Task LoadAsync(string? languageServer)
    {
        await ShowExplorerViewAsync(ExplorerView);
        _explorerShown = true;
        await StartLanguageServerAsync(languageServer);
    }

    /// <summary>
    /// Shows <paramref name="view" /> in the Explorer: its tree is read away from the UI thread the first time it is
    /// asked for, and kept from then on. A view that was left while its tree was still being read does not come back
    /// on its own when the reading ends.
    /// </summary>
    /// <param name="view">The view to show.</param>
    private async Task ShowExplorerViewAsync(ExplorerViewKind view)
    {
        // Reading a large project takes a moment: its tree is read away from the UI thread.
        if (!_trees.TryGetValue(view, out Task<ExplorerNode>? tree)) {
            _trees[view] = tree = Task.Run(() => ReadExplorerView(view));
        }

        ExplorerNode root = await tree;
        if (ExplorerView != view) {
            return;
        }

        // The tree of the view that was shown gives way to the new one's root.
        if (Roots.Count == 0) {
            Roots.Add(root);
        } else {
            Roots[0] = root;
        }
    }

    /// <summary>The Explorer's tree of <paramref name="view" />: the projects of the solution, or every file of the root folder.</summary>
    private ExplorerNode ReadExplorerView(ExplorerViewKind view)
    {
        return view == ExplorerViewKind.Solution && SolutionFile is { } solution
            ? ExplorerNode.LoadSolution(solution)
            : ExplorerNode.Load(Project.RootDirectory);
    }

    /// <summary>Starts the language server the Settings page names, or the one found on the system; one that cannot start is reported in the Output and the status.</summary>
    private async Task StartLanguageServerAsync(string? setting)
    {
        if (CSharpLanguageServerLocator.Locate(setting) is not { } command) {
            Log(AppLangResources.Get(AppLangResourceKind.LanguageServerMissing));
            ServerState = LanguageServerState.Missing;
            return;
        }

        ServerState = LanguageServerState.Starting;
        Log(AppLangResources.Get(AppLangResourceKind.LanguageServerStarting));
        try {
            _server = await CSharpLanguageServer.StartAsync(command, Project, Log);
        } catch (Exception e) when (e is not OperationCanceledException) {
            // A server that cannot start (not found, an old runtime) is reported with the reason and left at that;
            // the start already stopped whatever it began.
            Log($"{command.DisplayName}: {e.Message}");
            ServerState = LanguageServerState.Exited;
            return;
        }

        // The project may have closed while the server started: then it stops at once.
        if (_disposed) {
            await _server.DisposeAsync();
            _server = null;
            return;
        }

        _server.Exited += OnServerExited;
        _server.Channel.DiagnosticsChanged += OnDiagnosticsChanged;
        LanguageClient = _server.Client;
        ServerState = LanguageServerState.Running;
    }

    /// <summary>Keeps the problems the server publishes in the document they are about; the inline error layer draws them.</summary>
    private void OnDiagnosticsChanged(Uri uri, IReadOnlyList<EditorDiagnostic> diagnostics)
    {
        void Apply()
        {
            if (Documents.FirstOrDefault(document => document.Uri == uri) is { } document) {
                document.Diagnostics = diagnostics;
            }
        }

        // The channel raises this on the session's read thread.
        if (Dispatcher.UIThread.CheckAccess()) {
            Apply();
        } else {
            Dispatcher.UIThread.Post(Apply);
        }
    }

    /// <summary>Takes the server that went away off the workspace: the open documents lose its features.</summary>
    private void OnServerExited()
    {
        if (_server is { } server) {
            server.Channel.DiagnosticsChanged -= OnDiagnosticsChanged;
        }

        LanguageClient = null;
        ServerState = LanguageServerState.Exited;
        foreach (DocumentViewModel document in Documents) {
            document.Diagnostics = [];
        }

        Log(AppLangResources.Get(AppLangResourceKind.LanguageServerExited));
        // Why it went is what it wrote last on its error stream.
        if (_server?.RecentOutput is { Length: > 0 } output) {
            Log(output);
        }
    }

    /// <summary>Reads the texts of the status bar and the alert again in the new language.</summary>
    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ServerProblem));
    }

    /// <summary>Watches the documents that open and close: each one's changes can save it on their own.</summary>
    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasDocuments));
        if (e.OldItems is not null) {
            var closed = new List<DocumentViewModel>();
            foreach (DocumentViewModel document in e.OldItems) {
                document.PropertyChanged -= OnDocumentChanged;
                StopAutoSave(document);
                closed.Add(document);
            }

            DropClosed(closed);
        }

        if (e.NewItems is not null) {
            foreach (DocumentViewModel document in e.NewItems) {
                document.PropertyChanged += OnDocumentChanged;
            }
        }
    }

    /// <summary>Restarts the automatic save of a document whose text changed, when the Settings page says so.</summary>
    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(DocumentViewModel.Text) || sender is not DocumentViewModel document ||
            !AppSettings.Current.EditorAutoSave) {
            return;
        }

        StopAutoSave(document);
        var wait = new CancellationTokenSource();
        _autoSaveWaits[document] = wait;
        _ = AutoSaveAsync(document, wait.Token);
    }

    /// <summary>Saves <paramref name="document" /> once typing has stopped for <see cref="AutoSaveDelay" />.</summary>
    private async Task AutoSaveAsync(DocumentViewModel document, CancellationToken token)
    {
        try {
            await Task.Delay(AutoSaveDelay, token);
        } catch (OperationCanceledException) {
            return;
        }

        _autoSaveWaits.Remove(document);
        if (!_disposed && Documents.Contains(document) && document.IsDirty) {
            await SaveDocumentAsync(document);
        }
    }

    /// <summary>Takes the pending automatic save of <paramref name="document" /> back.</summary>
    private void StopAutoSave(DocumentViewModel document)
    {
        if (_autoSaveWaits.Remove(document, out var wait)) {
            wait.Cancel();
            wait.Dispose();
        }
    }

    /// <summary>Shows a file in the editor: in the tab it already has, or in a new one with the file's text.</summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="serverUri">What the language server knows the document by when that is not its file URI (the
    /// <c>csharp:</c> URI of a decompiled library source); null for a file of the project.</param>
    public async Task OpenFileAsync(string fullPath, Uri? serverUri = null)
    {
        // Two decompiled sources can lie in files of one name (two assemblies naming a symbol alike): the tab is the
        // server's URI's as much as the file's.
        if (Documents.FirstOrDefault(document => document.FullPath == fullPath && document.ServerUri == serverUri) is { } open) {
            ActiveDocument = open;
            return;
        }

        if (!SourceFiles.CanEdit(fullPath, out string languageId)) {
            await _dialogs.NotifyAsync(Name, string.Format(AppLangResources.Get(AppLangResourceKind.FileNotEditable),
                System.IO.Path.GetFileName(fullPath)));
            return;
        }

        DocumentViewModel document;
        try {
            document = await DocumentViewModel.ReadAsync(fullPath, languageId, serverUri);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            await NotifyOpenFailedAsync(fullPath, e);
            return;
        }

        Documents.Add(document);
        ActiveDocument = document;
    }

    /// <summary>
    /// Goes to the document of a jump (Ctrl+click, F12): the document is shown, in the tab it has or in a new one,
    /// and the jump's target is a new place at the end of the navigation history, so going back returns to where
    /// the jump started. Null when the document could not be opened.
    /// </summary>
    /// <param name="target">Where the jump goes.</param>
    public async Task<DocumentViewModel?> OpenJumpTargetAsync(NavigationTarget target)
    {
        // The document becoming active is part of the jump, not a place of its own: the jump's target below is.
        _historyMoves = true;
        try {
            if (ActiveDocument is not { } active || active.FullPath != target.FullPath || active.ServerUri != target.ServerUri) {
                await OpenFileAsync(target.FullPath, target.ServerUri);
            }
        } finally {
            _historyMoves = false;
        }

        if (Documents.FirstOrDefault(open => open.FullPath == target.FullPath && open.ServerUri == target.ServerUri) is not { } document) {
            return null;
        }

        Append(new HistoryEntry { Document = document, Line = target.Line, Column = target.Column, HasPosition = true });
        return document;
    }

    /// <summary>Opens the chosen file of the Explorer.</summary>
    [RelayCommand]
    private async Task OpenNodeAsync(ExplorerNode? node)
    {
        if (node is { IsFolder: false }) {
            await OpenFileAsync(node.FullPath);
        }
    }

    /// <summary>Closes a document, after asking what to do with its unsaved changes.</summary>
    [RelayCommand]
    private async Task CloseDocumentAsync(DocumentViewModel? document)
    {
        if (document is null || !Documents.Contains(document)) {
            return;
        }

        int index = Documents.IndexOf(document);
        if (await ResolveUnsavedAsync(document) == UnsavedChangesChoice.Cancel) {
            return;
        }

        // The editor then shows the document next to the one that closed: the tabs' selection moves on to it while
        // the document leaves them (or, with a host that has no tabs, the line below does). That is not a place the
        // person went to: the history goes on from that document's own place.
        _historyMoves = true;
        Documents.Remove(document);
        if (ActiveDocument == document) {
            ActiveDocument = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
        }

        _historyMoves = false;
        ContinueWithActiveDocument();
    }

    /// <summary>Goes back to the place the editor was in before the current one.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void NavigateBack()
    {
        Navigate(-1);
    }

    /// <summary>Goes forward to the place the editor was in before going back from it.</summary>
    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void NavigateForward()
    {
        Navigate(1);
    }

    /// <summary>
    /// Goes to the place next to the current one in the navigation history: its document is shown, and its caret
    /// place is what the editor is asked to show (<see cref="RequestedCaret" />).
    /// </summary>
    /// <param name="step">How many places to move: -1 is back, 1 is forward.</param>
    private void Navigate(int step)
    {
        int target = _historyIndex + step;
        if (target < 0 || target >= _history.Count) {
            return;
        }

        HistoryEntry entry = _history[target];
        _historyMoves = true;
        try {
            // The places of a document that closed leave the history with it, so its document is open.
            if (!ReferenceEquals(ActiveDocument, entry.Document)) {
                ActiveDocument = entry.Document;
            }
        } finally {
            _historyMoves = false;
        }

        _historyIndex = target;
        RequestedCaret = new CaretRequest { Document = entry.Document, Line = entry.Line, Column = entry.Column };
        UpdateNavigationState();
    }

    /// <summary>
    /// Follows the caret of the active document for the navigation history, so that going back to the document
    /// returns to where the caret was when the person left it. A move of <see cref="SamePlaceLines" /> lines or
    /// fewer stays in the current place; a longer one is a place of its own.
    /// </summary>
    /// <param name="document">The document whose caret moved.</param>
    /// <param name="line">The caret's line, counting from 1.</param>
    /// <param name="column">The caret's column, counting from 1.</param>
    public void NoteCaret(DocumentViewModel document, int line, int column)
    {
        // A document that is not the current place's is on its way in: its place was made when it became active.
        if (_historyIndex < 0 || !ReferenceEquals(_history[_historyIndex].Document, document)) {
            return;
        }

        HistoryEntry current = _history[_historyIndex];
        if (current.HasPosition && Math.Abs(current.Line - line) > SamePlaceLines) {
            Append(new HistoryEntry { Document = document, Line = line, Column = column, HasPosition = true });
        } else {
            current.Line = line;
            current.Column = column;
            current.HasPosition = true;
        }
    }

    /// <summary>
    /// Puts a new place at the end of the navigation history and makes it the current one; what lay forward from
    /// the place that was current is dropped.
    /// </summary>
    /// <param name="entry">The new place.</param>
    private void Append(HistoryEntry entry)
    {
        if (_historyIndex >= 0) {
            _history.RemoveRange(_historyIndex + 1, _history.Count - _historyIndex - 1);
        }

        _history.Add(entry);
        _historyIndex = _history.Count - 1;
        // A history that is full lets its oldest place go.
        if (_history.Count > MaxHistoryEntries) {
            _history.RemoveAt(0);
            _historyIndex--;
        }

        UpdateNavigationState();
    }

    /// <summary>
    /// Takes the places of the documents that closed out of the navigation history: going back never brings a
    /// closed document back. The current place stays where it was, unless it was one of those that left: then there
    /// is no current place until <see cref="ContinueWithActiveDocument" /> makes one.
    /// </summary>
    /// <param name="closed">The documents that closed.</param>
    private void DropClosed(IReadOnlyList<DocumentViewModel> closed)
    {
        HistoryEntry? current = _historyIndex >= 0 ? _history[_historyIndex] : null;
        _history.RemoveAll(entry => closed.Contains(entry.Document));
        _historyIndex = current is not null ? _history.IndexOf(current) : -1;
        UpdateNavigationState();
    }

    /// <summary>
    /// Makes the active document the current place of the navigation history after the place that was current left
    /// with its document (it closed, and the editor moved on to the document next to it): the document's last place,
    /// or a new one when it has none. Nothing changes while there is a current place.
    /// </summary>
    private void ContinueWithActiveDocument()
    {
        if (_historyIndex >= 0) {
            return;
        }

        FollowActiveDocument();
        if (_historyIndex < 0 && ActiveDocument is { } active) {
            _history.Add(new HistoryEntry { Document = active });
            _historyIndex = _history.Count - 1;
        }

        UpdateNavigationState();
    }

    /// <summary>Makes the last place of the active document the current one; there is none while the document has no place.</summary>
    private void FollowActiveDocument()
    {
        _historyIndex = -1;
        if (ActiveDocument is { } active) {
            _historyIndex = _history.FindLastIndex(entry => ReferenceEquals(entry.Document, active));
        }
    }

    /// <summary>Reads from the history whether there is a place to go back to, and one to go forward to.</summary>
    private void UpdateNavigationState()
    {
        CanGoBack = _historyIndex > 0;
        CanGoForward = _historyIndex >= 0 && _historyIndex < _history.Count - 1;
    }

    /// <summary>Going to a document is a new place of the navigation history, unless the history itself does the going.</summary>
    /// <param name="value">The document that became active.</param>
    partial void OnActiveDocumentChanged(DocumentViewModel? value)
    {
        if (value is null || _historyMoves) {
            return;
        }

        // While the place that was current left with its document, the tabs move their selection on to the document
        // next to it: the history goes on from that document's own place, which is no new one.
        if (_historyIndex < 0) {
            ContinueWithActiveDocument();
            return;
        }

        Append(new HistoryEntry { Document = value });
    }

    /// <summary>
    /// Shows the view the person chose in the Explorer. The view the project opens with is shown by
    /// <see cref="LoadAsync" /> instead.
    /// </summary>
    /// <param name="value">The view the Explorer is to show.</param>
    partial void OnExplorerViewChanged(ExplorerViewKind value)
    {
        if (_explorerShown && !_disposed) {
            _ = ShowExplorerViewAsync(value);
        }
    }

    /// <summary>Writes the active document's file.</summary>
    [RelayCommand(CanExecute = nameof(HasActiveDocument))]
    private Task SaveAsync()
    {
        return ActiveDocument is { } document ? SaveDocumentAsync(document) : Task.CompletedTask;
    }

    /// <summary>Whether there is a document to save.</summary>
    private bool HasActiveDocument()
    {
        return ActiveDocument is not null;
    }

    /// <summary>Hides the Explorer panel; the View menu brings it back.</summary>
    [RelayCommand]
    private void HideExplorer()
    {
        IsExplorerVisible = false;
    }

    /// <summary>Hides the Output panel; the View menu brings it back.</summary>
    [RelayCommand]
    private void HideOutput()
    {
        IsOutputVisible = false;
    }

    /// <summary>
    /// Closes every document, asking what to do with the unsaved ones: false when one of them is to stay open.
    /// </summary>
    public async Task<bool> CloseAsync()
    {
        foreach (DocumentViewModel document in Documents.ToArray()) {
            if (await ResolveUnsavedAsync(document) == UnsavedChangesChoice.Cancel) {
                return false;
            }

            // While a document leaves, the tabs' selection moves on from it (see CloseDocumentAsync): that is not a
            // place the person went to.
            _historyMoves = true;
            Documents.Remove(document);
            _historyMoves = false;
        }

        ActiveDocument = null;
        return true;
    }

    /// <summary>
    /// What becomes of the unsaved changes of <paramref name="document" />: Cancel when the person keeps the document
    /// open, or asked to save and the file could not be written.
    /// </summary>
    private async Task<UnsavedChangesChoice> ResolveUnsavedAsync(DocumentViewModel document)
    {
        if (!document.IsDirty) {
            return UnsavedChangesChoice.Discard;
        }

        UnsavedChangesChoice choice = await _dialogs.ConfirmSaveChangesAsync(document.Name);
        return choice == UnsavedChangesChoice.Save && !await SaveDocumentAsync(document)
            ? UnsavedChangesChoice.Cancel
            : choice;
    }

    /// <summary>Writes the document to its file; false when the file could not be written.</summary>
    public async Task<bool> SaveDocumentAsync(DocumentViewModel document)
    {
        try {
            await document.WriteAsync();
            document.MarkSaved();
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            await _dialogs.NotifyAsync(Name, string.Format(AppLangResources.Get(AppLangResourceKind.SaveFailed),
                document.Name, e.Message));
            return false;
        }
    }

    /// <summary>
    /// Where the name under a position lives: the definition (and failing that the implementation) the language
    /// server knows for a C# symbol, or the handler and class the code-behind declares for a XAML attribute.
    /// Null when nothing answers. Lines and columns count from 1 like the editor's. The server is asked under the
    /// document's URI (<see cref="DocumentViewModel.Uri" />), a decompiled source's <c>csharp:</c> URI included, so a
    /// jump goes on from a decompiled source too; a member declared in that same source is looked up in its outline.
    /// </summary>
    public async Task<NavigationTarget?> FindJumpTargetAsync(DocumentViewModel document, int line, int column)
    {
        if (document.IsXaml) {
            string? counterpartText = await ReadCounterpartAsync(document);
            return counterpartText is null || document.CounterpartPath is not { } counterpart
                ? null
                : CodeBehindLinks.FindJumpTarget(document.Text, counterpart, counterpartText, line, column);
        }

        if (!document.IsCSharp || _server?.Channel is not { } channel) {
            return null;
        }

        if (await channel.RequestNavigationAsync(document.Uri, line, column) is { } target) {
            return target;
        }

        // A jump to a member declared in the same decompiled source comes back empty (the server places no location
        // in a source that is no file on disk): the outline of the document knows the declaration.
        return document.ServerUri is { } uri && Identifiers.At(document.Text, line, column) is { } identifier &&
               await channel.RequestDeclarationAsync(uri, identifier, line, column) is { } declaration
            ? new NavigationTarget(document.FullPath, declaration.LineNumber, declaration.Column, uri)
            : null;
    }

    /// <summary>The text of a XAML document's code-behind: the open document's text, or the file read from disk.</summary>
    private async Task<string?> ReadCounterpartAsync(DocumentViewModel document)
    {
        if (document.CounterpartPath is not { } counterpart) {
            return null;
        }

        if (Documents.FirstOrDefault(open => open.FullPath == counterpart) is { } open) {
            return open.Text;
        }

        try {
            return await File.ReadAllTextAsync(counterpart, Encoding.UTF8);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    /// <summary>Says that a file could not be opened, and why.</summary>
    private Task NotifyOpenFailedAsync(string fullPath, Exception error)
    {
        return _dialogs.NotifyAsync(Name, string.Format(AppLangResources.Get(AppLangResourceKind.OpenFailed),
            System.IO.Path.GetFileName(fullPath), error.Message));
    }

    /// <summary>Adds a line to the Output, from any thread.</summary>
    private void Log(string line)
    {
        void Append()
        {
            Output.Add($"{DateTime.Now:HH:mm:ss} {line}");
            while (Output.Count > MaxOutputLines) {
                Output.RemoveAt(0);
            }
        }

        if (Dispatcher.UIThread.CheckAccess()) {
            Append();
        } else {
            Dispatcher.UIThread.Post(Append);
        }
    }

    /// <summary>Stops the language server.</summary>
    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        ArcLanguage.Changed -= OnLanguageChanged;
        foreach (DocumentViewModel document in Documents) {
            document.PropertyChanged -= OnDocumentChanged;
        }

        foreach (var wait in _autoSaveWaits.Values) {
            wait.Cancel();
            wait.Dispose();
        }

        _autoSaveWaits.Clear();
        if (_server is { } server) {
            server.Exited -= OnServerExited;
            server.Channel.DiagnosticsChanged -= OnDiagnosticsChanged;
            await server.DisposeAsync();
            _server = null;
        }
    }

    /// <summary>One place of the editor's navigation history: a document, and where the caret is in it.</summary>
    private sealed class HistoryEntry {
        /// <summary>The document of the place.</summary>
        public required DocumentViewModel Document { get; init; }

        /// <summary>The caret's line in the document, counting from 1.</summary>
        public int Line { get; set; } = 1;

        /// <summary>The caret's column in the document, counting from 1.</summary>
        public int Column { get; set; } = 1;

        /// <summary>
        /// Whether the caret's place is known: a document enters the history when it becomes active, before its
        /// editor says where its caret is, and the first place the editor reports is this place's own, not a move.
        /// </summary>
        public bool HasPosition { get; set; }
    }
}
