namespace Yuri.Rider.Models;

/// <summary>Names in the text of a document, at the positions the editor counts (lines and columns from 1).</summary>
public static class Identifiers {
    /// <summary>
    /// The identifier at <paramref name="line" /> : <paramref name="column" />, or the one the column just left when
    /// the position is the character after a name (a click lands there at times): the run of letters, digits and
    /// underscores around it, without the <c>@</c> that only escapes a keyword. Null when no identifier is there.
    /// </summary>
    /// <param name="text">The document's text.</param>
    /// <param name="line">The line, counting from 1.</param>
    /// <param name="column">The column, counting from 1.</param>
    public static string? At(string text, int line, int column)
    {
        string[] lines = text.Split('\n');
        if (line < 1 || line > lines.Length) {
            return null;
        }

        string content = lines[line - 1];
        int index = column - 1;
        if (index >= content.Length || !IsPart(content[index])) {
            index--;
        }

        if (index < 0 || !IsPart(content[index])) {
            return null;
        }

        int start = index;
        while (start > 0 && IsPart(content[start - 1])) {
            start--;
        }

        int end = index + 1;
        while (end < content.Length && IsPart(content[end])) {
            end++;
        }

        return start < index && content[start] == '@' ? content[(start + 1)..end] : content[start..end];
    }

    /// <summary>Whether the character can be part of a C# name.</summary>
    /// <param name="c">The character.</param>
    private static bool IsPart(char c)
    {
        return char.IsLetterOrDigit(c) || c == '_';
    }
}
