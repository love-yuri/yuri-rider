// Ported from TKCode.Arc (src/TKCode.Arc/Buttons/Button/Button.cs), MIT license. Differences from upstream: named
// ArcButton, not Button: C# looks up types in enclosing namespaces before using directives, so a Yuri.Rider.Controls.Button
// would silently replace Avalonia's Button in every file under a Yuri.Rider.Controls namespace (as ChromeWindow's header
// says of Window). There is no loading state (IsLoading and its spinner) and no label morph (the label is a plain content
// presenter, so LabelSwapMode and LabelSpring are not here), and no :raised state of a button on a raised surface.
// How much it moves is not a pseudo-class here: the theme declares its transitions, and they follow the motion level.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Layout;
using AvaloniaButton = Avalonia.Controls.Button;

namespace Yuri.Rider.Controls;

/// <summary>Visual weight of an <see cref="ArcButton" />.</summary>
public enum ButtonVariant
{
    /// <summary>The default. The foreground fill for the main action of a surface.</summary>
    Primary,

    /// <summary>A surface with a border, for the alternative next to the primary action.</summary>
    Secondary,

    /// <summary>A transparent button for low-emphasis actions.</summary>
    Ghost,

    /// <summary>A surface with a danger-coloured label, for destructive actions.</summary>
    Danger,

    /// <summary>
    /// Just the content: no fill, no border, no padding and no minimum height, so the button is as large as its label or
    /// icon. Only the label color answers hover, press and disabled. <see cref="ArcButton.Size" /> does not apply.
    /// </summary>
    Text
}

/// <summary>
/// Arc button: a clear, responsive action with quiet secondary states. Presses scale down on a snappy spring, and the
/// label keeps its place. <c>Content</c>, <c>Click</c>, <c>Command</c>, <c>IsDefault</c> and the Enter and Space
/// activation work as on any button.
/// </summary>
[PseudoClasses(NarrowPseudoClass, WidePseudoClass, PrimaryPseudoClass, SecondaryPseudoClass, GhostPseudoClass,
    DangerPseudoClass, TextPseudoClass, SmallPseudoClass, LargePseudoClass, PressScalePseudoClass)]
public class ArcButton : AvaloniaButton
{
    /// <summary>The button is at most 48 px wide: it presses a little deeper than a text button.</summary>
    public const string NarrowPseudoClass = ":narrow";

    /// <summary>The button is wider than 220 px: it presses a little less.</summary>
    public const string WidePseudoClass = ":wide";

    /// <summary><see cref="Variant" /> as a pseudo-class (the theme selects on these, not on the property).</summary>
    public const string PrimaryPseudoClass = ":primary";

    /// <inheritdoc cref="PrimaryPseudoClass" />
    public const string SecondaryPseudoClass = ":secondary";

    /// <inheritdoc cref="PrimaryPseudoClass" />
    public const string GhostPseudoClass = ":ghost";

    /// <inheritdoc cref="PrimaryPseudoClass" />
    public const string DangerPseudoClass = ":danger";

    /// <inheritdoc cref="PrimaryPseudoClass" />
    public const string TextPseudoClass = ":text";

    /// <summary><see cref="Size" /> Small or Large as a pseudo-class (Medium has none).</summary>
    public const string SmallPseudoClass = ":small";

    /// <inheritdoc cref="SmallPseudoClass" />
    public const string LargePseudoClass = ":large";

    /// <summary>Set while <see cref="IsPressScaleEnabled" /> is true.</summary>
    public const string PressScalePseudoClass = ":press-scale";

    /// <summary>Visual style: Primary (default), Secondary, Ghost, Danger or Text (the content alone, without any chrome).</summary>
    public static readonly StyledProperty<ButtonVariant> VariantProperty =
        AvaloniaProperty.Register<ArcButton, ButtonVariant>(nameof(Variant), ButtonVariant.Primary);

    /// <summary>Button height: Small, Medium (default) or Large.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<ArcButton, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>
    /// Anchors of popups and menus must not scale on press (the popup measures the pressed size); they answer with
    /// color only. True by default.
    /// </summary>
    public static readonly StyledProperty<bool> IsPressScaleEnabledProperty =
        AvaloniaProperty.Register<ArcButton, bool>(nameof(IsPressScaleEnabled), true);

    /// <inheritdoc cref="VariantProperty" />
    public ButtonVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    /// <inheritdoc cref="SizeProperty" />
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="IsPressScaleEnabledProperty" />
    public bool IsPressScaleEnabled
    {
        get => GetValue(IsPressScaleEnabledProperty);
        set => SetValue(IsPressScaleEnabledProperty, value);
    }

    /// <summary>Creates a primary button of the medium size.</summary>
    public ArcButton()
    {
        UpdateVariantPseudoClasses();
        UpdateSizePseudoClasses();
        PseudoClasses.Set(PressScalePseudoClass, IsPressScaleEnabled);
    }

    /// <summary>Avalonia's <c>Button</c> styles every subclass as a <c>Button</c>; this one has its own theme.</summary>
    protected override Type StyleKeyOverride => typeof(ArcButton);

    private void UpdateVariantPseudoClasses()
    {
        var variant = Variant;
        PseudoClasses.Set(PrimaryPseudoClass, variant == ButtonVariant.Primary);
        PseudoClasses.Set(SecondaryPseudoClass, variant == ButtonVariant.Secondary);
        PseudoClasses.Set(GhostPseudoClass, variant == ButtonVariant.Ghost);
        PseudoClasses.Set(DangerPseudoClass, variant == ButtonVariant.Danger);
        PseudoClasses.Set(TextPseudoClass, variant == ButtonVariant.Text);
    }

    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == VariantProperty)
        {
            UpdateVariantPseudoClasses();
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
        }
        else if (change.Property == IsPressScaleEnabledProperty)
        {
            PseudoClasses.Set(PressScalePseudoClass, IsPressScaleEnabled);
        }
        else if (change.Property == BoundsProperty)
        {
            // Press depth follows the width: icon-sized buttons press deeper, wide buttons shallower.
            var width = Bounds.Width;
            PseudoClasses.Set(NarrowPseudoClass, width > 0 && width <= 48);
            PseudoClasses.Set(WidePseudoClass, width > 220);
        }
    }
}
