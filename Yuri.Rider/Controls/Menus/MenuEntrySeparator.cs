// Ported from TKCode.Arc (src/TKCode.Arc/Menus/_Shared/MenuEntrySeparator.cs), MIT license. Differences from upstream: the
// one menu family leaves no :account and :sheet pseudo-classes.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;

namespace Yuri.Rider.Controls;

/// <summary>
/// A hairline between groups of rows in a <see cref="MenuSurface" />. It bleeds 4 px into the surface inset like Arc's
/// separators; keyboard navigation and the highlight pass over it. (Rows can also draw one with
/// <see cref="MenuEntry.HasSeparatorBefore" />.)
/// </summary>
public class MenuEntrySeparator : TemplatedControl
{
    /// <summary>Inherited from the owning <see cref="MenuSurface" />.</summary>
    public static readonly StyledProperty<MenuSurfaceVariant> VariantProperty =
        MenuSurface.VariantProperty.AddOwner<MenuEntrySeparator>();

    /// <inheritdoc cref="VariantProperty" />
    public MenuSurfaceVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    static MenuEntrySeparator()
    {
        FocusableProperty.OverrideDefaultValue<MenuEntrySeparator>(false);
        IsHitTestVisibleProperty.OverrideDefaultValue<MenuEntrySeparator>(false);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new MenuEntrySeparatorAutomationPeer(this);

    private sealed class MenuEntrySeparatorAutomationPeer : ControlAutomationPeer
    {
        public MenuEntrySeparatorAutomationPeer(Control owner)
            : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Separator;

        protected override bool IsContentElementCore() => false;
    }
}
