using System.Collections;
using Avalonia.Media;
using TKCode.Arc.Icons.Lucide;

namespace Yuri.Rider.Models;

/// <summary>
/// One row of the Explorer: a folder with its entries, or a file. The tree is read when the project opens; a folder
/// that is a build output or a tool's own folder (<c>bin</c>, <c>obj</c>, <c>.git</c>, ...) is left out. A XAML
/// file is a row with an entry of its own under it: its code-behind (<c>MainWindow.axaml.cs</c> lies under
/// <c>MainWindow.axaml</c>), the way Rider shows a file and the files that depend on it.
/// </summary>
public sealed class ExplorerNode {
    /// <summary>The folders left out of the Explorer, besides the hidden ones.</summary>
    private static readonly string[] SkippedFolders = ["bin", "obj"];

    /// <summary>
    /// How paths are compared: whatever their case on the file systems that do not tell cases apart (Windows, macOS),
    /// since a solution file can spell a project's path otherwise than the disk does.
    /// </summary>
    private static readonly StringComparison FileNameComparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>The icon the node was given at its creation, for a solution's and a project's own node; null for any other.</summary>
    private readonly LucideIconKind? _kind;

    /// <summary>The node's icon once it was made: a geometry is made once and kept.</summary>
    private Geometry? _icon;

    private ExplorerNode(string name, string fullPath, bool isFolder, IReadOnlyList<ExplorerNode> children,
                         LucideIconKind? kind = null)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Children = children;
        _kind = kind;
    }

    /// <summary>Creates the node of a file.</summary>
    /// <param name="fullPath">The file's full path.</param>
    public ExplorerNode(string fullPath) : this(System.IO.Path.GetFileName(fullPath), fullPath, false, [])
    {
    }

    /// <summary>Creates the node of a file that has files under it, in the order they are shown in.</summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="children">The files under it: the code-behind of a XAML file.</param>
    public ExplorerNode(string fullPath, IReadOnlyList<ExplorerNode> children)
        : this(System.IO.Path.GetFileName(fullPath), fullPath, false, children)
    {
    }

    /// <summary>
    /// The tree for the Explorer's file view of the folder <paramref name="root" />: one folder node for it, holding
    /// its entries (folders first, each group by name). Symlinked folders are not followed.
    /// </summary>
    /// <param name="root">The folder whose files the tree holds.</param>
    public static ExplorerNode Load(string root)
    {
        return new ExplorerNode(new DirectoryInfo(root).Name, root, true, LoadEntries(root, null));
    }

    /// <summary>
    /// The tree for the Explorer's solution view of <paramref name="solutionFile" /> (a .sln, a .slnx, or a project
    /// file): the projects the solution lists, in its order, each a node holding its project file and then the
    /// entries of its folder. Under a solution of several projects they lie under a node for the solution; a
    /// solution of one project is that project. What git ignores is left out of the projects (GitIgnoreRules), with
    /// what the file view leaves out; nothing else of the solution's folder is shown.
    /// </summary>
    /// <param name="solutionFile">The solution file, or a project file.</param>
    public static ExplorerNode LoadSolution(string solutionFile)
    {
        IReadOnlyList<string> projects = SolutionProjects.Read(solutionFile);
        if (projects.Count == 1) {
            return LoadProject(projects[0]);
        }

        ExplorerNode[] nodes = [.. projects.Select(LoadProject)];
        return new ExplorerNode(Path.GetFileNameWithoutExtension(solutionFile), Path.GetDirectoryName(solutionFile)!, true, nodes,
            LucideIconKind.Package);
    }

    /// <summary>
    /// The node of the project at <paramref name="projectFile" />: its project file first, then the entries of its
    /// folder with what git ignores left out. Git's rules are read from the root of the repository the project lies
    /// in down to the project's folder.
    /// </summary>
    private static ExplorerNode LoadProject(string projectFile)
    {
        string folder = Path.GetDirectoryName(projectFile)!;
        // The project's file is the first entry under the project; the entries of its folder leave it out.
        List<ExplorerNode> children = [new ExplorerNode(projectFile), .. LoadEntries(folder, GitIgnoreRules.For(folder))
            .Where(node => !string.Equals(node.FullPath, projectFile, FileNameComparison))];
        return new ExplorerNode(Path.GetFileNameWithoutExtension(projectFile), folder, true, children, LucideIconKind.FileCog);
    }

    /// <summary>Gives the Arc TreeView the children of a node (<c>ChildrenSelector</c>).</summary>
    public static readonly Func<object, IEnumerable?> SelectChildren = node => ((ExplorerNode)node).Children;

    /// <summary>Gives the Arc TreeView the label of a node (<c>HeaderSelector</c>).</summary>
    public static readonly Func<object, string?> SelectName = node => ((ExplorerNode)node).Name;

    /// <summary>Gives the Arc TreeView the icon of a node (<c>IconSelector</c>).</summary>
    public static readonly Func<object, Geometry?> SelectIcon = node => ((ExplorerNode)node).Icon;

    /// <summary>The file's or folder's name.</summary>
    public string Name { get; }

    /// <summary>The full path of the file or folder.</summary>
    public string FullPath { get; }

    /// <summary>Whether the node is a folder.</summary>
    public bool IsFolder { get; }

    /// <summary>
    /// The entries under the node, by the order they are shown in: a folder's, or a XAML file's code-behind; empty
    /// for any other file.
    /// </summary>
    public IReadOnlyList<ExplorerNode> Children { get; }

    /// <summary>
    /// The file's icon for the kind of file it is (source, project, solution, text), or for a solution's or a
    /// project's own node; null for the tree's own icons.
    /// </summary>
    public Geometry? Icon => _icon ??= _kind is { } kind ? Lucide.Geometry(kind) : CreateIcon();

    /// <summary>The icon of a file by its extension; null for a folder, or a file of a kind that has none.</summary>
    private Geometry? CreateIcon()
    {
        if (IsFolder) {
            return null;
        }

        return System.IO.Path.GetExtension(FullPath).ToLowerInvariant() switch {
            ".cs" => Lucide.Geometry(LucideIconKind.FileCode),
            ".csproj" or ".props" or ".targets" => Lucide.Geometry(LucideIconKind.FileCog),
            ".sln" or ".slnx" => Lucide.Geometry(LucideIconKind.Package),
            ".json" => Lucide.Geometry(LucideIconKind.FileJson),
            ".md" => Lucide.Geometry(LucideIconKind.FileText),
            ".axaml" or ".xaml" => Lucide.Geometry(LucideIconKind.CodeXml),
            _ => null
        };
    }

    /// <summary>
    /// The entries of a folder, each group by name; an empty list for one that cannot be read. A code-behind is not
    /// an entry beside its XAML file: it is the one file under it (see <see cref="CodeBehindLinks.XamlOfCodeBehind" />).
    /// Where there are <paramref name="ignores" />, what git ignores is left out as well.
    /// </summary>
    private static IReadOnlyList<ExplorerNode> LoadEntries(string folder, GitIgnoreRules? ignores)
    {
        bool IsIgnored(string path, bool isFolder) => ignores is { } rules && rules.IsIgnored(path, isFolder);

        var nodes = new List<ExplorerNode>();
        try {
            foreach (string directory in Directory.EnumerateDirectories(folder)) {
                if (IsSkipped(System.IO.Path.GetFileName(directory)) || new DirectoryInfo(directory).LinkTarget is not null ||
                    IsIgnored(directory, true)) {
                    continue;
                }

                nodes.Add(new ExplorerNode(System.IO.Path.GetFileName(directory), directory, true,
                    LoadEntries(directory, ignores?.Into(directory))));
            }

            nodes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            IOrderedEnumerable<string> filesOnDisk = Directory.EnumerateFiles(folder)
                .OrderBy(System.IO.Path.GetFileName, StringComparer.OrdinalIgnoreCase);

            // The code-behinds of each XAML file, which lie under it instead of beside it.
            var files = new List<string>();
            var codeBehinds = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in filesOnDisk) {
                if (IsIgnored(path, false)) {
                    continue;
                }

                // A code-behind whose XAML file git ignores is a file of its own.
                if (CodeBehindLinks.XamlOfCodeBehind(path) is not { } xaml || IsIgnored(xaml, false)) {
                    files.Add(path);
                } else if (codeBehinds.TryGetValue(xaml, out List<string>? children)) {
                    children.Add(path);
                } else {
                    codeBehinds[xaml] = [path];
                }
            }

            foreach (string path in files) {
                ExplorerNode[] under = codeBehinds.TryGetValue(path, out List<string>? children)
                    ? [.. children.Select(codeBehind => new ExplorerNode(codeBehind))]
                    : [];
                nodes.Add(new ExplorerNode(path, under));
            }
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            // A folder that cannot be read (it went away, or it is not ours) shows as empty.
        }

        return nodes;
    }

    /// <summary>Whether a folder is left out of the Explorer: a hidden one, or a build output.</summary>
    private static bool IsSkipped(string name)
    {
        return name.StartsWith('.') || Array.IndexOf(SkippedFolders, name) >= 0;
    }
}
