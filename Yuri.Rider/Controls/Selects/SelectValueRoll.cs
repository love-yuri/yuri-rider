// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectValueRoll.cs), MIT license. Differences from upstream: the value has
// no icon before it (IconForeground, IconSize and IconSpacing are not here) and none of MorphSelect's travel: a value does
// not fly in from its option (no fly argument) and does not travel on a spring (SpringTravel), so ContentWidth went with
// them. Arc's ArcBlur is not a primitive of the app: SelectBlur, here, is the same cache of blur effects. A text layout is
// disposed when it is dropped. How much it moves follows MotionPolicy (Yuri.Rider.Motion).

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>
/// Shared blur effects for the animated blur of a value roll. Radii are quantized to a quarter pixel and capped, and every
/// effect is created once and reused, so a running blur allocates nothing per frame (Arc's ArcBlur, which the app has no
/// primitive for).
/// </summary>
internal static class SelectBlur
{
    /// <summary>Quantization step in px.</summary>
    public const double Step = 0.25;

    /// <summary>The largest radius handed out (Arc's largest motion blur is 8 px).</summary>
    public const double MaxRadius = 10;

    private static readonly ImmutableBlurEffect?[] s_effects = new ImmutableBlurEffect?[(int)(MaxRadius / Step) + 1];

    /// <summary>A cached blur of about <paramref name="radius" /> px, or null when it rounds to zero (nothing to blur).</summary>
    /// <param name="radius">The blur radius in px.</param>
    /// <returns>The effect, or null for none.</returns>
    public static IEffect? Get(double radius)
    {
        if (!(radius > 0))
        {
            return null;
        }

        var index = (int)Math.Round(Math.Min(radius, MaxRadius) / Step);
        if (index <= 0)
        {
            return null;
        }

        return s_effects[index] ??= new ImmutableBlurEffect(index * Step);
    }
}

/// <summary>
/// The value shown in a select's trigger: a later option rises from below while the old one lifts away, both through a
/// short blur; an earlier option travels the other way. Every copy is arranged over the full slot and left aligned, so
/// the leaving copy never shifts sideways, and the label is cut with an ellipsis instead of widening the trigger.
/// </summary>
internal sealed class SelectValueRoll : Control
{
    /// <summary>The brush of the value: the text's foreground, which is inherited.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<SelectValueRoll>();

    /// <summary>Defines the <see cref="PlaceholderForeground" /> property.</summary>
    public static readonly StyledProperty<IBrush?> PlaceholderForegroundProperty =
        AvaloniaProperty.Register<SelectValueRoll, IBrush?>(nameof(PlaceholderForeground));

    /// <summary>Defines the <see cref="PlaceholderFontWeight" /> property.</summary>
    public static readonly StyledProperty<FontWeight> PlaceholderFontWeightProperty =
        AvaloniaProperty.Register<SelectValueRoll, FontWeight>(nameof(PlaceholderFontWeight), FontWeight.Normal);

    /// <summary>Travel of the incoming value in em (Arc: 0.35).</summary>
    public static readonly StyledProperty<double> EnterTravelProperty =
        AvaloniaProperty.Register<SelectValueRoll, double>(nameof(EnterTravel), 0.35);

    /// <summary>Travel of the outgoing value in em (Arc: 0.3).</summary>
    public static readonly StyledProperty<double> ExitTravelProperty =
        AvaloniaProperty.Register<SelectValueRoll, double>(nameof(ExitTravel), 0.3);

    /// <summary>Blur the incoming value starts with, in px (Arc: 4).</summary>
    public static readonly StyledProperty<double> EnterBlurProperty =
        AvaloniaProperty.Register<SelectValueRoll, double>(nameof(EnterBlur), 4);

    /// <summary>Blur the outgoing value fades into, in px (Arc: 2).</summary>
    public static readonly StyledProperty<double> ExitBlurProperty =
        AvaloniaProperty.Register<SelectValueRoll, double>(nameof(ExitBlur), 2);

    /// <summary>How long the outgoing value takes to leave (Arc: 160 ms).</summary>
    public static readonly StyledProperty<TimeSpan> ExitDurationProperty =
        AvaloniaProperty.Register<SelectValueRoll, TimeSpan>(nameof(ExitDuration), MotionPresets.Fast);

    /// <inheritdoc cref="ForegroundProperty" />
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <inheritdoc cref="PlaceholderForegroundProperty" />
    public IBrush? PlaceholderForeground
    {
        get => GetValue(PlaceholderForegroundProperty);
        set => SetValue(PlaceholderForegroundProperty, value);
    }

    /// <inheritdoc cref="PlaceholderFontWeightProperty" />
    public FontWeight PlaceholderFontWeight
    {
        get => GetValue(PlaceholderFontWeightProperty);
        set => SetValue(PlaceholderFontWeightProperty, value);
    }

    /// <inheritdoc cref="EnterTravelProperty" />
    public double EnterTravel
    {
        get => GetValue(EnterTravelProperty);
        set => SetValue(EnterTravelProperty, value);
    }

    /// <inheritdoc cref="ExitTravelProperty" />
    public double ExitTravel
    {
        get => GetValue(ExitTravelProperty);
        set => SetValue(ExitTravelProperty, value);
    }

    /// <inheritdoc cref="EnterBlurProperty" />
    public double EnterBlur
    {
        get => GetValue(EnterBlurProperty);
        set => SetValue(EnterBlurProperty, value);
    }

    /// <inheritdoc cref="ExitBlurProperty" />
    public double ExitBlur
    {
        get => GetValue(ExitBlurProperty);
        set => SetValue(ExitBlurProperty, value);
    }

    /// <inheritdoc cref="ExitDurationProperty" />
    public TimeSpan ExitDuration
    {
        get => GetValue(ExitDurationProperty);
        set => SetValue(ExitDurationProperty, value);
    }

    private RollLayer? _current;

    private readonly List<RollLayer> _leaving = new();

    static SelectValueRoll()
    {
        IsHitTestVisibleProperty.OverrideDefaultValue<SelectValueRoll>(false);
    }

    /// <summary>The text currently shown (the incoming copy).</summary>
    public string Text => _current?.Text ?? string.Empty;

    /// <summary>True while the placeholder is shown.</summary>
    public bool IsPlaceholder => _current?.IsPlaceholder ?? true;

    /// <summary>
    /// Shows <paramref name="text" />. <paramref name="direction" /> is 1 when the new value is later in the list, -1 when
    /// earlier: a later value rises from below, an earlier one falls from above.
    /// </summary>
    /// <param name="text">The text to show.</param>
    /// <param name="placeholder">True when it is the placeholder (the muted color).</param>
    /// <param name="direction">1 when the value is later in the list than the one shown, else -1.</param>
    /// <param name="animate">False switches the value at once.</param>
    public void Show(string text, bool placeholder, int direction = 1, bool animate = true)
    {
        if (_current is not null && _current.Text == text && _current.IsPlaceholder == placeholder)
        {
            return;
        }

        var layer = new RollLayer(this, text, placeholder);
        VisualChildren.Add(layer);
        var outgoing = _current;
        _current = layer;
        InvalidateMeasure();
        var level = MotionPolicy.GetEffectiveLevel(this);
        if (outgoing is null || !animate || !IsLoaded || level == MotionLevel.Off || !IsEffectivelyVisible)
        {
            if (outgoing is not null)
            {
                Remove(outgoing);
            }

            while (_leaving.Count > 0)
            {
                Remove(_leaving[_leaving.Count - 1]);
            }

            return;
        }

        var dir = direction >= 0 ? 1 : -1;
        Enter(layer, level == MotionLevel.Full, dir);
        Exit(outgoing, level == MotionLevel.Full, dir);
    }

    private void Enter(RollLayer layer, bool full, int dir)
    {
        var em = TextElement.GetFontSize(this);
        if (!full)
        {
            // Reduced motion: a short cross-fade.
            layer.Opacity = 0;
            var fade = layer.CreateProgress();
            fade.Changed += p => layer.Opacity = p;
            _ = fade.AnimateTo(1, MotionSpec.Tween(MotionPresets.Instant, MotionEasings.Standard));
            return;
        }

        var startY = dir * EnterTravel * em;
        var blur = EnterBlur;
        layer.Opacity = 0;
        layer.Offset = new Vector(0, startY);
        layer.SetBlur(blur);
        var progress = layer.CreateProgress();
        progress.Changed += p =>
        {
            layer.Opacity = p;
            layer.Offset = new Vector(0, startY * (1 - p));
            layer.SetBlur(blur * (1 - p));
        };
        _ = progress.AnimateTo(1, MotionSpec.Tween(MotionPresets.Standard, MotionEasings.Enter));
    }

    private void Exit(RollLayer layer, bool full, int dir)
    {
        layer.StopAll();
        _leaving.Add(layer);
        var em = TextElement.GetFontSize(this);
        // The copy may still be arriving: it fades from where its own run left it.
        var startOpacity = layer.Opacity;
        var startY = layer.Offset.Y;
        var endY = -dir * ExitTravel * em;
        var blur = ExitBlur;
        var progress = layer.CreateProgress();
        progress.Changed += p =>
        {
            layer.Opacity = startOpacity * (1 - p);
            if (full)
            {
                layer.Offset = new Vector(layer.Offset.X, startY + (endY - startY) * p);
                layer.SetBlur(blur * p);
            }
        };
        var spec = full
            ? MotionSpec.Tween(ExitDuration, MotionEasings.Standard)
            : MotionSpec.Tween(MotionPresets.Instant, MotionEasings.Standard);
        progress.AnimateTo(1, spec).ContinueWith(_ => Dispatcher.Post(() => Remove(layer)),
            TaskScheduler.Default);
    }

    private void Remove(RollLayer layer)
    {
        layer.StopAll();
        _leaving.Remove(layer);
        if (!ReferenceEquals(layer, _current))
        {
            VisualChildren.Remove(layer);
            layer.DropLayouts();
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty || change.Property == PlaceholderForegroundProperty ||
            change.Property == TextElement.FontFamilyProperty || change.Property == TextElement.FontSizeProperty ||
            change.Property == TextElement.FontWeightProperty || change.Property == PlaceholderFontWeightProperty)
        {
            foreach (var child in VisualChildren)
            {
                (child as RollLayer)?.Invalidate();
            }

            InvalidateMeasure();
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var height = 0.0;
        var width = 0.0;
        foreach (var visual in VisualChildren)
        {
            if (visual is not Layoutable child)
            {
                continue;
            }

            child.Measure(availableSize);
            height = Math.Max(height, child.DesiredSize.Height);
            if (ReferenceEquals(child, _current))
            {
                width = child.DesiredSize.Width;
            }
        }

        if (_current is null)
        {
            height = TextElement.GetFontSize(this) * 1.4;
        }

        return new Size(width, height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var visual in VisualChildren)
        {
            (visual as Layoutable)?.Arrange(new Rect(finalSize));
        }

        return finalSize;
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        while (_leaving.Count > 0)
        {
            Remove(_leaving[_leaving.Count - 1]);
        }

        if (_current is not null)
        {
            _current.StopAll();
            _current.Opacity = 1;
            _current.Offset = default;
            _current.SetBlur(0);
        }
    }

    /// <summary>One copy of the value: an ellipsizing label, drawn directly.</summary>
    private sealed class RollLayer : Control
    {
        private readonly SelectValueRoll _owner;

        private readonly TranslateTransform _translate = new();

        private TextLayout? _layout;

        // The unconstrained layout: it measures the layer and, when the text fits, is also the arranged one.
        private TextLayout? _natural;

        private double _layoutWidth = -1;

        private MotionValue<double>? _progress;

        /// <summary>Creates a copy that shows <paramref name="text" /> for <paramref name="owner" />.</summary>
        /// <param name="owner">The roll this copy belongs to.</param>
        /// <param name="text">The text to draw.</param>
        /// <param name="placeholder">True when the text is the placeholder.</param>
        public RollLayer(SelectValueRoll owner, string text, bool placeholder)
        {
            _owner = owner;
            Text = text;
            IsPlaceholder = placeholder;
            RenderTransform = _translate;
            IsHitTestVisible = false;
        }

        /// <summary>The text drawn.</summary>
        public string Text { get; }

        /// <summary>True when the text is the placeholder (the muted color and its weight).</summary>
        public bool IsPlaceholder { get; }

        /// <summary>Where the copy is drawn relative to its resting place, in px.</summary>
        public Vector Offset
        {
            get => new(_translate.X, _translate.Y);
            set
            {
                _translate.X = value.X;
                _translate.Y = value.Y;
            }
        }

        /// <summary>The motion value of the copy's next run (0 at the start, 1 at rest).</summary>
        /// <returns>A fresh value at 0; the run it had before is dropped.</returns>
        public MotionValue<double> CreateProgress()
        {
            _progress?.Dispose();
            _progress = new MotionValue<double>(this, 0, MotionVectors.Double);
            return _progress;
        }

        /// <summary>Stops the copy where it is.</summary>
        public void StopAll() => _progress?.Stop();

        /// <summary>Blurs the copy by <paramref name="radius" /> px (zero: sharp).</summary>
        /// <param name="radius">The blur radius in px.</param>
        public void SetBlur(double radius)
        {
            var effect = SelectBlur.Get(radius);
            if (!ReferenceEquals(Effect, effect))
            {
                Effect = effect;
            }
        }

        /// <summary>Reads the text again (its text, brush or font changed).</summary>
        public void Invalidate()
        {
            DropLayouts();
            InvalidateMeasure();
            InvalidateVisual();
        }

        /// <summary>Disposes the text layouts, which must not be drawn after this.</summary>
        public void DropLayouts()
        {
            _layout?.Dispose();
            if (!ReferenceEquals(_natural, _layout))
            {
                _natural?.Dispose();
            }

            _layout = null;
            _natural = null;
        }

        private TextLayout Build(double maxWidth)
        {
            var weight = IsPlaceholder ? _owner.PlaceholderFontWeight : TextElement.GetFontWeight(_owner);
            var brush = IsPlaceholder ? _owner.PlaceholderForeground ?? _owner.Foreground : _owner.Foreground;
            return new TextLayout(Text, new Typeface(TextElement.GetFontFamily(_owner), FontStyle.Normal, weight),
                TextElement.GetFontSize(_owner), brush, TextAlignment.Left, TextWrapping.NoWrap, TextTrimming.CharacterEllipsis,
                null, FlowDirection.LeftToRight, Math.Max(0, maxWidth), double.PositiveInfinity, double.NaN, 0, 1);
        }

        /// <inheritdoc />
        protected override Size MeasureOverride(Size availableSize)
        {
            var natural = _natural ??= Build(double.PositiveInfinity);
            var width = Math.Ceiling(natural.WidthIncludingTrailingWhitespace);
            return new Size(Math.Min(width, availableSize.Width), natural.Height);
        }

        /// <inheritdoc />
        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_layout is null || Math.Abs(finalSize.Width - _layoutWidth) > 0.5)
            {
                var next = _natural is { } natural && natural.WidthIncludingTrailingWhitespace <= finalSize.Width
                    ? natural
                    : Build(finalSize.Width);
                // The cut layout of another width is not kept (the natural one is).
                if (_layout is not null && !ReferenceEquals(_layout, next) && !ReferenceEquals(_layout, _natural))
                {
                    _layout.Dispose();
                }

                _layout = next;
                _layoutWidth = finalSize.Width;
            }

            return finalSize;
        }

        /// <inheritdoc />
        public override void Render(DrawingContext context)
        {
            var layout = _layout;
            if (layout is null)
            {
                return;
            }

            layout.Draw(context, new Point(0, (Bounds.Height - layout.Height) / 2));
        }
    }
}
