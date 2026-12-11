// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/FluidTabControl/FluidTabItem.cs), MIT license.
// Differences from upstream: the focus ring is a part of the template, shown on :focus-visible, instead of a ring the
// tab builds and hosts over its frame.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Mixins;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaSelectingItemsControl = Avalonia.Controls.Primitives.SelectingItemsControl;

namespace Yuri.Rider.Controls;

/// <summary>
/// One tab of a <see cref="FluidTabControl"/>: <see cref="HeaderedContentControl.Header"/> (with an optional
/// <see cref="Icon"/>) is shown in the tab list, and <see cref="ContentControl.Content"/> is shown as the tab's section
/// in the control's scroll area, stacked with the sections of the other tabs. Disabled tabs are skipped by the arrow keys
/// and cannot be selected; a hidden tab hides its section too.
/// </summary>
[PseudoClasses(SelectedPseudoClass, PressedPseudoClass, HasIconPseudoClass)]
public class FluidTabItem : HeaderedContentControl, ISelectable
{
    /// <summary>Set while the tab is the selected one.</summary>
    public const string SelectedPseudoClass = ":selected";
    /// <summary>Set while the tab is pressed.</summary>
    public const string PressedPseudoClass = ":pressed";

    /// <summary>Set while the tab has an <see cref="Icon"/>.</summary>
    public const string HasIconPseudoClass = ":has-icon";

    /// <summary>Whether this tab is the selected one.</summary>
    public static readonly StyledProperty<bool> IsSelectedProperty =
        AvaloniaSelectingItemsControl.IsSelectedProperty.AddOwner<FluidTabItem>();

    internal static readonly StyledProperty<IBrush?> SelectedItemForegroundProperty =
        FluidTabControl.SelectedItemForegroundProperty.AddOwner<FluidTabItem>();

    /// <summary>Optional icon shown before the header in the tab list: a glyph, a control or a value for <see cref="IconTemplate"/>.</summary>
    public static readonly StyledProperty<object?> IconProperty =
        AvaloniaProperty.Register<FluidTabItem, object?>(nameof(Icon));

    /// <summary>Template that renders <see cref="Icon"/>.</summary>
    public static readonly StyledProperty<IDataTemplate?> IconTemplateProperty =
        AvaloniaProperty.Register<FluidTabItem, IDataTemplate?>(nameof(IconTemplate));

    /// <inheritdoc cref="IsSelectedProperty"/>
    public bool IsSelected
    {
        get => GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    /// <inheritdoc cref="IconProperty"/>
    public object? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <inheritdoc cref="IconTemplateProperty"/>
    public IDataTemplate? IconTemplate
    {
        get => GetValue(IconTemplateProperty);
        set => SetValue(IconTemplateProperty, value);
    }

    static FluidTabItem()
    {
        SelectableMixin.Attach<FluidTabItem>(IsSelectedProperty);
        PressedMixin.Attach<FluidTabItem>();
        FocusableProperty.OverrideDefaultValue<FluidTabItem>(true);
        ForegroundProperty.OverrideMetadata<FluidTabItem>(new StyledPropertyMetadata<IBrush?>(
            coerce: static (item, value) => item is FluidTabItem { IsSelected: true } selected
                ? selected.GetValue(SelectedItemForegroundProperty) ?? value
                : value));
    }

    private FluidTabControl? Owner => ItemsControl.ItemsControlFromItemContainer(this) as FluidTabControl;

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ContentProperty || change.Property == ContentTemplateProperty || change.Property == IsVisibleProperty)
        {
            Owner?.OnTabContentChanged(this);
        }
        else if (change.Property == HeaderProperty)
        {
            if (change.NewValue is string header)
            {
                AutomationProperties.SetName(this, header);
            }
        }
        else if (change.Property == IconProperty)
        {
            PseudoClasses.Set(HasIconPseudoClass, change.NewValue is not null);
        }
        else if (change.Property == IsSelectedProperty || change.Property == SelectedItemForegroundProperty)
        {
            CoerceValue(ForegroundProperty);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // Mouse and pen select on press, like Tabs; touch selects on release so a drag can still scroll the list.
        if (e.Handled || e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Owner?.OnTabPressed(this);
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Handled || e.Pointer.Type != PointerType.Touch)
        {
            return;
        }
        if (new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            e.Handled = true;
            Owner?.OnTabPressed(this);
        }
    }

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        Owner?.OnTabFocused(this);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new FluidTabItemAutomationPeer(this);

    private sealed class FluidTabItemAutomationPeer : ListItemAutomationPeer
    {
        public FluidTabItemAutomationPeer(FluidTabItem owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;
    }
}
