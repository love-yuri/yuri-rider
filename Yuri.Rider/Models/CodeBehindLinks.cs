using System.Text.RegularExpressions;

namespace Yuri.Rider.Models;

/// <summary>
/// The links between a XAML file and its code-behind: which file is the other half of the pair (the Explorer shows
/// the code-behind under its XAML file), and where in it a name the XAML uses is defined (Ctrl+click on an event
/// attribute or on <c>x:Class</c> jumps there).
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
    public static string? CounterpartPath(string fullPath)
    {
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
    /// The XAML file a code-behind is shown under in the Explorer: the other half of its pair
    /// (<c>Foo.axaml.cs</c> → <c>Foo.axaml</c>). Null for a file that is no code-behind, and for one whose XAML
    /// file is not there.
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    public static string? XamlOfCodeBehind(string fullPath)
    {
        return fullPath.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ? CounterpartPath(fullPath) : null;
    }

    /// <summary>
    /// Where the XAML name under a position is defined in the code-behind: the handler of an event attribute
    /// (<c>Click="OnApply"</c> → <c>void OnApply(...)</c>), or the class of <c>x:Class</c>. The position may be on
    /// the attribute or in its value. Null when the name is no code or its definition is not in the code-behind.
    /// </summary>
    /// <param name="xamlText">The text of the XAML document the position is in.</param>
    /// <param name="counterpartPath">The full path of the code-behind.</param>
    /// <param name="counterpartText">The text of the code-behind.</param>
    /// <param name="line">The line of the position, counting from 1.</param>
    /// <param name="column">The column of the position, counting from 1.</param>
    public static NavigationTarget? FindJumpTarget(string xamlText, string counterpartPath, string counterpartText,
        int line, int column)
    {
        string[] lines = xamlText.Split('\n');
        if (line < 1 || line > lines.Length) {
            return null;
        }

        string lineText = lines[line - 1].TrimEnd('\r');
        foreach (Match attribute in Regex.Matches(lineText, "([\\w:.-]+)=\"([^\"]*)\"")) {
            Group name = attribute.Groups[1];
            Group value = attribute.Groups[2];
            // The column is on the attribute when it is on its name or in its value.
            bool onName = column >= name.Index + 1 && column <= name.Index + name.Length;
            bool onValue = column >= value.Index + 1 && column <= value.Index + value.Length;
            if (!onName && !onValue) {
                continue;
            }

            return name.Value.EndsWith(":Class", StringComparison.Ordinal)
                ? FindType(counterpartPath, counterpartText, value.Value)
                : FindMethod(counterpartPath, counterpartText, value.Value);
        }

        return null;
    }

    /// <summary>Where the code-behind declares the class <paramref name="typeName" /> names (the part after the last dot).</summary>
    private static NavigationTarget? FindType(string counterpartPath, string counterpartText, string typeName)
    {
        string simple = typeName[(typeName.LastIndexOf('.') + 1)..];
        if (simple.Length == 0) {
            return null;
        }

        return FindLine(counterpartPath, counterpartText,
            new Regex($@"\b(?:class|record|struct|interface)\s+{Regex.Escape(simple)}\b"));
    }

    /// <summary>Where the code-behind declares the method <paramref name="methodName" /> (an event handler).</summary>
    private static NavigationTarget? FindMethod(string counterpartPath, string counterpartText, string methodName)
    {
        if (methodName.Length == 0 || !char.IsLetter(methodName[0]) && methodName[0] != '_') {
            return null;
        }

        return FindLine(counterpartPath, counterpartText, new Regex($@"\bvoid\s+{Regex.Escape(methodName)}\s*\("));
    }

    /// <summary>The first line of the code-behind the pattern matches, as a jump to it.</summary>
    private static NavigationTarget? FindLine(string counterpartPath, string counterpartText, Regex pattern)
    {
        Match match = pattern.Match(counterpartText);
        if (!match.Success) {
            return null;
        }

        int line = 1;
        foreach (char character in counterpartText.AsSpan(0, match.Index)) {
            if (character == '\n') {
                line++;
            }
        }

        return new NavigationTarget(counterpartPath, line, 1);
    }
}
