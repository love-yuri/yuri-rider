// Ported from TKCode.Arc (src/TKCode.Arc/Selects/_Shared/SelectFieldAutomationPeer.cs), MIT license. Differences from upstream: the
// peer is the Select's own (no combobox or cascader shares it), so it holds the field itself instead of Arc's
// ISelectFieldAutomation, and its control type is always ComboBox. The field has no label or description to fall back on
// for its name and help text (the Select has neither): they are what the app sets with AutomationProperties, as on any
// control.

using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Yuri.Rider.Controls;

/// <summary>
/// Automation peer of the select: a ComboBox with expand / collapse and a read-only value. The visible value is drawn on
/// the trigger (and rolls when it changes); the real value is reported here.
/// </summary>
internal sealed class SelectFieldAutomationPeer : ControlAutomationPeer, IExpandCollapseProvider, IValueProvider
{
    private readonly Select _owner;

    /// <summary>Creates the peer of <paramref name="owner" />.</summary>
    /// <param name="owner">The select the peer reports.</param>
    public SelectFieldAutomationPeer(Select owner)
        : base(owner)
    {
        _owner = owner;
    }

    /// <summary>The field is announced as a combo box.</summary>
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ComboBox;

    /// <summary>Whether the select's menu is open.</summary>
    public ExpandCollapseState ExpandCollapseState =>
        _owner.IsOpen ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

    /// <summary>Expanding shows the list of options.</summary>
    public bool ShowsMenu => true;

    /// <summary>Opens the menu.</summary>
    public void Expand() => _owner.Open();

    /// <summary>Closes the menu without changing the value.</summary>
    public void Collapse() => _owner.Close();

    /// <summary>The value cannot be typed: it is chosen from the list.</summary>
    public bool IsReadOnly => true;

    /// <summary>The label of the selected option, or null.</summary>
    public string? Value => _owner.SelectedText;

    /// <summary>Does nothing: the value is read-only.</summary>
    /// <param name="value">Ignored.</param>
    public void SetValue(string? value)
    {
    }

    /// <summary>Tells assistive technology that the menu opened or closed.</summary>
    /// <param name="open">True when the menu is now open.</param>
    internal void RaiseExpandChanged(bool open) => RaisePropertyChangedEvent(
        ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty,
        open ? ExpandCollapseState.Collapsed : ExpandCollapseState.Expanded,
        open ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed);
}
