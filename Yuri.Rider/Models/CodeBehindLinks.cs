namespace Yuri.Rider.Models;

/// <summary>
/// The link between a XAML file and its code-behind: which file is the other half of the pair. The file tree shows the
/// code-behind under its XAML file.
/// </summary>
public static class CodeBehindLinks {
    /// <summary>Whether a file is a XAML document whose code-behind is a file of its own.</summary>
    /// <param name="fullPath">The file's full path.</param>
    public static bool IsXaml(string fullPath) =>
        fullPath.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ||
        fullPath.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The other half of a XAML pair: the code-behind of a XAML file (<c>Foo.axaml</c> → <c>Foo.axaml.cs</c>), or the
    /// XAML file of a code-behind. The other spelling of the XAML extension is tried too. Null when the file is one
    /// of no pair or its other half is not there.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    public static string? CounterpartPath(string fullPath) {
        if (fullPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)) {
            // The file of the same name is the other half only when it is a XAML file (a file of any other kind
            // can share the name: notes.txt and notes.txt.cs).
            string xaml = fullPath[..^3];
            if (IsXaml(xaml) && File.Exists(xaml)) {
                return xaml;
            }

            // Foo.axaml.cs may pair with Foo.xaml, and the other way round.
            string? swapped = xaml.EndsWith(".axaml", StringComparison.OrdinalIgnoreCase)
                ? xaml[..^".axaml".Length] + ".xaml"
                : xaml.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) ? xaml[..^".xaml".Length] + ".axaml" : null;
            return swapped is not null && File.Exists(swapped) ? swapped : null;
        }

        if (IsXaml(fullPath)) {
            string code = fullPath + ".cs";
            return File.Exists(code) ? code : null;
        }

        return null;
    }

    /// <summary>
    /// The XAML file a code-behind is shown under in the file tree: the other half of its pair
    /// (<c>Foo.axaml.cs</c> → <c>Foo.axaml</c>). Null for a file that is no code-behind, and for one whose XAML
    /// file is not there.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    public static string? XamlOfCodeBehind(string fullPath) {
        return fullPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? CounterpartPath(fullPath) : null;
    }
}
