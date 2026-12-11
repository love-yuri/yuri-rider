// A completion result and definitions, read straight from the protocol's JSON: a completion list can hold a thousand
// items, which never become DTOs here, and an item keeps its place in the result's memory for completionItem/resolve.
// An item also gets what accepting it puts in for C# (CSharpCompletion): the line it is completed in tells whether
// that is the parentheses of a call, or the handler of an event.
// The other feature results are in LspConvert.Features.cs.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Yuri.Rider.Editor.Engine.Languages;
using Yuri.Rider.Editor.Engine.Model;
using Yuri.Rider.Editor.Lsp.Protocol;

namespace Yuri.Rider.Editor.Lsp;

/// <summary>An item's protocol value, sent back as it came for completionItem/resolve.</summary>
internal sealed class RawCompletionItem(JsonElement value)
{
    public JsonElement Value { get; } = value;

    /// <summary>Whether the item was completed where accepting an event subscribes to it: the handler comes with what resolving the item finds out.</summary>
    public bool Subscription { get; init; }
}

internal static partial class LspConvert
{
    // ---- completion ----

    /// <summary>
    /// A completion result (CompletionItem[] | CompletionList). An item that says not what it replaces keeps the
    /// default range (the feature sets the typed word's range). <paramref name="line"/> is the text of the caret's
    /// line before the caret: with where an item starts in it, it says what accepting the item puts in.
    /// </summary>
    public static CompletionList ToCompletionList(JsonElement result, string line, TextPosition caret)
    {
        var items = default(JsonElement);
        var defaults = default(JsonElement);
        var incomplete = false;
        if (result.ValueKind == JsonValueKind.Array)
        {
            items = result;
        }
        else if (result.ValueKind == JsonValueKind.Object)
        {
            if (result.TryGetProperty("items", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                items = list;
            }
            incomplete = IsTrue(result, "isIncomplete");
            if (result.TryGetProperty("itemDefaults", out var itemDefaults) && itemDefaults.ValueKind == JsonValueKind.Object)
            {
                defaults = itemDefaults;
            }
        }

        var completionItems = new List<CompletionItem>();
        if (items.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in items.EnumerateArray())
            {
                if (ToCompletionItem(element, defaults, line, caret) is { } item)
                {
                    completionItems.Add(item);
                }
            }
        }
        return new CompletionList(completionItems) { IsIncomplete = incomplete };
    }

    /// <summary>
    /// The item as resolving it made it: the documentation, the detail and the edits elsewhere come from the answer
    /// when it has them (the specification leaves the rest of a resolved item the same).
    /// </summary>
    public static CompletionItem? ToResolvedCompletionItem(CompletionItem item, JsonElement resolved)
    {
        if (resolved.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var documentation = resolved.TryGetProperty("documentation", out var documentationValue)
            ? ToDocumentation(ReadStructProperty(documentationValue, s_json.LspStringOrMarkup))
            : null;
        IReadOnlyList<TextEdit>? additionalTextEdits = null;
        if (resolved.TryGetProperty("additionalTextEdits", out var edits) && edits.ValueKind == JsonValueKind.Array)
        {
            additionalTextEdits = ToTextEdits(ReadProperty(edits, s_json.LspTextEditArray));
        }
        return item.Resolved(documentation, String(resolved, "detail"), additionalTextEdits);
    }

    private static CompletionItem? ToCompletionItem(JsonElement element, JsonElement defaults, string line, TextPosition caret)
    {
        if (element.ValueKind != JsonValueKind.Object || String(element, "label") is not { } label)
        {
            return null;
        }
        var insertText = String(element, "insertText") ?? label;
        var range = default(TextRange);
        if (element.TryGetProperty("textEdit", out var edit) && edit.ValueKind == JsonValueKind.Object)
        {
            insertText = String(edit, "newText") ?? insertText;
            // TextEdit {range, newText} | InsertReplaceEdit {insert, replace, newText}: what the item replaces.
            if (!edit.TryGetProperty("replace", out var replaced) && !edit.TryGetProperty("range", out replaced))
            {
                replaced = default;
            }
            if (ReadProperty(replaced, s_json.LspRange) is { } replacedRange)
            {
                range = ToRange(replacedRange);
            }
        }
        else if (defaults.ValueKind == JsonValueKind.Object && ReadRange(defaults, "editRange") is { } defaultRange)
        {
            range = ToRange(defaultRange);
        }

        string? labelDetail = null;
        string? labelDescription = null;
        if (element.TryGetProperty("labelDetails", out var labelDetails) && labelDetails.ValueKind == JsonValueKind.Object)
        {
            labelDetail = String(labelDetails, "detail");
            labelDescription = String(labelDetails, "description");
        }

        var deprecated = false;
        if (element.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
        {
            foreach (var tag in tags.EnumerateArray())
            {
                if (tag.TryGetInt32(out var tagValue) && tagValue == 1)
                {
                    deprecated = true;
                    break;
                }
            }
        }

        var rules = element.TryGetProperty("insertTextFormat", out var format) && format.TryGetInt32(out var formatValue) && formatValue == 2
            ? CompletionItemInsertTextRule.InsertAsSnippet
            : CompletionItemInsertTextRule.None;
        // What accepting the item puts in for C# follows from what it is and from where on its line it stands.
        var kind = ToCompletionItemKind(element);
        var site = CSharpCompletion.At(line.AsSpan(0, StartColumn(range, line, caret) - 1));

        return new CompletionItem(label, kind, range, insertText)
        {
            LabelDetail = labelDetail,
            LabelDescription = labelDescription,
            Deprecated = deprecated,
            Detail = String(element, "detail"),
            Documentation = element.TryGetProperty("documentation", out var documentation)
                ? ToDocumentation(ReadStructProperty(documentation, s_json.LspStringOrMarkup))
                : null,
            SortText = String(element, "sortText"),
            FilterText = String(element, "filterText"),
            Preselect = IsTrue(element, "preselect"),
            InsertTextRules = rules,
            Tail = CSharpCompletion.IsCall(kind, label, insertText, rules, in site) ? CSharpCompletion.Call : null,
            CommitCharacters = Strings(element, "commitCharacters"),
            AdditionalTextEdits = element.TryGetProperty("additionalTextEdits", out var additionalEdits) && additionalEdits.ValueKind == JsonValueKind.Array
                ? ToTextEdits(ReadProperty(additionalEdits, s_json.LspTextEditArray))
                : null,
            Data = new RawCompletionItem(element) { Subscription = CSharpCompletion.IsSubscription(kind, in site) },
        };
    }

    /// <summary>
    /// The column (1-based) the item's text starts at: where the server says it does, else the start of the word typed
    /// before the caret (an item that says not what it replaces takes that word).
    /// </summary>
    private static int StartColumn(TextRange range, string line, TextPosition caret)
    {
        if (range.StartLineNumber == caret.LineNumber && range.StartColumn is >= 1 && range.StartColumn <= caret.Column)
        {
            return range.StartColumn;
        }

        int start = Math.Min(line.Length, Math.Max(0, caret.Column - 1));
        while (start > 0 && (char.IsLetterOrDigit(line[start - 1]) || line[start - 1] == '_'))
        {
            start--;
        }

        return start + 1;
    }

    /// <summary>A protocol CompletionItemKind as the engine's.</summary>
    private static CompletionItemKind ToCompletionItemKind(JsonElement element) =>
        element.TryGetProperty("kind", out var kind) && kind.TryGetInt32(out var value)
            ? value switch
            {
                1 => CompletionItemKind.Text,
                2 => CompletionItemKind.Method,
                3 => CompletionItemKind.Function,
                4 => CompletionItemKind.Constructor,
                5 => CompletionItemKind.Field,
                6 => CompletionItemKind.Variable,
                7 => CompletionItemKind.Class,
                8 => CompletionItemKind.Interface,
                9 => CompletionItemKind.Module,
                10 => CompletionItemKind.Property,
                11 => CompletionItemKind.Unit,
                12 => CompletionItemKind.Value,
                13 => CompletionItemKind.Enum,
                14 => CompletionItemKind.Keyword,
                15 => CompletionItemKind.Snippet,
                16 => CompletionItemKind.Color,
                17 => CompletionItemKind.File,
                18 => CompletionItemKind.Reference,
                19 => CompletionItemKind.Folder,
                20 => CompletionItemKind.EnumMember,
                21 => CompletionItemKind.Constant,
                22 => CompletionItemKind.Struct,
                23 => CompletionItemKind.Event,
                24 => CompletionItemKind.Operator,
                25 => CompletionItemKind.TypeParameter,
                _ => CompletionItemKind.Text,
            }
            : CompletionItemKind.Text;

    // ---- definitions ----

    /// <summary>textDocument/definition's result: Location | Location[] | LocationLink[] | null.</summary>
    public static IReadOnlyList<Location> ToLocations(JsonElement result)
    {
        var locations = new List<Location>();
        if (result.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in result.EnumerateArray())
            {
                AddLocation(locations, element);
            }
        }
        else
        {
            AddLocation(locations, result);
        }
        return locations;
    }

    private static void AddLocation(List<Location> locations, JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }
        // Location {uri, range}; a LocationLink's target is where it goes (its targetSelection is not ported).
        if (String(element, "uri") is { } uri && ReadRange(element, "range") is { } range)
        {
            locations.Add(new Location(ToUri(uri), ToRange(range)));
        }
        else if (String(element, "targetUri") is { } targetUri && ReadRange(element, "targetRange") is { } targetRange)
        {
            locations.Add(new Location(ToUri(targetUri), ToRange(targetRange)));
        }
    }

    // ---- JSON helpers ----

    private static string? String(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool IsTrue(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<string>? Strings(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Array)
        {
            return null;
        }
        List<string>? strings = null;
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                (strings ??= new List<string>()).Add(item.GetString()!);
            }
        }
        return strings;
    }

    private static LspRange? ReadRange(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? ReadProperty(value, s_json.LspRange) : null;

    private static T? ReadProperty<T>(JsonElement element, JsonTypeInfo<T> typeInfo)
        where T : class
    {
        try
        {
            return element.ValueKind == JsonValueKind.Undefined ? null : element.Deserialize(typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static T? ReadStructProperty<T>(JsonElement element, JsonTypeInfo<T> typeInfo)
        where T : struct
    {
        try
        {
            return element.ValueKind == JsonValueKind.Undefined || element.ValueKind == JsonValueKind.Null ? null : element.Deserialize(typeInfo);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
