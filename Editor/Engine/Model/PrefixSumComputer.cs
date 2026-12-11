// Ported from vscode (src/vs/editor/common/model/prefixSumComputer.ts: ConstantTimePrefixSumComputer, commit b57d5c9e),
// MIT license.
// Differences from upstream:
//  - it keeps upstream's uint arrays (Uint32Array) and takes and returns int; toUint32 clamps a negative index or value
//    to 0 as upstream's does, and the sums wrap around at 2^32 as a Uint32Array does;
//  - it keeps its values, sums and index in lists; an index past the end of the list reads as upstream's `undefined` does.

namespace Yuri.Rider.Editor.Engine.Model;

/// <summary>Prefix sums whose <see cref="GetIndexOf"/> has an amortized runtime complexity of O(1).</summary>
internal sealed class ConstantTimePrefixSumComputer
{
    private List<int> _values;
    private bool _isValid;
    private int _validEndIndex;

    /// <summary>_prefixSum[i] = SUM(values[j]), 0 &lt;= j &lt;= i.</summary>
    private readonly List<int> _prefixSum;

    /// <summary>_indexBySum[sum] = idx =&gt; _prefixSum[idx - 1] &lt;= sum &lt; _prefixSum[idx].</summary>
    private readonly List<int> _indexBySum;

    public ConstantTimePrefixSumComputer(IEnumerable<int> values)
    {
        _values = new List<int>(values);
        _isValid = false;
        _validEndIndex = -1;
        _prefixSum = new List<int>();
        _indexBySum = new List<int>();
    }

    /// <summary>Returns <c>SUM(0 &lt;= j &lt; values.length, values[j])</c>.</summary>
    public int GetTotalSum()
    {
        EnsureValid();
        return _indexBySum.Count;
    }

    /// <summary>Returns the sum of the first <paramref name="count"/> many items: <c>SUM(0 &lt;= j &lt; count, values[j])</c>.</summary>
    public int GetPrefixSum(int count)
    {
        EnsureValid();
        if (count == 0)
        {
            return 0;
        }

        return _prefixSum[count - 1];
    }

    /// <summary>Returns <c>result</c>, such that <c>getPrefixSum(result.index) + result.remainder = sum</c>.</summary>
    public PrefixSumIndexOfResult GetIndexOf(int sum)
    {
        EnsureValid();
        if (sum < 0 || sum >= _indexBySum.Count)
        {
            // sum does not have a direct entry in _indexBySum (e.g. sum >= getTotalSum() or the array is empty / all values are zero)
            var lastIdx = Math.Max(0, _values.Count - 1);
            var lastPrefixSum = lastIdx > 0 ? _prefixSum[lastIdx - 1] : 0;
            return new PrefixSumIndexOfResult(lastIdx, sum - lastPrefixSum);
        }

        var idx = _indexBySum[sum];
        var viewLinesAbove = idx > 0 ? _prefixSum[idx - 1] : 0;
        return new PrefixSumIndexOfResult(idx, sum - viewLinesAbove);
    }

    public void RemoveValues(int start, int deleteCount)
    {
        // Array.prototype.splice clamps the count.
        deleteCount = Math.Max(0, Math.Min(deleteCount, _values.Count - start));
        _values.RemoveRange(start, deleteCount);
        Invalidate(start);
    }

    public void InsertValues(int insertIndex, IReadOnlyList<int> insertArr)
    {
        _values = Arrays.ArrayInsert(_values, insertIndex, insertArr);
        Invalidate(insertIndex);
    }

    public void SetValue(int index, int value)
    {
        if (_values[index] == value)
        {
            // no change
            return;
        }

        _values[index] = value;
        Invalidate(index);
    }

    private void Invalidate(int index)
    {
        _isValid = false;
        _validEndIndex = Math.Min(_validEndIndex, index - 1);
    }

    private void EnsureValid()
    {
        if (_isValid)
        {
            return;
        }

        for (int i = _validEndIndex + 1, len = _values.Count; i < len; i++)
        {
            var value = _values[i];
            var sumAbove = i > 0 ? _prefixSum[i - 1] : 0;

            SetAt(_prefixSum, i, sumAbove + value);
            for (var j = 0; j < value; j++)
            {
                SetAt(_indexBySum, sumAbove + j, i);
            }
        }

        // trim things
        SetLength(_prefixSum, _values.Count);
        SetLength(_indexBySum, _values.Count > 0 ? _prefixSum[_values.Count - 1] : 0);

        // mark as valid
        _isValid = true;
        _validEndIndex = _values.Count - 1;
    }

    /// <summary>A JavaScript array write: past the end it grows the array.</summary>
    private static void SetAt(List<int> list, int index, int value)
    {
        while (list.Count < index)
        {
            list.Add(0);
        }

        if (index == list.Count)
        {
            list.Add(value);
        }
        else
        {
            list[index] = value;
        }
    }

    /// <summary>A JavaScript <c>array.length = length</c>.</summary>
    private static void SetLength(List<int> list, int length)
    {
        if (list.Count > length)
        {
            list.RemoveRange(length, list.Count - length);
        }

        while (list.Count < length)
        {
            list.Add(0);
        }
    }
}

/// <summary>The index of the value a sum falls in, and how far into that value it is.</summary>
internal readonly record struct PrefixSumIndexOfResult(int Index, int Remainder);
