using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Yuri.Rider.Editor.Lsp;
using Yuri.Rider.Lsp;
using Yuri.Rider.Localization;
using Yuri.Rider.Models;
using Yuri.Rider.Services;
using Yuri.Rider.Settings;

namespace Yuri.Rider.ViewModels;

/// <summary>What the C# language server of a workspace is doing.</summary>
public enum LanguageServerState {
    /// <summary>The server has not been looked for yet.</summary>
    NotStarted,

    /// <summary>The server is starting and loading the solution.</summary>
    Starting,

    /// <summary>The server answers: diagnostics and semantic highlighting work in the open C# files.</summary>
    Running,

    /// <summary>There was no language server to start.</summary>
    Missing,

    /// <summary>The server could not start, or it exited.</summary>
    Exited
}

/// <summary>
/// An open project: its files in the tree, the documents open in the editor, and the Roslyn language server that
/// serves them. It also keeps where the person went (<see cref="History" />): Back and Forward go through it.
/// </summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IAsyncDisposable {
    /// <summary>
    /// How long after the last change of a document the auto-save writes it (the person stopped typing, or paused).
    /// </summary>
    public static readonly TimeSpan AutoSaveDelay = TimeSpan.FromSeconds(1);

    private readonly IWorkspaceDialogs _dialogs;
    private RoslynLanguageServer? _server;

    /// <summary>The editor's settings: whether the documents save by themselves, and when.</summary>
    private readonly EditorSettings _editorSettings;

    /// <summary>Counts the moment the auto-save writes the documents that changed; it starts again at every change.</summary>
    private readonly DispatcherTimer _autoSave;

    /// <summary>Why the language server is unavailable, while it is: the reason the server gave when there is one.</summary>
    private string? _serverFailure;

    /// <summary>Whether the workspace was disposed of; a server still starting then is stopped once it has.</summary>
    private bool _disposed;

    private WorkspaceViewModel(CodeProject project, IWorkspaceDialogs dialogs, EditorSettings editorSettings) {
        Project = project;
        _dialogs = dialogs;
        _editorSettings = editorSettings;
        _autoSave = new DispatcherTimer { Interval = AutoSaveDelay };
        _autoSave.Tick += SaveDirtyDocuments;
        _editorSettings.PropertyChanged += OnEditorSettingChanged;
        Documents.CollectionChanged += OnDocumentsChanged;
        History.PropertyChanged += OnHistoryChanged;
    }

    /// <summary>The project: where its files are and what its language server loads.</summary>
    public CodeProject Project { get; }

    /// <summary>The project's name.</summary>
    public string Name => Project.Name;

    /// <summary>Where the person went in the project: Back (<see cref="GoBackCommand" />) and Forward (<see cref="GoForwardCommand" />) go through it.</summary>
    public NavigationHistory History { get; } = new();

    /// <summary>
    /// Back or Forward went to a place (<see cref="GoBackCommand" />, <see cref="GoForwardCommand" />): the document
    /// of the place is the active one, and what shows it puts the caret there. The event's data is the place.
    /// </summary>
    public event EventHandler<NavigationLocation>? LocationRequested;

    /// <summary>The root of the file tree: the one node that holds the project's folder.</summary>
    public ObservableCollection<ExplorerNode> Roots { get; } = [];

    /// <summary>The documents open in the editor.</summary>
    public ObservableCollection<DocumentViewModel> Documents { get; } = [];

    /// <summary>Whether a document is open.</summary>
    public bool HasDocuments => Documents.Count > 0;

    /// <summary>Whether a document has unsaved changes.</summary>
    public bool HasDirtyDocuments => Documents.Any(document => document.IsDirty);

    /// <summary>Whether the language server is not running and will not start again by itself.</summary>
    public bool IsServerUnavailable => ServerState is LanguageServerState.Missing or LanguageServerState.Exited;

    /// <summary>Why there is no language server, while there is none.</summary>
    public string ServerProblem {
        get {
            string problem = AppText.Get(ServerState == LanguageServerState.Missing
                ? AppTextKind.LanguageServerMissing
                : AppTextKind.LanguageServerExited);
            return _serverFailure is { } failure ? $"{problem} ({failure})" : problem;
        }
    }

    /// <summary>What the status bar says of the language server; empty when there is nothing to say.</summary>
    public string StatusText => ServerState switch {
        LanguageServerState.Starting => AppText.Get(AppTextKind.LanguageServerStarting),
        // The server does not say its version in the protocol; its program's file does.
        LanguageServerState.Running => AppText.Get(AppTextKind.LanguageServerRunning, _server?.Version ?? "").TrimEnd(),
        _ => ""
    };

    /// <summary>The file chosen in the tree.</summary>
    [ObservableProperty]
    public partial ExplorerNode? SelectedNode { get; set; }

    /// <summary>The document whose editor is shown.</summary>
    [ObservableProperty]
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

    /// <summary>
    /// Whether the language server is still loading the project: until it is, the C# files have no completions,
    /// diagnostics or navigation. The loading bar of the status bar shows while it is.
    /// </summary>
    [ObservableProperty]
    public partial bool IsProjectLoading { get; private set; }

    /// <summary>Whether Back has a place to go to (the person was somewhere else before).</summary>
    public bool CanGoBack => History.CanGoBack;

    /// <summary>Whether Forward has a place to go to (the person went Back before).</summary>
    public bool CanGoForward => History.CanGoForward;

    /// <summary>
    /// Opens <paramref name="project" />: its files are read for the tree, and its language server is started.
    /// </summary>
    /// <param name="project">The project to open.</param>
    /// <param name="dialogs">The pickers and questions of its window.</param>
    /// <param name="editorSettings">The editor's settings: whether its documents save by themselves.</param>
    public static async Task<WorkspaceViewModel> OpenAsync(CodeProject project, IWorkspaceDialogs dialogs, EditorSettings editorSettings) {
        var workspace = new WorkspaceViewModel(project, dialogs, editorSettings);
        // Reading a large project takes a moment: its tree is read away from the UI thread.
        workspace.Roots.Add(await Task.Run(() => ExplorerNode.Load(project.RootDirectory)));
        // The server starts in the background: the workspace shows while it loads the solution.
        _ = workspace.StartLanguageServerAsync();
        return workspace;
    }

    /// <summary>Starts the language server that lies next to the program; one that cannot start is reported with its reason.</summary>
    private async Task StartLanguageServerAsync() {
        if (RoslynLanguageServerLocator.Locate() is not { } command) {
            ServerState = LanguageServerState.Missing;
            return;
        }

        ServerState = LanguageServerState.Starting;
        // The server loads the project from its start until it says it is done (workspace/projectInitializationComplete).
        IsProjectLoading = Project.SolutionFile is not null || Project.ProjectFiles.Count > 0;
        RoslynLanguageServer server;
        try {
            server = await RoslynLanguageServer.StartAsync(command, Project,
                message => System.Diagnostics.Trace.WriteLine($"[language server] {message}"));
        } catch (Exception e) when (e is not OperationCanceledException) {
            // A server that cannot start is reported with its reason and left at that; the start already stopped
            // whatever it began.
            _serverFailure = Reason(e.Message);
            ServerState = LanguageServerState.Exited;
            IsProjectLoading = false;
            return;
        }

        // The window may have closed while the server started: then it stops at once.
        if (_disposed) {
            await server.DisposeAsync();
            return;
        }

        _server = server;
        server.Exited += OnServerExited;
        // The server may have gone between its start and here; the client is not running then.
        if (server.Client.IsRunning) {
            LanguageClient = server.Client;
            ServerState = LanguageServerState.Running;
            // The project is loaded in the background; the client's wait ends when the server says it is done.
            await server.Client.ProjectInitialization;
            IsProjectLoading = false;
        } else {
            OnServerExited();
        }
    }

    /// <summary>Takes the server that went away off the workspace: the open documents lose its features.</summary>
    private void OnServerExited() {
        LanguageClient = null;
        IsProjectLoading = false;
        // Why it went is what it wrote last on its error stream.
        _serverFailure = Reason(_server?.RecentOutput);
        ServerState = LanguageServerState.Exited;
    }

    /// <summary>The last line of what the server wrote when something went wrong; null when it wrote nothing.</summary>
    private static string? Reason(string? text) {
        string[] lines = text?.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries) ?? [];
        return lines.Length > 0 ? lines[^1] : null;
    }

    /// <summary>
    /// The open document of <paramref name="fullPath" />, or null when the file is not open. What is compared is
    /// the path apart from case on Windows: a language server may spell the same file otherwise (a lower-case drive).
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    public DocumentViewModel? FindDocument(string fullPath) {
        return Documents.FirstOrDefault(document => string.Equals(document.FullPath, fullPath, PathComparison));
    }

    /// <summary>How two full paths are compared: apart from case where the file system does (Windows), else exactly.</summary>
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Gives the documents' collection its listeners: the auto-save follows each open document.</summary>
    private void OnDocumentsChanged(object? sender, NotifyCollectionChangedEventArgs e) {
        OnPropertyChanged(nameof(HasDocuments));
        foreach (DocumentViewModel document in e.OldItems?.OfType<DocumentViewModel>() ?? []) {
            document.PropertyChanged -= OnDocumentChanged;
        }

        foreach (DocumentViewModel document in e.NewItems?.OfType<DocumentViewModel>() ?? []) {
            document.PropertyChanged += OnDocumentChanged;
        }
    }

    /// <summary>A document's text changed: with the auto-save on, it is written a moment after the last change.</summary>
    private void OnDocumentChanged(object? sender, PropertyChangedEventArgs e) {
        if (e.PropertyName == nameof(DocumentViewModel.Text) && _editorSettings.AutoSave && sender is DocumentViewModel { IsDirty: true }) {
            // The count starts again at every change: the file is written when the person stopped typing.
            _autoSave.Stop();
            _autoSave.Start();
        }
    }

    /// <summary>The auto-save was switched off, or on with documents that are dirty already.</summary>
    private void OnEditorSettingChanged(object? sender, PropertyChangedEventArgs e) {
        if (e.PropertyName != nameof(EditorSettings.AutoSave)) {
            return;
        }

        _autoSave.Stop();
        if (_editorSettings.AutoSave && Documents.Any(document => document.IsDirty)) {
            _autoSave.Start();
        }
    }

    /// <summary>Writes the documents that are dirty (the auto-save's moment came).</summary>
    private async void SaveDirtyDocuments(object? sender, EventArgs e) {
        _autoSave.Stop();
        foreach (DocumentViewModel document in Documents.Where(document => document.IsDirty).ToArray()) {
            // One that could not be written was said why: it is not tried again until it changes.
            if (!await SaveDocumentAsync(document)) {
                break;
            }
        }
    }

    /// <summary>
    /// Shows a file in the editor: in the tab it already has, or in a new one with the file's text. A file that is not
    /// to be shown is only opened.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="show">
    /// Whether the document becomes the one shown. Go to definition opens a file without showing it: the caret is placed
    /// first, because showing a document notes where its caret is, which would be where it was left in that document.
    /// </param>
    /// <returns>The document that is open now; null when the editor does not show the file, or it could not be read.</returns>
    public async Task<DocumentViewModel?> OpenFileAsync(string fullPath, bool show = true) {
        DocumentViewModel? document = FindDocument(fullPath);
        if (document is null) {
            if (!SourceFiles.CanEdit(fullPath, out string languageId)) {
                await _dialogs.NotifyAsync(Name, AppText.Get(AppTextKind.FileNotEditable, System.IO.Path.GetFileName(fullPath)));
                return null;
            }

            try {
                document = await DocumentViewModel.ReadAsync(fullPath, languageId);
            } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
                await _dialogs.NotifyAsync(Name, AppText.Get(AppTextKind.OpenFailed, System.IO.Path.GetFileName(fullPath), e.Message));
                return null;
            }

            Documents.Add(document);
        }

        if (show) {
            ActiveDocument = document;
        }

        return document;
    }

    /// <summary>Opens the chosen file of the tree; a folder only opens and closes in the tree.</summary>
    [RelayCommand]
    private async Task OpenNodeAsync(ExplorerNode? node) {
        if (node is { IsFolder: false }) {
            await OpenFileAsync(node.FullPath);
        }
    }

    /// <summary>
    /// The document of <paramref name="fullPath" />: the one that is open, or one opened for it. Null, and nothing
    /// said, when there is none to have: the editor does not show the file, or it cannot be read.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    private async Task<DocumentViewModel?> TryOpenDocumentAsync(string fullPath) {
        if (FindDocument(fullPath) is { } open) {
            return open;
        }

        if (!SourceFiles.CanEdit(fullPath, out string languageId)) {
            return null;
        }

        try {
            DocumentViewModel document = await DocumentViewModel.ReadAsync(fullPath, languageId);
            Documents.Add(document);
            return document;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    /// <summary>Goes back to where the person was before (<see cref="History" />).</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private Task GoBackAsync() => NavigateAsync(-1);

    /// <summary>Goes forward to where the person was before going back (<see cref="History" />).</summary>
    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private Task GoForwardAsync() => NavigateAsync(1);

    /// <summary>
    /// Goes one place back (<paramref name="step" /> -1) or forward (1). Where the caret is now is remembered first,
    /// so that the other way round leads back to it. The document of the place is shown (opened again when it was
    /// closed), then what shows it is asked to put the caret there (<see cref="LocationRequested" />). A place whose
    /// file is gone is forgotten.
    /// </summary>
    /// <param name="step">-1 for Back, 1 for Forward.</param>
    private async Task NavigateAsync(int step) {
        History.Flush();
        NavigationLocation? place = step < 0 ? History.BackPlace : History.ForwardPlace;
        if (place is null) {
            return;
        }

        History.Move(step);
        if (await TryOpenDocumentAsync(place.DocumentPath) is not { } document) {
            History.Forget(place);
            return;
        }

        // The caret goes there before the document is shown: a document that was not shown yet keeps where its caret is
        // to go until it is.
        LocationRequested?.Invoke(this, place);
        ActiveDocument = document;
    }

    /// <summary>The history got a place to go to, or lost one: the commands of Back and Forward follow it.</summary>
    private void OnHistoryChanged(object? sender, PropertyChangedEventArgs e) {
        if (e.PropertyName == nameof(NavigationHistory.CanGoBack)) {
            OnPropertyChanged(nameof(CanGoBack));
            GoBackCommand.NotifyCanExecuteChanged();
        } else if (e.PropertyName == nameof(NavigationHistory.CanGoForward)) {
            OnPropertyChanged(nameof(CanGoForward));
            GoForwardCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Closes a document, after asking what to do with its unsaved changes.</summary>
    [RelayCommand]
    private async Task CloseDocumentAsync(DocumentViewModel? document) {
        if (document is null || !Documents.Contains(document)) {
            return;
        }

        int index = Documents.IndexOf(document);
        if (await ResolveUnsavedAsync(document) == UnsavedChangesChoice.Cancel) {
            return;
        }

        // The tab strip moves its selection on to the neighbouring tab as the document leaves it, which sets ActiveDocument
        // through the binding; the same neighbour is chosen here, so it holds without the strip as well.
        bool wasActive = ActiveDocument == document;
        Documents.Remove(document);
        if (wasActive) {
            // The editor then shows the document next to the one that closed.
            ActiveDocument = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
        }
    }

    /// <summary>Writes the file of the document the editor shows.</summary>
    [RelayCommand(CanExecute = nameof(HasActiveDocument))]
    private Task SaveAsync() {
        return ActiveDocument is { } document ? SaveDocumentAsync(document) : Task.CompletedTask;
    }

    /// <summary>Whether there is a document to save.</summary>
    private bool HasActiveDocument() {
        return ActiveDocument is not null;
    }

    /// <summary>
    /// Closes every document, asking what to do with the unsaved ones: false when one of them is to stay open.
    /// </summary>
    public async Task<bool> CloseAsync() {
        foreach (DocumentViewModel document in Documents.ToArray()) {
            if (await ResolveUnsavedAsync(document) == UnsavedChangesChoice.Cancel) {
                return false;
            }

            Documents.Remove(document);
        }

        ActiveDocument = null;
        return true;
    }

    /// <summary>
    /// What becomes of the unsaved changes of <paramref name="document" />: Cancel when the person keeps the document
    /// open, or asked to save and the file could not be written.
    /// </summary>
    private async Task<UnsavedChangesChoice> ResolveUnsavedAsync(DocumentViewModel document) {
        if (!document.IsDirty) {
            return UnsavedChangesChoice.Discard;
        }

        UnsavedChangesChoice choice = await _dialogs.ConfirmSaveChangesAsync(document.Name);
        return choice == UnsavedChangesChoice.Save && !await SaveDocumentAsync(document)
            ? UnsavedChangesChoice.Cancel
            : choice;
    }

    /// <summary>Writes the document to its file; false when the file could not be written.</summary>
    public async Task<bool> SaveDocumentAsync(DocumentViewModel document) {
        try {
            await document.WriteAsync();
            document.MarkSaved();
            return true;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            await _dialogs.NotifyAsync(Name, AppText.Get(AppTextKind.SaveFailed, document.Name, e.Message));
            return false;
        }
    }

    /// <summary>Stops the auto-save and the language server.</summary>
    public async ValueTask DisposeAsync() {
        _disposed = true;
        _autoSave.Stop();
        _editorSettings.PropertyChanged -= OnEditorSettingChanged;
        History.PropertyChanged -= OnHistoryChanged;
        if (_server is { } server) {
            server.Exited -= OnServerExited;
            await server.DisposeAsync();
            _server = null;
        }
    }
}
