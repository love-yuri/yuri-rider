using Yuri.Rider.Motion;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Yuri.Rider.Controls;

/// <summary>
/// P7: one indicator that springs its position and size between items (selection rings, hover highlights,
/// active tabs). Place it in the same coordinate space as the items (for example as the first child of the
/// items panel host) and call <see cref="MoveTo(Rect, bool, MotionSpring?)"/>. Drawn in <see cref="Render"/>: the glide never relayouts.
/// </summary>
public class GlidingIndicator : Control
{
    /// <summary>The fill of the indicator.</summary>
    public static readonly StyledProperty<IBrush?> FillProperty =
        AvaloniaProperty.Register<GlidingIndicator, IBrush?>(nameof(Fill));

    /// <summary>The outline of the indicator; null for none.</summary>
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<GlidingIndicator, IBrush?>(nameof(Stroke));

    /// <summary>The width of <see cref="Stroke"/>.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<GlidingIndicator, double>(nameof(StrokeThickness));

    /// <summary>The corner radius of the indicator.</summary>
    public static readonly StyledProperty<CornerRadius> CornerRadiusProperty =
        AvaloniaProperty.Register<GlidingIndicator, CornerRadius>(nameof(CornerRadius));

    /// <summary>The shadow under the indicator.</summary>
    public static readonly StyledProperty<BoxShadows> BoxShadowProperty =
        AvaloniaProperty.Register<GlidingIndicator, BoxShadows>(nameof(BoxShadow));

    /// <summary>The spring a <see cref="MoveTo(Rect, bool, MotionSpring?)"/> moves with when it is given none.</summary>
    public static readonly StyledProperty<MotionSpring> SpringProperty =
        AvaloniaProperty.Register<GlidingIndicator, MotionSpring>(nameof(Spring), MotionSpring.Morph);

    /// <summary>
    /// How long the indicator takes to fade in where it lands (after <see cref="Hide"/> or at first) and to fade out on
    /// <see cref="Hide"/>. Defaults to <see cref="MotionPresets.Fast"/>; Arc's AI menus use 80ms.
    /// </summary>
    public static readonly StyledProperty<TimeSpan> FadeDurationProperty =
        AvaloniaProperty.Register<GlidingIndicator, TimeSpan>(nameof(FadeDuration), MotionPresets.Fast);

    /// <summary><inheritdoc cref="FillProperty"/></summary>
    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }
    /// <summary><inheritdoc cref="StrokeProperty"/></summary>
    public IBrush? Stroke { get => GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    /// <summary><inheritdoc cref="StrokeThicknessProperty"/></summary>
    public double StrokeThickness { get => GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    /// <summary><inheritdoc cref="CornerRadiusProperty"/></summary>
    public CornerRadius CornerRadius { get => GetValue(CornerRadiusProperty); set => SetValue(CornerRadiusProperty, value); }
    /// <summary><inheritdoc cref="BoxShadowProperty"/></summary>
    public BoxShadows BoxShadow { get => GetValue(BoxShadowProperty); set => SetValue(BoxShadowProperty, value); }
    /// <summary><inheritdoc cref="SpringProperty"/></summary>
    public MotionSpring Spring { get => GetValue(SpringProperty); set => SetValue(SpringProperty, value); }

    /// <inheritdoc cref="FadeDurationProperty"/>
    public TimeSpan FadeDuration { get => GetValue(FadeDurationProperty); set => SetValue(FadeDurationProperty, value); }

    private MotionValue<Rect>? _rect;
    private MotionValue<double>? _opacity;
    private bool _hasTarget;

    static GlidingIndicator()
    {
        AffectsRender<GlidingIndicator>(FillProperty, StrokeProperty, StrokeThicknessProperty, CornerRadiusProperty, BoxShadowProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<GlidingIndicator>(false);
    }

    /// <summary>
    /// Whether the indicator has a place: true after <see cref="MoveTo(Rect, bool, MotionSpring?)"/>, false before the
    /// first move and after <see cref="Hide"/>.
    /// </summary>
    public bool HasTarget => _hasTarget;

    /// <summary>Current (animated) rectangle in the indicator's coordinates.</summary>
    public Rect CurrentRect => _rect?.Value ?? default;

    /// <summary>Current (animated) opacity: 0 before the first move and after a hide has finished.</summary>
    public double CurrentOpacity => _opacity?.Value ?? 0;

    /// <summary>
    /// Moves to <paramref name="target"/>. With <paramref name="animate"/> false it snaps (keyboard moves,
    /// container resizes). When it appears from nothing it lands in place and fades in.
    /// </summary>
    /// <param name="target">The new rectangle in the indicator's coordinates.</param>
    /// <param name="animate">False snaps there.</param>
    /// <param name="spring">A preset for this move; defaults to <see cref="Spring"/>.</param>
    public void MoveTo(Rect target, bool animate = true, MotionSpring? spring = null)
        => MoveTo(target, MotionPresets.Get(spring ?? Spring), animate);

    /// <summary>
    /// Moves to <paramref name="target"/> on a custom spring (a component whose Arc source uses its own
    /// <c>visualDuration</c> / <c>bounce</c>, built with <see cref="SpringSpec.FromVisual"/>). Otherwise behaves like
    /// <see cref="MoveTo(Rect, bool, MotionSpring?)"/>: no animation snaps, appearing from nothing lands in place and fades in.
    /// </summary>
    /// <param name="target">The new rectangle in the indicator's coordinates.</param>
    /// <param name="spring">The spring for this move (position and size).</param>
    /// <param name="animate">False snaps there.</param>
    public void MoveTo(Rect target, SpringSpec spring, bool animate = true) => Move(target, MotionSpec.Spring(spring), animate);

    /// <summary>
    /// Moves to <paramref name="target"/> on a timed curve instead of a spring (an indicator whose Arc source tweens it,
    /// for example a 220ms tab highlight). Otherwise behaves like <see cref="MoveTo(Rect, bool, MotionSpring?)"/>.
    /// </summary>
    /// <param name="target">The new rectangle in the indicator's coordinates.</param>
    /// <param name="duration">How long the move takes.</param>
    /// <param name="easing">The curve of the move.</param>
    /// <param name="animate">False snaps there.</param>
    public void MoveTo(Rect target, TimeSpan duration, Avalonia.Animation.Easings.Easing easing, bool animate = true)
        => Move(target, MotionSpec.Tween(duration, easing), animate);

    private void Move(Rect target, MotionSpec spec, bool animate)
    {
        _rect ??= Create(target);
        _opacity ??= CreateOpacity();
        var full = animate && IsLoaded && MotionPolicy.GetEffectiveLevel(this) == MotionLevel.Full;
        if (!_hasTarget)
        {
            _rect.Jump(target);
            _hasTarget = true;
            if (full)
            {
                _opacity.Jump(0);
                _ = _opacity.AnimateTo(1, MotionSpec.Tween(FadeDuration, MotionEasings.Standard));
            }
            else
            {
                _opacity.Jump(1);
            }
            return;
        }
        if (_opacity.Target < 1)
        {
            _ = full ? _opacity.AnimateTo(1, MotionSpec.Tween(FadeDuration, MotionEasings.Standard)) : Task.CompletedTask;
            if (!full)
            {
                _opacity.Jump(1);
            }
        }
        if (full)
        {
            _ = _rect.AnimateTo(target, spec);
        }
        else
        {
            _rect.Jump(target);
        }
    }

    /// <summary>Fades the indicator out; the next <see cref="MoveTo(Rect, bool, MotionSpring?)"/> lands in place again.</summary>
    public void Hide(bool animate = true)
    {
        if (_opacity is null)
        {
            return;
        }
        _hasTarget = false;
        if (animate && IsLoaded && MotionPolicy.GetEffectiveLevel(this) == MotionLevel.Full)
        {
            _ = _opacity.AnimateTo(0, MotionSpec.Tween(FadeDuration, MotionEasings.Standard));
        }
        else
        {
            _opacity.Jump(0);
        }
    }

    private MotionValue<Rect> Create(Rect initial)
    {
        var value = new MotionValue<Rect>(this, initial, MotionVectors.Rect);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    private MotionValue<double> CreateOpacity()
    {
        var value = new MotionValue<double>(this, 0, MotionVectors.Double);
        value.Changed += _ => InvalidateVisual();
        return value;
    }

    /// <summary>Draws the indicator at its current rectangle, with its current opacity.</summary>
    public override void Render(DrawingContext context)
    {
        if (_rect is null || _opacity is null || _opacity.Value <= 0.001)
        {
            return;
        }
        var rect = _rect.Value;
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return;
        }
        var radius = CornerRadius;
        var rounded = new RoundedRect(rect, radius.TopLeft, radius.TopRight, radius.BottomRight, radius.BottomLeft);
        using (context.PushOpacity(_opacity.Value))
        {
            context.DrawRectangle(Fill, StrokePen(), rounded, BoxShadow);
        }
    }

    private Pen? _pen;

    /// <summary>The outline pen, rebuilt only when the stroke changes (a glide renders every frame).</summary>
    private Pen? StrokePen()
    {
        if (Stroke is not { } stroke || StrokeThickness <= 0)
        {
            return null;
        }
        if (_pen is null || !ReferenceEquals(_pen.Brush, stroke) || _pen.Thickness != StrokeThickness)
        {
            _pen = new Pen(stroke, StrokeThickness);
        }
        return _pen;
    }
}
