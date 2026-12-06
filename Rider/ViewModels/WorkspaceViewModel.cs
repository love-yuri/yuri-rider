using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Text;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rider.Lsp;
using Rider.Localization;
using Rider.Models;
using Rider.Services;
using Rider.Settings;
using TKCode.Arc.Editor.Lsp;
using TKCode.Arc.Localization;

namespace Rider.ViewModels;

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
/// An open project: its files in the Explorer, the documents open in the editor, and the C# language server that
/// serves them.
/// </summary>
public sealed partial class WorkspaceViewModel : ObservableObject, IAsyncDisposable {
    /// <summary>The most lines the Output keeps.</summary>
    private const int MaxOutputLines = 2000;

    /// <summary>How long typing has to stop before an open document saves itself (the Settings page's auto save).</summary>
    private static readonly TimeSpan AutoSaveDelay = TimeSpan.FromSeconds(1);

    private readonly IWorkspaceDialogs _dialogs;
    private CSharpLanguageServer? _server;

    /// <summary>What stops each document's pending automatic save; typing again restarts the wait.</summary>
    private readonly Dictionary<DocumentViewModel, CancellationTokenSource> _autoSaveWaits = [];

    /// <summary>Whether the workspace was disposed of; a server still starting then is stopped once it has.</summary>
    private bool _disposed;

    private WorkspaceViewModel(CodeProject project, IWorkspaceDialogs dialogs)
    {
        Project = project;
        _dialogs = dialogs;
        Documents.CollectionChanged += OnDocumentsChanged;
        // The texts of the status bar and the alert are read in the current language: read them again when it changes.
        ArcLanguage.Changed += OnLanguageChanged;
        Log(AppLangResources.Get(AppLangResourceKind.OutputReady));
    }

    /// <summary>The project: where its files are and which solution the language server loads.</summary>
    public CodeProject Project { get; }

    /// <summary>The project's name.</summary>
    public string Name => Project.Name;

    /// <summary>The root of the Explorer: one folder node holding the project's files.</summary>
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

    /// <summary>Whether the Output panel is shown.</summary>
    [ObservableProperty]
    public partial bool IsOutputVisible { get; set; }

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

    /// <summary>Reads the project's files for the Explorer, then starts the language server.</summary>
    private async Task LoadAsync(string? languageServer)
    {
        // Reading a large project takes a moment: the tree is built away from the UI thread.
        ExplorerNode root = await Task.Run(() => ExplorerNode.Load(Project.RootDirectory));
        Roots.Add(root);
        await StartLanguageServerAsync(languageServer);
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
            foreach (DocumentViewModel document in e.OldItems) {
                document.PropertyChanged -= OnDocumentChanged;
                StopAutoSave(document);
            }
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

        Documents.Remove(document);
        // The editor then shows the document next to the one that closed.
        if (ActiveDocument == document) {
            ActiveDocument = Documents.Count == 0 ? null : Documents[Math.Min(index, Documents.Count - 1)];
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

            Documents.Remove(document);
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
}
