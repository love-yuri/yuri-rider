using System.Collections;
using Avalonia.Media;
using TKCode.Arc.Icons.Lucide;

namespace Rider.Models;

/// <summary>
/// One row of the Explorer: a folder with its entries, or a file. The tree is read when the project opens; a folder
/// that is a build output or a tool's own folder (<c>bin</c>, <c>obj</c>, <c>.git</c>, ...) is left out.
/// </summary>
public sealed class ExplorerNode {
    /// <summary>The folders left out of the Explorer, besides the hidden ones.</summary>
    private static readonly string[] SkippedFolders = ["bin", "obj"];

    private Geometry? _icon;

    private ExplorerNode(string name, string fullPath, bool isFolder, IReadOnlyList<ExplorerNode> children)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Children = children;
    }

    /// <summary>Creates the node of a file.</summary>
    /// <param name="fullPath">The file's full path.</param>
    public ExplorerNode(string fullPath) : this(System.IO.Path.GetFileName(fullPath), fullPath, false, [])
    {
    }

    /// <summary>
    /// The tree of <paramref name="root" />: one folder node for it, holding its entries (folders first, each group by
    /// name). Symlinked folders are not followed.
    /// </summary>
    public static ExplorerNode Load(string root)
    {
        return new ExplorerNode(new DirectoryInfo(root).Name, root, true, LoadEntries(root));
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

    /// <summary>The folder's entries, by the order they are shown in; empty for a file.</summary>
    public IReadOnlyList<ExplorerNode> Children { get; }

    /// <summary>
    /// The file's icon for the kind of file it is (source, project, solution, text), or null for the tree's own icons.
    /// </summary>
    public Geometry? Icon => _icon ??= CreateIcon();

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

    /// <summary>The entries of a folder; an empty list for one that cannot be read.</summary>
    private static IReadOnlyList<ExplorerNode> LoadEntries(string folder)
    {
        var nodes = new List<ExplorerNode>();
        try {
            foreach (string directory in Directory.EnumerateDirectories(folder)) {
                if (IsSkipped(System.IO.Path.GetFileName(directory)) || new DirectoryInfo(directory).LinkTarget is not null) {
                    continue;
                }

                nodes.Add(new ExplorerNode(System.IO.Path.GetFileName(directory), directory, true, LoadEntries(directory)));
            }

            nodes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            nodes.AddRange(Directory.EnumerateFiles(folder).Select(path => new ExplorerNode(path))
                .OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase));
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
