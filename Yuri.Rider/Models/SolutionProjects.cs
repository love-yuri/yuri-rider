using System.Xml;
using System.Xml.Linq;

namespace Yuri.Rider.Models;

/// <summary>
/// The projects a solution file lists: those of a .sln or a .slnx file. The Explorer's solution view shows these
/// projects and nothing else of the solution's folder (see <see cref="ExplorerNode.LoadSolution" />).
/// </summary>
public static class SolutionProjects {
    /// <summary>The type of a solution folder in a .sln file: a group of the solution's own, with no file on disk.</summary>
    private const string SolutionFolderType = "{2150E333-8FDC-42A3-9474-1A3956D46DE8}";

    /// <summary>
    /// The project files <paramref name="solutionFile" /> lists, as full paths in the order of the solution, without
    /// the ones that are not on disk. A project file (.csproj) is the solution of that one project. A solution that
    /// cannot be read, or that lists nothing that is there, has none.
    /// </summary>
    /// <param name="solutionFile">The solution file, or a project file.</param>
    public static IReadOnlyList<string> Read(string solutionFile)
    {
        solutionFile = Path.GetFullPath(solutionFile);
        string folder = Path.GetDirectoryName(solutionFile)!;
        IEnumerable<string> listed = Path.GetExtension(solutionFile).ToLowerInvariant() switch {
            ".sln" => Classic(solutionFile),
            ".slnx" => Xml(solutionFile),
            _ => [solutionFile]
        };

        var projects = new List<string>();
        foreach (string path in listed) {
            try {
                // A solution lists its projects relative to its own folder.
                string full = Path.GetFullPath(path, folder);
                // A project that is not on disk has nothing to show.
                if (File.Exists(full)) {
                    projects.Add(full);
                }
            } catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) {
                // A path that is not one is left out.
            }
        }

        return projects;
    }

    /// <summary>
    /// The project paths a .sln file lists, relative to the solution: the second quoted text of each
    /// <c>Project(...)</c> line, which is the project's path (the first is its name). A file that cannot be read
    /// lists none.
    /// </summary>
    private static IReadOnlyList<string> Classic(string solutionFile)
    {
        string[] lines;
        try {
            lines = File.ReadAllLines(solutionFile);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException) {
            return [];
        }

        var paths = new List<string>();
        foreach (string line in lines) {
            // Project("<type>") = "<name>", "<path>", "{<id>}". A solution folder is written the same way, with the
            // type of one and its name where the path goes: it is not a project.
            ReadOnlySpan<char> text = line.AsSpan().TrimStart();
            if (!text.StartsWith("Project(") || text.Contains(SolutionFolderType, StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            int nameStart = Quote(text, Quote(text, text.IndexOf('=')));
            int nameEnd = Quote(text, nameStart + 1);
            int pathStart = Quote(text, nameEnd + 1);
            int pathEnd = Quote(text, pathStart + 1);
            if (pathEnd > pathStart) {
                paths.Add(text[(pathStart + 1)..pathEnd].ToString());
            }
        }

        return paths;
    }

    /// <summary>
    /// The project paths a .slnx file lists, relative to the solution: the <c>Path</c> of every <c>Project</c>
    /// element, whichever folder of the solution it lies in. A file that cannot be read lists none.
    /// </summary>
    private static IReadOnlyList<string> Xml(string solutionFile)
    {
        try {
            return XDocument.Load(solutionFile).Descendants()
                .Where(element => element.Name.LocalName == "Project")
                .Select(element => (string?)element.Attribute("Path") ?? "")
                .Where(path => path.Length > 0)
                .ToList();
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException) {
            return [];
        }
    }

    /// <summary>
    /// Where the next double quote of <paramref name="text" /> is, from <paramref name="from" /> on; -1 when there is
    /// none.
    /// </summary>
    private static int Quote(ReadOnlySpan<char> text, int from)
    {
        for (int i = Math.Max(from, 0); i < text.Length; i++) {
            if (text[i] == '"') {
                return i;
            }
        }

        return -1;
    }
}
