// Ported from TKCode.Arc (src/TKCode.Arc/Selects/Select/Select.cs and SelectToken.cs), MIT license. Differences from upstream:
// no label system: Label, Description, LabelPlacement, LabelWidth and LabelFontWeight are not here, and the template is the
// trigger, the popup and the announcer (no FieldLayout or FieldLabel), so the field has no accessible name or help text of
// its own. No ValueSelector, SelectedValueBinding or DisplayMemberBinding, and with them no SelectItem, SelectOption or
// DisabledSelector: the options are the plain objects of ItemsSource (or of the inline Items), their label is what
// TextSelector returns or their ToString(), and none can be disabled. There is no :raised state (the app has no surface
// elevation) and no FieldTextSelector. The focus ring is in the template (PART_FocusRing, shown by :focus-visible) where Arc
// builds a LazyFocusRing when first needed; ArcPopup is the app's FloatingPopup, ArcGlyph the app's Glyph, and the list does
// not follow ArcLanguage. Arc's SelectToken values are the defaults of the parts and the literals of the theme. A mouse press
// on the trigger that opens the menu keeps the pointer (Avalonia captures it on press), so the select hands the moves and
// the release of that gesture to the list, which Arc's list had received itself. How much moves follows MotionPolicy
// (Yuri.Rider.Motion).
// A mouse press on the trigger that opens the menu keeps the pointer (Avalonia captures it on press), so the select hands
// the moves and the release of that gesture to the list, which Arc's list had received itself; as the list is scrolled
// to the chosen option when the menu opens, the pointer has to be over the list's viewport for a row under it to count
// (OptionUnderPointer), or a click on the trigger would pick the row that lies beyond the list's edge.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Yuri.Rider.Controls;

/// <summary>
/// Arc select: a compact choice field with a keyboard friendly menu (Radix Select semantics). The shown value rolls in the
/// direction of the list, the menu drops from the trigger, a highlight glides between options and the chosen option carries
/// a check. Use it for short, fixed lists such as regions, fonts or sort orders.
/// <para>
/// Options are the plain objects of <see cref="ItemsControl.ItemsSource" /> (or of the inline
/// <see cref="ItemsControl.Items" />): their label is what <see cref="TextSelector" /> returns for them, else their
/// <c>ToString()</c>, and <see cref="SelectingItemsControl.SelectedItem" /> is the chosen object.
/// </para>
/// <para>
/// Keyboard: Enter, Space and the arrows open; arrows, Home / End and PageUp / PageDown move the highlight; Enter or Space
/// picks; Escape closes without a change; typing jumps to the next matching option (and picks it directly while the menu is
/// closed).
/// </para>
/// </summary>
[TemplatePart(TriggerPart, typeof(Border))]
[TemplatePart(ValuePart, typeof(SelectValueRoll))]
[TemplatePart(PopupPart, typeof(FloatingPopup))]
[TemplatePart(SurfacePart, typeof(Border))]
[TemplatePart(ScrollPart, typeof(ScrollViewer))]
[TemplatePart(OptionsPart, typeof(SelectOptionView))]
[TemplatePart(ScrollUpPart, typeof(Border))]
[TemplatePart(ScrollDownPart, typeof(Border))]
[PseudoClasses(OpenPseudoClass, PlaceholderPseudoClass, PressedPseudoClass, GhostPseudoClass)]
public class Select : SelectingItemsControl, ISelectOptionHost
{
    /// <summary>The trigger: the box that shows the value and anchors the menu.</summary>
    public const string TriggerPart = "PART_Trigger";

    /// <summary>The value in the trigger, which rolls when the choice changes.</summary>
    public const string ValuePart = "PART_Value";

    /// <summary>The popup that shows the menu under the trigger.</summary>
    public const string PopupPart = "PART_Popup";

    /// <summary>The menu's raised panel (built in code on the first open).</summary>
    public const string SurfacePart = "PART_Surface";

    /// <summary>Scrolls a list longer than its maximum height (built in code).</summary>
    public const string ScrollPart = "PART_Scroll";

    /// <summary>The list of options (built in code).</summary>
    public const string OptionsPart = "PART_Options";

    /// <summary>The band above the list that scrolls it up while the pointer rests on it (built when needed).</summary>
    public const string ScrollUpPart = "PART_ScrollUp";

    /// <summary>The band below the list that scrolls it down while the pointer rests on it (built when needed).</summary>
    public const string ScrollDownPart = "PART_ScrollDown";

    /// <summary>The polite live region that announces the highlighted option.</summary>
    public const string AnnouncerPart = "PART_Announcer";

    /// <summary>The menu is open.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>Nothing is selected: the trigger shows the placeholder.</summary>
    public const string PlaceholderPseudoClass = ":placeholder";

    /// <summary>The trigger is pressed.</summary>
    public const string PressedPseudoClass = ":pressed";

    /// <summary>The trigger is a ghost: no border or fill at rest.</summary>
    public const string GhostPseudoClass = ":ghost";

    /// <summary>Height of a scroll button, the band above or below a list that has rows beyond it (Arc: 28 px).</summary>
    private const double ScrollButtonHeight = 28;

    /// <summary>The list's viewport is inset 2 px at the top and at the bottom (Arc: Radix).</summary>
    private static readonly Thickness ViewportPadding = new(0, 2);

    /// <summary>
    /// What the menu adds to the height of its list on each side: 6 px of padding, a 1 px border and the viewport's 2 px
    /// inset (Arc: 18 px).
    /// </summary>
    private const double MenuChromeHeight = 18;

    /// <summary>The indicator of the chosen option grows in this long after the menu opened (Radix: 40 ms).</summary>
    private static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(40);

    /// <summary>The scroll buttons scroll the list every this long while the pointer rests on them.</summary>
    private static readonly TimeSpan AutoScrollInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>Defines the <see cref="Placeholder" /> property.</summary>
    public static readonly StyledProperty<string?> PlaceholderProperty =
        AvaloniaProperty.Register<Select, string?>(nameof(Placeholder), "Select an option");

    /// <summary>Trigger height: Small 36, Medium 44 (the default), Large 50, as for the text fields.</summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<Select, ControlSize>(nameof(Size), ControlSize.Medium);

    /// <summary>
    /// Chrome of the trigger: Outline (the default, a bordered box) or Ghost (no border or fill at rest, a width that
    /// follows the content, the muted fill on hover, press and while open).
    /// </summary>
    public static readonly StyledProperty<FieldVariant> VariantProperty =
        AvaloniaProperty.Register<Select, FieldVariant>(nameof(Variant), FieldVariant.Outline);

    /// <summary>Whether the menu is open (two-way).</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<Select, bool>(nameof(IsOpen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>
    /// The narrowest the menu gets (default 0: no minimum beyond the field's own width). The menu is as wide as its widest
    /// option needs, never narrower than the field or this value, and never wider than <see cref="MenuMaxWidth" /> or the
    /// window.
    /// </summary>
    public static readonly StyledProperty<double> MenuMinWidthProperty =
        AvaloniaProperty.Register<Select, double>(nameof(MenuMinWidth), 0d);

    /// <summary>The widest the menu gets (default infinity: bounded only by the window). Options wider than this are cut.</summary>
    public static readonly StyledProperty<double> MenuMaxWidthProperty =
        AvaloniaProperty.Register<Select, double>(nameof(MenuMaxWidth), double.PositiveInfinity);

    /// <summary>Whether an option whose text is cut shows its full text in a tooltip on hover (default true).</summary>
    public static readonly StyledProperty<bool> ShowTrimmedOptionToolTipProperty =
        AvaloniaProperty.Register<Select, bool>(nameof(ShowTrimmedOptionToolTip), true);

    /// <summary>Tallest the menu gets before it scrolls (Arc: 320 px, or the room available).</summary>
    public static readonly StyledProperty<double> MaxDropDownHeightProperty =
        AvaloniaProperty.Register<Select, double>(nameof(MaxDropDownHeight), 320);

    /// <summary>Label of a data item: what the trigger and its row show for it (the AOT-safe way to a label).</summary>
    public static readonly StyledProperty<Func<object?, string?>?> TextSelectorProperty =
        AvaloniaProperty.Register<Select, Func<object?, string?>?>(nameof(TextSelector));

    /// <summary>Label of the selected option, or null while nothing is selected.</summary>
    public static readonly DirectProperty<Select, string?> SelectedTextProperty =
        AvaloniaProperty.RegisterDirect<Select, string?>(nameof(SelectedText), o => o.SelectedText);

    /// <inheritdoc cref="PlaceholderProperty" />
    public string? Placeholder
    {
        get => GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    /// <inheritdoc cref="SizeProperty" />
    public ControlSize Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <inheritdoc cref="VariantProperty" />
    public FieldVariant Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    /// <summary>Whether the menu is open (two-way).</summary>
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="MenuMinWidthProperty" />
    public double MenuMinWidth
    {
        get => GetValue(MenuMinWidthProperty);
        set => SetValue(MenuMinWidthProperty, value);
    }

    /// <inheritdoc cref="MenuMaxWidthProperty" />
    public double MenuMaxWidth
    {
        get => GetValue(MenuMaxWidthProperty);
        set => SetValue(MenuMaxWidthProperty, value);
    }

    /// <inheritdoc cref="ShowTrimmedOptionToolTipProperty" />
    public bool ShowTrimmedOptionToolTip
    {
        get => GetValue(ShowTrimmedOptionToolTipProperty);
        set => SetValue(ShowTrimmedOptionToolTipProperty, value);
    }

    /// <inheritdoc cref="MaxDropDownHeightProperty" />
    public double MaxDropDownHeight
    {
        get => GetValue(MaxDropDownHeightProperty);
        set => SetValue(MaxDropDownHeightProperty, value);
    }

    /// <inheritdoc cref="TextSelectorProperty" />
    public Func<object?, string?>? TextSelector
    {
        get => GetValue(TextSelectorProperty);
        set => SetValue(TextSelectorProperty, value);
    }

    /// <inheritdoc cref="SelectedTextProperty" />
    public string? SelectedText
    {
        get => _selectedText;
        private set => SetAndRaise(SelectedTextProperty, ref _selectedText, value);
    }

    private readonly SelectEntrySource _entries;

    private readonly List<int> _all = new();

    private readonly SelectTypeahead _typeahead = new(1000);

    private string? _selectedText;

    private Border? _trigger;

    private SelectValueRoll? _value;

    private FloatingPopup? _popup;

    private Border? _surface;

    private ScrollViewer? _scroll;

    private SelectOptionView? _options;

    private DockPanel? _menuDock;

    private Border? _scrollUp;

    private Border? _scrollDown;

    private TextBlock? _announcer;

    private IDisposable? _toolTipSubscription;

    private DispatcherTimer? _autoScroll;

    private int _autoScrollDirection;

    private int _lastIndex = -1;

    private int _lastOptionsVersion = -1;

    private bool _optionsDirty = true;

    private bool _pressedOnTrigger;

    private bool _openedByPress;

    private bool _entriesRefreshPosted;

    static Select()
    {
        // The unset value must stay -1 (nothing selected), not default(int), and a view model's error on the index reaches
        // the select as it does on SelectedItem.
        SelectedIndexProperty.OverrideMetadata<Select>(new DirectPropertyMetadata<int>(-1, enableDataValidation: true));
        FocusableProperty.OverrideDefaultValue<Select>(true);
        SelectionModeProperty.OverrideDefaultValue<Select>(SelectionMode.Single);
        // The select has its own typeahead (SelectTypeahead), so Avalonia's text search stays off.
        IsTextSearchEnabledProperty.OverrideDefaultValue<Select>(false);
    }

    /// <summary>Creates an empty select with nothing selected.</summary>
    public Select()
    {
        _entries = new SelectEntrySource(this, () => TextSelector);
        _entries.Changed += OnEntriesChanged;
    }

    /// <summary>Avalonia has no theme for a select of its own; this one has its own.</summary>
    protected override Type StyleKeyOverride => typeof(Select);

    /// <summary>The options the rows are drawn from.</summary>
    SelectEntrySource ISelectOptionHost.Entries => _entries;

    /// <summary>The trigger part (what a test measures).</summary>
    internal Border? Trigger => _trigger;

    /// <summary>The menu's panel, once the menu was built (what a test measures).</summary>
    internal Border? MenuSurface => _surface;

    /// <summary>Opens the menu with the selected option highlighted, or the first option when nothing is selected.</summary>
    public void Open() => SetCurrentValue(IsOpenProperty, true);

    /// <summary>Closes the menu without changing the value.</summary>
    public void Close() => SetCurrentValue(IsOpenProperty, false);

    /// <summary>
    /// Reads the option labels again and refreshes the shown value (and the open menu, if shown). Use it when labels
    /// depend on something that does not notify, such as the app's language.
    /// </summary>
    public void RefreshItems()
    {
        _entries.Invalidate();
        UpdateValue(animate: false);
    }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new SelectFieldAutomationPeer(this);

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_trigger is not null)
        {
            _trigger.PointerPressed -= OnTriggerPressed;
            _trigger.PointerMoved -= OnTriggerMoved;
            _trigger.PointerReleased -= OnTriggerReleased;
            _trigger.PointerCaptureLost -= OnTriggerCaptureLost;
            _trigger.SizeChanged -= OnTriggerSizeChanged;
        }

        if (_popup is not null)
        {
            // Another template brings another popup: the menu leaves this one before it moves.
            _popup.Opened -= OnPopupOpened;
            _popup.Closed -= OnPopupClosed;
            _popup.IsOpen = false;
            _popup.Child = null;
        }

        StopAutoScroll();
        _scroll?.ScrollChanged -= OnScrollChanged;
        _toolTipSubscription?.Dispose();
        _toolTipSubscription = null;
        _options?.Host = null;
        DetachScrollButtons();

        _trigger = e.NameScope.Find<Border>(TriggerPart);
        _value = e.NameScope.Find<SelectValueRoll>(ValuePart);
        _popup = e.NameScope.Find<FloatingPopup>(PopupPart);
        _announcer = e.NameScope.Find<TextBlock>(AnnouncerPart);

        if (_trigger is not null)
        {
            _trigger.PointerPressed += OnTriggerPressed;
            _trigger.PointerMoved += OnTriggerMoved;
            _trigger.PointerReleased += OnTriggerReleased;
            _trigger.PointerCaptureLost += OnTriggerCaptureLost;
            _trigger.SizeChanged += OnTriggerSizeChanged;
        }

        if (_popup is not null)
        {
            _popup.PlacementTarget = _trigger;
            _popup.OverlayInputPassThroughElement = _trigger;
            _popup.Opened += OnPopupOpened;
            _popup.Closed += OnPopupClosed;
            // The menu was built for the popup of an earlier template.
            if (_surface is not null)
            {
                _popup.Child = _surface;
            }
        }

        WireMenu();
        UpdateValue(animate: false);
        if (IsOpen)
        {
            OpenPopup();
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == VariantProperty)
        {
            PseudoClasses.Set(GhostPseudoClass, change.GetNewValue<FieldVariant>() == FieldVariant.Ghost);
        }
        else if (change.Property == IsOpenProperty)
        {
            var open = change.GetNewValue<bool>();
            PseudoClasses.Set(OpenPseudoClass, open);
            if (open)
            {
                OpenPopup();
            }
            else
            {
                ClosePopup();
            }

            (ControlAutomationPeer.FromElement(this) as SelectFieldAutomationPeer)?.RaiseExpandChanged(open);
        }
        else if (change.Property == SelectedIndexProperty)
        {
            UpdateValue(animate: true);
            _options?.InvalidateRows();
        }
        else if (change.Property == PlaceholderProperty)
        {
            UpdateValue(animate: false);
        }
        else if (change.Property == TextSelectorProperty)
        {
            _entries.Invalidate();
        }
        else if (change.Property == MaxDropDownHeightProperty)
        {
            UpdateScrollMaxHeight();
        }
        else if (change.Property == FontWeightProperty)
        {
            _options?.SetValue(SelectOptionView.LabelFontWeightProperty, FontWeight, BindingPriority.Template);
            UpdateSurfaceWidth();
        }
        else if (change.Property == MenuMinWidthProperty || change.Property == MenuMaxWidthProperty ||
                 change.Property == FontSizeProperty || change.Property == FontFamilyProperty)
        {
            UpdateSurfaceWidth();
        }
        else if (change.Property == IsEffectivelyEnabledProperty && !IsEffectivelyEnabled)
        {
            SetCurrentValue(IsOpenProperty, false);
        }
    }

    private void OnEntriesChanged(object? sender, EventArgs e)
    {
        _optionsDirty = true;
        if (IsOpen)
        {
            EnsureOptions();
        }

        // Coalesce: several entry changes before the queue drains need one refresh; the post is dropped when the
        // control leaves the tree (a pending closure would root it).
        if (_entriesRefreshPosted)
        {
            return;
        }

        _entriesRefreshPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _entriesRefreshPosted = false;
            UpdateValue(animate: false);
        }, DispatcherPriority.Background);
    }

    private void EnsureOptions(bool updateWidth = true)
    {
        if (_options is null || !_optionsDirty)
        {
            return;
        }

        _optionsDirty = false;
        var version = _entries.Version;
        if (version != _lastOptionsVersion || _options.OptionCount != _all.Count)
        {
            _lastOptionsVersion = version;
            _entries.Indices(_all);
            _options.SetOptions(_all);
        }

        if (updateWidth && IsOpen)
        {
            UpdateSurfaceWidth();
        }
    }

    private void UpdateValue(bool animate)
    {
        var index = SelectedIndex;
        var text = index < 0 ? null : _entries.TextAt(index);
        SelectedText = text;
        PseudoClasses.Set(PlaceholderPseudoClass, text is null);
        if (_value is not null)
        {
            // The value rolls in the direction of the list: a later option rises from below, an earlier one falls.
            var direction = index > _lastIndex ? 1 : -1;
            _value.Show(text ?? Placeholder ?? string.Empty, text is null, direction, animate: animate);
        }

        _lastIndex = index;
    }

    // ---------------------------------------------------------------- popup

    /// <summary>Builds the menu on the first open.</summary>
    private void EnsureMenu()
    {
        if (_options is not null || _popup is null)
        {
            return;
        }

        _options = SelectMenuParts.Options();
        _options.GlideHighlight = true;
        _scroll = new ScrollViewer
        {
            Name = ScrollPart,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            // No bar: the list scrolls by wheel, by keyboard and by its scroll buttons (Radix).
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Padding = ViewportPadding,
            Content = _options
        };
        _menuDock = new DockPanel { Children = { _scroll } };
        _surface = SelectMenuParts.Surface(_menuDock);
        _popup.Child = _surface;
        WireMenu();
    }

    private void WireMenu()
    {
        if (_scroll is not null)
        {
            _scroll.ScrollChanged -= OnScrollChanged;
            _scroll.ScrollChanged += OnScrollChanged;
            UpdateScrollMaxHeight();
        }

        if (_options is not null)
        {
            _options.Host = this;
            _toolTipSubscription?.Dispose();
            _toolTipSubscription = _options.Bind(SelectOptionView.ShowTrimmedToolTipProperty,
                this.GetObservable(ShowTrimmedOptionToolTipProperty));
            _options.SetValue(SelectOptionView.LabelFontWeightProperty, FontWeight, BindingPriority.Template);
            _optionsDirty = true;
        }

        AttachScrollButtons();
    }

    private void OpenPopup()
    {
        if (!IsEffectivelyEnabled || _popup is null)
        {
            if (!IsEffectivelyEnabled)
            {
                SetCurrentValue(IsOpenProperty, false);
            }

            return;
        }

        EnsureMenu();
        _typeahead.Reset();
        if (_entries.MarkDirtyIfDynamic())
        {
            var currentVersion = _entries.Version;
            if (currentVersion != _lastOptionsVersion)
            {
                _optionsDirty = true;
                UpdateValue(animate: false);
            }
        }

        EnsureOptions(updateWidth: false);
        UpdateSurfaceWidth();
        if (_popup.IsOpen)
        {
            return;
        }

        if (_options is not null)
        {
            // The selected option is highlighted; the first one when nothing is selected.
            _options.SetActive(SelectedIndex >= 0 ? SelectedIndex : FirstIndex(), animate: false);
        }

        _popup.IsOpen = true;
    }

    private void OnPopupOpened(object? sender, EventArgs e)
    {
        // The menu lays out after the popup host shows it; scroll and play the indicator once it has a size.
        Dispatcher.UIThread.Post(() =>
        {
            if (_options is null || !IsOpen)
            {
                return;
            }

            var active = _options.ActiveOption;
            if (active >= 0)
            {
                _options.SetActive(active, animate: false);
                _options.ScrollIntoView(active);
            }

            if (SelectedIndex >= 0)
            {
                // Radix mounts the item indicator with the menu: it grows in from 0.6 after 40ms.
                _options.PlayCheck(SelectedIndex, on: true, fromZero: true, delay: CheckDelay);
            }

            UpdateScrollButtons();
        }, DispatcherPriority.Loaded);
    }

    private void ClosePopup()
    {
        StopAutoScroll();
        if (_popup is { IsOpen: true })
        {
            _popup.IsOpen = false;
        }

        _options?.SetActive(-1, animate: false);
        _typeahead.Reset();
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        if (IsOpen)
        {
            SetCurrentValue(IsOpenProperty, false);
        }
    }

    private void OnTriggerSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateSurfaceWidth();

    private void UpdateSurfaceWidth()
    {
        if (_surface is not null && _trigger is not null && _trigger.Bounds.Width > 0)
        {
            // At least as wide as the trigger (Radix), wider for the widest option, within MenuMaxWidth and the window.
            var content = _options is null ? 0 : _options.MeasureContentWidth(this, SelectMenuSizing.MeasuredOptions) +
                                                 SelectMenuSizing.Chrome(_surface, _scroll);
            _surface.Width = SelectMenuSizing.Resolve(_trigger.Bounds.Width, MenuMinWidth, MenuMaxWidth, content,
                SelectMenuSizing.Available(this));
        }
    }

    private void UpdateScrollMaxHeight()
    {
        if (_scroll is not null)
        {
            // What the surface adds around the list is not part of the list's height.
            _scroll.MaxHeight = Math.Max(0, MaxDropDownHeight - MenuChromeHeight);
        }
    }

    // ---------------------------------------------------------------- pointer

    private void OnTriggerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsEffectivelyEnabled || !e.GetCurrentPoint(_trigger).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus(NavigationMethod.Pointer);
        PseudoClasses.Set(PressedPseudoClass, true);
        _pressedOnTrigger = true;
        e.Handled = true;
        // Radix opens on pointer down for a mouse (so press, drag and release picks); touch waits for the release.
        if (e.Pointer.Type == PointerType.Mouse)
        {
            var wasOpen = IsOpen;
            SetCurrentValue(IsOpenProperty, !IsOpen);
            _pressedOnTrigger = false;
            _openedByPress = !wasOpen && IsOpen;
        }
    }

    private void OnTriggerMoved(object? sender, PointerEventArgs e)
    {
        if (!_openedByPress || !IsOpen || _options is null)
        {
            return;
        }

        // The press that opened the menu still holds the pointer: the row under it takes the highlight.
        var position = OptionUnderPointer(e);
        if (position != _options.ActiveOption)
        {
            _options.SetActive(position, animate: true);
        }
    }

    private void OnTriggerReleased(object? sender, PointerReleasedEventArgs e)
    {
        PseudoClasses.Set(PressedPseudoClass, false);
        var picking = _openedByPress;
        _openedByPress = false;
        if (picking)
        {
            // ...and its release picks the option under the pointer.
            if (IsOpen && _options is not null)
            {
                var position = OptionUnderPointer(e);
                if (position >= 0)
                {
                    Commit(position);
                }
            }

            return;
        }

        if (_pressedOnTrigger && _trigger is not null && new Rect(_trigger.Bounds.Size).Contains(e.GetPosition(_trigger)))
        {
            SetCurrentValue(IsOpenProperty, !IsOpen);
        }

        _pressedOnTrigger = false;
    }

    private void OnTriggerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        PseudoClasses.Set(PressedPseudoClass, false);
        _pressedOnTrigger = false;
        _openedByPress = false;
    }

    /// <summary>
    /// The option the pointer of the press that opened the menu is over, or -1. The list is scrolled to the chosen
    /// option when it opens, so a place in its content can lie under the trigger while its row is out of view: the
    /// pointer has to be over what the list shows (its viewport) for the row under it to count. Arc's list gets the
    /// press and the release itself, which keeps them inside it; here they are handed on by the trigger.
    /// </summary>
    private int OptionUnderPointer(PointerEventArgs e)
    {
        if (_options is null)
        {
            return -1;
        }

        if (_scroll is not null && !new Rect(_scroll.Bounds.Size).Contains(e.GetPosition(_scroll)))
        {
            return -1;
        }

        return _options.PositionAt(e.GetPosition(_options));
    }

    // ---------------------------------------------------------------- keyboard

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Handled || !IsEffectivelyEnabled)
        {
            base.OnKeyDown(e);
            return;
        }

        if (!IsOpen)
        {
            switch (e.Key)
            {
                case Key.Space when _typeahead.IsTyping:
                    break;
                case Key.Enter:
                case Key.Space:
                case Key.Down:
                case Key.Up:
                    e.Handled = true;
                    Open();
                    return;
            }

            base.OnKeyDown(e);
            return;
        }

        var active = _options?.ActiveOption ?? -1;
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
                return;
            case Key.Tab:
                // Not handled: focus moves on as usual.
                Close();
                return;
            case Key.Space when _typeahead.IsTyping:
                break;
            case Key.Enter:
            case Key.Space:
                e.Handled = true;
                if (active >= 0)
                {
                    Commit(active);
                }
                else
                {
                    Close();
                }

                return;
            case Key.Down:
                // Radix select does not loop: the highlight stops at either end.
                e.Handled = true;
                MoveActive(active < 0 ? FirstIndex() : NextIndex(active, 1));
                return;
            case Key.Up:
                e.Handled = true;
                MoveActive(active < 0 ? LastIndex() : NextIndex(active, -1));
                return;
            case Key.Home:
                e.Handled = true;
                MoveActive(FirstIndex());
                return;
            case Key.End:
                e.Handled = true;
                MoveActive(LastIndex());
                return;
            case Key.PageDown:
                e.Handled = true;
                MoveActive(ClampIndex(Math.Min(_all.Count - 1, Math.Max(active, 0) + 8)));
                return;
            case Key.PageUp:
                e.Handled = true;
                MoveActive(ClampIndex(Math.Max(0, active - 8)));
                return;
        }

        base.OnKeyDown(e);
    }

    /// <inheritdoc />
    protected override void OnTextInput(TextInputEventArgs e)
    {
        if (e.Handled || !IsEffectivelyEnabled || string.IsNullOrEmpty(e.Text))
        {
            base.OnTextInput(e);
            return;
        }

        if (e.Text == " " && !_typeahead.IsTyping)
        {
            // Space selects; only a search that is being typed takes it.
            base.OnTextInput(e);
            return;
        }

        e.Handled = true;
        var count = _entries.Count;
        if (IsOpen)
        {
            var current = _options?.ActiveOption ?? -1;
            var next = _typeahead.Next(e.Text, current, count, _entries.TextAt);
            if (next >= 0)
            {
                MoveActive(next);
            }

            return;
        }

        // Radix: typing on a closed trigger picks the match without opening the menu.
        var match = _typeahead.Next(e.Text, SelectedIndex, count, _entries.TextAt);
        if (match >= 0)
        {
            SetCurrentValue(SelectedIndexProperty, match);
        }
    }

    private void MoveActive(int position)
    {
        if (_options is null || position < 0)
        {
            return;
        }

        _options.SetActive(position, animate: true);
        _options.ScrollIntoView(position);
        // Focus stays on the trigger, so the highlighted option is announced (Radix focuses the item instead).
        if (_announcer is not null)
        {
            _announcer.Text = SelectOptionView.Describe(_entries, _options.EntryAt(position), position, _all.Count);
        }
    }

    private int FirstIndex() => ClampIndex(0);

    private int LastIndex() => ClampIndex(_all.Count - 1);

    private int ClampIndex(int index)
    {
        var count = _all.Count;
        return count > 0 ? Math.Clamp(index, 0, count - 1) : -1;
    }

    private int NextIndex(int from, int step) => ClampIndex(from + step);

    private void Commit(int position)
    {
        var entry = _options?.EntryAt(position) ?? -1;
        if (entry < 0)
        {
            return;
        }

        SetCurrentValue(SelectedIndexProperty, entry);
        Close();
        Focus(NavigationMethod.Pointer);
    }

    // ---------------------------------------------------------------- ISelectOptionHost

    bool ISelectOptionHost.IsEntrySelected(int entryIndex) => entryIndex == SelectedIndex;

    void ISelectOptionHost.OnOptionHovered(int position) => _options?.SetActive(position, animate: true);

    void ISelectOptionHost.OnOptionInvoked(int position) => Commit(position);

    void ISelectOptionHost.OnOptionsPointerExited()
    {
        // Radix clears the highlight when the pointer leaves the items.
        if (IsOpen)
        {
            _options?.SetActive(-1, animate: true);
        }
    }

    // ---------------------------------------------------------------- Radix scroll buttons

    private void AttachScrollButtons()
    {
        AttachScrollButton(_scrollUp);
        AttachScrollButton(_scrollDown);
    }

    private void AttachScrollButton(Border? button)
    {
        if (button is not null)
        {
            button.PointerEntered += OnScrollButtonEntered;
            button.PointerExited += OnScrollButtonExited;
        }
    }

    private void DetachScrollButtons()
    {
        DetachScrollButton(_scrollUp);
        DetachScrollButton(_scrollDown);
    }

    private void DetachScrollButton(Border? button)
    {
        if (button is not null)
        {
            button.PointerEntered -= OnScrollButtonEntered;
            button.PointerExited -= OnScrollButtonExited;
        }
    }

    /// <summary>A scroll button, built the first time the list can scroll that way (most lists never do).</summary>
    private Border? CreateScrollButton(bool up)
    {
        if (_menuDock is null || _scroll is null)
        {
            return null;
        }

        var button = new Border
        {
            Name = up ? ScrollUpPart : ScrollDownPart,
            IsVisible = false,
            Height = ScrollButtonHeight,
            Background = Brushes.Transparent,
            Child = SelectMenuParts.CreateGlyph(up ? SelectMenuParts.ChevronUp : Icons.ChevronDown)
        };
        DockPanel.SetDock(button, up ? Dock.Top : Dock.Bottom);
        // Before the list in the panel, so the list takes the room that is left.
        _menuDock.Children.Insert(_menuDock.Children.IndexOf(_scroll), button);
        AttachScrollButton(button);
        return button;
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e) => UpdateScrollButtons();

    private void UpdateScrollButtons()
    {
        if (_scroll is null)
        {
            return;
        }

        var offset = _scroll.Offset.Y;
        var max = Math.Max(0, _scroll.Extent.Height - _scroll.Viewport.Height);
        var showUp = offset > 0.5;
        var showDown = max - offset > 0.5;
        if (showUp)
        {
            _scrollUp ??= CreateScrollButton(up: true);
        }

        if (showDown)
        {
            _scrollDown ??= CreateScrollButton(up: false);
        }

        if (_scrollUp is not null)
        {
            _scrollUp.IsVisible = showUp;
        }

        if (_scrollDown is not null)
        {
            _scrollDown.IsVisible = showDown;
        }

        if ((_autoScrollDirection < 0 && offset <= 0.5) || (_autoScrollDirection > 0 && max - offset <= 0.5))
        {
            StopAutoScroll();
        }
    }

    private void OnScrollButtonEntered(object? sender, PointerEventArgs e)
    {
        _autoScrollDirection = ReferenceEquals(sender, _scrollUp) ? -1 : 1;
        _autoScroll ??= new DispatcherTimer(AutoScrollInterval, DispatcherPriority.Normal, (_, _) => StepAutoScroll());
        _autoScroll.Start();
    }

    private void OnScrollButtonExited(object? sender, PointerEventArgs e) => StopAutoScroll();

    private void StepAutoScroll()
    {
        if (_scroll is null || _autoScrollDirection == 0)
        {
            StopAutoScroll();
            return;
        }

        var step = (_options?.RowHeight ?? 36) * _autoScrollDirection;
        _scroll.Offset = new Vector(_scroll.Offset.X, Math.Max(0, _scroll.Offset.Y + step));
    }

    private void StopAutoScroll()
    {
        _autoScrollDirection = 0;
        _autoScroll?.Stop();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // Drop any pending refresh so it neither roots the control nor blocks a later attach.
        _entriesRefreshPosted = false;
        StopAutoScroll();
        SetCurrentValue(IsOpenProperty, false);
    }

    /// <inheritdoc />
    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        PseudoClasses.Set(PressedPseudoClass, false);
    }
}
