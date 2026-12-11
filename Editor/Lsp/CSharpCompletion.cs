// What accepting a completion item of C# puts in beyond the text the server gave, and where the cursor ends: the
// parentheses of a call, the subscription of an event. Written for this package, for the Roslyn language server: its
// items say what a symbol is (the kind) and, once resolved, its signature in the documentation, and nothing of the
// context, which the line the item is completed in tells.
//  - a method is accepted as a call: "()" goes in after its name, the cursor between the parentheses. So is a type
//    after "new". Not in nameof(...), nor after " += " or " -= ", where a method is taken for a delegate. When a
//    character typed accepts the item, ".", ";" and "?" keep the parentheses (the cursor ends after them, for the
//    character there); any other character takes the name alone, "(" included: the editor closes that one itself;
//  - an event reached through a member access, where it starts a line of its own, is accepted as subscribed to:
//    "Name += (parameters) => { };", the cursor in the braces. The parameters are those of the event's delegate, which
//    resolving the item names: EventHandler's are sender and e, Action's and Func's are counted, a delegate declared in
//    the solution's source is read where workspace/symbol finds it, and one of an assembly that is none of these is
//    taken for (sender, e). An event by a simple name (the enclosing type's own, which is read there as well as
//    subscribed to) and one that does not start a line are completed by its name alone.

using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Lsp.Protocol;

namespace Yuri.Rider.Editor.Lsp;

/// <summary>
/// Where on its line a completion item of C# is completed.
/// </summary>
/// <param name="AfterNew">The item follows the keyword <c>new</c>: accepting it creates an object.</param>
/// <param name="ThroughAccess">The item follows a dot: a member of what stands before it.</param>
/// <param name="StartsLine">Nothing but whitespace stands before what the item is a member of: the item starts a statement.</param>
/// <param name="AsDelegate">The item is what nameof(...) is asked for, or what an event is subscribed with (after += or -=): a method is taken for a delegate there.</param>
internal readonly record struct CSharpCompletionSite(bool AfterNew, bool ThroughAccess, bool StartsLine, bool AsDelegate);

/// <summary>
/// What accepting a completion item of C# puts in beyond the server's text; the head of the file says what and when.
/// </summary>
internal static class CSharpCompletion
{
    /// <summary>The parameters of a handler for <c>EventHandler</c> and <c>EventHandler&lt;T&gt;</c>.</summary>
    private static readonly string[] s_senderAndArguments = ["sender", "e"];

    /// <summary>The parentheses of a call: the cursor goes between them.</summary>
    public static CompletionItemTail Call { get; } = new("()", 1) { CommitCharacters = ".;?" };

    /// <summary>
    /// Where on its line an item is completed: <paramref name="before"/> is the text of the line before the item's text.
    /// </summary>
    public static CSharpCompletionSite At(ReadOnlySpan<char> before)
    {
        before = before.TrimEnd();
        var afterNew = before.EndsWith("new") && !EndsName(before[..^3]);
        var throughAccess = before.EndsWith(".");
        // What stands before what the item is a member of ("handler +=" before "order." in "handler += order.Changed"):
        // nothing, and the item starts a line; an operator that subscribes, and a method is taken for a delegate.
        var target = throughAccess ? before[..^1].TrimEnd() : [];
        var head = throughAccess ? target[..^ChainLength(target)].TrimEnd() : before;
        return new CSharpCompletionSite(
            afterNew,
            throughAccess,
            throughAccess && head.IsEmpty,
            head.EndsWith("nameof(") || head.EndsWith("+=") || head.EndsWith("-="));
    }

    /// <summary>
    /// Whether the item of <paramref name="kind"/>, which the server gives as <paramref name="label"/> and
    /// <paramref name="insertText"/>, is accepted as a call where <paramref name="site"/> is: a method; a type after
    /// "new", unless it is generic (that takes type arguments first). Not a snippet, which says itself what goes in,
    /// nor where a method is taken for a delegate.
    /// </summary>
    public static bool IsCall(CompletionItemKind kind, string label, string insertText, CompletionItemInsertTextRule rules, in CSharpCompletionSite site)
    {
        if ((rules & CompletionItemInsertTextRule.InsertAsSnippet) != 0 || site.AsDelegate || !IsItsName(label, insertText))
        {
            return false;
        }

        if (kind is CompletionItemKind.Method or CompletionItemKind.Function or CompletionItemKind.Constructor)
        {
            return true;
        }

        return site.AfterNew && label == insertText && (kind is CompletionItemKind.Class or CompletionItemKind.Struct);
    }

    /// <summary>
    /// Whether the item is an event that accepting it subscribes to: one of another type, where it starts a line of its
    /// own. An event by a simple name is the enclosing type's own, which is read there as well as subscribed to.
    /// </summary>
    public static bool IsSubscription(CompletionItemKind kind, in CSharpCompletionSite site) =>
        kind == CompletionItemKind.Event && site.ThroughAccess && site.StartsLine;

    /// <summary>
    /// The subscription of an event whose handler takes <paramref name="parameters"/>: " += (...) => { };", the cursor
    /// in the braces.
    /// </summary>
    public static CompletionItemTail Subscription(IReadOnlyList<string> parameters)
    {
        var text = " += (" + string.Join(", ", parameters) + ") => { };";
        return new CompletionItemTail(text, text.IndexOf("{ ", StringComparison.Ordinal) + 2);
    }

    /// <summary>
    /// The type of the event whose signature the resolved item's <paramref name="documentation"/> shows: the
    /// documentation's first code block, <c>EventHandler&lt;OrderEventArgs&gt; Order.Placed</c>, names the type before
    /// the event. Null when the documentation is not of that shape.
    /// </summary>
    public static string? EventType(StringOrMarkdown? documentation)
    {
        var content = documentation?.Content;
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        // A documentation without a code block (plain text) is read from its first line; what follows a code block
        // that says nothing is prose.
        string? first = null;
        int blocks = 0;
        foreach (var line in content.Split('\n'))
        {
            var text = line.AsSpan().Trim();
            if (text.StartsWith("```"))
            {
                blocks++;
            }
            else if (!text.IsEmpty)
            {
                if (blocks == 1)
                {
                    return TypeBefore(text);
                }

                first ??= text.ToString();
            }
        }

        return blocks > 0 || first is null ? null : TypeBefore(first);
    }

    /// <summary>The type in a line of the shape "<c>EventHandler&lt;T&gt; Order.Placed</c>": what stands before the name, which is the last word.</summary>
    private static string? TypeBefore(ReadOnlySpan<char> line)
    {
        int name = line.LastIndexOfAny(' ', '\t');
        var type = line[..(name < 0 ? 0 : name)].TrimEnd().TrimEnd('?');
        return type.IsEmpty ? null : type.ToString();
    }

    /// <summary>The name to ask the server's symbols for: the type's own, without a namespace and without type arguments.</summary>
    public static string SymbolName(string type) => Own(type)[(Own(type).LastIndexOf('.') + 1)..].ToString();

    /// <summary>
    /// The parameters of a handler for a delegate every C# programmer knows by sight: <c>EventHandler</c>'s sender and
    /// e, as many as <c>Action</c> takes and one fewer than <c>Func</c> takes. Null for any other: its declaration says.
    /// </summary>
    public static IReadOnlyList<string>? KnownParameters(string type)
    {
        var own = Own(type);
        if (own.SequenceEqual("EventHandler"))
        {
            return s_senderAndArguments;
        }

        if (own.SequenceEqual("Action"))
        {
            return Arguments(TypeArgumentCount(type));
        }

        return own.SequenceEqual("Func") ? Arguments(Math.Max(0, TypeArgumentCount(type) - 1)) : null;
    }

    /// <summary>
    /// What a handler takes for a delegate whose declaration was not to be had: nearly every event of an assembly that
    /// is not an EventHandler passes its sender and its arguments.
    /// </summary>
    public static IReadOnlyList<string> AssumedParameters => s_senderAndArguments;

    /// <summary>
    /// The parameters of the delegate named by <paramref name="name"/> in <paramref name="text"/>: the range is the
    /// server's (0-based line, UTF-16 character). Null when the declaration is not to be read there, as the file may
    /// have changed since the server found it.
    /// </summary>
    public static IReadOnlyList<string>? SourceParameters(string text, LspRange name)
    {
        int start = Offset(text, name.Start);
        int end = Offset(text, name.End);
        if (start < 0 || end <= start || end > text.Length || !IsIdentifier(text.AsSpan(start, end - start)))
        {
            return null;
        }

        // The parameter list follows the name and, of a generic delegate, its type parameters.
        int list = text.IndexOf('(', end);
        if (list < 0)
        {
            return null;
        }

        var between = text.AsSpan(end, list - end).Trim();
        if (!between.IsEmpty && (!between.StartsWith('<') || !between.EndsWith('>') || between.IndexOfAny(";{}=()".AsSpan()) >= 0))
        {
            return null;
        }

        for (int depth = 0, i = list; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return Parameters(text.AsSpan(list + 1, i - list - 1));
            }
        }

        return null;
    }

    /// <summary>The type's own name: what stands before its type arguments.</summary>
    private static ReadOnlySpan<char> Own(string type) => type.AsSpan(0, type.IndexOf('<') is >= 0 and var open ? open : type.Length);

    /// <summary>
    /// Whether the item's text is its name: the label, or the label of a generic name without the "&lt;&gt;" that
    /// marks it, whose type arguments the person adds.
    /// </summary>
    private static bool IsItsName(string label, string insertText) =>
        insertText == label || label.Length == insertText.Length + 2 && label.EndsWith("<>", StringComparison.Ordinal) && IsIdentifier(insertText);

    private static bool IsIdentifier(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty || char.IsDigit(text[0]))
        {
            return false;
        }

        foreach (var c in text)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    private static bool EndsName(ReadOnlySpan<char> text) => !text.IsEmpty && (char.IsLetterOrDigit(text[^1]) || text[^1] == '_');

    /// <summary>
    /// How much of the end of <paramref name="target"/> is one name with what it is made of and followed by (a dot,
    /// type arguments, a call's parentheses, an index's brackets, a question mark): the member access's own target.
    /// </summary>
    private static int ChainLength(ReadOnlySpan<char> target)
    {
        int i = target.Length;
        while (i > 0)
        {
            char c = target[i - 1];
            if (c is ')' or ']')
            {
                // what a call or an index holds, to its opening bracket
                char closing = c;
                char opening = c == ')' ? '(' : '[';
                for (int depth = 0; i > 0;)
                {
                    c = target[--i];
                    if (c == closing)
                    {
                        depth++;
                    }
                    else if (c == opening && --depth == 0)
                    {
                        break;
                    }
                }
            }
            else if (char.IsLetterOrDigit(c) || c is '_' or '.' or '?' or '<' or '>' or ',')
            {
                i--;
            }
            else
            {
                break;
            }
        }

        return target.Length - i;
    }

    /// <summary>How many type arguments <paramref name="type"/> has.</summary>
    private static int TypeArgumentCount(string type)
    {
        int open = type.IndexOf('<');
        if (open < 0)
        {
            return 0;
        }

        int count = 1;
        for (int depth = 0, i = open + 1; i < type.Length; i++)
        {
            switch (type[i])
            {
                case '<':
                    depth++;
                    break;
                case '>':
                    if (--depth < 0)
                    {
                        return count;
                    }

                    break;
                case ',' when depth == 0:
                    count++;
                    break;
            }
        }

        return count;
    }

    private static string[] Arguments(int count)
    {
        var names = new string[count];
        for (var i = 0; i < count; i++)
        {
            names[i] = "arg" + (i + 1);
        }

        return names;
    }

    /// <summary>Where a protocol position is in the file's text; -1 for a line the text does not have.</summary>
    private static int Offset(string text, LspPosition position)
    {
        int start = 0;
        for (int line = 0; line < position.Line; line++)
        {
            int end = text.IndexOf('\n', start);
            if (end < 0)
            {
                return -1;
            }

            start = end + 1;
        }

        return start + Math.Min(position.Character, LineEnd(text, start) - start);
    }

    /// <summary>Where the line that starts at <paramref name="start"/> ends, without its line break.</summary>
    private static int LineEnd(string text, int start)
    {
        int end = text.AsSpan(start).IndexOfAny('\r', '\n');
        return end < 0 ? text.Length : start + end;
    }

    /// <summary>
    /// The names of the parameters a delegate's parameter list declares: a parameter's name is its last word. A
    /// parameter whose name is not to be read is the n-th argument.
    /// </summary>
    private static IReadOnlyList<string> Parameters(ReadOnlySpan<char> list)
    {
        list = list.Trim();
        if (list.IsEmpty)
        {
            return [];
        }

        List<string> names = [];
        int start = 0;
        for (int depth = 0, i = 0; i <= list.Length; i++)
        {
            switch (i < list.Length ? list[i] : ',')
            {
                case '<':
                case '(':
                case '[':
                    depth++;
                    break;
                case '>':
                case ')':
                case ']':
                    depth--;
                    break;
                case ',' when depth == 0:
                    names.Add(Name(list[start..i]) ?? "arg" + (names.Count + 1));
                    start = i + 1;
                    break;
            }
        }

        return names;
    }

    /// <summary>
    /// The name of one parameter, "<c>int count</c>" or "<c>params object[] args = null</c>": its last word once the
    /// default value is off. Null when it has none that can be told from its type ("<c>ref int</c>").
    /// </summary>
    private static string? Name(ReadOnlySpan<char> parameter)
    {
        int equal = parameter.IndexOf('=');
        var declared = (equal >= 0 ? parameter[..equal] : parameter).TrimEnd();
        int end = declared.Length;
        while (end > 0 && (char.IsLetterOrDigit(declared[end - 1]) || declared[end - 1] == '_'))
        {
            end--;
        }

        var name = declared[end..];
        return end > 0 && !declared[..end].Trim().IsEmpty && IsIdentifier(name) && name is not ("ref" or "out" or "in" or "params" or "this")
            ? name.ToString()
            : null;
    }
}
