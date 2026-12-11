// Ported from TKCode.Arc (src/TKCode.Arc.Core/Motion/SpringTransitions.cs), MIT license. Differences from upstream:
// the Arc prefix is dropped (ArcTween, ArcBrushTransition, ArcSpring... are MotionTween, MotionBrushTransition,
// MotionSpring here), and the spring transitions there are not all here: only the double and the transform one, the
// two the ported themes declare.

using Avalonia;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Yuri.Rider.Motion;

/// <summary>
/// Shared spring configuration for the declarative spring transitions: the spring is baked into the easing over the
/// time it needs to settle.
/// </summary>
internal static class SpringTransitionConfig
{
    /// <summary>
    /// Bakes <paramref name="spring"/>, or the custom spring of <paramref name="visualDuration"/> and
    /// <paramref name="bounce"/> when one is given, into <paramref name="transition"/>.
    /// </summary>
    public static void Apply(TransitionBase transition, MotionSpring spring, double visualDuration, double bounce)
    {
        var easing = visualDuration > 0
            ? new MotionSpringEasing(SpringSpec.FromVisual(visualDuration, bounce))
            : MotionSpringEasing.For(spring);
        transition.Easing = easing;
        transition.Duration = easing.SettleDuration;
    }
}

/// <summary>Settings shared by the spring transitions.</summary>
public interface ISpringTransition
{
    /// <summary>The preset spring; <see cref="VisualDuration"/> above zero replaces it.</summary>
    MotionSpring Spring { get; set; }

    /// <summary>Custom visual duration in seconds; when greater than zero it overrides <see cref="Spring"/>.</summary>
    double VisualDuration { get; set; }

    /// <summary>Custom bounce (0 none, 1 the most); goes with <see cref="VisualDuration"/>.</summary>
    double Bounce { get; set; }
}

/// <summary>
/// Declares a spring in a ControlTheme. The spring shape is baked into the easing over its settle time (Avalonia
/// transitions run on a fixed duration and restart from the current value with zero velocity).
/// </summary>
public sealed class SpringDoubleTransition : DoubleTransition, ISpringTransition
{
    private MotionSpring _spring = MotionSpring.Smooth;
    private double _visualDuration;
    private double _bounce;

    /// <summary>Creates the transition on the Smooth spring.</summary>
    public SpringDoubleTransition() => SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);

    /// <inheritdoc cref="ISpringTransition.Spring"/>
    public MotionSpring Spring
    {
        get => _spring;
        set
        {
            _spring = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }

    /// <inheritdoc cref="ISpringTransition.VisualDuration"/>
    public double VisualDuration
    {
        get => _visualDuration;
        set
        {
            _visualDuration = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }

    /// <inheritdoc cref="ISpringTransition.Bounce"/>
    public double Bounce
    {
        get => _bounce;
        set
        {
            _bounce = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }
}

/// <summary>
/// A spring on a <c>RenderTransform</c>: presses scale down and spring back. Declared in a ControlTheme as
/// <c>&lt;SpringTransformOperationsTransition Property="RenderTransform" Spring="Snappy" /&gt;</c>.
/// </summary>
public sealed class SpringTransformOperationsTransition : TransformOperationsTransition, ISpringTransition
{
    private MotionSpring _spring = MotionSpring.Snappy;
    private double _visualDuration;
    private double _bounce;

    /// <summary>Creates the transition on the Snappy spring.</summary>
    public SpringTransformOperationsTransition() => SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);

    /// <inheritdoc cref="ISpringTransition.Spring"/>
    public MotionSpring Spring
    {
        get => _spring;
        set
        {
            _spring = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }

    /// <inheritdoc cref="ISpringTransition.VisualDuration"/>
    public double VisualDuration
    {
        get => _visualDuration;
        set
        {
            _visualDuration = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }

    /// <inheritdoc cref="ISpringTransition.Bounce"/>
    public double Bounce
    {
        get => _bounce;
        set
        {
            _bounce = value;
            SpringTransitionConfig.Apply(this, _spring, _visualDuration, _bounce);
        }
    }
}

/// <summary>Tween presets for the color and opacity transitions declared in ControlThemes.</summary>
public enum MotionTween
{
    /// <summary>A change that should read as immediate (120 ms).</summary>
    Instant,

    /// <summary>A small change: a hover, a fade (160 ms).</summary>
    Fast,

    /// <summary>Something leaving (180 ms).</summary>
    Exit,

    /// <summary>The usual duration of something entering or moving (240 ms).</summary>
    Standard,

    /// <summary>A large or important change (480 ms).</summary>
    Considered,

    /// <summary>Standard duration (240 ms) on the enter curve: reveals such as images fading in from a blur.</summary>
    Enter,

    /// <summary>Arc's CSS spring: 580 ms on its linear() curve. Press releases, hover lifts.</summary>
    Spring
}

/// <summary>
/// A brush transition preconfigured with an Arc tween (default: fast + standard ease). Solid colors mix with
/// premultiplied alpha, so a transparent end contributes no color: <c>Transparent</c> is transparent white, and
/// Avalonia's <see cref="BrushTransition"/> (a plain ARGB mix) passes through a translucent light gray on the way
/// from or to it, which reads as a flash on dark surfaces (a ghost button's hover). Other brushes switch halfway, as
/// <see cref="BrushTransition"/> does.
/// </summary>
public sealed class MotionBrushTransition : InterpolatingTransitionBase<IBrush?>
{
    private MotionTween _tween = MotionTween.Fast;

    /// <summary>Creates the transition on the Fast tween.</summary>
    public MotionBrushTransition() => MotionTweenConfig.Apply(this, _tween);

    /// <summary>The preset timing of the transition.</summary>
    public MotionTween Tween
    {
        get => _tween;
        set
        {
            _tween = value;
            MotionTweenConfig.Apply(this, _tween);
        }
    }

    /// <inheritdoc />
    protected override IBrush? Interpolate(double progress, IBrush? from, IBrush? to)
    {
        if (progress >= 1)
        {
            return to;
        }
        if (from is not (ISolidColorBrush or null) || to is not (ISolidColorBrush or null) || (from is null && to is null))
        {
            return progress < 0.5 ? from : to;
        }
        return new ImmutableSolidColorBrush(MixPremultiplied(Effective(from), Effective(to), Math.Max(progress, 0)));
    }

    private static Color Effective(IBrush? brush) => brush is ISolidColorBrush solid
        ? Color.FromArgb((byte)Math.Round(solid.Color.A * Math.Clamp(solid.Opacity, 0, 1)), solid.Color.R, solid.Color.G, solid.Color.B)
        : Colors.Transparent;

    /// <summary>
    /// Mixes two colors with premultiplied alpha: a transparent end keeps the other end's hue, so every intermediate
    /// color lies between the two as they appear on screen.
    /// </summary>
    public static Color MixPremultiplied(Color from, Color to, double progress)
    {
        var a1 = from.A / 255.0;
        var a2 = to.A / 255.0;
        var a = a1 + (a2 - a1) * progress;
        if (a <= 0)
        {
            return Color.FromArgb(0, to.R, to.G, to.B);
        }
        byte Channel(byte c1, byte c2) =>
            (byte)Math.Clamp(Math.Round((c1 * a1 * (1 - progress) + c2 * a2 * progress) / a), 0, 255);
        return Color.FromArgb((byte)Math.Round(a * 255), Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }
}

/// <summary>A double (opacity) transition preconfigured with an Arc tween.</summary>
public sealed class MotionDoubleTransition : DoubleTransition
{
    private MotionTween _tween = MotionTween.Fast;

    /// <summary>Creates the transition on the Fast tween.</summary>
    public MotionDoubleTransition() => MotionTweenConfig.Apply(this, _tween);

    /// <summary>The preset timing of the transition.</summary>
    public MotionTween Tween
    {
        get => _tween;
        set
        {
            _tween = value;
            MotionTweenConfig.Apply(this, _tween);
        }
    }
}

/// <summary>A box shadows transition preconfigured with an Arc tween.</summary>
public sealed class MotionBoxShadowsTransition : BoxShadowsTransition
{
    private MotionTween _tween = MotionTween.Fast;

    /// <summary>Creates the transition on the Fast tween.</summary>
    public MotionBoxShadowsTransition() => MotionTweenConfig.Apply(this, _tween);

    /// <summary>The preset timing of the transition.</summary>
    public MotionTween Tween
    {
        get => _tween;
        set
        {
            _tween = value;
            MotionTweenConfig.Apply(this, _tween);
        }
    }
}

/// <summary>A transform transition preconfigured with an Arc tween (rotations, non-spring moves).</summary>
public sealed class MotionTransformOperationsTransition : TransformOperationsTransition
{
    private MotionTween _tween = MotionTween.Fast;

    /// <summary>Creates the transition on the Fast tween.</summary>
    public MotionTransformOperationsTransition() => MotionTweenConfig.Apply(this, _tween);

    /// <summary>The preset timing of the transition.</summary>
    public MotionTween Tween
    {
        get => _tween;
        set
        {
            _tween = value;
            MotionTweenConfig.Apply(this, _tween);
        }
    }
}

/// <summary>The duration and the curve of each tween preset (Arc's <c>--duration-*</c> and <c>--ease-*</c>).</summary>
internal static class MotionTweenConfig
{
    /// <summary>Sets the duration and the easing of <paramref name="transition"/> to those of <paramref name="tween"/>.</summary>
    public static void Apply(TransitionBase transition, MotionTween tween)
    {
        transition.Duration = tween switch
        {
            MotionTween.Instant => MotionPresets.Instant,
            MotionTween.Fast => MotionPresets.Fast,
            MotionTween.Exit => MotionPresets.Exit,
            MotionTween.Standard => MotionPresets.Standard,
            MotionTween.Considered => MotionPresets.Considered,
            MotionTween.Enter => MotionPresets.Standard,
            MotionTween.Spring => MotionPresets.CssSpring,
            _ => MotionPresets.Fast
        };
        transition.Easing = tween switch
        {
            MotionTween.Exit => MotionEasings.Exit,
            MotionTween.Considered or MotionTween.Enter => MotionEasings.Enter,
            MotionTween.Spring => MotionEasings.CssSpring,
            _ => MotionEasings.Standard
        };
    }
}
