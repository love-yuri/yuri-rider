namespace Yuri.Rider.Models;

/// <summary>Which files the editor can show, and in which language.</summary>
public static class SourceFiles {
    /// <summary>The largest file opened in the editor.</summary>
    private const long MaxLength = 5 * 1024 * 1024;

    /// <summary>The bytes read to tell a text file from a binary one.</summary>
    private const int SnippetLength = 8192;

    /// <summary>
    /// Whether the editor can show <paramref name="path" />: a file of a known text type, or a small file without NUL
    /// bytes. <paramref name="languageId" /> is the editor's language for it (plain text when the type is unknown).
    /// </summary>
    public static bool CanEdit(string path, out string languageId)
    {
        if (Languages.TryGetValue(System.IO.Path.GetExtension(path), out string? known)) {
            languageId = known;
            return true;
        }

        languageId = "plaintext";
        return IsSmallText(path);
    }

    /// <summary>
    /// The editor's language for each file type it knows. Ids are the editor's own (<c>csharp</c>, <c>json</c>, ...);
    /// C# is the one the language server serves.
    /// </summary>
    private static readonly Dictionary<string, string> Languages = new(StringComparer.OrdinalIgnoreCase) {
        [".cs"] = "csharp",
        [".csx"] = "csharp",
        [".json"] = "json",
        [".jsonc"] = "json",
        [".xml"] = "xml",
        [".xaml"] = "xml",
        [".axaml"] = "xml",
        [".xlf"] = "xml",
        [".config"] = "xml",
        [".csproj"] = "xml",
        [".props"] = "xml",
        [".targets"] = "xml",
        [".sln"] = "plaintext",
        [".slnx"] = "xml",
        [".md"] = "markdown",
        [".txt"] = "plaintext",
        [".yaml"] = "yaml",
        [".yml"] = "yaml",
        [".ts"] = "typescript",
        [".tsx"] = "typescript",
        [".js"] = "javascript",
        [".py"] = "python",
        [".rs"] = "rust",
        [".go"] = "go",
        [".c"] = "c",
        [".h"] = "c",
        [".cpp"] = "cpp",
        [".hpp"] = "cpp",
        [".html"] = "html",
        [".htm"] = "html",
        [".css"] = "css",
        [".scss"] = "scss",
        [".sql"] = "sql",
        [".sh"] = "shell",
        [".bash"] = "shell",
        [".zsh"] = "shell",
        [".ps1"] = "powershell",
        [".bat"] = "bat",
        [".cmd"] = "bat",
        [".svg"] = "xml",
        [".lua"] = "lua",
        [".rb"] = "ruby",
        [".java"] = "java",
        [".kt"] = "kotlin",
        [".ini"] = "ini",
        [".toml"] = "ini",
        [".editorconfig"] = "ini"
    };

    /// <summary>Whether the file is small enough for the editor and holds no NUL byte in its first bytes.</summary>
    private static bool IsSmallText(string path)
    {
        try {
            var info = new FileInfo(path);
            if (info.Length > MaxLength) {
                return false;
            }

            using FileStream stream = info.OpenRead();
            var snippet = new byte[(int)Math.Min(SnippetLength, info.Length)];
            int read = 0;
            while (read < snippet.Length) {
                int count = stream.Read(snippet, read, snippet.Length - read);
                if (count == 0) {
                    return false;
                }

                read += count;
            }

            return Array.IndexOf(snippet, (byte)0) < 0;
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return false;
        }
    }
}
