// Ported from TKCode.Arc (src/TKCode.Arc.Core/Primitives/RollingDigits.cs), MIT license. Differences from upstream: it is in
// Yuri.Rider.Controls instead of TKCode.Arc.Primitives and uses the app's motion types (Yuri.Rider.Motion) instead of
// Arc's: MotionValue.AnimateTo for Arc's Start, MotionSpring for ArcSpring, MotionSpec for Arc's spec of that name and
// MotionPolicy for ArcMotion. The kinds of a formatted number's characters (Arc's ArcFormatting.Classify) are classified
// here, privately. A glyph at partial opacity is tinted with an ImmutableSolidColorBrush instead of through Arc's token
// parser. A leaving column is removed on the UI thread whatever thread the awaited shrink ends on (Arc relies on the
// synchronization context). The hooks Arc's tests read (WheelTargets, WheelPositions) are not here.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>How a digit fades as it rolls away from the reading line.</summary>
public enum RollingDigitsFalloff
{
    /// <summary>Opacity falls linearly with the distance (1 − d).</summary>
    Linear,

    /// <summary>Arc's number-field wheel: stays solid longer, then fades (1 − 1.1·d^1.5).</summary>
    Eased,

    /// <summary>
    /// No fade: glyphs stay solid and are only clipped to the line box, like a CSS digit strip with
    /// <c>overflow: hidden</c> (Arc's Showpiece panel counters).
    /// </summary>
    None
}

/// <summary>The kind of one character of a formatted number (what <c>Intl.formatToParts</c> assigns it).</summary>
internal enum FormattedPartKind
{
    /// <summary>A digit of the number.</summary>
    Digit,

    /// <summary>A group separator, such as the comma of 1,000.</summary>
    Group,

    /// <summary>The decimal separator, such as the point of 1.5.</summary>
    Decimal,

    /// <summary>Any other character: a sign or a symbol.</summary>
    Literal
}

/// <summary>
/// P14 odometer: every digit is a wheel of ten glyphs keyed by place value (999 → 1,000 keeps the ones column),
/// turning in the direction the whole number moved. New columns grow in on the morph spring; changes ride
/// <see cref="WheelSpring"/> (smooth) or, when set, <see cref="WheelMotion"/> (any spring or timed ease); the first
/// reveal (when <see cref="IsArmed"/> turns false) staggers per digit. Drawn in
/// <see cref="Render"/> with cached glyphs: no per-digit controls, no layout during the roll.
/// </summary>
public class RollingDigits : Control
{
    /// <summary>The number on display.</summary>
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<RollingDigits, double>(nameof(Value));

    /// <summary>The fraction digits the number is formatted with.</summary>
    public static readonly StyledProperty<int> DecimalsProperty =
        AvaloniaProperty.Register<RollingDigits, int>(nameof(Decimals));

    /// <summary>Text drawn before the number, which does not roll.</summary>
    public static readonly StyledProperty<string?> PrefixProperty =
        AvaloniaProperty.Register<RollingDigits, string?>(nameof(Prefix));

    /// <summary>Text drawn after the number, which does not roll.</summary>
    public static readonly StyledProperty<string?> SuffixProperty =
        AvaloniaProperty.Register<RollingDigits, string?>(nameof(Suffix));

    /// <summary>Formatting culture name (Arc formats with en-US by default).</summary>
    public static readonly StyledProperty<string> CultureNameProperty =
        AvaloniaProperty.Register<RollingDigits, string>(nameof(CultureName), "en-US");

    /// <summary>When true the wheels rest at zero; setting it to false plays the first reveal.</summary>
    public static readonly StyledProperty<bool> IsArmedProperty =
        AvaloniaProperty.Register<RollingDigits, bool>(nameof(IsArmed));

    /// <summary>When false, digits are formatted without group separators.</summary>
    public static readonly StyledProperty<bool> UseGroupingProperty =
        AvaloniaProperty.Register<RollingDigits, bool>(nameof(UseGrouping), true);

    /// <summary>Spring for changes after the first reveal (Arc's counters use smooth; its number field uses snappy).</summary>
    public static readonly StyledProperty<MotionSpring> WheelSpringProperty =
        AvaloniaProperty.Register<RollingDigits, MotionSpring>(nameof(WheelSpring), MotionSpring.Smooth);

    /// <summary>
    /// Motion for changes after the first reveal when the presets are not enough: any spring
    /// (<c>MotionSpec.Spring(SpringSpec.FromVisual(0.28, 0))</c>) or a timed ease
    /// (<c>MotionSpec.Tween(TimeSpan.FromMilliseconds(240), easing)</c>). Null (the default) uses <see cref="WheelSpring"/>.
    /// Reduced and Off motion still jump.
    /// </summary>
    public static readonly StyledProperty<MotionSpec?> WheelMotionProperty =
        AvaloniaProperty.Register<RollingDigits, MotionSpec?>(nameof(WheelMotion));

    /// <summary>When true each wheel turns the short way round (9 → 0 goes up by one) instead of following the value.</summary>
    public static readonly StyledProperty<bool> IsShortestTurnProperty =
        AvaloniaProperty.Register<RollingDigits, bool>(nameof(IsShortestTurn));

    /// <summary>Distance between neighbouring glyphs on a wheel, in em (Arc's number field spaces them 1.05em apart).</summary>
    public static readonly StyledProperty<double> GlyphPitchProperty =
        AvaloniaProperty.Register<RollingDigits, double>(nameof(GlyphPitch), 1.0);

    /// <summary>How rolling glyphs fade with their distance from the reading line.</summary>
    public static readonly StyledProperty<RollingDigitsFalloff> FalloffProperty =
        AvaloniaProperty.Register<RollingDigits, RollingDigitsFalloff>(nameof(Falloff));

    /// <summary>When true value changes jump without rolling (for example while the number is being typed).</summary>
    public static readonly StyledProperty<bool> IsInstantProperty =
        AvaloniaProperty.Register<RollingDigits, bool>(nameof(IsInstant));

    /// <summary>The font of the glyphs.</summary>
    public static readonly StyledProperty<FontFamily> FontFamilyProperty = TextElement.FontFamilyProperty.AddOwner<RollingDigits>();

    /// <summary>The size of the glyphs; a wheel's pitch and its fade feather are measured from it.</summary>
    public static readonly StyledProperty<double> FontSizeProperty = TextElement.FontSizeProperty.AddOwner<RollingDigits>();

    /// <summary>The weight of the glyphs.</summary>
    public static readonly StyledProperty<FontWeight> FontWeightProperty = TextElement.FontWeightProperty.AddOwner<RollingDigits>();

    /// <summary>The brush of the glyphs (inherited, like the text's foreground).</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<RollingDigits>();

    /// <summary>
    /// The most glyphs of separators and signs that are kept; the cache is emptied when it would grow past this.
    /// </summary>
    private const int TextGlyphCache = 32;

    /// <inheritdoc cref="ValueProperty" />
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <inheritdoc cref="DecimalsProperty" />
    public int Decimals
    {
        get => GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    /// <inheritdoc cref="PrefixProperty" />
    public string? Prefix
    {
        get => GetValue(PrefixProperty);
        set => SetValue(PrefixProperty, value);
    }

    /// <inheritdoc cref="SuffixProperty" />
    public string? Suffix
    {
        get => GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    /// <inheritdoc cref="CultureNameProperty" />
    public string CultureName
    {
        get => GetValue(CultureNameProperty);
        set => SetValue(CultureNameProperty, value);
    }

    /// <inheritdoc cref="IsArmedProperty" />
    public bool IsArmed
    {
        get => GetValue(IsArmedProperty);
        set => SetValue(IsArmedProperty, value);
    }

    /// <inheritdoc cref="UseGroupingProperty" />
    public bool UseGrouping
    {
        get => GetValue(UseGroupingProperty);
        set => SetValue(UseGroupingProperty, value);
    }

    /// <inheritdoc cref="WheelSpringProperty" />
    public MotionSpring WheelSpring
    {
        get => GetValue(WheelSpringProperty);
        set => SetValue(WheelSpringProperty, value);
    }

    /// <inheritdoc cref="WheelMotionProperty" />
    public MotionSpec? WheelMotion
    {
        get => GetValue(WheelMotionProperty);
        set => SetValue(WheelMotionProperty, value);
    }

    /// <inheritdoc cref="IsShortestTurnProperty" />
    public bool IsShortestTurn
    {
        get => GetValue(IsShortestTurnProperty);
        set => SetValue(IsShortestTurnProperty, value);
    }

    /// <inheritdoc cref="GlyphPitchProperty" />
    public double GlyphPitch
    {
        get => GetValue(GlyphPitchProperty);
        set => SetValue(GlyphPitchProperty, value);
    }

    /// <inheritdoc cref="FalloffProperty" />
    public RollingDigitsFalloff Falloff
    {
        get => GetValue(FalloffProperty);
        set => SetValue(FalloffProperty, value);
    }

    /// <inheritdoc cref="IsInstantProperty" />
    public bool IsInstant
    {
        get => GetValue(IsInstantProperty);
        set => SetValue(IsInstantProperty, value);
    }

    /// <inheritdoc cref="FontFamilyProperty" />
    public FontFamily FontFamily
    {
        get => GetValue(FontFamilyProperty);
        set => SetValue(FontFamilyProperty, value);
    }

    /// <inheritdoc cref="FontSizeProperty" />
    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <inheritdoc cref="FontWeightProperty" />
    public FontWeight FontWeight
    {
        get => GetValue(FontWeightProperty);
        set => SetValue(FontWeightProperty, value);
    }

    /// <inheritdoc cref="ForegroundProperty" />
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The plain text currently shown (for accessibility).</summary>
    public string DisplayText => _displayText ??= string.Concat(Prefix, _formatted, Suffix);

    /// <summary>
    /// What a column stands for across rebuilds: an integer digit by place value, a fraction digit by position, the
    /// decimal mark, a group separator by the place it follows, or any other character by position and text.
    /// </summary>
    private readonly record struct ColumnKey(char Kind, int Index, char Text);

    /// <summary>One character of the formatted number: a wheel when it is a digit, else a single glyph.</summary>
    private sealed class Column
    {
        /// <summary>What the column stands for across rebuilds.</summary>
        public required ColumnKey Key { get; init; }

        /// <summary>True for a digit: the column is a wheel of ten glyphs.</summary>
        public bool IsDigit { get; init; }

        /// <summary>The character of a column that is not a digit.</summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>The digit the wheel rests on.</summary>
        public int Digit { get; set; }

        /// <summary>Where the wheel is going, in wheel steps.</summary>
        public double Target { get; set; }

        /// <summary>False until the first reveal has turned this wheel.</summary>
        public bool Revealed { get; set; }

        /// <summary>The digit's position from the left, for the stagger of the first reveal.</summary>
        public int Order { get; set; }

        /// <summary>Where the wheel is now.</summary>
        public MotionValue<double>? Position { get; set; }

        /// <summary>How much of the column's width it takes: 1 when present, 0 when gone.</summary>
        public MotionValue<double>? Presence { get; set; }

        /// <summary>True while a column that disappeared shrinks away.</summary>
        public bool Leaving { get; set; }

        /// <summary>Matched by the rebuild in progress.</summary>
        public bool Claimed { get; set; }
    }

    // Joined when read: a value driven every frame rebuilds often and is read rarely.
    private string? _displayText = string.Empty;

    /// <summary>The formatted number of the last rebuild, without the prefix and the suffix.</summary>
    private string _formatted = string.Empty;

    /// <summary>The culture of the last rebuild, kept so its format is not parsed again.</summary>
    private CultureInfo? _culture;

    /// <summary>The culture name the culture was parsed from.</summary>
    private string? _cultureName;

    /// <summary>The standard format string of the last rebuild.</summary>
    private string? _format;

    /// <summary>The fraction digits <see cref="_format"/> was built for.</summary>
    private int _formatDecimals;

    /// <summary>Whether <see cref="_format"/> groups digits.</summary>
    private bool _formatGrouping;

    /// <summary>The columns on display, most significant first.</summary>
    private List<Column> _columns = new();

    /// <summary>The list the next rebuild fills; the two lists are swapped, never reallocated.</summary>
    private List<Column> _nextColumns = new();

    // Glyphs are laid-out TextLayouts whose glyph runs are drawn in Foreground: Avalonia 12's FormattedText.Draw breaks
    // and shapes its text again on every draw (1–2 KB of garbage per glyph, up to three glyphs per wheel per frame while
    // a number rolls), a TextLayout keeps its lines.
    /// <summary>The glyphs of the ten digits, in the current font.</summary>
    private readonly TextLayout?[] _digitGlyphs = new TextLayout?[10];

    /// <summary>The glyphs of the other characters (separators, a sign).</summary>
    private readonly Dictionary<string, TextLayout> _textGlyphs = new(StringComparer.Ordinal);

    /// <summary>The text the prefix glyph was laid out for.</summary>
    private string? _prefixGlyphText;

    /// <summary>The prefix's glyph.</summary>
    private TextLayout? _prefixGlyph;

    /// <summary>The text the suffix glyph was laid out for.</summary>
    private string? _suffixGlyphText;

    /// <summary>The suffix's glyph.</summary>
    private TextLayout? _suffixGlyph;

    /// <summary>The width every digit cell takes: the widest digit's, so turning wheels never move their neighbours.</summary>
    private double _cellWidth;

    /// <summary>The height of a line of glyphs.</summary>
    private double _lineHeight;

    /// <summary>The value of the last rebuild, to know which way the number moved.</summary>
    private double _previousValue = double.NaN;

    /// <summary>1 when the number last grew, -1 when it last fell: the way the wheels turn.</summary>
    private int _direction = 1;

    static RollingDigits()
    {
        AffectsMeasure<RollingDigits>(FontFamilyProperty, FontSizeProperty, FontWeightProperty, PrefixProperty, SuffixProperty);
        AffectsRender<RollingDigits>(ForegroundProperty, GlyphPitchProperty, FalloffProperty);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == DecimalsProperty ||
            change.Property == CultureNameProperty || change.Property == UseGroupingProperty)
        {
            Rebuild();
        }
        else if (change.Property == IsArmedProperty && !IsArmed)
        {
            Reveal();
        }
        else if (change.Property == PrefixProperty)
        {
            _displayText = null;
            _prefixGlyph?.Dispose();
            _prefixGlyph = null;
            _prefixGlyphText = null;
        }
        else if (change.Property == SuffixProperty)
        {
            _displayText = null;
            _suffixGlyph?.Dispose();
            _suffixGlyph = null;
            _suffixGlyphText = null;
        }
        else if (change.Property == FontFamilyProperty || change.Property == FontSizeProperty ||
                 change.Property == FontWeightProperty)
        {
            // Glyphs are drawn in the current Foreground, so only font changes lay them out again.
            DisposeGlyphs();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_columns.Count == 0)
        {
            Rebuild();
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        DisposeGlyphs();
    }

    /// <summary>Releases every glyph; they are laid out again on the next measure.</summary>
    private void DisposeGlyphs()
    {
        for (var i = 0; i < _digitGlyphs.Length; i++)
        {
            _digitGlyphs[i]?.Dispose();
            _digitGlyphs[i] = null;
        }
        foreach (var layout in _textGlyphs.Values)
        {
            layout.Dispose();
        }
        _textGlyphs.Clear();
        _prefixGlyph?.Dispose();
        _prefixGlyph = null;
        _prefixGlyphText = null;
        _suffixGlyph?.Dispose();
        _suffixGlyph = null;
        _suffixGlyphText = null;
    }

    /// <summary>Formats the value and turns, adds or removes columns so the display matches it.</summary>
    private void Rebuild()
    {
        var value = Value;
        if (!double.IsNaN(_previousValue) && value != _previousValue)
        {
            _direction = value > _previousValue ? 1 : -1;
        }
        _previousValue = value;

        // A rebuild runs on every value change (every frame for a driven counter), so it allocates only the formatted
        // string and the columns that are new: the culture, the format string and the column list are kept, and the
        // characters are classified in place instead of split into parts.
        var cultureName = CultureName;
        if (_culture is null || !string.Equals(_cultureName, cultureName, StringComparison.Ordinal))
        {
            _culture = CultureInfo.GetCultureInfo(cultureName);
            _cultureName = cultureName;
        }
        var culture = _culture;
        var decimals = Math.Max(0, Decimals);
        var grouping = UseGrouping;
        if (_format is null || _formatDecimals != decimals || _formatGrouping != grouping)
        {
            _format = (grouping ? "N" : "F") + decimals.ToString(CultureInfo.InvariantCulture);
            _formatDecimals = decimals;
            _formatGrouping = grouping;
        }
        var formatted = value.ToString(_format, culture);
        _formatted = formatted;
        _displayText = null;
        var numberFormat = culture.NumberFormat;

        var integerDigits = 0;
        var seenDecimal = false;
        for (var i = 0; i < formatted.Length; i++)
        {
            var kind = Classify(formatted[i], numberFormat);
            if (kind == FormattedPartKind.Decimal)
            {
                seenDecimal = true;
            }
            else if (kind == FormattedPartKind.Digit && !seenDecimal)
            {
                integerDigits++;
            }
        }

        var level = MotionPolicy.GetEffectiveLevel(this);
        var animate = IsLoaded && !IsInstant && level == MotionLevel.Full;
        var reduced = level != MotionLevel.Full;
        var structureChanged = false;
        var columns = _columns;
        foreach (var column in columns)
        {
            column.Claimed = false;
        }
        var next = _nextColumns;
        next.Clear();

        var place = integerDigits;
        var fraction = 0;
        var order = 0;
        seenDecimal = false;
        for (var i = 0; i < formatted.Length; i++)
        {
            var c = formatted[i];
            var kind = Classify(c, numberFormat);
            ColumnKey key;
            var isDigit = false;
            var digit = 0;
            var columnOrder = 0;
            switch (kind)
            {
                case FormattedPartKind.Digit when !seenDecimal:
                    key = new ColumnKey('i', --place, '\0');
                    isDigit = true;
                    digit = c - '0';
                    columnOrder = order++;
                    break;
                case FormattedPartKind.Digit:
                    key = new ColumnKey('f', fraction++, '\0');
                    isDigit = true;
                    digit = c - '0';
                    columnOrder = order++;
                    break;
                case FormattedPartKind.Decimal:
                    seenDecimal = true;
                    key = new ColumnKey('d', 0, '\0');
                    break;
                case FormattedPartKind.Group:
                    key = new ColumnKey('g', place, '\0');
                    break;
                default:
                    key = new ColumnKey('l', next.Count, c);
                    break;
            }
            var existing = FindUnclaimed(columns, key);
            if (existing is not null)
            {
                existing.Claimed = true;
                existing.Order = columnOrder;
                if (existing.IsDigit)
                {
                    if (existing.Digit != digit)
                    {
                        TurnTo(existing, digit, reduced);
                    }
                }
                else if (existing.Text.Length != 1 || existing.Text[0] != c)
                {
                    // A separator keeps its column when the culture changes its character.
                    existing.Text = c.ToString();
                }
                next.Add(existing);
            }
            else
            {
                structureChanged = true;
                var column = new Column
                {
                    Key = key,
                    IsDigit = isDigit,
                    Text = isDigit ? string.Empty : c.ToString(),
                    Digit = digit,
                    Order = columnOrder,
                    Claimed = true,
                    Revealed = !IsArmed
                };
                column.Target = IsArmed ? 0 : digit;
                if (isDigit)
                {
                    column.Position = CreateValue(column.Target, invalidateMeasure: false);
                }
                column.Presence = CreateValue(animate ? 0 : 1, invalidateMeasure: true);
                if (animate)
                {
                    _ = column.Presence.AnimateTo(1, MotionSpec.Spring(MotionSpring.Morph));
                }
                next.Add(column);
            }
        }
        // Columns that disappeared shrink away, then are removed.
        for (var index = 0; index < columns.Count; index++)
        {
            var gone = columns[index];
            if (gone.Leaving || gone.Claimed)
            {
                continue;
            }
            structureChanged = true;
            gone.Leaving = true;
            if (animate && gone.Presence is not null)
            {
                next.Insert(Math.Min(index, next.Count), gone);
                _ = RemoveWhenGone(gone, gone.Presence.AnimateTo(0, MotionSpec.Spring(MotionSpring.Morph)));
            }
        }
        _nextColumns = columns;
        _columns = next;
        // Digits are tabular: turning wheels never change the width, so only a change of columns needs a layout pass.
        if (structureChanged)
        {
            InvalidateMeasure();
        }
        InvalidateVisual();
    }

    /// <summary>The kind of one character of a formatted number, without allocating.</summary>
    private static FormattedPartKind Classify(char c, NumberFormatInfo format)
    {
        if (char.IsDigit(c))
        {
            return FormattedPartKind.Digit;
        }
        if (Matches(c, format.NumberGroupSeparator) || Matches(c, format.CurrencyGroupSeparator))
        {
            return FormattedPartKind.Group;
        }
        if (Matches(c, format.NumberDecimalSeparator) || Matches(c, format.CurrencyDecimalSeparator))
        {
            return FormattedPartKind.Decimal;
        }
        return FormattedPartKind.Literal;
    }

    /// <summary>Whether the culture's separator is the one character <paramref name="c"/>.</summary>
    private static bool Matches(char c, string token) => token.Length == 1 && c == token[0];

    /// <summary>The not yet claimed column that stands for <paramref name="key"/>, if there is one.</summary>
    private static Column? FindUnclaimed(List<Column> columns, ColumnKey key)
    {
        // A number has a dozen columns at most: a scan beats building a dictionary per rebuild.
        for (var i = 0; i < columns.Count; i++)
        {
            var column = columns[i];
            if (!column.Leaving && !column.Claimed && column.Key == key)
            {
                return column;
            }
        }
        return null;
    }

    /// <summary>Drops a leaving column once its shrink ran. The awaited value may end on any thread: the list is touched on the UI thread.</summary>
    private async Task RemoveWhenGone(Column column, Task<bool> shrink)
    {
        await shrink;
        Dispatcher.UIThread.Post(() =>
        {
            _columns.Remove(column);
            InvalidateMeasure();
        });
    }

    /// <summary>Turns a wheel to another digit, or makes it jump when nothing may roll.</summary>
    private void TurnTo(Column column, int digit, bool reduced)
    {
        var delta = _direction < 0 && column.Revealed
            ? -((column.Digit - digit + 10) % 10)
            : (digit - column.Digit + 10) % 10;
        if (IsShortestTurn && Math.Abs(delta) > 5)
        {
            delta -= Math.Sign(delta) * 10;
        }
        column.Target += delta;
        column.Digit = digit;
        if (IsArmed)
        {
            return;
        }
        if (reduced || !IsLoaded || IsInstant)
        {
            column.Position?.Jump(column.Target);
        }
        else
        {
            var spec = column.Revealed
                ? WheelMotion ?? MotionSpec.Spring(WheelSpring)
                : MotionSpec.Spring(SpringSpec.FromVisual(0.48, 0), TimeSpan.FromSeconds(Math.Min(column.Order * 0.035, 0.25)));
            _ = column.Position?.AnimateTo(column.Target, spec);
        }
        column.Revealed = true;
    }

    /// <summary>Plays the first reveal of every wheel that has not turned yet, digit by digit.</summary>
    private void Reveal()
    {
        var reduced = MotionPolicy.GetEffectiveLevel(this) != MotionLevel.Full;
        foreach (var column in _columns)
        {
            if (!column.IsDigit || column.Revealed)
            {
                continue;
            }
            column.Target = column.Digit;
            if (reduced || !IsLoaded)
            {
                column.Position?.Jump(column.Target);
            }
            else
            {
                var delay = TimeSpan.FromSeconds(Math.Min(column.Order * 0.035, 0.25));
                _ = column.Position?.AnimateTo(column.Target, MotionSpec.Spring(SpringSpec.FromVisual(0.48, 0), delay));
            }
            column.Revealed = true;
        }
    }

    /// <summary>Opacity of a glyph <paramref name="distance"/> wheel steps (0–1) from the reading line.</summary>
    internal static double GlyphOpacity(RollingDigitsFalloff falloff, double distance) => falloff switch
    {
        RollingDigitsFalloff.Eased => Math.Max(0, 1 - Math.Pow(distance, 1.5) * 1.1),
        RollingDigitsFalloff.None => 1,
        _ => 1 - distance
    };

    /// <summary>
    /// How many wheel steps from the reading line a glyph can still be seen: one step when glyphs fade out; without
    /// fade, as far as the line box shows (more than one step when the pitch is tighter than the line).
    /// </summary>
    internal static double GlyphReach(RollingDigitsFalloff falloff, double lineHeight, double pitch)
        => falloff == RollingDigitsFalloff.None && pitch > 0 ? Math.Max(1, lineHeight / pitch) : 1;

    /// <summary>Creates a motion value that invalidates measure or render of this control whenever it changes.</summary>
    private MotionValue<double> CreateValue(double initial, bool invalidateMeasure)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        if (invalidateMeasure)
        {
            value.Changed += OnPresenceChanged;
        }
        else
        {
            value.Changed += OnPositionChanged;
        }
        return value;
    }

    /// <summary>A column's presence changed: its width changed with it.</summary>
    private void OnPresenceChanged(double _) => InvalidateMeasure();

    /// <summary>A wheel moved.</summary>
    private void OnPositionChanged(double _) => InvalidateVisual();

    /// <summary>Lays out the ten digits if they are not, and with them the cell width and the line height.</summary>
    private void EnsureGlyphs()
    {
        if (_digitGlyphs[0] is not null)
        {
            return;
        }
        var typeface = new Typeface(FontFamily, FontStyle.Normal, FontWeight);
        var maxWidth = 0.0;
        for (var d = 0; d < 10; d++)
        {
            var layout = new TextLayout(d.ToString(CultureInfo.InvariantCulture), typeface, FontSize, Brushes.Black);
            _digitGlyphs[d] = layout;
            if (layout.WidthIncludingTrailingWhitespace > maxWidth)
            {
                maxWidth = layout.WidthIncludingTrailingWhitespace;
            }
        }
        // Tabular cells: every digit occupies the width of the widest digit.
        _cellWidth = maxWidth;
        _lineHeight = _digitGlyphs[0]!.Height;
    }

    /// <summary>The glyph of a character that is not a digit, laid out once and kept.</summary>
    private TextLayout TextGlyph(string text)
    {
        if (!_textGlyphs.TryGetValue(text, out var glyph))
        {
            if (_textGlyphs.Count >= TextGlyphCache)
            {
                foreach (var old in _textGlyphs.Values)
                {
                    old.Dispose();
                }
                _textGlyphs.Clear();
            }
            glyph = new TextLayout(text, new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Brushes.Black);
            _textGlyphs[text] = glyph;
        }
        return glyph;
    }

    /// <summary>The prefix's glyph, laid out again when the prefix changed.</summary>
    private TextLayout GetPrefixGlyph(string prefix)
    {
        if (_prefixGlyph is null || !string.Equals(_prefixGlyphText, prefix, StringComparison.Ordinal))
        {
            _prefixGlyph?.Dispose();
            _prefixGlyph = new TextLayout(prefix, new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Brushes.Black);
            _prefixGlyphText = prefix;
        }
        return _prefixGlyph;
    }

    /// <summary>The suffix's glyph, laid out again when the suffix changed.</summary>
    private TextLayout GetSuffixGlyph(string suffix)
    {
        if (_suffixGlyph is null || !string.Equals(_suffixGlyphText, suffix, StringComparison.Ordinal))
        {
            _suffixGlyph?.Dispose();
            _suffixGlyph = new TextLayout(suffix, new Typeface(FontFamily, FontStyle.Normal, FontWeight), FontSize, Brushes.Black);
            _suffixGlyphText = suffix;
        }
        return _suffixGlyph;
    }

    /// <summary>
    /// Draws a glyph's runs in <paramref name="brush"/> with its top left at <paramref name="origin"/>: the calls
    /// <see cref="TextLayout.Draw"/> makes, with the brush given here instead of the one the glyph was laid out with.
    /// </summary>
    private static void DrawGlyph(DrawingContext context, TextLayout glyph, IBrush brush, Point origin)
    {
        var y = origin.Y;
        var lines = glyph.TextLines;
        for (var l = 0; l < lines.Count; l++)
        {
            var line = lines[l];
            var x = origin.X + line.Start;
            var runs = line.TextRuns;
            for (var r = 0; r < runs.Count; r++)
            {
                if (runs[r] is not DrawableTextRun drawable)
                {
                    continue;
                }
                if (drawable is ShapedTextRun shaped && shaped.GlyphRun.GlyphInfos.Count > 0)
                {
                    using (context.PushTransform(Matrix.CreateTranslation(x, y + (line.Baseline - shaped.Baseline))))
                    {
                        context.DrawGlyphRun(brush, shaped.GlyphRun);
                    }
                }
                x += drawable.Size.Width;
            }
            y += line.Height;
        }
    }

    /// <summary>The width a column takes now: its glyph's, times its presence.</summary>
    private double ColumnWidth(Column column)
    {
        var width = column.IsDigit ? _cellWidth : TextGlyph(column.Text).WidthIncludingTrailingWhitespace;
        return width * (column.Presence?.Value ?? 1);
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        EnsureGlyphs();
        var width = 0.0;
        if (!string.IsNullOrEmpty(Prefix))
        {
            width += GetPrefixGlyph(Prefix).WidthIncludingTrailingWhitespace;
        }
        foreach (var column in _columns)
        {
            width += ColumnWidth(column);
        }
        if (!string.IsNullOrEmpty(Suffix))
        {
            width += GetSuffixGlyph(Suffix).WidthIncludingTrailingWhitespace;
        }
        return new Size(width, _lineHeight);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        EnsureGlyphs();
        var brush = Foreground ?? Brushes.Black;
        var solid = brush as ISolidColorBrush;
        var x = 0.0;
        if (!string.IsNullOrEmpty(Prefix))
        {
            var prefix = GetPrefixGlyph(Prefix);
            DrawGlyph(context, prefix, brush, new Point(x, 0));
            x += prefix.WidthIncludingTrailingWhitespace;
        }
        var feather = FontSize * 0.16;
        var pitch = FontSize * GlyphPitch;
        var falloff = Falloff;
        var reach = GlyphReach(falloff, _lineHeight, pitch);
        foreach (var column in _columns)
        {
            var width = ColumnWidth(column);
            var presence = Math.Clamp(column.Presence?.Value ?? 1, 0, 1);
            if (width <= 0.01 || presence <= 0.001)
            {
                continue;
            }
            // Fading wheels feather past the line box; a wheel without fade is cut at the line box (overflow: hidden).
            var clip = falloff == RollingDigitsFalloff.None
                ? new Rect(x, 0, width, _lineHeight)
                : new Rect(x, -feather, width, _lineHeight + 2 * feather);
            using (context.PushClip(clip))
            {
                if (column.IsDigit)
                {
                    var position = column.Position?.Value ?? column.Digit;
                    var cellX = x + (width - _cellWidth) / 2;
                    for (var d = 0; d < 10; d++)
                    {
                        var offset = ((((d - position) % 10) + 15) % 10) - 5;
                        var abs = Math.Abs(offset);
                        if (abs >= reach)
                        {
                            continue;
                        }
                        var glyph = _digitGlyphs[d]!;
                        var gx = cellX + (_cellWidth - glyph.WidthIncludingTrailingWhitespace) / 2;
                        var combinedOpacity = presence * GlyphOpacity(falloff, abs);
                        if (combinedOpacity <= 0.001)
                        {
                            continue;
                        }
                        if (combinedOpacity >= 0.999)
                        {
                            DrawGlyph(context, glyph, brush, new Point(gx, offset * pitch));
                        }
                        else if (solid is not null)
                        {
                            var tinted = Tint(solid, combinedOpacity);
                            DrawGlyph(context, glyph, tinted, new Point(gx, offset * pitch));
                        }
                        else
                        {
                            using (context.PushOpacity(combinedOpacity))
                            {
                                DrawGlyph(context, glyph, brush, new Point(gx, offset * pitch));
                            }
                        }
                    }
                }
                else
                {
                    var textGlyph = TextGlyph(column.Text);
                    if (presence >= 0.999)
                    {
                        DrawGlyph(context, textGlyph, brush, new Point(x, 0));
                    }
                    else if (solid is not null)
                    {
                        DrawGlyph(context, textGlyph, Tint(solid, presence), new Point(x, 0));
                    }
                    else
                    {
                        using (context.PushOpacity(presence))
                        {
                            DrawGlyph(context, textGlyph, brush, new Point(x, 0));
                        }
                    }
                }
            }
            x += width;
        }
        if (!string.IsNullOrEmpty(Suffix))
        {
            DrawGlyph(context, GetSuffixGlyph(Suffix), brush, new Point(x, 0));
        }
    }

    /// <summary>A solid brush's color at an opacity (its own included): drawing a glyph in it fades the glyph cheaper than a layer.</summary>
    private static IBrush Tint(ISolidColorBrush solid, double opacity)
    {
        var color = solid.Color;
        var alpha = (byte)Math.Round(color.A * Math.Clamp(opacity * solid.Opacity, 0, 1));
        return new ImmutableSolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
    }
}
