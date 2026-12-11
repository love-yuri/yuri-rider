// Ported from vscode (src/vs/editor/contrib/suggest/browser/completionModel.ts: the items a typed word leaves and
// their order, upstream's _createState; commit b57d5c9e), MIT license.
// Differences from upstream:
//  - there is no fuzzy score (fuzzyScore is in base/common, which is not ported): an item matches by tier (the
//    word at its start in the same case, at its start, at the starts of its words, inside it); the shorter word of
//    the second tier comes first (DateTime before DataMisalignedException for "dat"), and the provider's order
//    decides otherwise (as upstream's sortText would; Roslyn's server sends its items in that order);
//  - the lowest tier (the word somewhere inside the item) shows a few items only: a language server that filters
//    nothing answers a thousand items to one letter.

using System;
using Yuri.Rider.Editor.Engine.Languages;

namespace Yuri.Rider.Editor.Engine.Contrib.Suggest;

/// <summary>How well a completion item matches the typed word (a tier; the higher the better).</summary>
internal enum CompletionMatch
{
    /// <summary>The typed word is not in the item.</summary>
    None = 0,

    /// <summary>The typed word is inside the item, but not where a word of it starts.</summary>
    Substring = 1,

    /// <summary>The typed word's characters are the starts of the item's words ("sb" for StringBuilder).</summary>
    WordStart = 2,

    /// <summary>The item starts with the typed word.</summary>
    Prefix = 3,
}

/// <summary>
/// The completion items a typed word leaves, in the order to show them (upstream's CompletionModel): every item
/// matching the word, the best matches first. Refiltering is one pass over the items, on the editor's thread.
/// </summary>
internal sealed class CompletionModel
{
    /// <summary>How many items of the lowest tier show after the better matches.</summary>
    public const int MaxSubstringMatches = 12;

    // The scores of the tiers. Inside the case-insensitive prefix tier every character the word lacks costs a
    // little; inside the word-start tier a few points tell the matches apart.
    private const int MissingCharacterCost = 4;
    private const int SubstringScore = 1_000;
    private const int WordStartScore = 10_000;
    private const int PrefixScore = 20_000;
    private const int SameCaseBonus = 10_000;

    private readonly int[] _scores;

    public CompletionModel(IReadOnlyList<CompletionItem> items, string word, bool incomplete)
    {
        RawItems = items;
        Word = word;
        IsIncomplete = incomplete;
        _scores = new int[items.Count];
        var scored = new List<(int Score, int Index)>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var score = Score(word, items[i].FilterText ?? items[i].Label);
            if (score > 0)
            {
                scored.Add((score, i));
            }
        }

        scored.Sort(static (a, b) => a.Score != b.Score ? b.Score.CompareTo(a.Score) : a.Index.CompareTo(b.Index));
        var shown = new List<CompletionItem>(scored.Count);
        var substrings = 0;
        foreach (var (score, index) in scored)
        {
            if (score < WordStartScore && ++substrings > MaxSubstringMatches)
            {
                break;
            }

            shown.Add(items[index]);
            _scores[shown.Count - 1] = score;
        }

        Items = shown;
    }

    /// <summary>Every item the providers gave.</summary>
    public IReadOnlyList<CompletionItem> RawItems { get; }

    /// <summary>The word typed when the model was made.</summary>
    public string Word { get; }

    /// <summary>The items matching the word, the best first.</summary>
    public IReadOnlyList<CompletionItem> Items { get; }

    /// <summary>
    /// The providers' list was not complete (<see cref="CompletionList.IsIncomplete"/>): they are asked again as the
    /// user keeps typing.
    /// </summary>
    public bool IsIncomplete { get; }

    /// <summary>The tier of the item shown at <paramref name="index"/> (the model's score of it).</summary>
    public CompletionMatch GetMatch(int index) => _scores[index] switch
    {
        >= PrefixScore => CompletionMatch.Prefix,
        >= WordStartScore => CompletionMatch.WordStart,
        >= SubstringScore => CompletionMatch.Substring,
        _ => CompletionMatch.None,
    };

    /// <summary>
    /// How well an item matches the typed word: 0 when it does not. An empty word matches everything with one score,
    /// which leaves the provider's order.
    /// </summary>
    public static int Score(ReadOnlySpan<char> word, ReadOnlySpan<char> text)
    {
        if (word.IsEmpty)
        {
            return PrefixScore;
        }

        if (text.StartsWith(word, StringComparison.Ordinal))
        {
            return PrefixScore + SameCaseBonus;
        }

        if (text.StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            return Math.Max(WordStartScore, PrefixScore - ((text.Length - word.Length) * MissingCharacterCost));
        }

        if (MatchesWordStarts(word, text, out var bonus))
        {
            return WordStartScore + bonus;
        }

        var index = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
        return index < 0 ? 0 : Math.Max(1, SubstringScore + (text.Slice(index, word.Length).SequenceEqual(word) ? 500 : 0) - (2 * index));
    }

    /// <summary>
    /// Whether each character of <paramref name="word"/> is, in order, at the start of <paramref name="text"/> or of
    /// one of its words, or right after the one before it; <paramref name="bonus"/> grows with the characters that
    /// matched in the same case and the ones that follow each other.
    /// </summary>
    private static bool MatchesWordStarts(ReadOnlySpan<char> word, ReadOnlySpan<char> text, out int bonus)
    {
        bonus = 0;
        var previous = -2;
        var next = 0;
        foreach (var character in word)
        {
            var lower = char.ToLowerInvariant(character);
            var found = -1;
            for (var i = next; i < text.Length; i++)
            {
                if (char.ToLowerInvariant(text[i]) == lower && (i == 0 || i == previous + 1 || IsWordStart(text, i)))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0)
            {
                return false;
            }

            if (text[found] == character)
            {
                bonus += 4;
            }

            if (found == previous + 1)
            {
                bonus += 8;
            }

            previous = found;
            next = found + 1;
        }

        return true;
    }

    /// <summary>Whether the word of <paramref name="text"/> starts at <paramref name="index"/>: after a separator, or at an upper-case letter that follows a lower-case one.</summary>
    private static bool IsWordStart(ReadOnlySpan<char> text, int index)
    {
        var before = text[index - 1];
        var current = text[index];
        if (before is '_' or '-' or '.' or ' ' or '(' or '<' or '[' or '/' or '\\' or '+' or '&' or '`' or '\'')
        {
            return true;
        }

        return (char.IsUpper(current) && char.IsLower(before)) || (char.IsDigit(current) && !char.IsDigit(before));
    }
}
