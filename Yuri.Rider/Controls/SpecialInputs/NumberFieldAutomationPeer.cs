// Ported from TKCode.Arc (src/TKCode.Arc/SpecialInputs/NumberField/NumberFieldAutomationPeer.cs), MIT license. Differences
// from upstream: none but the namespace.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Yuri.Rider.Controls;

/// <summary>
/// Spin button peer of a <see cref="NumberField"/> (Arc <c>role="spinbutton"</c>): <see cref="IRangeValueProvider"/>
/// with the field's limits, step and large step, and a value text (the formatted number; Arc's also carries a prefix and
/// a suffix, <c>aria-valuetext</c>).
/// </summary>
internal sealed class NumberFieldAutomationPeer : TextBoxAutomationPeer, IRangeValueProvider, IValueProvider
{
    /// <summary>Creates the peer of <paramref name="owner"/>.</summary>
    /// <param name="owner">The number field the peer stands for.</param>
    public NumberFieldAutomationPeer(NumberField owner)
        : base(owner)
    {
    }

    /// <summary>The field the peer stands for.</summary>
    private NumberField Field => (NumberField)Owner;

    /// <summary>A spin button, not an edit control.</summary>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;

    /// <inheritdoc />
    public double Minimum => (double)Field.Minimum;

    /// <inheritdoc />
    public double Maximum => (double)Field.Maximum;

    /// <inheritdoc />
    double IRangeValueProvider.Value => (double)Field.Value;

    /// <inheritdoc />
    public double SmallChange => (double)Field.EffectiveStep;

    /// <inheritdoc />
    public double LargeChange => (double)Field.EffectiveLargeStep;

    /// <inheritdoc />
    void IRangeValueProvider.SetValue(double value) => Field.SetValueFromAutomation((decimal)value);

    /// <inheritdoc />
    string? IValueProvider.Value => Field.ValueText;

    /// <inheritdoc />
    void IValueProvider.SetValue(string? value) => Field.SetTextFromAutomation(value);

    /// <summary>Tells assistive technology when the value or one of its limits changed.</summary>
    protected override void OwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        base.OwnerPropertyChanged(sender, e);
        if (e.Property == NumberField.ValueProperty)
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty,
                (double)e.GetOldValue<decimal>(), (double)e.GetNewValue<decimal>());
        }
        else if (e.Property == NumberField.MinimumProperty)
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MinimumProperty,
                (double)e.GetOldValue<decimal>(), (double)e.GetNewValue<decimal>());
        }
        else if (e.Property == NumberField.MaximumProperty)
        {
            RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MaximumProperty,
                (double)e.GetOldValue<decimal>(), (double)e.GetNewValue<decimal>());
        }
    }
}
