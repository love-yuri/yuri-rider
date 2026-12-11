// Ported from TKCode.Arc (src/TKCode.Arc/Menus/DropdownMenu/DropdownMenu.cs), MIT license. Differences from upstream: the
// built-in trigger is the app's ArcButton with a plain label (Arc's label rises in from a blur while the trigger's width
// springs: that label slot is not here), its Variant and Size are the dropdown's own properties (Arc adds them from
// its Select and Field), a menu of this app sets its own automation name (Arc's is the fixed word "Actions"), and a
// custom trigger gets the menu-open class while its menu is open.

using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Metadata;
using AvaloniaButton = Avalonia.Controls.Button;

namespace Yuri.Rider.Controls;

/// <summary>
/// A focused list of actions anchored to a labelled trigger (Arc's dropdown menu). The trigger shows an optional icon,
/// the <see cref="Label" /> and a chevron that turns while the menu is open. The menu grows from the trigger's edge on
/// Arc's 580 ms CSS spring with a 160 ms fade, one shared highlight goes to the row under the pointer and to the keyboard
/// position, and rows fade in with a short stagger.
/// <para>
/// Rows are declared inline (<c>&lt;controls:MenuEntry Header="Rename" /&gt;</c>) or supplied with
/// <see cref="ItemsSource" />. Replace the built-in trigger with <see cref="Trigger" /> (any control; buttons toggle the
/// menu on click, and while the menu is open the trigger carries the <see cref="TriggerOpenClass" /> class for its open
/// look). Enter, Space or ArrowDown on the trigger open the menu on its first row; Escape closes it and returns
/// focus to the trigger.
/// </para>
/// <para>
/// Rows with child rows open submenus (nest <see cref="MenuEntry" /> elements, or set <see cref="ChildrenSelector" /> for
/// <see cref="ItemsSource" /> data); <see cref="ItemClicked" /> reports rows of every level.
/// </para>
/// </summary>
[TemplatePart(TriggerPart, typeof(ArcButton))]
[TemplatePart(TriggerPresenterPart, typeof(ContentPresenter))]
[PseudoClasses(OpenPseudoClass, CustomTriggerPseudoClass, GhostPseudoClass)]
public class DropdownMenu : TemplatedControl
{
    /// <summary>The built-in trigger button.</summary>
    public const string TriggerPart = "PART_Trigger";

    /// <summary>Shows the custom <see cref="Trigger" /> in place of the built-in one.</summary>
    public const string TriggerPresenterPart = "PART_TriggerPresenter";

    /// <summary>The menu is open.</summary>
    public const string OpenPseudoClass = ":open";

    /// <summary>A custom <see cref="Trigger" /> replaces the built-in button.</summary>
    public const string CustomTriggerPseudoClass = ":custom-trigger";

    /// <summary>The built-in trigger is a ghost button.</summary>
    public const string GhostPseudoClass = ":ghost";

    /// <summary>
    /// On a custom <see cref="Trigger" /> while its menu is open, so its theme can hold the open look (the built-in
    /// trigger gets its from the dropdown's <see cref="OpenPseudoClass" />). A class and not a pseudo-class: Avalonia
    /// lets only a control set its own pseudo-classes.
    /// </summary>
    public const string TriggerOpenClass = "menu-open";

    /// <summary>
    /// Turns any control into a dropdown trigger for a <see cref="MenuSurface" />: clicks (buttons) or taps toggle the
    /// menu, Enter / Space / ArrowDown open it on the first row, ArrowUp on the last, Escape returns focus to the
    /// control, and Arc buttons stop press-scaling while they anchor the menu. Used by row "more" buttons:
    /// <c>&lt;Button controls:DropdownMenu.Menu="{StaticResource RowMenu}" /&gt;</c>.
    /// </summary>
    public static readonly AttachedProperty<MenuSurface?> MenuProperty =
        AvaloniaProperty.RegisterAttached<DropdownMenu, Control, MenuSurface?>("Menu");

    /// <summary>Trigger text. Arc's is required and reads "Actions" by default.</summary>
    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<DropdownMenu, string?>(nameof(Label), "Actions");

    /// <summary>Leading icon of the built-in trigger (a 24 × 24 Lucide geometry).</summary>
    public static readonly StyledProperty<Geometry?> IconProperty =
        AvaloniaProperty.Register<DropdownMenu, Geometry?>(nameof(Icon));

    /// <summary>Custom trigger content that replaces the built-in button (the menu anchors to it).</summary>
    public static readonly StyledProperty<object?> TriggerProperty =
        AvaloniaProperty.Register<DropdownMenu, object?>(nameof(Trigger));

    /// <summary>
    /// Chrome of the built-in trigger button: Outline (the default) keeps the bordered secondary look, Ghost gives it no
    /// border or fill at rest. A custom <see cref="Trigger" /> is not affected.
    /// </summary>
    public static readonly StyledProperty<FieldVariant> VariantProperty =
        AvaloniaProperty.Register<DropdownMenu, FieldVariant>(nameof(Variant), FieldVariant.Outline);

    /// <summary>
    /// Size of the built-in trigger button. The default is <see cref="ControlSize.Small" /> (most controls default to
    /// Medium), as the trigger always was; set Medium or Large for a taller trigger. A custom <see cref="Trigger" /> is
    /// not affected.
    /// </summary>
    public static readonly StyledProperty<ControlSize> SizeProperty =
        AvaloniaProperty.Register<DropdownMenu, ControlSize>(nameof(Size), ControlSize.Small);

    /// <summary>Whether the menu is open (two-way).</summary>
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<DropdownMenu, bool>(nameof(IsOpen), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Edge of the trigger the menu opens from: Bottom (the default), Top, Left or Right.</summary>
    public static readonly StyledProperty<MenuSide> SideProperty =
        AvaloniaProperty.Register<DropdownMenu, MenuSide>(nameof(Side), MenuSide.Bottom);

    /// <summary>Menu alignment against the trigger (Arc: End).</summary>
    public static readonly StyledProperty<MenuAlignment> AlignmentProperty =
        AvaloniaProperty.Register<DropdownMenu, MenuAlignment>(nameof(Alignment), MenuAlignment.End);

    /// <summary>
    /// Maximum height of the menu; longer menus scroll. NaN (the default) uses the theme's 384 px. The menu never grows
    /// past the room the window leaves beside the trigger, whatever this is set to.
    /// </summary>
    public static readonly StyledProperty<double> MaxDropDownHeightProperty =
        AvaloniaProperty.Register<DropdownMenu, double>(nameof(MaxDropDownHeight), double.NaN);

    /// <summary>Data items shown as one row each; <see cref="ItemTemplate" /> renders them when it is set.</summary>
    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<DropdownMenu, IEnumerable?>(nameof(ItemsSource));

    /// <summary>Template that renders each <see cref="ItemsSource" /> item as a row.</summary>
    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<DropdownMenu, IDataTemplate?>(nameof(ItemTemplate));

    /// <summary>
    /// Children of an <see cref="ItemsSource" /> item: a non-empty result makes its row open a submenu of those children
    /// (applied at every level).
    /// </summary>
    public static readonly StyledProperty<Func<object, IEnumerable?>?> ChildrenSelectorProperty =
        AvaloniaProperty.Register<DropdownMenu, Func<object, IEnumerable?>?>(nameof(ChildrenSelector));

    /// <summary>Raised when a row is activated.</summary>
    public static readonly RoutedEvent<MenuEntryClickedEventArgs> ItemClickedEvent =
        RoutedEvent.Register<DropdownMenu, MenuEntryClickedEventArgs>(nameof(ItemClicked), RoutingStrategies.Bubble);

    /// <summary>Raised when the menu opens.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> OpenedEvent =
        RoutedEvent.Register<DropdownMenu, RoutedEventArgs>(nameof(Opened), RoutingStrategies.Direct);

    /// <summary>Raised when the menu closes.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> ClosedEvent =
        RoutedEvent.Register<DropdownMenu, RoutedEventArgs>(nameof(Closed), RoutingStrategies.Direct);

    /// <summary>The menu a <see cref="MenuProperty" /> attaches to <paramref name="element" />.</summary>
    public static MenuSurface? GetMenu(Control element) => element.GetValue(MenuProperty);

    /// <summary>Attaches <paramref name="value" /> to <paramref name="element" /> as its dropdown menu.</summary>
    public static void SetMenu(Control element, MenuSurface? value) => element.SetValue(MenuProperty, value);

    /// <inheritdoc cref="LabelProperty" />
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <inheritdoc cref="IconProperty" />
    public Geometry? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <inheritdoc cref="TriggerProperty" />
    public object? Trigger
    {
        get => GetValue(TriggerProperty);
        set => SetValue(TriggerProperty, value);
    }

    /// <inheritdoc cref="VariantProperty" />
    public FieldVariant Variant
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

    /// <inheritdoc cref="IsOpenProperty" />
    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <inheritdoc cref="SideProperty" />
    public MenuSide Side
    {
        get => GetValue(SideProperty);
        set => SetValue(SideProperty, value);
    }

    /// <inheritdoc cref="AlignmentProperty" />
    public MenuAlignment Alignment
    {
        get => GetValue(AlignmentProperty);
        set => SetValue(AlignmentProperty, value);
    }

    /// <inheritdoc cref="MaxDropDownHeightProperty" />
    public double MaxDropDownHeight
    {
        get => GetValue(MaxDropDownHeightProperty);
        set => SetValue(MaxDropDownHeightProperty, value);
    }

    /// <inheritdoc cref="ItemsSourceProperty" />
    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    /// <inheritdoc cref="ItemTemplateProperty" />
    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    /// <inheritdoc cref="ChildrenSelectorProperty" />
    public Func<object, IEnumerable?>? ChildrenSelector
    {
        get => GetValue(ChildrenSelectorProperty);
        set => SetValue(ChildrenSelectorProperty, value);
    }

    /// <summary>Inline rows (<see cref="MenuEntry" /> and <see cref="MenuEntrySeparator" />).</summary>
    [Content]
    public ItemCollection Items => Menu.Items;

    /// <summary>The menu surface (for settings Arc keeps on the dropdown, such as <see cref="MenuSurface.AnchorGap" />).</summary>
    public MenuSurface Menu { get; }

    /// <summary>Raised when a row is activated.</summary>
    public event EventHandler<MenuEntryClickedEventArgs>? ItemClicked
    {
        add => AddHandler(ItemClickedEvent, value);
        remove => RemoveHandler(ItemClickedEvent, value);
    }

    /// <summary>Raised when the menu opens.</summary>
    public event EventHandler<RoutedEventArgs>? Opened
    {
        add => AddHandler(OpenedEvent, value);
        remove => RemoveHandler(OpenedEvent, value);
    }

    /// <summary>Raised when the menu closes.</summary>
    public event EventHandler<RoutedEventArgs>? Closed
    {
        add => AddHandler(ClosedEvent, value);
        remove => RemoveHandler(ClosedEvent, value);
    }

    private ArcButton? _trigger;
    private ContentPresenter? _triggerPresenter;
    private Control? _customTrigger;

    private static readonly AttachedProperty<DropdownMenuAttachment?> AttachmentProperty =
        AvaloniaProperty.RegisterAttached<DropdownMenu, Control, DropdownMenuAttachment?>("Attachment");

    static DropdownMenu()
    {
        MenuProperty.Changed.AddClassHandler<Control>(OnAttachedMenuChanged);
    }

    private static void OnAttachedMenuChanged(Control trigger, AvaloniaPropertyChangedEventArgs e)
    {
        trigger.GetValue(AttachmentProperty)?.Dispose();
        trigger.ClearValue(AttachmentProperty);
        if (trigger is not DropdownMenu && e.NewValue is MenuSurface surface)
        {
            trigger.SetValue(AttachmentProperty, new DropdownMenuAttachment(trigger, surface));
        }
    }

    /// <summary>Creates a dropdown menu with a "Actions" trigger and an empty menu.</summary>
    public DropdownMenu()
    {
        Menu = new MenuSurface { Variant = MenuSurfaceVariant.Dropdown, Alignment = MenuAlignment.End, AnchorGap = 6 };
        Menu.ItemClicked += OnMenuItemClicked;
        Menu.Opened += (_, _) => RaiseEvent(new RoutedEventArgs(OpenedEvent, this));
        Menu.Closed += (_, _) => RaiseEvent(new RoutedEventArgs(ClosedEvent, this));
        Menu.PropertyChanged += OnMenuPropertyChanged;
    }

    /// <summary>The control the menu is anchored to (the built-in trigger or the custom <see cref="Trigger" />).</summary>
    public Control? Anchor => _customTrigger ?? _trigger;

    /// <summary>Opens the menu; with <paramref name="focusFirst" /> the highlight starts on the first row.</summary>
    public void Open(bool focusFirst = false)
    {
        if (Anchor is { } anchor)
        {
            Menu.Open(anchor, focusFirst ? MenuOpenFocus.First : MenuOpenFocus.Surface);
        }
        else
        {
            SetCurrentValue(IsOpenProperty, true);
        }
    }

    /// <summary>Closes the menu (focus returns to the trigger when it was inside the menu).</summary>
    public void Close() => Menu.Close(returnFocus: false);

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_trigger is not null)
        {
            SetMenu(_trigger, null);
        }
        _triggerPresenter?.PropertyChanged -= OnTriggerPresenterPropertyChanged;
        _trigger = e.NameScope.Find<ArcButton>(TriggerPart);
        _triggerPresenter = e.NameScope.Find<ContentPresenter>(TriggerPresenterPart);
        if (_trigger is not null)
        {
            SetMenu(_trigger, Menu);
            ApplyTriggerVariant();
        }
        _triggerPresenter?.PropertyChanged += OnTriggerPresenterPropertyChanged;
        AttachCustomTrigger(_triggerPresenter?.Child);
    }

    /// <inheritdoc />
    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        // A menu that starts open does not steal focus.
        if (IsOpen && !Menu.IsOpen && Anchor is { } anchor)
        {
            Menu.Open(anchor, MenuOpenFocus.None);
        }
    }

    private void ApplyTriggerVariant()
    {
        // The built-in trigger is a template part, so its variant is synced here: a style setter would lose to the
        // template's value.
        if (_trigger is { } button)
        {
            button.Variant = Variant == FieldVariant.Ghost ? ButtonVariant.Ghost : ButtonVariant.Secondary;
        }
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == VariantProperty)
        {
            PseudoClasses.Set(GhostPseudoClass, change.GetNewValue<FieldVariant>() == FieldVariant.Ghost);
            ApplyTriggerVariant();
        }
        else if (change.Property == IsOpenProperty)
        {
            var open = change.GetNewValue<bool>();
            PseudoClasses.Set(OpenPseudoClass, open);
            if (_customTrigger is { } customTrigger)
            {
                customTrigger.Classes.Set(TriggerOpenClass, open);
            }
            if (open && !Menu.IsOpen)
            {
                if (Anchor is { } anchor && TopLevel.GetTopLevel(anchor) is not null)
                {
                    Menu.Open(anchor);
                }
            }
            else if (!open && Menu.IsOpen)
            {
                Menu.Close(returnFocus: false);
            }
        }
        else if (change.Property == ItemsSourceProperty)
        {
            Menu.ItemsSource = change.GetNewValue<IEnumerable?>();
        }
        else if (change.Property == ItemTemplateProperty)
        {
            Menu.ItemTemplate = change.GetNewValue<IDataTemplate?>();
        }
        else if (change.Property == ChildrenSelectorProperty)
        {
            Menu.ChildrenSelector = change.GetNewValue<Func<object, IEnumerable?>?>();
        }
        else if (change.Property == MaxDropDownHeightProperty)
        {
            var height = change.GetNewValue<double>();
            if (double.IsNaN(height))
            {
                Menu.ClearValue(MaxHeightProperty);
            }
            else
            {
                Menu.MaxHeight = height;
            }
        }
        else if (change.Property == SideProperty)
        {
            Menu.Side = change.GetNewValue<MenuSide>();
        }
        else if (change.Property == AlignmentProperty)
        {
            Menu.Alignment = change.GetNewValue<MenuAlignment>();
        }
        else if (change.Property == TriggerProperty)
        {
            PseudoClasses.Set(CustomTriggerPseudoClass, change.NewValue is not null);
        }
    }

    private void OnTriggerPresenterPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ContentPresenter.ChildProperty)
        {
            AttachCustomTrigger(e.GetNewValue<Control?>());
        }
    }

    private void AttachCustomTrigger(Control? trigger)
    {
        var next = Trigger is null ? null : trigger;
        if (ReferenceEquals(next, _customTrigger))
        {
            return;
        }
        if (_customTrigger is not null)
        {
            SetMenu(_customTrigger, null);
        }
        _customTrigger = next;
        if (_customTrigger is not null)
        {
            // Clicks toggle, keys open on a row, and Arc buttons stop press-scaling while they anchor the menu.
            SetMenu(_customTrigger, Menu);
            _customTrigger.Classes.Set(TriggerOpenClass, Menu.IsOpen);
        }
    }

    private void OnMenuPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == MenuSurface.IsOpenProperty)
        {
            SetCurrentValue(IsOpenProperty, e.GetNewValue<bool>());
        }
    }

    private void OnMenuItemClicked(object? sender, MenuEntryClickedEventArgs e)
    {
        RaiseEvent(new MenuEntryClickedEventArgs(ItemClickedEvent, e.Entry, e.Item));
    }

    /// <summary>Trigger wiring of <see cref="MenuProperty" /> on an arbitrary control.</summary>
    private sealed class DropdownMenuAttachment : IDisposable
    {
        private readonly Control _trigger;
        private readonly MenuSurface _surface;
        private bool _keyboardActivation;

        public DropdownMenuAttachment(Control trigger, MenuSurface surface)
        {
            _trigger = trigger;
            _surface = surface;
            if (trigger is ArcButton arcButton)
            {
                arcButton.IsPressScaleEnabled = false;
            }
            if (trigger is AvaloniaButton button)
            {
                button.Click += OnClick;
            }
            else
            {
                trigger.AddHandler(TappedEvent, OnTapped);
            }
            trigger.AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            trigger.DetachedFromVisualTree += OnDetached;
        }

        private void OnClick(object? sender, RoutedEventArgs e)
        {
            var focus = _keyboardActivation ? MenuOpenFocus.First : MenuOpenFocus.Surface;
            _keyboardActivation = false;
            _surface.Toggle(_trigger, focus);
        }

        private void OnTapped(object? sender, TappedEventArgs e) => _surface.Toggle(_trigger);

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Down:
                case Key.Up:
                    e.Handled = true;
                    if (!_surface.IsOpen)
                    {
                        _surface.Open(_trigger, e.Key == Key.Down ? MenuOpenFocus.First : MenuOpenFocus.Last);
                    }
                    break;
                case Key.Enter:
                case Key.Space:
                    _keyboardActivation = true;
                    if (_trigger is not AvaloniaButton)
                    {
                        e.Handled = true;
                        _surface.Toggle(_trigger, MenuOpenFocus.First);
                    }
                    break;
            }
        }

        private void OnDetached(object? sender, VisualTreeAttachmentEventArgs e) => _surface.Close(returnFocus: false);

        /// <inheritdoc />
        public void Dispose()
        {
            _surface.Close(returnFocus: false);
            if (_trigger is AvaloniaButton button)
            {
                button.Click -= OnClick;
            }
            else
            {
                _trigger.RemoveHandler(TappedEvent, OnTapped);
            }
            _trigger.RemoveHandler(KeyDownEvent, OnKeyDown);
            _trigger.DetachedFromVisualTree -= OnDetached;
        }
    }
}
