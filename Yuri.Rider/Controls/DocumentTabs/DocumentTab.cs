// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/Tabs/TabItem.cs), MIT license.
// Differences from upstream: only the look of the card variant (no variant switch, no panel content: the app shows
// the document's editor itself), and the focus ring is a part of the template shown on :focus-visible instead of a ring
// the tab builds and hosts over its frame.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Mixins;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaSelectingItemsControl = Avalonia.Controls.Primitives.SelectingItemsControl;

namespace Yuri.Rider.Controls;

/// <summary>
/// One tab of a <see cref="DocumentTabs"/> strip: <see cref="HeaderedContentControl.Header"/> is its label. A closable
/// tab (<see cref="IsClosable"/>, or every tab with <see cref="DocumentTabs.AreTabsClosable"/>) shows a close button
/// after its label and asks its <see cref="DocumentTabs"/> to close it through <see cref="DocumentTabs.TabCloseRequested"/>.
/// </summary>
[TemplatePart(ItemsPart, typeof(ShrinkRow))]
[PseudoClasses(SelectedPseudoClass, PressedPseudoClass, ClosablePseudoClass)]
public class DocumentTab : HeaderedContentControl, ISelectable
{
    /// <summary>Set while the tab is the selected one.</summary>
    public const string SelectedPseudoClass = ":selected";

    /// <summary>Set while the tab is pressed.</summary>
    public const string PressedPseudoClass = ":pressed";

    /// <summary>Set while the tab shows a close button.</summary>
    public const string ClosablePseudoClass = ":closable";

    /// <summary>The row that holds the label and, on a closable tab, the close button.</summary>
    public const string ItemsPart = "PART_Items";

    /// <summary>Name of the close button, built the first time the tab is closable.</summary>
    public const string CloseButtonPart = "PART_CloseButton";

    /// <summary>The width and the height of the close button (Arc: 18).</summary>
    internal const double CloseButtonSize = 18;

    /// <summary>Whether this tab is the selected one.</summary>
    public static readonly StyledProperty<bool> IsSelectedProperty =
        AvaloniaSelectingItemsControl.IsSelectedProperty.AddOwner<DocumentTab>();

    internal static readonly StyledProperty<IBrush?> SelectedItemForegroundProperty =
        DocumentTabs.SelectedItemForegroundProperty.AddOwner<DocumentTab>();

    /// <summary>
    /// Whether the tab shows a close button (on hover, and on the selected or keyboard-focused tab, like a browser tab)
    /// and can be closed with a middle click or Delete. Closing raises <see cref="DocumentTabs.TabCloseRequested"/>; the
    /// app removes the tab. Default false.
    /// </summary>
    public static readonly StyledProperty<bool> IsClosableProperty =
        AvaloniaProperty.Register<DocumentTab, bool>(nameof(IsClosable));

    /// <inheritdoc cref="IsSelectedProperty"/>
    public bool IsSelected
    {
        get => GetValue(IsSelectedProperty);
        set => SetValue(IsSelectedProperty, value);
    }

    /// <inheritdoc cref="IsClosableProperty"/>
    public bool IsClosable
    {
        get => GetValue(IsClosableProperty);
        set => SetValue(IsClosableProperty, value);
    }

    static DocumentTab()
    {
        SelectableMixin.Attach<DocumentTab>(IsSelectedProperty);
        PressedMixin.Attach<DocumentTab>();
        FocusableProperty.OverrideDefaultValue<DocumentTab>(true);
        ForegroundProperty.OverrideMetadata<DocumentTab>(new StyledPropertyMetadata<IBrush?>(
            coerce: static (item, value) => item is DocumentTab { IsSelected: true } selected
                ? selected.GetValue(SelectedItemForegroundProperty) ?? value
                : value));
    }

    private ShrinkRow? _items;
    private Panel? _closeSlot;
    private DocumentTabGlyphButton? _close;
    private bool _ownerClosable;
    private string _closeLabel = "Close tab";

    private DocumentTabs? Owner => ItemsControl.ItemsControlFromItemContainer(this) as DocumentTabs;

    /// <summary>Whether the tab shows its close button: <see cref="IsClosable"/> or the owner's <see cref="DocumentTabs.AreTabsClosable"/>.</summary>
    internal bool IsEffectivelyClosable => IsClosable || _ownerClosable;

    /// <summary>The close button once the tab has been closable; null before.</summary>
    internal DocumentTabGlyphButton? CloseButton => _close;

    /// <summary>Called by <see cref="DocumentTabs"/> when the tab is prepared and when the owner's settings change.</summary>
    internal void ApplyOwnerState(bool closable, string closeLabel)
    {
        _ownerClosable = closable;
        _closeLabel = closeLabel;
        if (_close is not null)
        {
            AutomationProperties.SetName(_close, closeLabel);
        }
        UpdateCloseParts();
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == HeaderProperty)
        {
            if (change.NewValue is string header)
            {
                AutomationProperties.SetName(this, header);
            }
        }
        else if (change.Property == IsSelectedProperty)
        {
            CoerceValue(ForegroundProperty);
            UpdateCloseParts();
        }
        else if (change.Property == SelectedItemForegroundProperty)
        {
            CoerceValue(ForegroundProperty);
        }
        else if (change.Property == IsClosableProperty || change.Property == IsPointerOverProperty)
        {
            UpdateCloseParts();
        }
    }

    /// <summary>
    /// Builds the close slot the first time the tab is closable and shows the button by state: on hover, and on the
    /// selected or keyboard-focused tab. The slot keeps its room while the button is hidden, so the label never shifts.
    /// </summary>
    private void UpdateCloseParts()
    {
        var closable = IsEffectivelyClosable;
        PseudoClasses.Set(ClosablePseudoClass, closable);
        if (_items is null)
        {
            return;
        }
        if (closable && _closeSlot is null)
        {
            BuildCloseSlot(_items);
        }
        if (_closeSlot is null || _close is null)
        {
            return;
        }
        _closeSlot.IsVisible = closable;
        // Hidden rather than transparent: a hidden button builds its template only once it shows.
        _close.IsVisible = closable && (IsPointerOver || IsSelected || PseudoClasses.Contains(":focus-visible"));
    }

    private void BuildCloseSlot(ShrinkRow items)
    {
        _closeSlot = new Panel { Width = CloseButtonSize, Height = CloseButtonSize, VerticalAlignment = VerticalAlignment.Center };
        _close = new DocumentTabGlyphButton { Name = CloseButtonPart, Glyph = Icons.X, IsVisible = false };
        _close.Classes.Add(DocumentTabGlyphButton.CloseClass);
        _close.Click += OnCloseClick;
        AutomationProperties.SetName(_close, _closeLabel);
        _closeSlot.Children.Add(_close);
        items.Children.Add(_closeSlot);
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Owner?.RequestClose(this, NavigationMethod.Pointer);
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        // Activates on mouse down with the primary button; touch activates on release (see below).
        if (e.Handled || e.Pointer.Type == PointerType.Touch)
        {
            return;
        }
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsLeftButtonPressed && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            Owner?.OnTabPressed(this);
        }
        else if (properties.IsMiddleButtonPressed && IsEffectivelyClosable)
        {
            // A middle click closes on release, like a browser tab.
            e.Handled = true;
        }
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (e.Handled)
        {
            return;
        }
        var inside = new Rect(Bounds.Size).Contains(e.GetPosition(this));
        if (e.InitialPressMouseButton == MouseButton.Middle && e.Pointer.Type == PointerType.Mouse)
        {
            if (inside && IsEffectivelyClosable)
            {
                e.Handled = true;
                Owner?.RequestClose(this, NavigationMethod.Pointer);
            }
            return;
        }
        if (e.Pointer.Type != PointerType.Touch)
        {
            return;
        }
        if (inside)
        {
            e.Handled = true;
            Owner?.OnTabPressed(this);
        }
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _close?.Click -= OnCloseClick;
        _closeSlot = null;
        _close = null;
        _items = e.NameScope.Find<ShrinkRow>(ItemsPart);
        UpdateCloseParts();
    }

    /// <inheritdoc />
    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        UpdateCloseParts();
        Owner?.OnTabFocused(this, e.NavigationMethod);
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        UpdateCloseParts();
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new TabItemAutomationPeer(this);

    private sealed class TabItemAutomationPeer : ListItemAutomationPeer
    {
        public TabItemAutomationPeer(DocumentTab owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.TabItem;
    }
}
