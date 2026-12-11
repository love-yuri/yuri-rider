// Ported from vscode (src/vs/editor/common/core/ranges/lineRange.ts: the LineRange members and LineRangeSet;
// src/vs/editor/common/core/ranges/offsetRange.ts: the OffsetRange members; src/vs/base/common/arraysFind.ts: the
// monotonous searches and MonotonousArray; src/vs/base/common/arrays.ts: groupAdjacentBy; commit b57d5c9e), MIT license.
// Differences:
// - The LineRange and OffsetRange members the diff needs are extension methods here (the shared record structs keep
//   only what other parts need), with upstream's names; "undefined" results are nullable structs.
// - toInclusiveRange uses int.MaxValue as the end column (upstream: Number.MAX_SAFE_INTEGER).
// - LineRangeSet lives in the diff namespace; only the members the diff and the diff editor use.

namespace Yuri.Rider.Editor.Engine.Diff;

/// <summary>The <see cref="LineRange"/> members of upstream's lineRange.ts that the diff uses.</summary>
internal static class LineRangeDiffExtensions
{
    extension(LineRange range)
    {

        /// <summary>The smallest line range that contains all of <paramref name="lineRanges"/> (at least one).</summary>
        public static LineRange Join(IReadOnlyList<LineRange> lineRanges)
        {
            if (lineRanges.Count == 0)
            {
                throw new InvalidOperationException("lineRanges cannot be empty");
            }

            var startLineNumber = lineRanges[0].StartLineNumber;
            var endLineNumberExclusive = lineRanges[0].EndLineNumberExclusive;
            for (var i = 1; i < lineRanges.Count; i++)
            {
                startLineNumber = Math.Min(startLineNumber, lineRanges[i].StartLineNumber);
                endLineNumberExclusive = Math.Max(endLineNumberExclusive, lineRanges[i].EndLineNumberExclusive);
            }

            return new LineRange(startLineNumber, endLineNumberExclusive);
        }

        public LineRange Join(LineRange other) =>
            new(Math.Min(range.StartLineNumber, other.StartLineNumber), Math.Max(range.EndLineNumberExclusive, other.EndLineNumberExclusive));

        public LineRange Delta(int offset) =>
            new(range.StartLineNumber + offset, range.EndLineNumberExclusive + offset);

        public bool ContainsRange(LineRange other) =>
            range.StartLineNumber <= other.StartLineNumber && other.EndLineNumberExclusive <= range.EndLineNumberExclusive;
    }
}

/// <summary>The <see cref="OffsetRange"/> members of upstream's offsetRange.ts that the diff uses.</summary>
internal static class OffsetRangeDiffExtensions
{
    extension(OffsetRange range)
    {

        public OffsetRange Join(OffsetRange other) =>
            new(Math.Min(range.Start, other.Start), Math.Max(range.EndExclusive, other.EndExclusive));

        public bool Intersects(OffsetRange other) =>
            Math.Max(range.Start, other.Start) < Math.Min(range.EndExclusive, other.EndExclusive);

        public bool ContainsRange(OffsetRange other) =>
            range.Start <= other.Start && other.EndExclusive <= range.EndExclusive;

        /// <summary>The items of <paramref name="array"/> in the range.</summary>
        public T[] Slice<T>(IReadOnlyList<T> array)
        {
            var result = new T[range.Length];
            for (var i = 0; i < result.Length; i++)
            {
                result[i] = array[range.Start + i];
            }

            return result;
        }
    }
}
