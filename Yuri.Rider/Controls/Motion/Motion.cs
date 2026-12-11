using Avalonia;

namespace Yuri.Rider.Motion;

/// <summary>How much the controls inside a scope animate.</summary>
public enum MotionLevel
{
    /// <summary>Everything animates.</summary>
    Full,

    /// <summary>Short tweens run; springs land at once.</summary>
    Reduced,

    /// <summary>Nothing animates.</summary>
    Off
}

/// <summary>
/// Where the controls of a scope read how much they animate from. <see cref="LevelProperty" /> is inherited: set it
/// on a window or any container, and the animated values below (<see cref="MotionValue{T}" />) ask for it with
/// <see cref="GetEffectiveLevel" />.
/// </summary>
public static class MotionPolicy
{
    /// <summary>Defines the <see cref="GetLevel" /> property.</summary>
    public static readonly AttachedProperty<MotionLevel> LevelProperty =
        AvaloniaProperty.RegisterAttached<Visual, MotionLevel>("Level", typeof(MotionPolicy), MotionLevel.Full, inherits: true);

    /// <summary>The motion level in scope at <paramref name="visual" />.</summary>
    /// <param name="visual">The control to read it for.</param>
    public static MotionLevel GetLevel(Visual visual)
    {
        return visual.GetValue(LevelProperty);
    }

    /// <summary>Sets how much the controls in <paramref name="visual" /> and below animate.</summary>
    /// <param name="visual">The scope: a window or a container.</param>
    /// <param name="level">How much they animate.</param>
    public static void SetLevel(Visual visual, MotionLevel level)
    {
        visual.SetValue(LevelProperty, level);
    }

    /// <summary>The motion level an animation at <paramref name="visual" /> follows.</summary>
    /// <param name="visual">The control that animates.</param>
    public static MotionLevel GetEffectiveLevel(Visual visual)
    {
        return visual.GetValue(LevelProperty);
    }
}
