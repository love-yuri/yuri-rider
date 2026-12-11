// Ported from vscode (src/vs/editor/common/languages.ts: CompletionItemProvider, CompletionContext,
// CompletionTriggerKind, CompletionItem, CompletionItemKind, CompletionItemInsertTextRule, CompletionList; commit
// b57d5c9e), MIT license. The general differences are listed in LanguageFeatures.Types.cs. Here also:
//  - CompletionItemLabel (label with its detail and description) is two properties of the item: LabelDetail and
//    LabelDescription;
//  - CompletionItem is a class with settable properties: a feature normalizes the range of the items it was given;
//  - snippet targets (DocumentationWithNewLines?, the target properties of a snippet) and the internal score,
//    extension and index of an item are not ported;
//  - there are no snippet sessions, so an item cannot put the cursor inside what it inserts by a snippet: an item has
//    a Tail instead, text that goes in after its own (the parentheses of a call, an event's handler) and where the
//    cursor ends in it (CompletionItemTail).

using Yuri.Rider.Editor.Engine.Model;

namespace Yuri.Rider.Editor.Engine.Languages;

/// <summary>How a completion was triggered (upstream's CompletionTriggerKind).</summary>
internal enum CompletionTriggerKind
{
    /// <summary>Typing, or the feature asked (Ctrl+Space).</summary>
    Invoke = 0,

    /// <summary>A character a provider names as a trigger was typed.</summary>
    TriggerCharacter = 1,

    /// <summary>Typing while an incomplete list is shown: the providers are asked again.</summary>
    TriggerForIncompleteCompletions = 2,
}

/// <summary>How a completion was triggered (upstream's CompletionContext).</summary>
internal sealed record CompletionContext(CompletionTriggerKind TriggerKind, string? TriggerCharacter);

/// <summary>What a completion item is (upstream's CompletionItemKind; the values are upstream's).</summary>
internal enum CompletionItemKind
{
    Method = 0,
    Function = 1,
    Constructor = 2,
    Field = 3,
    Variable = 4,
    Class = 5,
    Struct = 6,
    Interface = 7,
    Module = 8,
    Property = 9,
    Event = 10,
    Operator = 11,
    Unit = 12,
    Value = 13,
    Constant = 14,
    Enum = 15,
    EnumMember = 16,
    Keyword = 17,
    Text = 18,
    Color = 19,
    File = 20,
    Reference = 21,
    Customcolor = 22,
    Folder = 23,
    TypeParameter = 24,
    User = 25,
    Issue = 26,
    Snippet = 27,
}

/// <summary>Rules of an item's insert text (upstream's CompletionItemInsertTextRule).</summary>
[Flags]
internal enum CompletionItemInsertTextRule
{
    None = 0,

    /// <summary>The whitespace of the insert text is kept (the editor would adjust its indentation).</summary>
    KeepWhitespace = 1,

    /// <summary>The insert text is a snippet.</summary>
    InsertAsSnippet = 1 << 1,
}

/// <summary>
/// What goes in after a completion item's own text when the item is accepted, and where the cursor ends in it: the
/// parentheses of a call, the handler an event is subscribed with.
/// </summary>
/// <param name="Text">The text that goes in right after the item's.</param>
/// <param name="CaretOffset">Where in <paramref name="Text"/> the cursor ends once the item was accepted with Enter, Tab or a click.</param>
internal sealed record CompletionItemTail(string Text, int CaretOffset)
{
    /// <summary>
    /// The characters that keep the tail when they are typed to accept the item: the cursor then ends after all that
    /// went in, for the character to be typed there. Another character accepts the item's text alone.
    /// </summary>
    public string CommitCharacters { get; init; } = string.Empty;
}

/// <summary>
/// A completion a provider offers (upstream's CompletionItem): what to show, what to insert and where. A feature
/// normalizes <see cref="Range"/> for the items it was given.
/// </summary>
internal sealed class CompletionItem
{
    /// <summary>Creates an item that inserts <paramref name="label"/> where <paramref name="range"/> is.</summary>
    public CompletionItem(string label, CompletionItemKind kind, TextRange range, string insertText)
    {
        Label = label;
        Kind = kind;
        Range = range;
        InsertText = insertText;
    }

    /// <summary>The name shown.</summary>
    public string Label { get; init; }

    /// <summary>What the label is in its owner, such as the parameters of a method (upstream's labelDetails.detail).</summary>
    public string? LabelDetail { get; init; }

    /// <summary>The owner, such as the namespace of a type that is not imported yet (upstream's labelDetails.description).</summary>
    public string? LabelDescription { get; init; }

    public CompletionItemKind Kind { get; init; }

    /// <summary>The item is deprecated.</summary>
    public bool Deprecated { get; init; }

    /// <summary>A line about the item: its signature or its type.</summary>
    public string? Detail { get; init; }

    /// <summary>What the item does.</summary>
    public StringOrMarkdown? Documentation { get; init; }

    /// <summary>What the items are ordered by; the label when null.</summary>
    public string? SortText { get; init; }

    /// <summary>What the typed word is matched against; the label when null.</summary>
    public string? FilterText { get; init; }

    /// <summary>The item is selected when the list appears.</summary>
    public bool Preselect { get; init; }

    /// <summary>What is inserted.</summary>
    public string InsertText { get; init; }

    /// <summary>What goes in after <see cref="InsertText"/> once the item is accepted: a call's parentheses, an event's handler; null for nothing.</summary>
    public CompletionItemTail? Tail { get; init; }

    /// <summary>The rules of the insert text.</summary>
    public CompletionItemInsertTextRule InsertTextRules { get; init; }

    /// <summary>What the insert text replaces.</summary>
    public TextRange Range { get; set; }

    /// <summary>Characters that accept the item when typed; null for the feature's.</summary>
    public IReadOnlyList<string>? CommitCharacters { get; init; }

    /// <summary>Edits elsewhere in the document that accepting the item makes too (an import to add).</summary>
    public IReadOnlyList<TextEdit>? AdditionalTextEdits { get; init; }

    /// <summary>What the provider needs to resolve the item (<see cref="ICompletionProvider.ResolveCompletionItem"/>).</summary>
    public object? Data { get; init; }

    /// <summary>The provider that gave the item, which is the one to resolve it.</summary>
    public ICompletionProvider? Provider { get; set; }

    /// <summary>
    /// The item as a resolved one: the same, with the documentation, the detail, the edits elsewhere and the tail that
    /// resolving it gave (<see langword="null"/> keeps what the item had).
    /// </summary>
    public CompletionItem Resolved(StringOrMarkdown? documentation, string? detail, IReadOnlyList<TextEdit>? additionalTextEdits, CompletionItemTail? tail = null) => new(Label, Kind, Range, InsertText)
    {
        LabelDetail = LabelDetail,
        LabelDescription = LabelDescription,
        Deprecated = Deprecated,
        Detail = detail ?? Detail,
        Documentation = documentation ?? Documentation,
        SortText = SortText,
        FilterText = FilterText,
        Preselect = Preselect,
        InsertTextRules = InsertTextRules,
        Tail = tail ?? Tail,
        CommitCharacters = CommitCharacters,
        AdditionalTextEdits = additionalTextEdits ?? AdditionalTextEdits,
        Data = Data,
        Provider = Provider,
    };
}

/// <summary>The completion items of a request (upstream's CompletionList).</summary>
internal sealed class CompletionList(IReadOnlyList<CompletionItem> items)
{
    public IReadOnlyList<CompletionItem> Items { get; } = items;

    /// <summary>
    /// The list is not complete: more items could come when more is typed. A feature asks the provider again as the
    /// user keeps typing (<see cref="CompletionTriggerKind.TriggerForIncompleteCompletions"/>).
    /// </summary>
    public bool IsIncomplete { get; init; }
}

/// <summary>Provides the completions at a position (upstream's CompletionItemProvider).</summary>
internal interface ICompletionProvider
{
    /// <summary>Characters that make a feature ask for completions as they are typed.</summary>
    IReadOnlyList<string> TriggerCharacters => [];

    /// <summary>Characters that accept every item of this provider when typed; null for the feature's own.</summary>
    IReadOnlyList<string>? CommitCharacters => null;

    /// <summary>
    /// The completions at <paramref name="position"/>, or null when the provider has none there (an empty list is
    /// "nothing applies").
    /// </summary>
    Task<CompletionList?> ProvideCompletionItems(TextModel model, TextPosition position, CompletionContext context, CancellationToken token);

    /// <summary>Whether <see cref="ResolveCompletionItem"/> is implemented.</summary>
    bool SupportsResolveCompletionItem => false;

    /// <summary>Completes an item it gave (its documentation, the edits elsewhere); null adds nothing.</summary>
    Task<CompletionItem?> ResolveCompletionItem(CompletionItem item, CancellationToken token) => Task.FromResult<CompletionItem?>(null);
}
