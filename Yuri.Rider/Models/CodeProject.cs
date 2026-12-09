namespace Yuri.Rider.Models;

/// <summary>
/// A C# workspace the app can open: a solution file (.sln, .slnx), a project file (.csproj) or a folder. The files
/// browsed are those under <see cref="RootDirectory" />; <see cref="SolutionFile" /> is what the language server loads.
/// </summary>
public sealed class CodeProject {
    /// <summary>The extensions of the files "Open project" takes: a solution or a project.</summary>
    public static readonly string[] FileExtensions = [".sln", ".slnx", ".csproj"];

    private CodeProject(string name, string rootDirectory, string? solutionFile)
    {
        Name = name;
        RootDirectory = rootDirectory;
        SolutionFile = solutionFile;
    }

    /// <summary>The name shown for the project: the file's name without its extension, or the folder's name.</summary>
    public string Name { get; }

    /// <summary>The folder whose files are browsed: the folder itself, or the one the opened file is in.</summary>
    public string RootDirectory { get; }

    /// <summary>The solution or project file the language server loads; null for a folder until one is found in it.</summary>
    public string? SolutionFile { get; }

    /// <summary>Whether <paramref name="path" /> is a solution or project file this app opens directly.</summary>
    public static bool IsProjectFile(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return Array.IndexOf(FileExtensions, extension) >= 0;
    }

    /// <summary>
    /// The workspace at <paramref name="path" />: a solution or project file, or else a folder. Null when the path is
    /// neither.
    /// </summary>
    public static CodeProject? Open(string path)
    {
        if (File.Exists(path) && IsProjectFile(path)) {
            return new CodeProject(Path.GetFileNameWithoutExtension(path), Path.GetDirectoryName(Path.GetFullPath(path))!,
                Path.GetFullPath(path));
        }

        return Directory.Exists(path)
            ? new CodeProject(new DirectoryInfo(path).Name, Path.GetFullPath(path), null)
            : null;
    }

    /// <summary>
    /// The solution the language server of this workspace loads: the file that was opened, else the first solution or
    /// project file at the root of the folder (a .sln first, then a .slnx, then a .csproj). Null when there is none.
    /// </summary>
    public string? FindSolution()
    {
        if (SolutionFile is not null) {
            return SolutionFile;
        }

        foreach (string extension in FileExtensions) {
            string? file = Directory.EnumerateFiles(RootDirectory, "*" + extension, SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            if (file is not null) {
                return file;
            }
        }

        return null;
    }
}
