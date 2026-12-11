// Ported from TKCode.Arc (src/TKCode.Arc/TextFields/_Shared/FieldTextBox.cs), MIT license. Differences from upstream: the
// app's fields have no label, description or error rows (the window draws its own label column and its own errors), so
// Label, Description, ErrorMessage, EffectiveErrorMessage, IsLabelVisible, the LabelPlacement / LabelWidth / LabelFontWeight
// attached properties and Arc's FormFieldHost (form items, a form's read-only) are not here. Nor are the Prefix and Suffix
// content slots (FieldTextBox.Prefix / Suffix) and Arc's default context menu (IsDefaultContextMenuEnabled,
// TextContextMenu): the number field, the only field of the app, puts its steppers in the frame's slots itself. What stays
// is Size with its pseudo-classes, Placeholder, the invalid state (IsInvalid, which a data-validation error of the Text
// binding or of a derived field's value also sets) and the frame part. StyleKeyOverride is typeof(FieldTextBox), so the
// theme of Avalonia's TextBox does not reach the fields.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using AvaloniaTextBox = Avalonia.Controls.TextBox;

namespace Yuri.Rider.Controls;

/// <summary>
/// Base class of Arc text inputs (Input, Textarea, PasswordField, SearchField, and text-based special inputs).
/// It keeps everything Avalonia's <see cref="AvaloniaTextBox"/> does (caret, selection, IME, undo, clipboard,
/// two-way <c>Text</c>) and adds the field structure on the control itself: <see cref="Placeholder"/>,
/// <see cref="Size"/>, and the invalid state. A data-validation error from the <c>Text</c> binding, or from the binding
/// of a derived field's value, makes the field invalid.
/// </summary>
/// <remarks>
/// A derived control's theme puts a <see cref="FieldFrame"/> named <c>PART_Frame</c> around its editor. Bind the frame's
/// <c>IsFocusActive</c> to <c>IsFocused</c>, <c>IsInvalid</c>, <c>IsReadOnly</c> and <c>Size</c>.
/// </remarks>
[TemplatePart(FramePart, typeof(FieldFrame))]
[PseudoClasses(InvalidPseudoClass, SmallPseudoClass, MediumPseudoClass, LargePseudoClass)]
public abstract class FieldTextBox : AvaloniaTextBox
{
    /// <summary>The frame part of the template: the shell around the editor.</summary>
    public const string FramePart = "PART_Frame";

    /// <summary>Set while <see cref="IsInvalid"/> is true.</summary>
    public const string InvalidPseudoClass = ":invalid";

    /// <summary><see cref="Size"/> as a pseudo-class (the themes select on these, not on the property).</summary>
    public const string SmallPseudoClass = ":small";

    /// <inheritdoc cref="SmallPseudoClass" />
    public const string MediumPseudoClass = ":medium";

    /// <inheritdoc cref="SmallPseudoClass" />
    public const string LargePseudoClass = ":large";

    /// <summary>Invalid state; true while it is set, or while the last binding reported a validation error.</summary>
    public static readonly StyledProperty<bool> IsInvalidProperty =
        AvaloniaProperty.Register<FieldTextBox, bool>(nameof(IsInvalid), coerce: CoerceIsInvalid);

    /// <summary>Frame height: Small 36, Medium 44 (default), Large 50.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<FieldTextBox, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>
    /// Hint for an empty field (same as <see cref="AvaloniaTextBox.PlaceholderText"/>, which it is written to as well).
    /// Kept for Arc's API: the number field is never empty, since its value is never null, so nothing shows it.
    /// </summary>
    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<FieldTextBox, string?>(nameof(Placeholder));

    /// <summary>The frame part of the applied template.</summary>
    protected FieldFrame? Frame { get; private set; }

    /// <summary>True while the last data validation of a binding reported an error.</summary>
    private bool _hasValidationError;

    /// <summary>Creates a field of the medium size.</summary>
    protected FieldTextBox()
    {
        UpdateSizePseudoClasses();
    }

    /// <summary>Avalonia's <c>TextBox</c> styles every subclass as a <c>TextBox</c>; the fields have their own themes.</summary>
    protected override Type StyleKeyOverride => typeof(FieldTextBox);

    /// <summary>A field stays invalid while a binding reports an error, whatever <see cref="IsInvalid"/> is set to.</summary>
    private static bool CoerceIsInvalid(AvaloniaObject target, bool value)
    {
        var box = (FieldTextBox)target;
        return value || box._hasValidationError;
    }

    /// <summary>Sets the size pseudo-classes from <see cref="Size"/>.</summary>
    private void UpdateSizePseudoClasses()
    {
        var size = Size;
        PseudoClasses.Set(SmallPseudoClass, size == ControlSize.Small);
        PseudoClasses.Set(MediumPseudoClass, size == ControlSize.Medium);
        PseudoClasses.Set(LargePseudoClass, size == ControlSize.Large);
    }

    /// <inheritdoc cref="IsInvalidProperty" />
    public bool IsInvalid
    {
        get => GetValue(IsInvalidProperty);
        set => SetValue(IsInvalidProperty, value);
    }

    /// <inheritdoc cref="SizeProperty" />
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="PlaceholderProperty" />
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Frame = e.NameScope.Find<FieldFrame>(FramePart);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsInvalidProperty)
        {
            PseudoClasses.Set(InvalidPseudoClass, IsInvalid);
        }
        else if (change.Property == PlaceholderProperty)
        {
            SetCurrentValue(PlaceholderTextProperty, Placeholder);
        }
        else if (change.Property == SizeProperty)
        {
            UpdateSizePseudoClasses();
        }
    }

    /// <inheritdoc />
    protected override void UpdateDataValidation(AvaloniaProperty property, BindingValueType state, Exception? error)
    {
        base.UpdateDataValidation(property, state, error);
        // Only properties registered with data validation get here (Text, and the typed value of a derived field such as
        // NumberField.Value). An error marks the field invalid until the binding is sound again.
        _hasValidationError = state.HasFlag(BindingValueType.DataValidationError) || state.HasFlag(BindingValueType.BindingError);
        CoerceValue(IsInvalidProperty);
    }
}
