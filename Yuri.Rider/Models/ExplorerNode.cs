using System.Collections;
using Avalonia.Media;
using Yuri.Rider.Controls;

namespace Yuri.Rider.Models;

/// <summary>
/// One row of the file tree: a folder with its entries, or a file. The tree is read when the project opens; a folder
/// that is a build output or a tool's own folder (<c>bin</c>, <c>obj</c>, <c>.git</c>, ...) is left out. A XAML file
/// is a row with an entry of its own under it: its code-behind (<c>MainWindow.axaml.cs</c> lies under
/// <c>MainWindow.axaml</c>), the way Rider shows a file and the files that depend on it.
/// </summary>
public sealed class ExplorerNode {
    /// <summary>The folders left out of the tree, besides the hidden ones.</summary>
    private static readonly string[] SkippedFolders = ["bin", "obj"];

    /// <summary>The node's icon once it was made: a geometry is made once and kept.</summary>
    private Geometry? _icon;

    private ExplorerNode(string name, string fullPath, bool isFolder, IReadOnlyList<ExplorerNode> children) {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Children = children;
    }

    /// <summary>Creates the node of a file.</summary>
    /// <param name="fullPath">The file's full path.</param>
    public ExplorerNode(string fullPath) : this(System.IO.Path.GetFileName(fullPath), fullPath, false, []) {
    }

    /// <summary>Creates the node of a file that has files under it, in the order they are shown in.</summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <param name="children">The files under it: the code-behind of a XAML file.</param>
    public ExplorerNode(string fullPath, IReadOnlyList<ExplorerNode> children)
        : this(System.IO.Path.GetFileName(fullPath), fullPath, false, children) {
    }

    /// <summary>
    /// The tree of the folder <paramref name="root" />: one folder node for it, holding its entries (folders first,
    /// each group by name). Symlinked folders are not followed.
    /// </summary>
    /// <param name="root">The folder whose files the tree holds.</param>
    public static ExplorerNode Load(string root) {
        return new ExplorerNode(new DirectoryInfo(root).Name, root, true, LoadEntries(root));
    }

    /// <summary>Gives the tree view the children of a node (<c>ChildrenSelector</c>).</summary>
    public static readonly Func<object, IEnumerable?> SelectChildren = node => ((ExplorerNode)node).Children;

    /// <summary>Gives the tree view the label of a node (<c>HeaderSelector</c>).</summary>
    public static readonly Func<object, string?> SelectName = node => ((ExplorerNode)node).Name;

    /// <summary>Gives the tree view the icon of a node (<c>IconSelector</c>).</summary>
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
    /// The file's icon for the kind of file it is (source, project, solution, markup, data, text); null for a folder
    /// and for a file of any other kind, which get the tree's own.
    /// </summary>
    public Geometry? Icon => _icon ??= CreateIcon();

    /// <summary>The icon of a file by its extension; null for a folder, or a file of a kind that has none.</summary>
    private Geometry? CreateIcon() {
        if (IsFolder) {
            return null;
        }

        return System.IO.Path.GetExtension(FullPath).ToLowerInvariant() switch {
            ".cs" => Icons.FileCode,
            ".csproj" => Icons.FileCog,
            ".sln" or ".slnx" => Icons.Package,
            ".axaml" or ".xaml" => Icons.CodeXml,
            ".json" => Icons.FileJson,
            ".md" => Icons.FileText,
            _ => null
        };
    }

    /// <summary>
    /// The entries of a folder, each group by name; an empty list for one that cannot be read. A code-behind is not
    /// an entry beside its XAML file: it is the one file under it (see <see cref="CodeBehindLinks.XamlOfCodeBehind" />).
    /// </summary>
    private static IReadOnlyList<ExplorerNode> LoadEntries(string folder) {
        var nodes = new List<ExplorerNode>();
        try {
            foreach (string directory in Directory.EnumerateDirectories(folder)) {
                if (IsSkipped(System.IO.Path.GetFileName(directory)) || new DirectoryInfo(directory).LinkTarget is not null) {
                    continue;
                }

                nodes.Add(new ExplorerNode(System.IO.Path.GetFileName(directory), directory, true, LoadEntries(directory)));
            }

            nodes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            IEnumerable<string> filesOnDisk = Directory.EnumerateFiles(folder)
                .OrderBy(System.IO.Path.GetFileName, StringComparer.OrdinalIgnoreCase);

            // The code-behinds of each XAML file, which lie under it instead of beside it.
            var files = new List<string>();
            var codeBehinds = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in filesOnDisk) {
                if (CodeBehindLinks.XamlOfCodeBehind(path) is not { } xaml) {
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

    /// <summary>Whether a folder is left out of the tree: a hidden one, or a build output.</summary>
    private static bool IsSkipped(string name) {
        return name.StartsWith('.') || Array.IndexOf(SkippedFolders, name) >= 0;
    }
}
