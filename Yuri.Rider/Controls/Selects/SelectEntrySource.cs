// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectEntrySource.cs), MIT license. Differences from upstream: only
// what the Select needs is here. An entry has a label and nothing else: no meta text, icon, group, keywords or disabled
// state, because the Select's options are plain objects and none can be disabled (SelectItem, SelectOption and
// DisabledSelector are not ported). With them went the matching of a query against label, meta and keywords (Filter is
// Indices, the list of every option) and SelectBindingEvaluator and SelectValueConverter, which served DisplayMemberBinding
// and SelectedValueBinding. ArcLanguage no longer invalidates the entries (the control has no language tables of its own:
// call Select.RefreshItems after the app's language changed). The typeahead keeps its clock override.

using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Yuri.Rider.Controls;

/// <summary>
/// One option of a select list, resolved once from its source item: the item, its position and the label of its text.
/// </summary>
internal sealed class SelectEntry
{
    /// <summary>Position of the item in the source.</summary>
    public int Index { get; init; }

    /// <summary>The source item.</summary>
    public object? Item { get; init; }

    /// <summary>The label of the option; an empty string when the item has none.</summary>
    public string Text { get; init; } = string.Empty;
}

/// <summary>
/// Projects an <see cref="ItemsControl" />'s items (plain data objects) into <see cref="SelectEntry" /> rows. Rebuilt
/// lazily after a collection or selector change, and nothing is created per option beyond its entry, so a long list
/// costs what is drawn of it.
/// </summary>
internal sealed class SelectEntrySource
{
    /// <summary>Items whose own changes are listened to; past this count only the selected item is.</summary>
    private const int MaxWatchedDataItems = 1024;

    private readonly ItemsControl _owner;

    private readonly Func<Func<object?, string?>?> _textSelector;

    private readonly List<SelectEntry> _entries = new();

    private readonly List<INotifyPropertyChanged> _watchedData = new();

    private INotifyPropertyChanged? _watchedSelected;

    private bool _attached;

    private bool _dirty = true;

    private bool _dynamicRefresh;

    private int _version;

    /// <summary>
    /// Creates the source of <paramref name="owner" />. <paramref name="textSelector" /> gives the selector that labels an
    /// item each time the entries are resolved (null: the item's own text).
    /// </summary>
    /// <param name="owner">The control whose items are the options.</param>
    /// <param name="textSelector">Reads the label selector as it is set on the owner now.</param>
    public SelectEntrySource(ItemsControl owner, Func<Func<object?, string?>?> textSelector)
    {
        _owner = owner;
        _textSelector = textSelector;
        owner.ItemsView.CollectionChanged += OnCollectionChanged;
        owner.AttachedToVisualTree += OnOwnerAttached;
        owner.DetachedFromVisualTree += OnOwnerDetached;
        if (owner is SelectingItemsControl selecting)
        {
            selecting.PropertyChanged += OnSelectingPropertyChanged;
        }
    }

    /// <summary>Raised after the entries were invalidated (items, the selector or the data of an item changed).</summary>
    public event EventHandler? Changed;

    /// <summary>Monotonically incremented whenever the resolved entries change.</summary>
    public int Version
    {
        get
        {
            Ensure();
            return _version;
        }
    }

    /// <summary>Number of options.</summary>
    public int Count
    {
        get
        {
            Ensure();
            return _entries.Count;
        }
    }

    /// <summary>The entry at <paramref name="index" />.</summary>
    /// <param name="index">Position of the option.</param>
    public SelectEntry this[int index]
    {
        get
        {
            Ensure();
            return _entries[index];
        }
    }

    /// <summary>Label of the entry at <paramref name="index" />, or null when it is out of range.</summary>
    /// <param name="index">Position of the option.</param>
    /// <returns>The label, or null.</returns>
    public string? TextAt(int index) => index >= 0 && index < Count ? _entries[index].Text : null;

    /// <summary>Forgets the entries; they are resolved again on next use.</summary>
    public void Invalidate()
    {
        _dirty = true;
        _dynamicRefresh = false;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Marks cached entries stale without raising <see cref="Changed" /> when labels come from a dynamic source
    /// (<see cref="Select.TextSelector" />), so opening the menu reads fresh text. Returns true when the cache was
    /// marked dirty.
    /// </summary>
    /// <returns>True when labels are read through a selector and the entries are to be read again.</returns>
    public bool MarkDirtyIfDynamic()
    {
        if (_textSelector() is null || _owner.ItemsView.Count > MaxWatchedDataItems)
        {
            return false;
        }
        if (!_dirty && _entries.Count > 0 && _entries.Count == _owner.ItemsView.Count)
        {
            _dynamicRefresh = true;
        }
        else
        {
            _dirty = true;
            _dynamicRefresh = false;
        }
        return true;
    }

    /// <summary>Fills <paramref name="into" /> with the position of every option, in display order.</summary>
    /// <param name="into">The list to fill; what it held is dropped.</param>
    public void Indices(List<int> into)
    {
        Ensure();
        into.Clear();
        if (into.Capacity < _entries.Count)
        {
            into.Capacity = _entries.Count;
        }

        for (var i = 0; i < _entries.Count; i++)
        {
            into.Add(i);
        }
    }

    private void OnOwnerAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (_attached)
        {
            return;
        }

        _attached = true;
        if (_dirty)
        {
            Invalidate();
        }
        else
        {
            SyncDataWatches();
        }
    }

    private void OnOwnerDetached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        if (!_attached)
        {
            return;
        }

        _attached = false;
        ClearDataWatches();
        _dirty = true;
    }

    private void OnSelectingPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == SelectingItemsControl.SelectedItemProperty)
        {
            SyncSelectedWatch();
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => Invalidate();

    private void OnDataPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_dirty)
        {
            return;
        }

        Invalidate();
    }

    private void ClearDataWatches()
    {
        foreach (var item in _watchedData)
        {
            item.PropertyChanged -= OnDataPropertyChanged;
        }

        _watchedData.Clear();
        if (_watchedSelected is not null)
        {
            _watchedSelected.PropertyChanged -= OnDataPropertyChanged;
            _watchedSelected = null;
        }
    }

    private void SyncDataWatches()
    {
        ClearDataWatches();
        if (!_attached)
        {
            return;
        }

        var view = _owner.ItemsView;
        if (view.Count > MaxWatchedDataItems)
        {
            SyncSelectedWatch();
            return;
        }

        for (var i = 0; i < view.Count; i++)
        {
            if (view[i] is INotifyPropertyChanged inpc)
            {
                inpc.PropertyChanged += OnDataPropertyChanged;
                _watchedData.Add(inpc);
            }
        }
    }

    private void SyncSelectedWatch()
    {
        if (_watchedSelected is not null)
        {
            _watchedSelected.PropertyChanged -= OnDataPropertyChanged;
            _watchedSelected = null;
        }

        if (!_attached || _watchedData.Count > 0)
        {
            return;
        }

        if (_owner is SelectingItemsControl { SelectedItem: INotifyPropertyChanged inpc })
        {
            inpc.PropertyChanged += OnDataPropertyChanged;
            _watchedSelected = inpc;
        }
    }

    private void Ensure()
    {
        if (!_dirty && !_dynamicRefresh)
        {
            return;
        }

        var view = _owner.ItemsView;
        var textSelector = _textSelector();
        if (!_dirty && _dynamicRefresh)
        {
            _dynamicRefresh = false;
            if (TryRefreshDynamicInPlace(textSelector))
            {
                return;
            }
        }

        _dirty = false;
        _dynamicRefresh = false;
        ClearDataWatches();
        _entries.Clear();
        if (_entries.Capacity < view.Count)
        {
            _entries.Capacity = view.Count;
        }

        var watchAll = _attached && view.Count <= MaxWatchedDataItems;
        for (var i = 0; i < view.Count; i++)
        {
            var item = view[i];
            _entries.Add(new SelectEntry { Index = i, Item = item, Text = TextOf(item, textSelector) });
            if (watchAll && item is INotifyPropertyChanged inpc)
            {
                inpc.PropertyChanged += OnDataPropertyChanged;
                _watchedData.Add(inpc);
            }
        }

        if (_attached && !watchAll)
        {
            SyncSelectedWatch();
        }

        _version++;
    }

    private bool TryRefreshDynamicInPlace(Func<object?, string?>? textSelector)
    {
        var view = _owner.ItemsView;
        if (view.Count != _entries.Count)
        {
            return false;
        }

        var changed = false;
        for (var i = 0; i < view.Count; i++)
        {
            var item = view[i];
            var existing = _entries[i];
            if (!ReferenceEquals(existing.Item, item))
            {
                return false;
            }

            var text = TextOf(item, textSelector);
            if (!string.Equals(existing.Text, text, StringComparison.Ordinal))
            {
                _entries[i] = new SelectEntry { Index = i, Item = item, Text = text };
                changed = true;
            }
        }

        if (changed)
        {
            _version++;
        }

        return true;
    }

    /// <summary>The label of a source item: the selector's result, else the item's own text.</summary>
    /// <param name="item">The source item; may be null.</param>
    /// <param name="textSelector">The selector set on the control; null for none.</param>
    /// <returns>The label, never null.</returns>
    private static string TextOf(object? item, Func<object?, string?>? textSelector)
    {
        if (textSelector is not null)
        {
            return textSelector(item) ?? string.Empty;
        }

        return item switch
        {
            null => string.Empty,
            string s => s,
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture),
            _ => item.ToString() ?? string.Empty
        };
    }
}

/// <summary>
/// Radix-style typeahead: characters typed within the reset window build a prefix; repeating one letter cycles through
/// the options starting with it; the search starts after the current match and wraps.
/// </summary>
internal sealed class SelectTypeahead
{
    private string _buffer = string.Empty;

    private long _lastAt;

    /// <summary>Creates the typeahead: typed characters belong to one search for <paramref name="resetMilliseconds" />.</summary>
    /// <param name="resetMilliseconds">A pause this long starts a new search.</param>
    public SelectTypeahead(int resetMilliseconds) => ResetMilliseconds = resetMilliseconds;

    /// <summary>A pause this long starts a new search.</summary>
    public int ResetMilliseconds { get; }

    /// <summary>Millisecond clock; tests freeze it so a slow run cannot split one typed word into two searches.</summary>
    internal Func<long> Clock { get; set; } = static () => Environment.TickCount64;

    /// <summary>True while a search is being typed (Space then belongs to the search, not to selection).</summary>
    public bool IsTyping => _buffer.Length > 0 && Clock() - _lastAt < ResetMilliseconds;

    /// <summary>Forgets what was typed.</summary>
    public void Reset() => _buffer = string.Empty;

    /// <summary>Appends <paramref name="text" /> and returns the position of the next match, or -1.</summary>
    /// <param name="text">The character typed.</param>
    /// <param name="current">The position the search starts after (-1 for none).</param>
    /// <param name="count">Number of options.</param>
    /// <param name="label">Gives the label of the option at a position.</param>
    /// <returns>The position of the next option whose label starts with the typed prefix, or -1.</returns>
    public int Next(string text, int current, int count, Func<int, string?> label)
    {
        var now = Clock();
        _buffer = now - _lastAt > ResetMilliseconds ? text : _buffer + text;
        _lastAt = now;
        if (count == 0 || _buffer.Length == 0)
        {
            return -1;
        }

        var repeated = _buffer.Length > 1 && _buffer.All(c => char.ToLowerInvariant(c) == char.ToLowerInvariant(_buffer[0]));
        var search = repeated ? _buffer[..1] : _buffer;
        var excludeCurrent = search.Length == 1;
        var start = Math.Max(current, 0);
        for (var step = 0; step < count; step++)
        {
            var index = (start + step) % count;
            if (excludeCurrent && index == current)
            {
                continue;
            }

            if (label(index)?.StartsWith(search, StringComparison.CurrentCultureIgnoreCase) ?? false)
            {
                return index == current ? -1 : index;
            }
        }

        return -1;
    }
}
