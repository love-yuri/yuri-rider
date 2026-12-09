using System.Text;

namespace Yuri.Rider.Lsp;

/// <summary>
/// The decompiled source of a library symbol — the jump Ctrl+click makes into a package or the framework, where
/// there is no file of the project to open. csharp-ls's metadata-uris feature names such a source with a
/// <c>csharp:/.../decompiled/...</c> URI and answers <c>csharp/metadata</c> with its text. The server keeps that
/// source in its workspace under the <c>csharp:</c> URI, so the document opens under that URI (hover, completion
/// and jumps from there work on it); the text is also kept here as a file, which names the tab and which nothing
/// edits.
/// </summary>
public static class MetadataSource {
    /// <summary>Where the decompiled sources are kept, under the user's local application data.</summary>
    public static string RootDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.DoNotVerify),
        "Yuri.Rider",
        "metadata");

    /// <summary>Whether a file is a decompiled source of this cache (a document the editor shows read-only).</summary>
    /// <param name="fullPath">The file's full path.</param>
    public static bool IsGenerated(string fullPath)
    {
        return fullPath.StartsWith(RootDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    /// <summary>
    /// Keeps one decompiled source as a file and gives back its path. Null when the file cannot be written (the jump
    /// then has nowhere to go).
    /// </summary>
    /// <param name="assemblyName">The assembly the symbol is defined in. Each assembly's sources are kept in a folder
    /// of their own, so two assemblies that name a symbol alike do not overwrite each other's file.</param>
    /// <param name="symbolName">The symbol the source is of; the file is named after it.</param>
    /// <param name="source">The decompiled C# the server answered with.</param>
    public static string? Save(string? assemblyName, string symbolName, string source)
    {
        string directory = Path.Combine(RootDirectory, SafeName(assemblyName ?? ""));
        string path = Path.Combine(directory, SafeName(symbolName) + ".cs");

        try {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, source, new UTF8Encoding(false));
            return path;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    /// <summary>The name with the characters a file name cannot hold replaced.</summary>
    /// <param name="name">The assembly or symbol name.</param>
    private static string SafeName(string name)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars()) {
            name = name.Replace(invalid, '_');
        }

        return name;
    }
}
