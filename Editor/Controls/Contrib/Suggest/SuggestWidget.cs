// Ported from vscode (src/vs/editor/contrib/suggest/browser/suggestWidget.ts: the completion list and the details of
// the selected item, upstream's SuggestWidget and its list renderer; commit b57d5c9e), MIT license.
// Differences from upstream:
//  - one control draws everything (upstream builds DOM lists and views with a scrollbar of their own, and renders the
//    Markdown documentation to elements): the rows and the documentation are laid out here, and the documentation
//    shows as plain text (its Markdown written without its marks);
//  - the icon of an item is a letter on a square in the color of its kind (upstream: the codicons of the completion
//    item kinds);
//  - the list is at most <see cref="MostWidth"/> wide, and the rest of a longer row is cut (upstream lets the row
//    grow to the editor's width and cuts its text with an ellipsis);
//  - there is no status bar with the toggle of the details (Ctrl+Space toggles them), no read-more bar, and the
//    selected item is not focused: the editor keeps the focus, the keys go through its keybindings.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Yuri.Rider.Editor.Engine.Contrib.Suggest;
using Yuri.Rider.Editor.Engine.Languages;

namespace Yuri.Rider.Editor;

/// <summary>
/// The completion list of a <see cref="CodeEditor"/>: the items that match with the selected one highlighted, and the
/// documentation of the selected one below. The editor's suggest contribution (<see cref="SuggestController"/>) fills
/// it and places it in the editor's overlay; it takes the mouse only (a click accepts an item, the wheel scrolls).
/// </summary>
internal sealed partial class SuggestWidget : Control
{
    /// <summary>How many rows the list shows at most (upstream's maxVisibleSuggestions).</summary>
    public const int MaxVisibleRows = 12;

    /// <summary>How many lines of documentation show at most.</summary>
    public const int MaxDocumentationLines = 8;

    /// <summary>The least width of the widget.</summary>
    public const double LeastWidth = 220;

    /// <summary>The widest the list becomes, however long a row is: what does not fit of a row is cut at the edge.</summary>
    public const double MostWidth = 660;

    /// <summary>The space the widget keeps to the edges of the editor's view.</summary>
    public const double EdgeMargin = 4;

    private const double CornerRadiusValue = 6;
    private const double PadLeft = 8;
    private const double PadRight = 10;
    private const double GlyphSize = 15;
    private const double GlyphGap = 8;
    private const double TailGap = 24;
    private const double ScrollBarWidth = 4;

    /// <summary>Identifies the <see cref="Background"/> property.</summary>
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(Background));

    /// <summary>Identifies the <see cref="BorderBrush"/> property.</summary>
    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(BorderBrush));

    /// <summary>Identifies the <see cref="ItemForeground"/> property.</summary>
    public static readonly StyledProperty<IBrush?> ItemForegroundProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(ItemForeground));

    /// <summary>Identifies the <see cref="SecondaryForeground"/> property.</summary>
    public static readonly StyledProperty<IBrush?> SecondaryForegroundProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(SecondaryForeground));

    /// <summary>Identifies the <see cref="SelectionBrush"/> property.</summary>
    public static readonly StyledProperty<IBrush?> SelectionBrushProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(SelectionBrush));

    /// <summary>Identifies the <see cref="SeparatorBrush"/> property.</summary>
    public static readonly StyledProperty<IBrush?> SeparatorBrushProperty =
        AvaloniaProperty.Register<SuggestWidget, IBrush?>(nameof(SeparatorBrush));

    /// <summary>Identifies the <see cref="RowHeight"/> property.</summary>
    public static readonly StyledProperty<double> RowHeightProperty =
        AvaloniaProperty.Register<SuggestWidget, double>(nameof(RowHeight), 19);

    /// <summary>What shows while the providers are asked.</summary>
    internal static readonly string LoadingNotice = "Loading...";

    private IReadOnlyList<CompletionItem> _items = [];
    private int _selected = -1;
    private int _top;
    private string? _notice;
    private string? _documentation;
    private string? _detail;
    private bool _detailsWanted = true;
    private bool _detailsShown;
    private bool _warmed;
    private bool _stale = true;
    private List<RowLayout> _rows = [];
    private readonly Dictionary<CompletionItemKind, TextLayout> _glyphs = [];
    private TextLayout? _noticeLayout;
    private TextLayout? _documentationLayout;
    private Size _desired;

    static SuggestWidget()
    {
        FocusableProperty.OverrideDefaultValue<SuggestWidget>(false);
        ClipToBoundsProperty.OverrideDefaultValue<SuggestWidget>(true);
    }

    /// <summary>The surface of the widget.</summary>
    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>The outline of the widget.</summary>
    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    /// <summary>The color of an item's label.</summary>
    public IBrush? ItemForeground
    {
        get => GetValue(ItemForegroundProperty);
        set => SetValue(ItemForegroundProperty, value);
    }

    /// <summary>The color of an item's detail, its owner, a notice and the documentation.</summary>
    public IBrush? SecondaryForeground
    {
        get => GetValue(SecondaryForegroundProperty);
        set => SetValue(SecondaryForegroundProperty, value);
    }

    /// <summary>The background of the selected row.</summary>
    public IBrush? SelectionBrush
    {
        get => GetValue(SelectionBrushProperty);
        set => SetValue(SelectionBrushProperty, value);
    }

    /// <summary>The line between the list and the documentation, and the list's scrollbar track.</summary>
    public IBrush? SeparatorBrush
    {
        get => GetValue(SeparatorBrushProperty);
        set => SetValue(SeparatorBrushProperty, value);
    }

    /// <summary>The height of one row (the editor's line height).</summary>
    public double RowHeight
    {
        get => GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    /// <summary>Whether the list shows items (and not a notice).</summary>
    internal bool HasItems => _items.Count > 0;

    /// <summary>The index of the selected item; -1 when there is none.</summary>
    internal int SelectedIndex => _selected;

    /// <summary>How many items are in the list.</summary>
    internal int ItemCount => _items.Count;

    /// <summary>The user clicked the item at an index.</summary>
    internal event Action<int>? ItemInvoked;

    /// <summary>The wheel scrolled the list onto another item, which becomes the selected one.</summary>
    internal event Action<int>? SelectionMoved;

    /// <summary>The item at an index (for tests).</summary>
    internal CompletionItem? GetItem(int index) => index >= 0 && index < _items.Count ? _items[index] : null;

    /// <summary>Shows <paramref name="items"/> with the item at <paramref name="selected"/> selected; -1 for none.</summary>
    internal void Show(IReadOnlyList<CompletionItem> items, int selected)
    {
        _items = items;
        _selected = items.Count == 0 ? -1 : Math.Clamp(selected, -1, items.Count - 1);
        _notice = null;
        // The selected row is on screen: the first rows when the list opens, the selection's neighbors once it moved.
        _top = _selected < 0 ? 0 : Math.Clamp(_top, Math.Max(0, _selected - MaxVisibleRows + 1), _selected);
        Rebuild();
    }

    /// <summary>Shows a notice in place of the list.</summary>
    internal void ShowNotice(string notice)
    {
        _items = [];
        _selected = -1;
        _notice = notice;
        Rebuild();
    }

    /// <summary>Selects the item at <paramref name="index"/> and keeps it on screen.</summary>
    internal void Select(int index)
    {
        if (index == _selected || index < 0 || index >= _items.Count)
        {
            return;
        }

        _selected = index;
        _top = Math.Clamp(_top, Math.Max(0, index - MaxVisibleRows + 1), index);
        Rebuild();
    }

    /// <summary>Sets what the details show for the selected item; nothing shows while both are null.</summary>
    internal void SetDetails(string? documentation, string? detail)
    {
        var text = documentation is { Length: > 0 } ? AsText(documentation) : null;
        if (text == _documentation && detail == _detail)
        {
            return;
        }

        _documentation = text;
        _detail = detail;
        Rebuild();
    }

    /// <summary>Shows or hides the details (upstream's toggleDetails).</summary>
    internal void ToggleDetails()
    {
        _detailsWanted = !_detailsWanted;
        Rebuild();
    }

    /// <summary>
    /// Lays a row and a documentation out once, invisibly: the first list of the editor then does not wait for what
    /// shaping its font costs the first time.
    /// </summary>
    internal void WarmUp()
    {
        if (_warmed)
        {
            return;
        }

        _warmed = true;
        _items =
        [
            new CompletionItem("WriteLine", CompletionItemKind.Method, default, "WriteLine") { LabelDetail = "(string value)", Detail = "void", LabelDescription = "System" },
        ];
        _selected = 0;
        _detailsShown = true;
        _documentation = "Writes the specified string value, followed by the current line terminator.";
        _detail = "void";
        _stale = true;
        MeasureFor(600);
        Clear();
    }

    /// <summary>Empties the widget.</summary>
    internal void Clear()
    {
        _items = [];
        _selected = -1;
        _notice = null;
        _documentation = null;
        _detail = null;
        Rebuild();
    }

    /// <summary>Measures the widget to at most <paramref name="maxWidth"/> and tells the size it wants.</summary>
    internal Size MeasureFor(double maxWidth)
    {
        MaxWidth = Math.Max(LeastWidth, maxWidth);
        Measure(new Size(MaxWidth, double.PositiveInfinity));
        return _desired;
    }

    /// <summary>The height the documentation takes, to tell whether it fits.</summary>
    internal double DocumentationHeight => _documentationLayout?.Height ?? 0;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        // Its canvas gives no width: MaxWidth (what MeasureFor set) is the limit.
        var limit = Math.Max(LeastWidth, double.IsInfinity(availableSize.Width) ? MaxWidth : Math.Min(MaxWidth, availableSize.Width));
        RebuildIfStale();
        var listWidth = _rows.Count > 0 ? ListWidth() : (_noticeLayout?.WidthIncludingTrailingWhitespace ?? 0) + PadLeft + PadRight;
        listWidth = Math.Clamp(listWidth, LeastWidth, Math.Min(MostWidth, limit));

        _documentationLayout?.Dispose();
        _documentationLayout = null;
        if (_detailsShown && _documentation is { } documentation)
        {
            _documentationLayout = Layout(documentation, SecondaryForeground, listWidth - PadLeft - PadRight, MaxDocumentationLines * RowHeight);
        }

        var height = (_rows.Count * RowHeight) + (_documentationLayout is { } documentationLayout ? documentationLayout.Height + 1 : 0);
        _desired = new Size(Math.Max(listWidth, _documentationLayout?.WidthIncludingTrailingWhitespace + PadLeft + PadRight ?? 0), Math.Max(RowHeight, height) + 2);
        return _desired;
    }

    /// <summary>
    /// Where the widget goes for its <paramref name="size"/> next to the caret's line (<paramref name="anchor"/> in
    /// the editor's view coordinates): below the line, or above it when below is not on screen; never past the edges.
    /// </summary>
    internal static Point Place((double Top, double Left, double Height) anchor, Size size, Size view)
    {
        var left = Math.Clamp(anchor.Left, EdgeMargin, Math.Max(EdgeMargin, view.Width - size.Width - EdgeMargin));
        var top = anchor.Top + anchor.Height + 2;
        if (top + size.Height > view.Height - EdgeMargin && anchor.Top - size.Height - 2 >= 0)
        {
            top = anchor.Top - size.Height - 2;
        }

        return new Point(left, top);
    }

    private void Rebuild()
    {
        DisposeRows();
        _rows = [];
        _noticeLayout?.Dispose();
        _noticeLayout = null;
        _documentationLayout?.Dispose();
        _documentationLayout = null;
        _detailsShown = _detailsWanted && _documentation is not null;
        _stale = true;
        InvalidateMeasure();
        InvalidateVisual();
    }

    // Lays the visible rows out (once per change: the selection and the scroll position are part of what is laid out).
    private void RebuildIfStale()
    {
        if (!_stale)
        {
            return;
        }

        _stale = false;
        DisposeRows();
        _rows = [];
        if (_items.Count == 0)
        {
            _noticeLayout = _notice is null ? null : Layout(_notice, SecondaryForeground);
            return;
        }

        var foreground = ItemForeground;
        var secondary = SecondaryForeground;
        var last = Math.Min(_items.Count, _top + MaxVisibleRows);
        for (var i = _top; i < last; i++)
        {
            var item = _items[i];
            if (!_glyphs.TryGetValue(item.Kind, out var glyph))
            {
                // the letter on the kind's square: smaller, in the color of the widget's surface
                _glyphs[item.Kind] = glyph = Layout(GlyphOf(item.Kind).Letter.ToString(), Background, scale: 0.66);
            }

            var row = new RowLayout { Glyph = glyph, Label = Layout(item.Label, foreground) };
            if (item.LabelDetail is { Length: > 0 } labelDetail)
            {
                row.LabelDetail = Layout(" " + labelDetail, secondary);
            }

            row.LeftWidth = PadLeft + GlyphSize + GlyphGap + row.Label.WidthIncludingTrailingWhitespace + (row.LabelDetail?.WidthIncludingTrailingWhitespace ?? 0);
            var tail = item.LabelDescription ?? item.Detail;
            if (tail is { Length: > 0 } && tail != item.Label)
            {
                row.Tail = Layout(tail, secondary);
            }

            _rows.Add(row);
        }
    }

    private double ListWidth()
    {
        var width = LeastWidth;
        foreach (var row in _rows)
        {
            width = Math.Max(width, row.LeftWidth + (row.Tail is null ? 0 : TailGap + row.Tail.WidthIncludingTrailingWhitespace) + PadRight);
        }

        return width;
    }

    // ---- drawing ----

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        RebuildIfStale();
        var size = new Size(Bounds.Width, Bounds.Height);
        var outline = new Rect(0.5, 0.5, Math.Max(0, size.Width - 1), Math.Max(0, size.Height - 1));
        context.DrawRectangle(Background, null, outline, CornerRadiusValue, CornerRadiusValue);
        context.DrawRectangle(null, new ImmutablePen(BorderBrush?.ToImmutable(), 1), outline, CornerRadiusValue, CornerRadiusValue);

        if (_rows.Count == 0)
        {
            if (_noticeLayout is { } notice)
            {
                notice.Draw(context, new Point(PadLeft, 1 + ((RowHeight - notice.Height) / 2)));
            }

            return;
        }

        // A tail that does not fit at the right is left out: the label keeps the row's meaning.
        var right = size.Width - PadRight - (_items.Count > MaxVisibleRows ? ScrollBarWidth + 2 : 0);
        var dark = ActualThemeVariant != Avalonia.Styling.ThemeVariant.Light;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var index = _top + i;
            var top = 1 + (i * RowHeight);
            if (index == _selected)
            {
                context.DrawRectangle(SelectionBrush, null, new Rect(2, top, size.Width - 4, RowHeight), 4, 4);
            }

            var glyphTop = top + ((RowHeight - GlyphSize) / 2);
            context.DrawRectangle(BrushOf(GlyphOf(_items[index].Kind), dark), null, new Rect(PadLeft, glyphTop, GlyphSize, GlyphSize), 3, 3);
            row.Glyph.Draw(context, new Point(PadLeft + ((GlyphSize - row.Glyph.WidthIncludingTrailingWhitespace) / 2), glyphTop + ((GlyphSize - row.Glyph.Height) / 2)));
            var x = PadLeft + GlyphSize + GlyphGap;
            var textTop = top + ((RowHeight - row.Label.Height) / 2);
            row.Label.Draw(context, new Point(x, textTop));
            x += row.Label.WidthIncludingTrailingWhitespace;
            row.LabelDetail?.Draw(context, new Point(x, textTop));
            if (row.Tail is { } tail && row.LeftWidth + TailGap + tail.WidthIncludingTrailingWhitespace <= right)
            {
                tail.Draw(context, new Point(right - tail.WidthIncludingTrailingWhitespace, textTop));
            }
        }

        if (_items.Count > MaxVisibleRows)
        {
            // a scrollbar of the list's own, as long as the rows are
            var trackTop = 1 + (RowHeight / 2);
            var trackHeight = (_rows.Count - 1) * RowHeight;
            var thumbHeight = Math.Max(RowHeight, trackHeight * (_rows.Count / (double)_items.Count));
            var thumbTop = trackTop + (thumbHeight >= trackHeight ? 0 : ((trackHeight - thumbHeight) * _top) / (_items.Count - _rows.Count));
            context.DrawRectangle(SeparatorBrush, null, new Rect(size.Width - 1 - ScrollBarWidth, trackTop, 2, trackHeight), 1, 1);
            context.DrawRectangle(SecondaryForeground, null, new Rect(size.Width - 1 - ScrollBarWidth, thumbTop, 2, thumbHeight), 1, 1);
        }

        if (_documentationLayout is { } documentation)
        {
            var separatorTop = 1 + (_rows.Count * RowHeight);
            context.DrawRectangle(SeparatorBrush, null, new Rect(1, separatorTop, size.Width - 2, 1));
            documentation.Draw(context, new Point(PadLeft, separatorTop + 1));
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextElement.FontFamilyProperty
            || change.Property == TextElement.FontSizeProperty
            || change.Property == TextElement.FontWeightProperty
            || change.Property == TextElement.FontStyleProperty
            || change.Property == BackgroundProperty)
        {
            foreach (var glyph in _glyphs.Values)
            {
                glyph.Dispose();
            }

            _glyphs.Clear();
            Rebuild();
        }
        else if (change.Property == ItemForegroundProperty || change.Property == SecondaryForegroundProperty)
        {
            Rebuild();
        }
    }

    // ---- the mouse ----

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var row = (int)((e.GetPosition(this).Y - 1) / RowHeight);
        if (row < 0 || row >= _rows.Count)
        {
            return;
        }

        ItemInvoked?.Invoke(_top + row);
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_items.Count <= MaxVisibleRows)
        {
            return;
        }

        var top = Math.Clamp(_top + (e.Delta.Y > 0 ? -3 : 3), 0, _items.Count - MaxVisibleRows);
        if (top == _top)
        {
            return;
        }

        // The selection follows what is on screen; a list with nothing selected (nothing typed) keeps it so.
        _top = top;
        var selected = Math.Clamp(_selected, _top, Math.Min(_items.Count, _top + MaxVisibleRows) - 1);
        if (_selected >= 0 && selected != _selected)
        {
            _selected = selected;
            SelectionMoved?.Invoke(selected);
        }

        Rebuild();
        e.Handled = true;
    }

    // ---- text ----

    private TextLayout Layout(string text, IBrush? foreground, double maxWidth = double.PositiveInfinity, double maxHeight = double.PositiveInfinity, double scale = 1) =>
        new(text, new Typeface(TextElement.GetFontFamily(this), TextElement.GetFontStyle(this), TextElement.GetFontWeight(this)), TextElement.GetFontSize(this) * scale, foreground,
            maxWidth: maxWidth, maxHeight: maxHeight, textWrapping: TextWrapping.Wrap, lineHeight: RowHeight * scale);

    private void DisposeRows()
    {
        foreach (var row in _rows)
        {
            row.Dispose();
        }
    }

    /// <summary>
    /// The documentation as the lines to show: no code fences, no heading marks, and the Markdown of a line written
    /// plainly (a backslash escape, an entity, the backticks around code, the marks of bold, the target of a link).
    /// </summary>
    private static string AsText(string documentation)
    {
        var builder = new System.Text.StringBuilder(documentation.Length);
        foreach (var rawLine in documentation.Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append('\n');
            }

            AppendPlain(builder, trimmed.StartsWith('#') ? trimmed.TrimStart('#', ' ') : line);
        }

        return builder.ToString();
    }

    /// <summary>Appends <paramref name="text" /> to <paramref name="builder" /> without the Markdown marks of a line.</summary>
    private static void AppendPlain(System.Text.StringBuilder builder, string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            char character = text[i];
            switch (character)
            {
                case '\\' when i + 1 < text.Length && IsMark(text[i + 1]):
                    // an escape: \. is a dot
                    builder.Append(text[i + 1]);
                    i++;
                    break;
                case '`':
                    // the code itself stays
                    break;
                case '*':
                    // what was bold stays as it is: both its marks go
                    if (i + 1 < text.Length && text[i + 1] == '*')
                    {
                        i++;
                    }

                    break;
                case '&' when Entity(text, i) is { } entity:
                    builder.Append(entity);
                    i = text.IndexOf(';', i) - 1;
                    break;
                case '[' when Link(text, i) is { } link:
                    // [text](target): the text stays
                    builder.Append(link.Text);
                    i = link.End - 1;
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }
    }

    /// <summary>Whether <paramref name="character" /> is an ASCII punctuation mark (what a backslash escapes in Markdown).</summary>
    private static bool IsMark(char character) => character is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';

    /// <summary>The character an HTML entity at <paramref name="start" /> names; null when it is none the documentation uses.</summary>
    private static char? Entity(string text, int start)
    {
        int end = text.IndexOf(';', start);
        if (end < 0 || end - start > 8)
        {
            return null;
        }

        return text[start..(end + 1)] switch
        {
            "&nbsp;" => ' ',
            "&lt;" => '<',
            "&gt;" => '>',
            "&amp;" => '&',
            "&quot;" => '"',
            "&apos;" or "&#39;" => '\'',
            _ => null,
        };
    }

    /// <summary>
    /// The link that starts at <paramref name="start" /> in <paramref name="text" /> (<c>[text](target)</c>); null when
    /// there is none.
    /// </summary>
    private static (string Text, int End)? Link(string text, int start)
    {
        int bracket = text.IndexOf("](", start, StringComparison.Ordinal);
        if (bracket < 0)
        {
            return null;
        }

        int end = text.IndexOf(')', bracket + 2);
        return end < 0 ? null : (text[(start + 1)..bracket], end + 1);
    }

    /// <summary>The letter of an item's kind and the color of its square, for the dark and the light theme.</summary>
    private readonly record struct SuggestKindGlyph(char Letter, Color Dark, Color Light);

    /// <summary>
    /// How an item's kind shows: a letter (as the icons of JetBrains' views) on a square in the semantic color of the
    /// kind in VS Code's dark and light themes (a method yellow, a type teal, a variable light blue, a keyword blue).
    /// </summary>
    private static SuggestKindGlyph GlyphOf(CompletionItemKind kind) => kind switch
    {
        CompletionItemKind.Method or CompletionItemKind.Function or CompletionItemKind.Constructor => new('M', Color.Parse("#DCDCAA"), Color.Parse("#795E26")),
        CompletionItemKind.Class => new('C', Color.Parse("#4EC9B0"), Color.Parse("#267F99")),
        CompletionItemKind.Struct => new('S', Color.Parse("#86C691"), Color.Parse("#267F99")),
        CompletionItemKind.Interface => new('I', Color.Parse("#B8D7A3"), Color.Parse("#267F99")),
        CompletionItemKind.Enum => new('E', Color.Parse("#B8D7A3"), Color.Parse("#267F99")),
        CompletionItemKind.Event => new('E', Color.Parse("#DCDCAA"), Color.Parse("#795E26")),
        CompletionItemKind.Module => new('N', Color.Parse("#4EC9B0"), Color.Parse("#267F99")),
        CompletionItemKind.TypeParameter => new('T', Color.Parse("#B8D7A3"), Color.Parse("#267F99")),
        CompletionItemKind.Field => new('F', Color.Parse("#9CDCFE"), Color.Parse("#001080")),
        CompletionItemKind.Variable => new('V', Color.Parse("#9CDCFE"), Color.Parse("#001080")),
        CompletionItemKind.Property => new('P', Color.Parse("#9CDCFE"), Color.Parse("#001080")),
        CompletionItemKind.EnumMember or CompletionItemKind.Constant or CompletionItemKind.Value => new('V', Color.Parse("#4FC1FF"), Color.Parse("#0070C1")),
        CompletionItemKind.Keyword => new('K', Color.Parse("#569CD6"), Color.Parse("#0000FF")),
        _ => new('T', Color.Parse("#8C8C8C"), Color.Parse("#7D7D7D")),
    };

    private static IBrush BrushOf(SuggestKindGlyph glyph, bool dark) => BrushCache.Of(glyph, dark);

    private static class BrushCache
    {
        private static readonly Dictionary<SuggestKindGlyph, IBrush[]> Brushes = [];

        public static IBrush Of(SuggestKindGlyph glyph, bool dark)
        {
            var index = dark ? 0 : 1;
            if (!Brushes.TryGetValue(glyph, out var brushes))
            {
                Brushes[glyph] = brushes = [new ImmutableSolidColorBrush(glyph.Dark), new ImmutableSolidColorBrush(glyph.Light)];
            }

            return brushes[index];
        }
    }

    /// <summary>The text layouts of one visible row (not the glyph's: every row of a kind shares it).</summary>
    private sealed class RowLayout : IDisposable
    {
        internal required TextLayout Glyph { get; init; }

        internal required TextLayout Label { get; init; }

        internal TextLayout? LabelDetail { get; set; }

        internal TextLayout? Tail { get; set; }

        /// <summary>Where the row's text ends, the label's detail included.</summary>
        internal double LeftWidth { get; set; }

        public void Dispose()
        {
            Label.Dispose();
            LabelDetail?.Dispose();
            Tail?.Dispose();
        }
    }
}
