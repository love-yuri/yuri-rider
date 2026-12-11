using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Yuri.Rider.ViewModels;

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
    /// <param name="languageId">The editor's language for the file (see <see cref="Models.SourceFiles" />).</param>
    public DocumentViewModel(string fullPath, string text, bool hasByteOrderMark, string languageId) {
        FullPath = fullPath;
        _savedText = text;
        Text = text;
        HasByteOrderMark = hasByteOrderMark;
        LanguageId = languageId;
        IsDecompiled = IsDecompiledPath(fullPath);
        Uri = new Uri(fullPath);
    }

    /// <summary>
    /// Whether <paramref name="fullPath" /> is code the language server decompiled from an assembly: it writes such
    /// code under "MetadataAsSource" in the temp directory when a definition is asked for in one.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    public static bool IsDecompiledPath(string fullPath) {
        return fullPath.StartsWith(Path.Combine(Path.GetTempPath(), "MetadataAsSource", ""), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads a UTF-8 file as a document. Throws what reading the file throws (<see cref="IOException" />,
    /// <see cref="UnauthorizedAccessException" />).
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="languageId">The editor's language for the file (see <see cref="Models.SourceFiles" />).</param>
    public static async Task<DocumentViewModel> ReadAsync(string fullPath, string languageId) {
        // ReadAllText takes the byte order mark off the text; whether there was one is read first.
        bool hasByteOrderMark = await HasByteOrderMarkAsync(fullPath);
        return new DocumentViewModel(fullPath, await File.ReadAllTextAsync(fullPath, Encoding.UTF8), hasByteOrderMark, languageId);
    }

    /// <summary>Whether the file starts with the UTF-8 byte order mark.</summary>
    private static async Task<bool> HasByteOrderMarkAsync(string path) {
        var preamble = new byte[3];
        using FileStream stream = File.OpenRead(path);
        int read = await stream.ReadAsync(preamble);
        return read == 3 && preamble.AsSpan().SequenceEqual("\uFEFF"u8);
    }

    /// <summary>
    /// Writes the document's text to its file as the file was: UTF-8, with a byte order mark when it had one.
    /// </summary>
    /// <returns>A task that completes when the file is written; it faults as writing the file does.</returns>
    public Task WriteAsync() {
        return File.WriteAllTextAsync(FullPath, Text, new UTF8Encoding(HasByteOrderMark));
    }

    /// <summary>The file's full path.</summary>
    public string FullPath { get; }

    /// <summary>The file's name.</summary>
    public string Name => System.IO.Path.GetFileName(FullPath);

    /// <summary>The document as the language server knows it: its <c>file://</c> URI. Its editor is attached under it.</summary>
    public Uri Uri { get; }

    /// <summary>The editor's language for the file.</summary>
    public string LanguageId { get; }

    /// <summary>Whether the language server serves this file: it serves C# only.</summary>
    public bool IsCSharp => LanguageId == "csharp";

    /// <summary>
    /// Whether the file is code the language server decompiled from an assembly (see <see cref="IsDecompiledPath" />).
    /// Its editor is read-only, and it is never saved: it is not the program's source.
    /// </summary>
    public bool IsDecompiled { get; }

    /// <summary>Whether the file starts with a byte order mark, which writing it keeps.</summary>
    public bool HasByteOrderMark { get; }

    /// <summary>The tab's label: the file's name, with a mark while there are unsaved changes.</summary>
    public string Title => IsDirty ? $"{Name} *" : Name;

    /// <summary>The file's text, as shown in the editor.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial string Text { get; set; }

    /// <summary>Whether the text differs from what the file on disk holds.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    public partial bool IsDirty { get; private set; }

    partial void OnTextChanged(string value) {
        IsDirty = value != _savedText;
    }

    /// <summary>Takes the current text as what the file on disk holds.</summary>
    public void MarkSaved() {
        _savedText = Text;
        IsDirty = false;
    }
}
