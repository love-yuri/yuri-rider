// Ported from TKCode.Arc (src/TKCode.Arc/SpecialInputs/NumberField/NumberFieldParts.cs), MIT license. Differences from
// upstream: NumberFieldAffixText is not here (the field has no prefix or suffix), so the value group holds the number and
// the editor only, and it carries no scrub follow (the label cannot be dragged). The motion types are the app's
// (Yuri.Rider.Motion: MotionValue.AnimateTo for Arc's Start, MotionSpring for ArcSpring, MotionPolicy for ArcMotion,
// MotionPresets and MotionEasings for Arc's). The limit note's blur comes from a small quantized cache here instead of
// Arc's ArcBlur, and its fade-out finishes through the dispatcher whatever thread the awaited opacity lands on (Arc
// continues the task on the thread pool and posts). The hooks Arc's tests read (BumpOffset, ScrubOffset, ShiftOffset,
// PressScale, ShakeCount) are not here.

using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>
/// The centered value group of a <see cref="NumberField"/>: the number travels as one group (Arc <c>.value</c>). The
/// number cell is the rolling digits, or the editor's text while a draft is open, so the value keeps one position whether
/// it rolls or is edited; the editor (caret and selection) overlays the cell and reaches 1em past it. The group carries
/// two offsets on one transform: the limit kick (y) and the typing glide (x).
/// </summary>
/// <remarks>
/// Code-driven motion: the kick needs an initial velocity and the glide is measured from layout before and after a
/// change, neither of which a ControlTheme transition can express.
/// </remarks>
internal sealed class NumberFieldValueGroup : Panel
{
    /// <summary>Arc's kick: the morph spring written as stiffness and damping so it can carry a velocity.</summary>
    private static readonly SpringSpec s_kick = SpringSpec.FromVisual(0.42, 0.16);

    /// <summary>Where the group is drawn relative to its place in the layout.</summary>
    private readonly TranslateTransform _offset = new();

    /// <summary>The vertical kick of a refused press.</summary>
    private MotionValue<double>? _bump;

    /// <summary>The horizontal glide after a draft changed the group's width.</summary>
    private MotionValue<double>? _shift;

    /// <summary>Where the content started at the last arrangement, for the next glide.</summary>
    private double _contentLeft = double.NaN;

    /// <summary>Where the content was when the change that is being laid out began; null when there is none.</summary>
    private double? _shiftFrom;

    /// <summary>True while a draft is open and the editor's text is the number cell.</summary>
    private bool _isEditing;

    /// <summary>Creates an empty group.</summary>
    public NumberFieldValueGroup()
    {
        RenderTransform = _offset;
    }

    /// <summary>While true the number cell is the editor's text and the digits are left out.</summary>
    public bool IsEditing
    {
        get => _isEditing;
        set
        {
            if (_isEditing != value)
            {
                _isEditing = value;
                InvalidateMeasure();
            }
        }
    }

    /// <summary>The rolling digits of the number (the first child).</summary>
    private RollingDigits? Digits => Children.Count > 0 ? Children[0] as RollingDigits : null;

    /// <summary>The editor over the number (the second child).</summary>
    private TextPresenter? Editor => Children.Count > 1 ? Children[1] as TextPresenter : null;

    /// <summary>Strains the group toward a limit and lets it spring home (velocity in px/s, negative is up).</summary>
    public void Kick(double velocity)
    {
        _bump ??= Create();
        _ = _bump.AnimateTo(0, MotionSpec.Spring(s_kick), velocity);
    }

    /// <summary>Remembers where the group sits so the next layout can glide from there instead of hopping.</summary>
    public void CaptureShift()
    {
        if (_shiftFrom is not null || double.IsNaN(_contentLeft))
        {
            return;
        }
        _shiftFrom = _contentLeft;
        // A change that does not move the group leaves no stale capture for a later layout.
        Dispatcher.UIThread.Post(() => _shiftFrom = null, DispatcherPriority.Background);
    }

    /// <summary>Creates a motion value of this group that writes the transform whenever it changes.</summary>
    private MotionValue<double> Create()
    {
        var value = new MotionValue<double>(this, 0, MotionVectors.Double);
        value.Changed += _ => ApplyOffset();
        return value;
    }

    /// <summary>Writes the glide and the kick to the transform.</summary>
    private void ApplyOffset()
    {
        _offset.X = _shift?.Value ?? 0;
        _offset.Y = _bump?.Value ?? 0;
    }

    /// <summary>The width of the number cell: the draft's while editing, else the digits'.</summary>
    private double NumberWidth()
    {
        if (_isEditing)
        {
            return Editor?.DesiredSize.Width ?? 0;
        }
        return Digits?.DesiredSize.Width ?? 0;
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize)
    {
        var child = new Size(double.PositiveInfinity, availableSize.Height);
        var height = 0.0;
        foreach (var c in Children)
        {
            c.Measure(child);
            height = Math.Max(height, c.DesiredSize.Height);
        }
        return new Size(NumberWidth(), height);
    }

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        var number = NumberWidth();
        var left = (finalSize.Width - number) / 2;
        if (_shiftFrom is { } from)
        {
            _shiftFrom = null;
            var delta = from - left;
            if (Math.Abs(delta) >= 0.5)
            {
                _shift ??= Create();
                var velocity = _shift.Velocity;
                _shift.Jump(_shift.Value + delta);
                _ = _shift.AnimateTo(0, MotionSpec.Spring(MotionSpring.Morph), velocity);
            }
        }
        _contentLeft = left;

        Place(Digits, left, finalSize.Height, Digits?.DesiredSize.Width ?? 0);
        if (Editor is { } editor)
        {
            // The editor reaches 1em past the number so the caret at the end is never clipped.
            var em = editor.FontSize;
            Place(editor, left, finalSize.Height, Math.Max(number + em, editor.DesiredSize.Width));
        }
        return finalSize;
    }

    /// <summary>Puts a child at <paramref name="x"/>, centered on the group's height, in a slot of <paramref name="width"/>.</summary>
    private static void Place(Control? child, double x, double height, double width)
    {
        if (child is null)
        {
            return;
        }
        var h = child.DesiredSize.Height;
        child.Arrange(new Rect(x, (height - h) / 2, width, h));
    }
}

/// <summary>
/// Lucide Minus / Plus for a <see cref="NumberField"/> stepper (16px, stroke 1.75 in viewBox units). While pressed the
/// glyph sinks to .82 in 90ms and comes back on the CSS spring; a refused press shakes it once (x keyframes
/// 0, −2.5, 2.5, −1.5, 1, 0 over 0.32s, ease-out per segment). The sink and the shake are full motion only. Code-driven:
/// the press and release use different timings on one property and the shake is a keyframe run fired by an event, not a
/// state.
/// </summary>
internal sealed class NumberFieldStepGlyph : Control
{
    /// <summary>True for the plus stepper's glyph, false for the minus one's.</summary>
    public static readonly StyledProperty<bool> IsPlusProperty =
        AvaloniaProperty.Register<NumberFieldStepGlyph, bool>(nameof(IsPlus));

    /// <summary>The glyph's width and height.</summary>
    public static readonly StyledProperty<double> GlyphSizeProperty =
        AvaloniaProperty.Register<NumberFieldStepGlyph, double>(nameof(GlyphSize), 16);

    /// <summary>The stroke's width, in the glyph's 24 × 24 grid.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<NumberFieldStepGlyph, double>(nameof(StrokeThickness), 1.75);

    /// <summary>The stroke's brush: the foreground of the text, which the glyph inherits.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<NumberFieldStepGlyph>();

    /// <summary>The x offsets of the refusal shake, one per keyframe.</summary>
    private static readonly double[] s_shake = [0, -2.5, 2.5, -1.5, 1, 0];

    /// <summary>The curve between two keyframes of the shake.</summary>
    private static readonly Easing s_easeOut = new SplineEasing(0, 0, 0.58, 1);

    /// <summary>How long the glyph takes to sink.</summary>
    private static readonly TimeSpan s_pressDuration = TimeSpan.FromMilliseconds(90);

    /// <summary>How long a refusal shake runs.</summary>
    private static readonly TimeSpan s_shakeDuration = TimeSpan.FromMilliseconds(320);

    /// <inheritdoc cref="IsPlusProperty" />
    public bool IsPlus
    {
        get => GetValue(IsPlusProperty);
        set => SetValue(IsPlusProperty, value);
    }

    /// <inheritdoc cref="GlyphSizeProperty" />
    public double GlyphSize
    {
        get => GetValue(GlyphSizeProperty);
        set => SetValue(GlyphSizeProperty, value);
    }

    /// <inheritdoc cref="StrokeThicknessProperty" />
    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    /// <inheritdoc cref="ForegroundProperty" />
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>The glyph's scale: 1 at rest, .82 while its stepper is pressed.</summary>
    private MotionValue<double>? _scale;

    /// <summary>The progress of the refusal shake, 0 to 1; at rest at 1.</summary>
    private MotionValue<double>? _shake;

    /// <summary>The stroke of the last draw, kept while its brush and width are the same.</summary>
    private Pen? _pen;

    /// <summary>True while the glyph's stepper is pressed or held.</summary>
    private bool _isPressedVisual;

    static NumberFieldStepGlyph()
    {
        AffectsMeasure<NumberFieldStepGlyph>(GlyphSizeProperty);
        AffectsRender<NumberFieldStepGlyph>(IsPlusProperty, StrokeThicknessProperty, ForegroundProperty);
    }

    /// <summary>Sinks the glyph while its stepper is pressed or held; not at a limit, where the press is refused.</summary>
    public bool IsPressedVisual
    {
        get => _isPressedVisual;
        set
        {
            if (_isPressedVisual == value)
            {
                return;
            }
            _isPressedVisual = value;
            _scale ??= Create(1);
            if (MotionPolicy.GetEffectiveLevel(this) != MotionLevel.Full)
            {
                _scale.Jump(1);
            }
            else if (value)
            {
                _ = _scale.AnimateTo(0.82, MotionSpec.Tween(s_pressDuration, MotionEasings.Standard));
            }
            else
            {
                _ = _scale.AnimateTo(1, MotionSpec.Tween(MotionPresets.CssSpring, MotionEasings.CssSpring));
            }
        }
    }

    /// <summary>One refusal shake (full motion only).</summary>
    public void Shake()
    {
        if (MotionPolicy.GetEffectiveLevel(this) != MotionLevel.Full)
        {
            return;
        }
        _shake ??= Create(1);
        _shake.Jump(0);
        _ = _shake.AnimateTo(1, MotionSpec.Tween(s_shakeDuration, new LinearEasing()));
    }

    /// <summary>Creates a motion value of this glyph that draws it again whenever it changes.</summary>
    private MotionValue<double> Create(double initial)
    {
        var value = new MotionValue<double>(this, initial, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty || change.Property == StrokeThicknessProperty)
        {
            _pen = null;
        }
    }

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(GlyphSize, GlyphSize);

    /// <summary>Where the shake has the glyph now.</summary>
    private double ShakeOffset()
    {
        var p = Math.Clamp(_shake?.Value ?? 1, 0, 1);
        if (p >= 1)
        {
            return 0;
        }
        var position = p * (s_shake.Length - 1);
        var segment = Math.Min(s_shake.Length - 2, (int)position);
        var local = s_easeOut.Ease(position - segment);
        return s_shake[segment] + (s_shake[segment + 1] - s_shake[segment]) * local;
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        if (Foreground is not { } brush)
        {
            return;
        }
        _pen ??= new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        var size = GlyphSize;
        var unit = size / 24;
        var scale = _scale?.Value ?? 1;
        var origin = new Point((Bounds.Width - size) / 2, (Bounds.Height - size) / 2);
        var centre = new Point(origin.X + size / 2, origin.Y + size / 2);
        var transform = Matrix.CreateScale(unit, unit) * Matrix.CreateTranslation(origin.X, origin.Y) *
                        Matrix.CreateTranslation(-centre.X, -centre.Y) * Matrix.CreateScale(scale, scale) *
                        Matrix.CreateTranslation(centre.X + ShakeOffset(), centre.Y);
        using (context.PushTransform(transform))
        {
            context.DrawLine(_pen, new Point(5, 12), new Point(19, 12));
            if (IsPlus)
            {
                context.DrawLine(_pen, new Point(12, 5), new Point(12, 19));
            }
        }
    }
}

/// <summary>Quantized, cached blur effects for the limit note's entry (Arc's ArcBlur): no effect is built per frame.</summary>
internal static class NumberFieldBlur
{
    /// <summary>Quantization step in px.</summary>
    public const double Step = 0.25;

    /// <summary>The largest radius handed out.</summary>
    public const double MaxRadius = 10;

    /// <summary>The effects handed out so far, by quantized radius.</summary>
    private static readonly ImmutableBlurEffect?[] s_effects = new ImmutableBlurEffect?[(int)(MaxRadius / Step) + 1];

    /// <summary>A cached blur of about <paramref name="radius"/> px, or null when it rounds to zero (nothing to blur).</summary>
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
/// The limit note of a <see cref="NumberField"/> ("Max 10"). It rises in from the side it guards
/// (+0.45em for a maximum, −0.45em for a minimum) out of a subtle blur, y on the snappy spring and opacity and blur on
/// the fast duration, and fades out in place (standard duration and ease). Reduced motion only fades (instant).
/// Code-driven: the entry offset depends on the guarded edge and the exit is a different motion that ends by hiding.
/// </summary>
internal sealed class NumberFieldLimitNote : TextBlock
{
    /// <summary>The note's rise from where it enters.</summary>
    private readonly TranslateTransform _rise = new();

    /// <summary>The vertical offset of the entry.</summary>
    private MotionValue<double>? _y;

    /// <summary>The note's opacity: in when it enters, out when it leaves.</summary>
    private MotionValue<double>? _opacity;

    /// <summary>The note's blur radius: 2 px when it enters, 0 at rest.</summary>
    private MotionValue<double>? _blur;

    /// <summary>True while the note is meant to be on (entering or shown), and until the fade-out is done.</summary>
    private bool _shown;

    /// <summary>True while the note fades out.</summary>
    private bool _hiding;

    /// <summary>Creates a hidden note.</summary>
    public NumberFieldLimitNote()
    {
        RenderTransform = _rise;
        IsVisible = false;
    }

    /// <summary>True while the note is shown or entering (not while it fades out).</summary>
    internal bool IsShown => _shown && !_hiding;

    /// <summary>Shows <paramref name="text"/> for the limit at <paramref name="edge"/> (1 a maximum, -1 a minimum).</summary>
    public void Show(string text, int edge)
    {
        Text = text;
        var level = MotionPolicy.GetEffectiveLevel(this);
        if (_shown && !_hiding)
        {
            return;
        }
        Ensure();
        IsVisible = true;
        var wasHiding = _hiding;
        _shown = true;
        _hiding = false;
        if (!IsLoaded || level == MotionLevel.Off)
        {
            _y!.Jump(0);
            _blur!.Jump(0);
            _opacity!.Jump(1);
            return;
        }
        var fade = level == MotionLevel.Full ? MotionPresets.Fast : MotionPresets.Instant;
        if (!wasHiding)
        {
            _opacity!.Jump(0);
            if (level == MotionLevel.Full)
            {
                _y!.Jump(edge * 0.45 * FontSize);
                _blur!.Jump(2);
                _ = _y.AnimateTo(0, MotionSpec.Spring(MotionSpring.Snappy));
                _ = _blur.AnimateTo(0, MotionSpec.Tween(MotionPresets.Fast, MotionEasings.Standard));
            }
        }
        _ = _opacity!.AnimateTo(1, MotionSpec.Tween(fade, MotionEasings.Standard));
    }

    /// <summary>Hides the note: at once when nothing moves, else fading out in place.</summary>
    public void Hide()
    {
        if (!_shown || _hiding)
        {
            return;
        }
        _hiding = true;
        var level = MotionPolicy.GetEffectiveLevel(this);
        if (!IsLoaded || level == MotionLevel.Off || _opacity is null)
        {
            Finish();
            return;
        }
        var duration = level == MotionLevel.Full ? MotionPresets.Standard : MotionPresets.Instant;
        _ = FadeOut(_opacity, MotionSpec.Tween(duration, MotionEasings.Standard));
    }

    /// <summary>Finishes the fade once the opacity landed, on the UI thread whatever thread the awaited value ends on.</summary>
    private async Task FadeOut(MotionValue<double> opacity, MotionSpec fade)
    {
        await opacity.AnimateTo(0, fade);
        Dispatcher.UIThread.Post(() =>
        {
            if (_hiding)
            {
                Finish();
            }
        });
    }

    /// <summary>Takes the note off screen and forgets it was shown.</summary>
    private void Finish()
    {
        _shown = false;
        _hiding = false;
        _opacity?.Jump(0);
        IsVisible = false;
    }

    /// <summary>Creates the three motion values of the note the first time it shows.</summary>
    private void Ensure()
    {
        if (_y is not null)
        {
            return;
        }
        _y = new MotionValue<double>(this, 0, MotionVectors.Double);
        _y.Changed += v => _rise.Y = v;
        _opacity = new MotionValue<double>(this, 0, MotionVectors.Double);
        _opacity.Changed += v => Opacity = Math.Clamp(v, 0, 1);
        _blur = new MotionValue<double>(this, 0, MotionVectors.Double);
        _blur.Changed += v => Effect = NumberFieldBlur.Get(v);
    }
}
