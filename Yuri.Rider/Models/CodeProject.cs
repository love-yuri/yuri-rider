namespace Yuri.Rider.Models;

/// <summary>
/// A C# workspace the app can open: a solution file (.sln, .slnx) or a project file (.csproj). The files shown in the
/// tree are those under <see cref="RootDirectory" />; what the language server loads is <see cref="SolutionFile" />,
/// or else <see cref="ProjectFiles" />.
/// </summary>
public sealed class CodeProject {
    /// <summary>The extensions of the files "Open project" takes: a solution or a project.</summary>
    public static readonly string[] FileExtensions = [".sln", ".slnx", ".csproj"];

    /// <summary>The extensions of the files the language server loads as a solution.</summary>
    private static readonly string[] SolutionExtensions = [".sln", ".slnx"];

    private CodeProject(string name, string rootDirectory, string? solutionFile, IReadOnlyList<string> projectFiles) {
        Name = name;
        RootDirectory = rootDirectory;
        SolutionFile = solutionFile;
        ProjectFiles = projectFiles;
    }

    /// <summary>The name shown for the project: the file's name without its extension.</summary>
    public string Name { get; }

    /// <summary>The folder whose files are shown in the tree: the one the opened file is in.</summary>
    public string RootDirectory { get; }

    /// <summary>The solution file the language server loads; null for a project file.</summary>
    public string? SolutionFile { get; }

    /// <summary>The project files the language server loads when there is no solution; empty otherwise.</summary>
    public IReadOnlyList<string> ProjectFiles { get; }

    /// <summary>Whether <paramref name="path" /> is a solution or project file this app opens directly.</summary>
    public static bool IsProjectFile(string path) {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return Array.IndexOf(FileExtensions, extension) >= 0;
    }

    /// <summary>The workspace of the solution or project file at <paramref name="path" />; null when the path is neither.</summary>
    public static CodeProject? Open(string path) {
        if (!File.Exists(path) || !IsProjectFile(path)) {
            return null;
        }

        path = Path.GetFullPath(path);
        bool isSolution = Array.IndexOf(SolutionExtensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;
        return new CodeProject(Path.GetFileNameWithoutExtension(path), Path.GetDirectoryName(path)!, isSolution ? path : null,
            isSolution ? [] : [path]);
    }
}
