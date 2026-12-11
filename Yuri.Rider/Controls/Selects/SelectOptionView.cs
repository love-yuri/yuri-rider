// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectOptionView.cs), MIT license. Differences from upstream: only what
// the Select's list needs is here. No group headings (ShowGroups, GroupHeaderHeight, GroupSpacing), no icon or meta text
// on a row, no rows of a branch host (ISelectOptionBranchHost, PathBrush and its chevron), no spacing between rows, and
// one check only: Arc's Select indicator, 10 px from the right edge, that grows in from 0.6 (SelectCheckMode, ReserveCheck
// and ContentSpacing went with the drawn and the flexed checks of other fields). No option can be disabled (DisabledOpacity
// and EmphasisForeground are gone), so every label has the Foreground. The list is the Select's, so its row height, radius
// and padding are the defaults of the properties (Arc's SelectToken values) instead of values bound from tokens, and a row's
// place follows from its position (there are no rows but options). The highlight is the app's GlidingIndicator and the
// check the app's Icons.Check; how much moves follows MotionPolicy (Yuri.Rider.Motion).

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>Callbacks from a <see cref="SelectOptionView" /> to the control that owns it.</summary>
internal interface ISelectOptionHost
{
    /// <summary>The options the rows are drawn from.</summary>
    SelectEntrySource Entries { get; }

    /// <summary>Whether the option at <paramref name="entryIndex" /> is the selected one.</summary>
    /// <param name="entryIndex">Position of the option.</param>
    /// <returns>True when it carries the check.</returns>
    bool IsEntrySelected(int entryIndex);

    /// <summary>The pointer moved onto the option at <paramref name="position" /> (mouse only).</summary>
    /// <param name="position">Position of the option.</param>
    void OnOptionHovered(int position);

    /// <summary>The option at <paramref name="position" /> was clicked or tapped.</summary>
    /// <param name="position">Position of the option.</param>
    void OnOptionInvoked(int position);

    /// <summary>The pointer left the list.</summary>
    void OnOptionsPointerExited();
}

/// <summary>
/// The option list of the select. Rows are drawn for the visible part of the scroll viewport only, so a long list costs
/// a few text layouts and no containers. A <see cref="GlidingIndicator" /> under the rows draws the highlight.
/// </summary>
internal sealed class SelectOptionView : Control
{
    /// <summary>Height of an option row (Arc: 36 px).</summary>
    public static readonly StyledProperty<double> RowHeightProperty =
        AvaloniaProperty.Register<SelectOptionView, double>(nameof(RowHeight), 36);

    /// <summary>Corner radius of a row's highlight (Arc: 14).</summary>
    public static readonly StyledProperty<CornerRadius> RowCornerRadiusProperty =
        AvaloniaProperty.Register<SelectOptionView, CornerRadius>(nameof(RowCornerRadius), new CornerRadius(14));

    /// <summary>Space around a row's label: 11 px before it and 34 px kept free after it for the check (Arc).</summary>
    public static readonly StyledProperty<Thickness> RowPaddingProperty =
        AvaloniaProperty.Register<SelectOptionView, Thickness>(nameof(RowPadding), new Thickness(11, 0, 34, 0));

    /// <summary>The check of the chosen option sits this far from the right edge of the list (Arc: 10 px).</summary>
    public static readonly StyledProperty<double> CheckInsetProperty =
        AvaloniaProperty.Register<SelectOptionView, double>(nameof(CheckInset), 10);

    /// <summary>Defines the <see cref="GlideHighlight" /> property.</summary>
    public static readonly StyledProperty<bool> GlideHighlightProperty =
        AvaloniaProperty.Register<SelectOptionView, bool>(nameof(GlideHighlight));

    /// <summary>Defines the <see cref="HighlightBrush" /> property.</summary>
    public static readonly StyledProperty<IBrush?> HighlightBrushProperty =
        AvaloniaProperty.Register<SelectOptionView, IBrush?>(nameof(HighlightBrush));

    /// <summary>The brush of the labels: the text's foreground, which is inherited.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<SelectOptionView>();

    /// <summary>Defines the <see cref="CheckForeground" /> property.</summary>
    public static readonly StyledProperty<IBrush?> CheckForegroundProperty =
        AvaloniaProperty.Register<SelectOptionView, IBrush?>(nameof(CheckForeground));

    /// <summary>Defines the <see cref="LabelFontWeight" /> property.</summary>
    public static readonly StyledProperty<FontWeight?> LabelFontWeightProperty =
        AvaloniaProperty.Register<SelectOptionView, FontWeight?>(nameof(LabelFontWeight));

    /// <summary>Defines the <see cref="ShowTrimmedToolTip" /> property.</summary>
    public static readonly StyledProperty<bool> ShowTrimmedToolTipProperty =
        AvaloniaProperty.Register<SelectOptionView, bool>(nameof(ShowTrimmedToolTip));

    /// <summary>Hit-test surface (transparent by default, so gaps between rows still track the pointer).</summary>
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<SelectOptionView, IBrush?>(nameof(Background));

    /// <inheritdoc cref="RowHeightProperty" />
    public double RowHeight
    {
        get => GetValue(RowHeightProperty);
        set => SetValue(RowHeightProperty, value);
    }

    /// <inheritdoc cref="RowCornerRadiusProperty" />
    public CornerRadius RowCornerRadius
    {
        get => GetValue(RowCornerRadiusProperty);
        set => SetValue(RowCornerRadiusProperty, value);
    }

    /// <inheritdoc cref="RowPaddingProperty" />
    public Thickness RowPadding
    {
        get => GetValue(RowPaddingProperty);
        set => SetValue(RowPaddingProperty, value);
    }

    /// <inheritdoc cref="CheckInsetProperty" />
    public double CheckInset
    {
        get => GetValue(CheckInsetProperty);
        set => SetValue(CheckInsetProperty, value);
    }

    /// <inheritdoc cref="GlideHighlightProperty" />
    public bool GlideHighlight
    {
        get => GetValue(GlideHighlightProperty);
        set => SetValue(GlideHighlightProperty, value);
    }

    /// <inheritdoc cref="HighlightBrushProperty" />
    public IBrush? HighlightBrush
    {
        get => GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    /// <inheritdoc cref="ForegroundProperty" />
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc cref="CheckForegroundProperty" />
    public IBrush? CheckForeground
    {
        get => GetValue(CheckForegroundProperty);
        set => SetValue(CheckForegroundProperty, value);
    }

    /// <inheritdoc cref="LabelFontWeightProperty" />
    public FontWeight? LabelFontWeight
    {
        get => GetValue(LabelFontWeightProperty);
        set => SetValue(LabelFontWeightProperty, value);
    }

    /// <inheritdoc cref="ShowTrimmedToolTipProperty" />
    public bool ShowTrimmedToolTip
    {
        get => GetValue(ShowTrimmedToolTipProperty);
        set => SetValue(ShowTrimmedToolTipProperty, value);
    }

    /// <inheritdoc cref="BackgroundProperty" />
    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>Lucide check: the indicator of the chosen option.</summary>
    internal static readonly Geometry CheckGlyph = Icons.Check;

    /// <summary>Side of the check, in px.</summary>
    private const double CheckSize = 16;

    /// <summary>Up to this many options every label is shaped for the menu's width.</summary>
    private const int PreScreenThreshold = 8;

    /// <summary>Labels shaped exactly after the estimate put them among the widest.</summary>
    private const int WidestCandidates = 4;

    /// <summary>Layouts kept before the cache is dropped as a whole.</summary>
    private const int MaxCachedTexts = 512;

    private readonly GlidingIndicator _highlight = new();

    private readonly RowsLayer _rows;

    private readonly Dictionary<int, TextLayout> _texts = new();

    private readonly Dictionary<int, MotionValue<double>> _checks = new();

    private IReadOnlyList<int> _positions = Array.Empty<int>();

    private ISelectOptionHost? _host;

    private Rect? _viewport;

    private double _extent;

    private double _textWidth = -1;

    private int _active = -1;

    private int _pressed = -1;

    private Pen? _checkPen;

    // The last result of MeasureContentWidth with what it was worked out from, so reopening, resizing and a list that
    // grows skip the shaping of the labels.
    private ISelectOptionHost? _widthHost;

    private int _widthEntriesVersion = -1;

    private int _widthMaxItems;

    private FontFamily? _widthFamily;

    private double _widthFontSize;

    private FontWeight _widthWeight;

    private Thickness _widthPadding;

    private double _widthCheckInset;

    private double _cachedContentWidth;

    static SelectOptionView()
    {
        AffectsMeasure<SelectOptionView>(RowHeightProperty);
        FocusableProperty.OverrideDefaultValue<SelectOptionView>(false);
    }

    /// <summary>Creates an empty list.</summary>
    public SelectOptionView()
    {
        _rows = new RowsLayer(this);
        VisualChildren.Add(_highlight);
        VisualChildren.Add(_rows);
        LogicalChildren.Add(_highlight);
        EffectiveViewportChanged += (_, e) =>
        {
            _viewport = e.EffectiveViewport;
            _rows.InvalidateVisual();
        };
        Background = Brushes.Transparent;
    }

    /// <summary>The control the options come from; null while the list is not in use.</summary>
    public ISelectOptionHost? Host
    {
        get => _host;
        set
        {
            _host = value;
            _widthEntriesVersion = -1;
        }
    }

    /// <summary>Number of options.</summary>
    public int OptionCount => _positions.Count;

    /// <summary>Height of all rows, available right after <see cref="SetOptions" />.</summary>
    public double Extent => _extent;

    /// <summary>The highlighted option position, or -1.</summary>
    public int ActiveOption => _active;

    /// <summary>The highlight under the rows.</summary>
    internal GlidingIndicator Highlight => _highlight;

    /// <summary>How many rows the last frame drew (what a test reads).</summary>
    internal int DrawnRows { get; private set; }

    /// <summary>How many checks are animating (what a test reads).</summary>
    internal int AnimatingChecks => _checks.Count;

    /// <summary>Entry index (into <see cref="ISelectOptionHost.Entries" />) shown at <paramref name="position" />.</summary>
    /// <param name="position">Position of the option.</param>
    /// <returns>The entry index, or -1 when there is no such option.</returns>
    public int EntryAt(int position) => position >= 0 && position < _positions.Count ? _positions[position] : -1;

    /// <summary>Replaces the rows with <paramref name="entryIndices" /> (in display order).</summary>
    /// <param name="entryIndices">The entry each row shows.</param>
    public void SetOptions(IReadOnlyList<int> entryIndices)
    {
        _positions = entryIndices;
        _active = -1;
        _highlight.Hide(animate: false);
        ClearTextCache();
        _extent = entryIndices.Count * RowHeight;
        InvalidateMeasure();
        _rows.InvalidateVisual();
    }

    private void ClearTextCache()
    {
        if (_texts.Count == 0)
        {
            return;
        }

        foreach (var layout in _texts.Values)
        {
            layout.Dispose();
        }

        _texts.Clear();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ClearTextCache();
    }

    /// <summary>The selection changed somewhere: repaints the checks.</summary>
    public void InvalidateRows() => _rows.InvalidateVisual();

    /// <summary>Moves the highlight to <paramref name="position" /> (-1 hides it).</summary>
    /// <param name="position">The option to highlight, or -1.</param>
    /// <param name="animate">False puts the highlight there at once.</param>
    public void SetActive(int position, bool animate)
    {
        _active = position >= 0 && position < _positions.Count ? position : -1;
        if (_active < 0)
        {
            _highlight.Hide(animate);
        }
        else
        {
            _highlight.MoveTo(OptionRect(_active), animate && GlideHighlight, MotionSpring.Snappy);
        }

        _rows.InvalidateVisual();
    }

    /// <summary>Rectangle of the option at <paramref name="position" /> in this control's coordinates.</summary>
    /// <param name="position">Position of the option.</param>
    /// <returns>The row's rectangle, or an empty one when there is no such option.</returns>
    public Rect OptionRect(int position)
    {
        if (position < 0 || position >= _positions.Count)
        {
            return default;
        }

        var width = Bounds.Width > 0 ? Bounds.Width : _textWidth;
        return new Rect(0, position * RowHeight, Math.Max(0, width), RowHeight);
    }

    /// <summary>Scrolls the nearest scroll viewer so the option at <paramref name="position" /> is visible.</summary>
    /// <param name="position">Position of the option.</param>
    /// <param name="padding">Space kept free around the row.</param>
    public void ScrollIntoView(int position, double padding = 0)
    {
        if (position < 0 || position >= _positions.Count)
        {
            return;
        }

        var rect = OptionRect(position);
        this.BringIntoView(new Rect(rect.X, rect.Y - padding, rect.Width, rect.Height + 2 * padding));
    }

    /// <summary>Animates the check of <paramref name="entryIndex" /> toward <paramref name="on" />.</summary>
    /// <param name="entryIndex">The entry whose check changes.</param>
    /// <param name="on">True: the check appears; false: it goes.</param>
    /// <param name="fromZero">True: the run starts at nothing (the indicator grows in with the menu).</param>
    /// <param name="delay">How long the run waits.</param>
    public void PlayCheck(int entryIndex, bool on, bool fromZero = false, TimeSpan delay = default)
    {
        if (entryIndex < 0)
        {
            _rows.InvalidateVisual();
            return;
        }

        // Reduced motion: the indicator simply appears (Arc drops it).
        if (!IsLoaded || MotionPolicy.GetEffectiveLevel(this) != MotionLevel.Full)
        {
            if (_checks.Remove(entryIndex, out var stale))
            {
                stale.Dispose();
            }

            _rows.InvalidateVisual();
            return;
        }

        if (!_checks.TryGetValue(entryIndex, out var value))
        {
            var start = fromZero ? 0 : (on ? 0 : 1);
            value = new MotionValue<double>(this, start, MotionVectors.Double);
            value.Changed += _ => _rows.InvalidateVisual();
            _checks[entryIndex] = value;
        }
        else if (fromZero)
        {
            value.Jump(0);
        }

        _ = Finish(entryIndex, value, value.AnimateTo(on ? 1 : 0, MotionSpec.Tween(MotionPresets.Standard, MotionEasings.Enter, delay)));
    }

    private async Task Finish(int entryIndex, MotionValue<double> value, Task<bool> run)
    {
        if (await run && _checks.TryGetValue(entryIndex, out var current) && ReferenceEquals(current, value))
        {
            _checks.Remove(entryIndex);
            value.Dispose();
            _rows.InvalidateVisual();
        }
    }

    /// <summary>Weight of the labels: the one set on the list, else the inherited one.</summary>
    private FontWeight EffectiveLabelFontWeight => LabelFontWeight ?? TextElement.GetFontWeight(this);

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowHeightProperty)
        {
            _extent = _positions.Count * RowHeight;
            InvalidateMeasure();
            _rows.InvalidateVisual();
            if (_active >= 0)
            {
                _highlight.MoveTo(OptionRect(_active), animate: false);
            }
        }
        else if (change.Property == ForegroundProperty || change.Property == LabelFontWeightProperty ||
                 change.Property == TextElement.FontFamilyProperty || change.Property == TextElement.FontSizeProperty ||
                 change.Property == TextElement.FontWeightProperty)
        {
            ClearTextCache();
            _rows.InvalidateVisual();
        }
        else if (change.Property == CheckForegroundProperty)
        {
            _checkPen = null;
            _rows.InvalidateVisual();
        }
        else if (change.Property == HighlightBrushProperty)
        {
            _highlight.Fill = HighlightBrush;
        }
        else if (change.Property == RowCornerRadiusProperty)
        {
            _highlight.CornerRadius = RowCornerRadius;
        }
        else if (change.Property == RowPaddingProperty || change.Property == CheckInsetProperty)
        {
            _rows.InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        _highlight.Measure(availableSize);
        _rows.Measure(availableSize);
        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        return new Size(width, _extent);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var rect = new Rect(finalSize);
        _highlight.Arrange(rect);
        _rows.Arrange(rect);
        if (Math.Abs(finalSize.Width - _textWidth) > 0.5)
        {
            _textWidth = finalSize.Width;
            ClearTextCache();
            if (_active >= 0)
            {
                _highlight.MoveTo(OptionRect(_active), animate: false);
            }
        }

        return finalSize;
    }

    /// <summary>Paints the hit-test surface.</summary>
    /// <param name="context">What is drawn with.</param>
    public override void Render(DrawingContext context)
    {
        if (Background is { } background)
        {
            context.FillRectangle(background, new Rect(Bounds.Size));
        }
    }

    // ---------------------------------------------------------------- input

    /// <summary>The option at <paramref name="point" /> (in this control's coordinates), or -1 when there is none.</summary>
    /// <param name="point">Where the pointer is, in this control's coordinates.</param>
    /// <returns>The option's position, or -1.</returns>
    internal int PositionAt(Point point)
    {
        if (_positions.Count == 0 || RowHeight <= 0 || point.Y < 0)
        {
            return -1;
        }

        var position = (int)Math.Floor(point.Y / RowHeight);
        return position < _positions.Count ? position : -1;
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (e.Pointer.Type != PointerType.Mouse || _host is null)
        {
            return;
        }

        var position = PositionAt(e.GetPosition(this));
        UpdateToolTip(position);
        if (position >= 0 && position != _active)
        {
            _host.OnOptionHovered(position);
        }
    }

    private void UpdateToolTip(int position)
    {
        var tip = ShowTrimmedToolTip ? TrimmedTextAt(position) : null;
        if (!Equals(ToolTip.GetTip(this), tip))
        {
            ToolTip.SetTip(this, tip);
        }
    }

    /// <summary>The full label of the option at <paramref name="position" /> when the row shows it cut, else null.</summary>
    /// <param name="position">Position of the option.</param>
    /// <returns>The label when it does not fit its row, else null.</returns>
    internal string? TrimmedTextAt(int position)
    {
        var host = _host;
        var entryIndex = EntryAt(position);
        if (host is null || entryIndex < 0 || entryIndex >= host.Entries.Count || Bounds.Width <= 0)
        {
            return null;
        }

        var entry = host.Entries[entryIndex];
        var padding = RowPadding;
        var available = Bounds.Width - padding.Left - padding.Right;
        var full = MeasureText(entry.Text, TextElement.GetFontFamily(this), EffectiveLabelFontWeight, TextElement.GetFontSize(this));
        return full > available + 0.5 ? entry.Text : null;
    }

    private static double MeasureText(string text, FontFamily family, FontWeight weight, double size)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        using var layout = new TextLayout(text, new Typeface(family, FontStyle.Normal, weight), size, null, TextAlignment.Left,
            TextWrapping.NoWrap, TextTrimming.None, null, FlowDirection.LeftToRight, double.PositiveInfinity,
            double.PositiveInfinity, double.NaN, 0, 1);
        return layout.WidthIncludingTrailingWhitespace;
    }

    /// <summary>
    /// Width a row needs to show the widest of the first <paramref name="maxItems" /> options uncut: its label and the
    /// row's padding. <paramref name="fontSource" /> supplies the font while the list is not in the visual tree yet.
    /// </summary>
    /// <param name="fontSource">The control whose font the labels use.</param>
    /// <param name="maxItems">Options measured for the widest text.</param>
    /// <returns>The width of the content, without the menu's chrome.</returns>
    internal double MeasureContentWidth(Control? fontSource = null, int maxItems = 200)
    {
        var host = _host;
        if (host is null)
        {
            return 0;
        }

        var source = VisualRoot is not null || fontSource is null ? this : fontSource;
        var family = TextElement.GetFontFamily(source);
        var size = TextElement.GetFontSize(source);
        var weight = LabelFontWeight ?? TextElement.GetFontWeight(fontSource ?? source);
        var entries = host.Entries;
        var entriesVersion = entries.Version;
        var padding = RowPadding;
        var checkInset = CheckInset;

        if (ReferenceEquals(_widthHost, host) && _widthEntriesVersion == entriesVersion && _widthMaxItems == maxItems &&
            Equals(_widthFamily, family) && _widthFontSize.Equals(size) && _widthWeight == weight &&
            _widthPadding == padding && _widthCheckInset.Equals(checkInset))
        {
            return _cachedContentWidth;
        }

        var count = Math.Min(entries.Count, maxItems);
        var widest = 0.0;

        if (count <= PreScreenThreshold)
        {
            for (var entryIndex = 0; entryIndex < count; entryIndex++)
            {
                widest = Math.Max(widest, MeasureText(entries[entryIndex].Text, family, weight, size));
            }
        }
        else
        {
            // Fast pre-screen with the font's glyph advances (no heap allocation), then exact shaping of the widest few only.
            Span<double> asciiAdvances = stackalloc double[95];
            var hasAdvances = TryBuildAsciiAdvances(new Typeface(family, FontStyle.Normal, weight), size, asciiAdvances);

            Span<int> topIndices = stackalloc int[WidestCandidates];
            Span<double> topEstimates = stackalloc double[WidestCandidates];
            var topCount = 0;
            var minTop = double.NegativeInfinity;
            var minTopSlot = 0;

            for (var entryIndex = 0; entryIndex < count; entryIndex++)
            {
                var estimate = EstimateTextWidth(entries[entryIndex].Text, size, asciiAdvances, hasAdvances);
                if (topCount < WidestCandidates)
                {
                    topIndices[topCount] = entryIndex;
                    topEstimates[topCount] = estimate;
                    topCount++;
                    if (topCount == WidestCandidates)
                    {
                        (minTop, minTopSlot) = Smallest(topEstimates);
                    }
                }
                else if (estimate > minTop)
                {
                    topIndices[minTopSlot] = entryIndex;
                    topEstimates[minTopSlot] = estimate;
                    (minTop, minTopSlot) = Smallest(topEstimates);
                }
            }

            for (var k = 0; k < topCount; k++)
            {
                widest = Math.Max(widest, MeasureText(entries[topIndices[k]].Text, family, weight, size));
            }
        }

        var result = widest + padding.Left + padding.Right;
        _widthHost = host;
        _widthEntriesVersion = entriesVersion;
        _widthMaxItems = maxItems;
        _widthFamily = family;
        _widthFontSize = size;
        _widthWeight = weight;
        _widthPadding = padding;
        _widthCheckInset = checkInset;
        _cachedContentWidth = result;
        return result;
    }

    private static (double Estimate, int Slot) Smallest(ReadOnlySpan<double> estimates)
    {
        var smallest = estimates[0];
        var slot = 0;
        for (var k = 1; k < estimates.Length; k++)
        {
            if (estimates[k] < smallest)
            {
                smallest = estimates[k];
                slot = k;
            }
        }

        return (smallest, slot);
    }

    private static bool TryBuildAsciiAdvances(Typeface typeface, double fontSize, Span<double> advancesOut)
    {
        if (!FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphTypeface))
        {
            return false;
        }

        var em = glyphTypeface.Metrics.DesignEmHeight;
        if (em <= 0)
        {
            return false;
        }

        var map = glyphTypeface.CharacterToGlyphMap;
        Span<ushort> glyphs = stackalloc ushort[95];
        for (var i = 0; i < 95; i++)
        {
            if (map.TryGetGlyph(' ' + i, out var glyph))
            {
                glyphs[i] = glyph;
            }
        }

        Span<ushort> rawAdvances = stackalloc ushort[95];
        if (!glyphTypeface.TryGetHorizontalGlyphAdvances(glyphs, rawAdvances))
        {
            return false;
        }

        var scale = fontSize / em;
        for (var i = 0; i < 95; i++)
        {
            advancesOut[i] = rawAdvances[i] * scale;
        }

        return true;
    }

    private static double EstimateTextWidth(string text, double fontSize, ReadOnlySpan<double> asciiAdvances, bool hasAdvances)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var total = 0.0;
        if (hasAdvances)
        {
            for (var i = 0; i < text.Length; i++)
            {
                var c = text[i];
                if (c is >= ' ' and <= '~')
                {
                    total += asciiAdvances[c - ' '];
                }
                else
                {
                    total += c >= 0x1100 ? fontSize * 1.15 : fontSize * 0.7;
                }
            }

            return total;
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c is 'i' or 'I' or 'l' or '1' or '|' or '.' or ',' or ':' or ';' or '\'' or '!' or ' ')
            {
                total += fontSize * 0.35;
            }
            else if (c is 'M' or 'W' or '@' or '#' or '%' or '&')
            {
                total += fontSize * 0.9;
            }
            else if (c <= 0x7F)
            {
                total += fontSize * 0.6;
            }
            else
            {
                total += c >= 0x1100 ? fontSize * 1.15 : fontSize * 0.75;
            }
        }

        return total;
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        ToolTip.SetTip(this, null);
        _host?.OnOptionsPointerExited();
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _pressed = PositionAt(e.GetPosition(this));
        // Keeps keyboard focus where it is (the trigger), like Arc's preventDefault on mousedown.
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var position = PositionAt(e.GetPosition(this));
        var pressed = _pressed;
        _pressed = -1;
        if (position >= 0 && position == pressed && _host is not null)
        {
            e.Handled = true;
            _host.OnOptionInvoked(position);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _pressed = -1;
    }

    private int RowIndexAt(double y)
    {
        if (_positions.Count == 0)
        {
            return -1;
        }

        return Math.Clamp((int)Math.Floor(y / RowHeight), 0, _positions.Count - 1);
    }

    // ---------------------------------------------------------------- rendering

    private double CheckProgress(int entryIndex, bool selected)
    {
        if (_checks.TryGetValue(entryIndex, out var value))
        {
            return value.Value;
        }

        return selected ? 1 : 0;
    }

    private Typeface Typeface(FontWeight weight) =>
        new(TextElement.GetFontFamily(this), FontStyle.Normal, weight);

    private TextLayout GetText(int key, string text, double maxWidth, IBrush? brush, FontWeight weight, double size)
    {
        var clampedMaxWidth = Math.Max(0, maxWidth);
        if (_texts.TryGetValue(key, out var layout))
        {
            if (Math.Abs(layout.MaxWidth - clampedMaxWidth) < 0.5)
            {
                return layout;
            }

            layout.Dispose();
            _texts.Remove(key);
        }

        if (_texts.Count > MaxCachedTexts)
        {
            ClearTextCache();
        }

        layout = new TextLayout(text, Typeface(weight), size, brush, TextAlignment.Left, TextWrapping.NoWrap,
            TextTrimming.CharacterEllipsis, null, FlowDirection.LeftToRight, clampedMaxWidth, double.PositiveInfinity,
            double.NaN, 0, 1);
        _texts[key] = layout;
        return layout;
    }

    private void RenderRows(DrawingContext context)
    {
        var host = _host;
        if (host is null || _positions.Count == 0)
        {
            DrawnRows = 0;
            return;
        }

        var entries = host.Entries;
        var width = Bounds.Width;
        var top = 0.0;
        var bottom = Bounds.Height;
        if (_viewport is { } viewport && viewport.Width > 0)
        {
            top = viewport.Top;
            bottom = viewport.Bottom;
        }

        var fontSize = TextElement.GetFontSize(this);
        var foreground = Foreground;
        var padding = RowPadding;
        var weight = EffectiveLabelFontWeight;
        var drawn = 0;
        var first = RowIndexAt(top);
        var last = RowIndexAt(bottom);
        for (var position = first; position <= last; position++)
        {
            var entryIndex = _positions[position];
            if (entryIndex < 0 || entryIndex >= entries.Count)
            {
                continue;
            }

            var entry = entries[entryIndex];
            var selected = host.IsEntrySelected(entryIndex);
            var cy = position * RowHeight + RowHeight / 2;
            var x = padding.Left;
            var right = width - padding.Right;

            var progress = CheckProgress(entryIndex, selected);
            if (progress > 0.001)
            {
                DrawCheck(context, new Rect(width - CheckInset - CheckSize, cy - CheckSize / 2, CheckSize, CheckSize), progress);
            }

            var label = GetText(entryIndex, entry.Text, right - x, foreground, weight, fontSize);
            label.Draw(context, new Point(x, cy - label.Height / 2));
            drawn++;
        }

        DrawnRows = drawn;
    }

    /// <summary>Draws the check of the chosen option: it grows from 0.6 of its size and fades in with <paramref name="progress" />.</summary>
    /// <param name="context">What is drawn with.</param>
    /// <param name="rect">Where the check goes once it has grown.</param>
    /// <param name="progress">0 to 1: how far the check has appeared.</param>
    private void DrawCheck(DrawingContext context, Rect rect, double progress)
    {
        var brush = CheckForeground ?? Foreground;
        if (brush is null)
        {
            return;
        }

        _checkPen ??= new Pen(brush, 1.75, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var scale = rect.Width / 24.0;
        var clamped = Math.Clamp(progress, 0, 1);
        var grown = scale * (0.6 + 0.4 * progress);
        var center = rect.Center;
        using (context.PushOpacity(clamped))
        using (context.PushTransform(Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(grown, grown) *
                                     Matrix.CreateTranslation(center.X, center.Y)))
        {
            context.DrawGeometry(null, _checkPen, CheckGlyph);
        }
    }

    /// <summary>What the highlighted option is announced as: its label, and where it is in the list.</summary>
    /// <param name="entries">The options.</param>
    /// <param name="entryIndex">The highlighted option.</param>
    /// <param name="position">Its position in the list.</param>
    /// <param name="count">Number of options.</param>
    /// <returns>The text for the polite live region.</returns>
    internal static string Describe(SelectEntrySource entries, int entryIndex, int position, int count) =>
        entryIndex < 0 || entryIndex >= entries.Count
            ? string.Empty
            : string.Format(CultureInfo.CurrentCulture, "{0}, {1} of {2}", entries[entryIndex].Text, position + 1, count);

    /// <summary>The visual layer that paints rows above the gliding highlight.</summary>
    private sealed class RowsLayer : Control
    {
        private readonly SelectOptionView _owner;

        /// <summary>Creates the layer that draws the options of <paramref name="owner" />.</summary>
        /// <param name="owner">The list whose rows it paints.</param>
        public RowsLayer(SelectOptionView owner)
        {
            _owner = owner;
            IsHitTestVisible = false;
        }

        /// <summary>Paints the options of the list.</summary>
        /// <param name="context">What is drawn with.</param>
        public override void Render(DrawingContext context) => _owner.RenderRows(context);
    }
}
