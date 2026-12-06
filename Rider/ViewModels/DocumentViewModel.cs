using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using Rider.Lsp;
using Rider.Models;

namespace Rider.ViewModels;

/// <summary>
/// A file open in the editor. The editor shows <see cref="Text" /> and writes what the person types back into it;
/// the file on disk is written when the document is saved.
/// </summary>
public sealed partial class DocumentViewModel : ObservableObject {
    /// <summary>The text as it was last read from or written to the file.</summary>
    private string? _savedText;

    /// <summary>Creates the document of a file with the text it holds.</summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="text">The file's text.</param>
    /// <param name="hasByteOrderMark">Whether the file starts with a UTF-8 byte order mark, to write it back the same.</param>
    /// <param name="languageId">The editor's language for the file (see <c>SourceFiles</c>).</param>
    /// <param name="serverUri">What the language server knows the document by when that is not its file URI (see
    /// <see cref="ServerUri" />); null for a file of the project.</param>
    public DocumentViewModel(string fullPath, string text, bool hasByteOrderMark, string languageId, Uri? serverUri = null)
    {
        FullPath = fullPath;
        _savedText = text;
        Text = text;
        HasByteOrderMark = hasByteOrderMark;
        LanguageId = languageId;
        ServerUri = serverUri;
        Uri = serverUri ?? new Uri(fullPath);
        CounterpartPath = CodeBehindLinks.CounterpartPath(fullPath);
    }

    /// <summary>
    /// Reads a UTF-8 file as a document. Throws what reading the file throws (<see cref="IOException" />,
    /// <see cref="UnauthorizedAccessException" />).
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="languageId">The editor's language for the file (see <c>SourceFiles</c>).</param>
    /// <param name="serverUri">What the language server knows the document by when that is not its file URI (see
    /// <see cref="ServerUri" />); null for a file of the project.</param>
    public static async Task<DocumentViewModel> ReadAsync(string fullPath, string languageId, Uri? serverUri = null)
    {
        // ReadAllText takes the byte order mark off the text; whether there was one is read first.
        bool hasByteOrderMark = await HasByteOrderMarkAsync(fullPath);
        return new DocumentViewModel(fullPath, await File.ReadAllTextAsync(fullPath, Encoding.UTF8), hasByteOrderMark, languageId, serverUri);
    }

    /// <summary>Whether the file starts with the UTF-8 byte order mark.</summary>
    private static async Task<bool> HasByteOrderMarkAsync(string path)
    {
        var preamble = new byte[3];
        using FileStream stream = File.OpenRead(path);
        int read = await stream.ReadAsync(preamble);
        return read == 3 && preamble.AsSpan().SequenceEqual("\uFEFF"u8);
    }

    /// <summary>
    /// Writes the document's text to its file as the file was: UTF-8, with a byte order mark when it had one.
    /// </summary>
    /// <returns>A task that completes when the file is written; it faults as writing the file does.</returns>
    public Task WriteAsync()
    {
        return File.WriteAllTextAsync(FullPath, Text, new UTF8Encoding(HasByteOrderMark));
    }

    /// <summary>The file's full path.</summary>
    public string FullPath { get; }

    /// <summary>The file's name.</summary>
    public string Name => System.IO.Path.GetFileName(FullPath);

    /// <summary>
    /// The document as the language server knows it: its <c>file://</c> URI, or <see cref="ServerUri" />. Every
    /// request and the attachment of its editor go out under this URI.
    /// </summary>
    public Uri Uri { get; }

    /// <summary>
    /// The <c>csharp:</c> metadata URI of a decompiled library source (see <c>Rider/Lsp/MetadataSource.cs</c>): the
    /// server keeps that source in its workspace under this URI, while the file at <see cref="FullPath" /> only holds
    /// its text. Null for a file of the project.
    /// </summary>
    public Uri? ServerUri { get; }

    /// <summary>The editor's language for the file.</summary>
    public string LanguageId { get; }

    /// <summary>Whether the language server serves this file: it serves C# only.</summary>
    public bool IsCSharp => LanguageId == "csharp";

    /// <summary>
    /// Whether the file is shown read-only: a decompiled library source the metadata cache holds (see
    /// <c>Rider/Lsp/MetadataSource.cs</c>), which the jump into a package opens and which nothing edits.
    /// </summary>
    public bool IsReadOnly => MetadataSource.IsGenerated(FullPath);

    /// <summary>Whether the file is a XAML document whose code-behind is linked to it (see <see cref="CodeBehindLinks" />).</summary>
    public bool IsXaml => CodeBehindLinks.IsXaml(FullPath);

    /// <summary>
    /// The other half of the file's XAML pair: the code-behind of a XAML file, or the XAML file of a code-behind.
    /// Null when the file is one of no pair or its other half is not there; it is looked for once, when the file
    /// opens.
    /// </summary>
    public string? CounterpartPath { get; }

    /// <summary>The name of <see cref="CounterpartPath" />: what the tab shows next to the file (null when there is none).</summary>
    public string? CounterpartName => CounterpartPath is { } path ? System.IO.Path.GetFileName(path) : null;

    /// <summary>The tab's label: the file's name, with a mark while there are unsaved changes.</summary>
    public string Title => IsDirty ? $"{Name} *" : Name;

    /// <summary>Whether the file starts with a byte order mark, which writing it keeps.</summary>
    public bool HasByteOrderMark { get; }

    /// <summary>The file's text, as shown in the editor.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Text { get; set; }

    /// <summary>The problems the language server reports in the file; the inline error layer draws them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<EditorDiagnostic> Diagnostics { get; set; } = [];

    /// <summary>Whether the text differs from what the file on disk holds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool IsDirty { get; private set; }

    partial void OnTextChanged(string value)
    {
        IsDirty = value != _savedText;
    }

    /// <summary>Takes the current text as what the file on disk holds.</summary>
    public void MarkSaved()
    {
        _savedText = Text;
        IsDirty = false;
    }
}
