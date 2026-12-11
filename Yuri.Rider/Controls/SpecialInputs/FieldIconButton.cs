// Ported from TKCode.Arc (src/TKCode.Arc/TextFields/_Shared/FieldIconButton.cs), MIT license. Differences from upstream: its
// ControlTheme is in NumberFieldTheme.axaml (the only field buttons of the app are the number field's steppers), with the
// editor palette's brushes instead of Arc's tokens. The focus ring is in the template, shown by :focus-visible with a corner
// radius that follows FocusRingRadius, where Arc builds it when first needed (FieldFocusRing / LazyFocusRing). The press scale
// applies whenever the button is pressed (the theme decides with PressScale: the steppers set 1 and sink their glyph instead);
// Arc also required its motion-full pseudo-class, which the app does not have. There is no toggle state: IsToggle, IsOn, :on
// and the toggle automation peer belong to PasswordField's reveal button. StyleKeyOverride is typeof(FieldIconButton), so
// the theme of Avalonia's Button does not reach it.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using AvaloniaButton = Avalonia.Controls.Button;

namespace Yuri.Rider.Controls;

/// <summary>
/// A small icon button that lives inside a <see cref="FieldFrame"/> (clear, reveal, a stepper): a muted glyph,
/// the muted surface as a fill and the foreground as its glyph on hover, a press that scales to <see cref="PressScale"/>,
/// and the 2px focus ring for keyboard focus.
/// </summary>
public class FieldIconButton : AvaloniaButton
{
    /// <summary>Scale while pressed (Arc: 0.96; PasswordStrength: 0.94; the number field's steppers: 1, they sink their glyph).</summary>
    public static readonly StyledProperty<double> PressScaleProperty =
        AvaloniaProperty.Register<FieldIconButton, double>(nameof(PressScale), 0.96);

    /// <summary>
    /// Corner radius of the 2px keyboard focus ring, which sits 4px outside the button. Keep it at the button's radius
    /// plus 4 so the ring stays concentric when a host changes the button's <c>CornerRadius</c>.
    /// </summary>
    public static readonly StyledProperty<CornerRadius> FocusRingRadiusProperty =
        AvaloniaProperty.Register<FieldIconButton, CornerRadius>(nameof(FocusRingRadius));

    /// <summary>The transform of a button at rest. Explicit, so the first press animates too.</summary>
    private static readonly TransformOperations s_identity = TransformOperations.Parse("scale(1)");

    /// <summary>The transform of the press, built on the first one and kept until <see cref="PressScale"/> changes.</summary>
    private TransformOperations? _pressed;

    /// <summary>Creates a field icon button.</summary>
    public FieldIconButton()
    {
        // Start from an explicit identity so the first press animates too.
        RenderTransform = s_identity;
    }

    /// <summary>Avalonia's <c>Button</c> styles every subclass as a <c>Button</c>; this has its own theme.</summary>
    protected override Type StyleKeyOverride => typeof(FieldIconButton);

    /// <inheritdoc cref="PressScaleProperty" />
    public double PressScale
    {
        get => GetValue(PressScaleProperty);
        set => SetValue(PressScaleProperty, value);
    }

    /// <inheritdoc cref="FocusRingRadiusProperty" />
    public CornerRadius FocusRingRadius
    {
        get => GetValue(FocusRingRadiusProperty);
        set => SetValue(FocusRingRadiusProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PressScaleProperty)
        {
            _pressed = null;
        }
        if (change.Property == IsPressedProperty || change.Property == PressScaleProperty)
        {
            UpdatePressTransform();
        }
    }

    /// <summary>Writes the pressed or the resting transform as a value, so the theme's transition animates it.</summary>
    private void UpdatePressTransform()
    {
        if (IsPressed)
        {
            _pressed ??= TransformOperations.Parse(FormattableString.Invariant($"scale({PressScale})"));
            RenderTransform = _pressed;
        }
        else
        {
            RenderTransform = s_identity;
        }
    }
}
