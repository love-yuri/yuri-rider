// Ported from TKCode.Arc (src/TKCode.Arc/TextFields/_Shared/FieldFrame.cs), MIT license. Differences from upstream: its
// ControlTheme is in NumberFieldTheme.axaml (the only field of the app that has a frame is the number field), with the
// editor palette's brushes instead of Arc's tokens; SuffixSpacing is not here (the number field sets one gap for both
// sides); StyleKeyOverride is typeof(FieldFrame), so the theme of Avalonia's ContentControl does not reach it.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;

namespace Yuri.Rider.Controls;

/// <summary>
/// The Arc input shell shared by every field (text fields, special inputs, picker and select triggers):
/// a 1 px <see cref="Border"/> on the surface with the control radius's corners, optional prefix and
/// suffix slots, and the Arc state language. Hover and focus answer with the border colour alone
/// (<c>Foreground</c>, the text's color), an invalid field shows a danger border, a disabled one fades to 0.5 on
/// the muted surface, and a read-only one ignores hover. Arc's 3px focus halo is <c>--focus-ring: transparent</c>, so the
/// border colour is the whole focus indicator.
/// </summary>
/// <remarks>
/// Focus is <see cref="IsFocusActive"/> or keyboard focus anywhere inside the frame. A control whose editor is
/// the templated parent (a <see cref="TextBox"/> that hosts the frame in its own template) binds
/// <c>IsFocusActive="{TemplateBinding IsFocused}"</c>; a composite control that places its editor inside the
/// frame gets the state for free.
/// </remarks>
[TemplatePart(PrefixPart, typeof(ContentPresenter))]
[TemplatePart(SuffixPart, typeof(ContentPresenter))]
[PseudoClasses(FocusActivePseudoClass, InvalidPseudoClass, ReadOnlyPseudoClass, SmallPseudoClass, LargePseudoClass)]
public class FieldFrame : ContentControl
{
    /// <summary>The presenter of <see cref="Prefix"/> in the template.</summary>
    public const string PrefixPart = "PART_Prefix";

    /// <summary>The presenter of <see cref="Suffix"/> in the template.</summary>
    public const string SuffixPart = "PART_Suffix";

    /// <summary>Set while the field has focus (see <see cref="IsFocusActive"/>).</summary>
    public const string FocusActivePseudoClass = ":focus-active";

    /// <summary><see cref="Size"/> Small or Large as a pseudo-class (Medium has none); the theme selects on these, not on the property.</summary>
    public const string SmallPseudoClass = ":small";

    /// <inheritdoc cref="SmallPseudoClass" />
    public const string LargePseudoClass = ":large";

    /// <summary>Set while <see cref="IsInvalid"/> is true.</summary>
    public const string InvalidPseudoClass = ":invalid";

    /// <summary>Set while <see cref="IsReadOnly"/> is true.</summary>
    public const string ReadOnlyPseudoClass = ":readonly";

    /// <summary>Content placed before the editor (icons, currency, country trigger).</summary>
    public static readonly StyledProperty<object?> PrefixProperty =
        AvaloniaProperty.Register<FieldFrame, object?>(nameof(Prefix));

    /// <summary>Content placed after the editor (clear, reveal, steppers, units).</summary>
    public static readonly StyledProperty<object?> SuffixProperty =
        AvaloniaProperty.Register<FieldFrame, object?>(nameof(Suffix));

    /// <summary>Frame height: Small 36, Medium 44 (default), Large 50, with matching inline padding.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<FieldFrame, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>Shows the danger border.</summary>
    public static readonly StyledProperty<bool> IsInvalidProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsInvalid));

    /// <summary>Read-only fields keep their look but do not react to hover.</summary>
    public static readonly StyledProperty<bool> IsReadOnlyProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsReadOnly));

    /// <summary>Marks the field as focused when its editor is outside the frame (the templated parent).</summary>
    public static readonly StyledProperty<bool> IsFocusActiveProperty =
        AvaloniaProperty.Register<FieldFrame, bool>(nameof(IsFocusActive));

    /// <summary>Gap between the prefix / suffix and the editor (Arc: <c>gap: var(--space-2)</c>, 8px).</summary>
    public static readonly StyledProperty<double> SpacingProperty =
        AvaloniaProperty.Register<FieldFrame, double>(nameof(Spacing), 8);

    /// <inheritdoc cref="SpacingProperty" />
    public double Spacing
    {
        get => GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>The presenter of <see cref="Prefix"/> in the applied template.</summary>
    private ContentPresenter? _prefix;

    /// <summary>The presenter of <see cref="Suffix"/> in the applied template.</summary>
    private ContentPresenter? _suffix;

    /// <summary>Creates a frame of the medium size.</summary>
    public FieldFrame()
    {
        UpdateSizePseudoClasses();
    }

    /// <summary>Avalonia's <c>ContentControl</c> styles every subclass as one; this has its own theme.</summary>
    protected override Type StyleKeyOverride => typeof(FieldFrame);

    /// <summary>Sets the size pseudo-classes from <see cref="Size"/>.</summary>
    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    /// <inheritdoc cref="PrefixProperty" />
    public object? Prefix
    {
        get => GetValue(PrefixProperty);
        set => SetValue(PrefixProperty, value);
    }

    /// <inheritdoc cref="SuffixProperty" />
    public object? Suffix
    {
        get => GetValue(SuffixProperty);
        set => SetValue(SuffixProperty, value);
    }

    /// <inheritdoc cref="SizeProperty" />
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="IsInvalidProperty" />
    public bool IsInvalid
    {
        get => GetValue(IsInvalidProperty);
        set => SetValue(IsInvalidProperty, value);
    }

    /// <inheritdoc cref="IsReadOnlyProperty" />
    public bool IsReadOnly
    {
        get => GetValue(IsReadOnlyProperty);
        set => SetValue(IsReadOnlyProperty, value);
    }

    /// <inheritdoc cref="IsFocusActiveProperty" />
    public bool IsFocusActive
    {
        get => GetValue(IsFocusActiveProperty);
        set => SetValue(IsFocusActiveProperty, value);
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _prefix = e.NameScope.Find<ContentPresenter>(PrefixPart);
        _suffix = e.NameScope.Find<ContentPresenter>(SuffixPart);
        UpdateSpacing();
    }

    /// <summary>Writes <see cref="Spacing"/> to the presenters' margins.</summary>
    private void UpdateSpacing()
    {
        _prefix?.Margin = new Thickness(0, 0, Spacing, 0);
        _suffix?.Margin = new Thickness(Spacing, 0, 0, 0);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SpacingProperty)
        {
            UpdateSpacing();
        }
        else if (change.Property == PrefixProperty || change.Property == SuffixProperty)
        {
            // Slot controls join the frame's logical tree: they inherit resources and data context, and controls
            // declared in a templated parent's template get that parent (TemplateBinding works in slots).
            if (change.OldValue is Control oldChild && LogicalChildren.Contains(oldChild))
            {
                LogicalChildren.Remove(oldChild);
            }
            if (change.NewValue is Control newChild && newChild.Parent is null)
            {
                LogicalChildren.Add(newChild);
            }
        }
        else if (change.Property == IsFocusActiveProperty || change.Property == IsKeyboardFocusWithinProperty)
        {
            PseudoClasses.Set(FocusActivePseudoClass, IsFocusActive || IsKeyboardFocusWithin);
        }
        else if (change.Property == IsInvalidProperty)
        {
            PseudoClasses.Set(InvalidPseudoClass, IsInvalid);
        }
        else if (change.Property == IsReadOnlyProperty)
        {
            PseudoClasses.Set(ReadOnlyPseudoClass, IsReadOnly);
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
        }
    }
}
