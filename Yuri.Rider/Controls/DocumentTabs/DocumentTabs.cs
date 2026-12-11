// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/Tabs/Tabs.cs), MIT license.
// Differences from upstream: only the list of the Card variant, which is what the editor's open documents need (Arc's
// other parts are not here: the Pill variant, the panels under the tabs, the add button and the manual activation mode);
// the scroll buttons are in the template, the list scrolls on the app's motion library (Controls/Motion), the look
// comes from the app's brushes through the theme, and the strip says whether the person walks it with the arrow keys
// (KeepsKeyboardFocus), for what shows the chosen document.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;
using System.Windows.Input;
using Yuri.Rider.Motion;
using AvaloniaButton = Avalonia.Controls.Button;

namespace Yuri.Rider.Controls;

/// <summary>
/// The tabs of the editor's open documents, as Arc's tabs in their browser-like look: cards on a muted strip, with the
/// selected one a card that glides along the strip's baseline and is open at the bottom, so it runs into the editor under
/// it. A long list scrolls sideways, with soft edges and scroll buttons at its ends, and the selected tab is always
/// scrolled into view. Arrow keys move through the tabs and select the one they reach.
/// <para>
/// Items are <see cref="DocumentTab"/> containers generated from <see cref="ItemsControl.ItemsSource"/>;
/// <see cref="ItemsControl.ItemTemplate"/> renders the label.
/// </para>
/// <para>
/// Tabs can be closable (<see cref="DocumentTab.IsClosable"/> or <see cref="AreTabsClosable"/>): closing raises
/// <see cref="TabCloseRequested"/> and the app removes the item; when the selected tab is removed the selection moves to
/// the next tab, or to the previous one at the end.
/// </para>
/// </summary>
[TemplatePart(ListViewportPart, typeof(ScrollViewer))]
[TemplatePart(ListPanelPart, typeof(TabListPanel))]
[TemplatePart(SelectionCardPart, typeof(GlidingIndicator))]
[TemplatePart(ScrollLeftPart, typeof(AvaloniaButton))]
[TemplatePart(ScrollRightPart, typeof(AvaloniaButton))]
[PseudoClasses(OverflowPseudoClass, ScrolledStartPseudoClass, ScrolledEndPseudoClass)]
public partial class DocumentTabs : SelectingItemsControl
{
    /// <summary>The scroll area the tabs scroll in.</summary>
    public const string ListViewportPart = "PART_ListViewport";
    /// <summary>The panel that hosts the gliding card and the tabs.</summary>
    public const string ListPanelPart = "PART_ListPanel";
    /// <summary>The selected tab's card, gliding along the strip.</summary>
    public const string SelectionCardPart = "PART_SelectionCard";
    /// <summary>The scroll button at the left end of the list.</summary>
    public const string ScrollLeftPart = "PART_ScrollLeft";
    /// <summary>The scroll button at the right end of the list.</summary>
    public const string ScrollRightPart = "PART_ScrollRight";

    /// <summary>Set while the tab list is wider than its frame.</summary>
    public const string OverflowPseudoClass = ":overflow";

    /// <summary>Set while there are tabs hidden before the visible part of the list.</summary>
    public const string ScrolledStartPseudoClass = ":scrolled-start";

    /// <summary>Set while there are tabs hidden after the visible part of the list.</summary>
    public const string ScrolledEndPseudoClass = ":scrolled-end";

    /// <summary>Width of the edge fade over the scrolled list (Arc: 35px).</summary>
    internal const double EdgeFade = 35;

    /// <summary>Room kept free for a scroll button when a tab is scrolled into view (Arc: 34px).</summary>
    internal const double RevealInset = 34;

    /// <summary>How far the selected card runs past the list's bottom so its bottom stroke is clipped away.</summary>
    internal const double CardIndicatorOverhang = 2;

    /// <summary>Accessible name of the left scroll button.</summary>
    public static readonly StyledProperty<string> ScrollLeftLabelProperty =
        AvaloniaProperty.Register<DocumentTabs, string>(nameof(ScrollLeftLabel), "Scroll tabs left");

    /// <summary>Accessible name of the right scroll button.</summary>
    public static readonly StyledProperty<string> ScrollRightLabelProperty =
        AvaloniaProperty.Register<DocumentTabs, string>(nameof(ScrollRightLabel), "Scroll tabs right");

    /// <summary>
    /// The fill of the selected card that glides under the selected tab. The theme sets it to the editor's background,
    /// so the card reads as open into the editor; set it (or clear it to return to the theme's) where another fill reads
    /// better. The indicator keeps its border.
    /// </summary>
    public static readonly StyledProperty<IBrush?> SelectedItemBackgroundProperty =
        AvaloniaProperty.Register<DocumentTabs, IBrush?>(nameof(SelectedItemBackground));

    /// <summary>
    /// The label color of the selected tab, or null for the theme's. It holds over hover, focus and press. Inherited, so
    /// each <see cref="DocumentTab"/> reads it from its <see cref="DocumentTabs"/>.
    /// </summary>
    public static readonly StyledProperty<IBrush?> SelectedItemForegroundProperty =
        AvaloniaProperty.Register<DocumentTabs, IBrush?>(nameof(SelectedItemForeground), inherits: true);

    /// <summary>
    /// Whether every tab is closable, as if each set <see cref="DocumentTab.IsClosable"/> (handy with
    /// <see cref="ItemsControl.ItemsSource"/>). A tab's own <see cref="DocumentTab.IsClosable"/> still makes it closable
    /// when this is false. Default false.
    /// </summary>
    public static readonly StyledProperty<bool> AreTabsClosableProperty =
        AvaloniaProperty.Register<DocumentTabs, bool>(nameof(AreTabsClosable));

    /// <summary>Accessible name of the close buttons.</summary>
    public static readonly StyledProperty<string> CloseTabLabelProperty =
        AvaloniaProperty.Register<DocumentTabs, string>(nameof(CloseTabLabel), "Close tab");

    /// <summary>
    /// Executed with the tab's item (see <see cref="DocumentTabCloseRequestedEventArgs.Item"/>) when the user closes a
    /// tab, after <see cref="TabCloseRequested"/> unless a handler handled it.
    /// </summary>
    public static readonly StyledProperty<ICommand?> CloseTabCommandProperty =
        AvaloniaProperty.Register<DocumentTabs, ICommand?>(nameof(CloseTabCommand));

    /// <summary>Raised when the user closes a closable tab (close button, middle click, Delete); the app removes the item.</summary>
    public static readonly RoutedEvent<DocumentTabCloseRequestedEventArgs> TabCloseRequestedEvent =
        RoutedEvent.Register<DocumentTabs, DocumentTabCloseRequestedEventArgs>(nameof(TabCloseRequested), RoutingStrategies.Bubble);

    /// <inheritdoc cref="ScrollLeftLabelProperty"/>
    public string ScrollLeftLabel
    {
        get => GetValue(ScrollLeftLabelProperty);
        set => SetValue(ScrollLeftLabelProperty, value);
    }

    /// <inheritdoc cref="ScrollRightLabelProperty"/>
    public string ScrollRightLabel
    {
        get => GetValue(ScrollRightLabelProperty);
        set => SetValue(ScrollRightLabelProperty, value);
    }

    /// <inheritdoc cref="SelectedItemBackgroundProperty"/>
    public IBrush? SelectedItemBackground
    {
        get => GetValue(SelectedItemBackgroundProperty);
        set => SetValue(SelectedItemBackgroundProperty, value);
    }

    /// <inheritdoc cref="SelectedItemForegroundProperty"/>
    public IBrush? SelectedItemForeground
    {
        get => GetValue(SelectedItemForegroundProperty);
        set => SetValue(SelectedItemForegroundProperty, value);
    }

    /// <inheritdoc cref="AreTabsClosableProperty"/>
    public bool AreTabsClosable
    {
        get => GetValue(AreTabsClosableProperty);
        set => SetValue(AreTabsClosableProperty, value);
    }

    /// <inheritdoc cref="CloseTabLabelProperty"/>
    public string CloseTabLabel
    {
        get => GetValue(CloseTabLabelProperty);
        set => SetValue(CloseTabLabelProperty, value);
    }

    /// <inheritdoc cref="CloseTabCommandProperty"/>
    public ICommand? CloseTabCommand
    {
        get => GetValue(CloseTabCommandProperty);
        set => SetValue(CloseTabCommandProperty, value);
    }

    /// <inheritdoc cref="TabCloseRequestedEvent"/>
    public event EventHandler<DocumentTabCloseRequestedEventArgs>? TabCloseRequested
    {
        add => AddHandler(TabCloseRequestedEvent, value);
        remove => RemoveHandler(TabCloseRequestedEvent, value);
    }

    /// <summary>
    /// Whether the person is moving through the tabs with the arrow keys: the keyboard focus is in the strip and came
    /// there by the keyboard, not by a click. What shows the chosen tab's content may then leave the focus where it is
    /// (the app's editor does, until Enter or a click), so that the arrows go on from tab to tab.
    /// </summary>
    public bool KeepsKeyboardFocus => _focusMethod == NavigationMethod.Directional && IsKeyboardFocusWithin;

    private ScrollViewer? _viewport;
    private TabListPanel? _listPanel;
    private GlidingIndicator? _card;
    private AvaloniaButton? _scrollLeft;
    private AvaloniaButton? _scrollRight;
    private MotionValue<double>? _scroll;
    private (bool Start, bool End, double Fade) _edgeMaskKey;
    private Rect _cardTarget;
    private bool _overflow;
    private bool _scrolledStart;
    private bool _scrolledEnd;
    private int _focusIndex = -1;
    private NavigationMethod _focusMethod;
    private bool _revealPending;
    private bool _revealPendingInstant;

    static DocumentTabs()
    {
        SelectionModeProperty.OverrideDefaultValue<DocumentTabs>(SelectionMode.AlwaysSelected);
        FocusableProperty.OverrideDefaultValue<DocumentTabs>(false);
        // The list reveals the selected tab itself (RevealIndex, on the smooth spring). The stock scroll-into-view of the
        // selected item would also jump the list and, because the request bubbles, scroll any page the tabs sit in.
        AutoScrollToSelectedItemProperty.OverrideDefaultValue<DocumentTabs>(false);
    }

    /// <summary>Creates a strip without tabs.</summary>
    public DocumentTabs()
    {
        // Items is the same view for inline items and ItemsSource; it reports a removal before the selection model does.
        Items.CollectionChanged += OnItemsCollectionChanged;
    }

    /// <summary>Selects the tab at <paramref name="index"/> when it exists and is enabled.</summary>
    /// <param name="index">The tab's place in the list.</param>
    /// <returns>False when there is no such tab, or it cannot be selected.</returns>
    public bool SelectTab(int index)
    {
        if (index < 0 || index >= ItemCount || !IsTabEnabled(index))
        {
            return false;
        }
        SelectedIndex = index;
        return true;
    }

    #region Containers

    /// <inheritdoc />
    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new DocumentTab();

    /// <inheritdoc />
    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
        => NeedsContainer<DocumentTab>(item, out recycleKey);

    /// <inheritdoc />
    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        if (container is DocumentTab tab)
        {
            ApplyOwnerState(tab);
        }
    }

    /// <inheritdoc />
    protected override void ContainerForItemPreparedOverride(Control container, object? item, int index)
    {
        base.ContainerForItemPreparedOverride(container, item, index);
        UpdateTabStops();
    }

    /// <inheritdoc />
    protected override void ClearContainerForItemOverride(Control container)
    {
        base.ClearContainerForItemOverride(container);
        UpdateTabStops();
    }

    #endregion

    #region Template

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_viewport is not null)
        {
            _viewport.ScrollChanged -= OnViewportScrollChanged;
            _viewport.SizeChanged -= OnViewportSizeChanged;
            _viewport.RemoveHandler(PointerWheelChangedEvent, OnViewportWheel);
        }
        if (_scrollLeft is not null)
        {
            _scrollLeft.Click -= OnScrollLeftClick;
        }
        if (_scrollRight is not null)
        {
            _scrollRight.Click -= OnScrollRightClick;
        }
        if (_listPanel is not null)
        {
            _listPanel.Arranged = null;
        }

        base.OnApplyTemplate(e);

        _viewport = e.NameScope.Find<ScrollViewer>(ListViewportPart);
        _listPanel = e.NameScope.Find<TabListPanel>(ListPanelPart);
        _card = e.NameScope.Find<GlidingIndicator>(SelectionCardPart);
        _scrollLeft = e.NameScope.Find<AvaloniaButton>(ScrollLeftPart);
        _scrollRight = e.NameScope.Find<AvaloniaButton>(ScrollRightPart);
        _cardTarget = default;

        if (_viewport is not null)
        {
            _viewport.ScrollChanged += OnViewportScrollChanged;
            _viewport.SizeChanged += OnViewportSizeChanged;
            _viewport.AddHandler(PointerWheelChangedEvent, OnViewportWheel, RoutingStrategies.Tunnel);
        }
        if (_listPanel is not null)
        {
            _listPanel.Arranged = OnListArranged;
        }
        // The scroll buttons show once the list overflows.
        UpdateScrollButton(_scrollLeft, overflow: false, enabled: false);
        UpdateScrollButton(_scrollRight, overflow: false, enabled: false);
        if (_scrollLeft is not null)
        {
            _scrollLeft.Click += OnScrollLeftClick;
        }
        if (_scrollRight is not null)
        {
            _scrollRight.Click += OnScrollRightClick;
        }
        _revealPending = true;
        _revealPendingInstant = true;
    }

    #endregion

    #region Selection

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedIndexProperty)
        {
            var to = change.GetNewValue<int>();
            if (to < 0 && _removedSelection >= 0)
            {
                // The selected tab is being removed; the next selection follows at once (DocumentTabs.Closing.cs), so the old
                // card stays until then instead of emptying for a moment.
                return;
            }
            _focusIndex = to;
            UpdateIndicator(animate: true);
            UpdateTabStops();
            // A tab that is not laid out yet (just added, or before the first layout) is revealed once it is.
            _revealPending = !RevealIndex(to);
            _revealPendingInstant = !IsLoaded;
        }
        else if (change.Property == AreTabsClosableProperty || change.Property == CloseTabLabelProperty)
        {
            UpdateOwnerStates();
        }
    }

    /// <summary>Called by a <see cref="DocumentTab"/> when it is pressed (mouse down).</summary>
    internal void OnTabPressed(DocumentTab tab)
    {
        var index = IndexFromContainer(tab);
        if (index >= 0 && tab.IsEffectivelyEnabled)
        {
            _focusIndex = index;
            SelectedIndex = index;
        }
    }

    /// <summary>Called by a <see cref="DocumentTab"/> when it receives keyboard focus.</summary>
    internal void OnTabFocused(DocumentTab tab, NavigationMethod method)
    {
        var index = IndexFromContainer(tab);
        if (index < 0)
        {
            return;
        }
        _focusIndex = index;
        _focusMethod = method;
        UpdateTabStops();
        RevealIndex(index);
        // A tab is selected when it receives focus from the arrow keys (and from programmatic focus, as Radix does).
        if (method == NavigationMethod.Directional && index != SelectedIndex)
        {
            SelectedIndex = index;
        }
    }

    // A tab can take focus and selection when it is enabled and visible.
    private bool IsTabEnabled(int index) => ContainerFromIndex(index) is not { } container || (container.IsEffectivelyEnabled && container.IsVisible);

    private void UpdateTabStops()
    {
        var count = ItemCount;
        var stop = _focusIndex >= 0 && _focusIndex < count ? _focusIndex : SelectedIndex;
        for (var i = 0; i < count; i++)
        {
            if (ContainerFromIndex(i) is DocumentTab tab)
            {
                tab.IsTabStop = i == stop || (stop < 0 && i == 0);
            }
        }
    }

    #endregion

    #region Keyboard

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Handled || e.Source is not Visual source)
        {
            base.OnKeyDown(e);
            return;
        }
        var tab = FindTab(source);
        if (tab is null)
        {
            base.OnKeyDown(e);
            return;
        }
        var current = IndexFromContainer(tab);
        int? target = e.Key switch
        {
            Key.Left => Step(current, -1),
            Key.Right => Step(current, 1),
            Key.Home => FirstEnabled(0, 1),
            Key.End => FirstEnabled(ItemCount - 1, -1),
            _ => null
        };
        if (target is { } index && index >= 0)
        {
            e.Handled = true;
            FocusTab(index);
            return;
        }
        if ((e.Key == Key.Enter || e.Key == Key.Space) && current >= 0)
        {
            e.Handled = true;
            SelectedIndex = current;
            return;
        }
        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None && current >= 0 && tab.IsEffectivelyClosable)
        {
            e.Handled = true;
            RequestClose(tab, NavigationMethod.Tab);
            return;
        }
        base.OnKeyDown(e);
    }

    private DocumentTab? FindTab(Visual source)
    {
        for (Visual? v = source; v is not null && v != this; v = v.GetVisualParent())
        {
            if (v is DocumentTab tab && IndexFromContainer(tab) >= 0)
            {
                return tab;
            }
        }
        return null;
    }

    private void FocusTab(int index)
    {
        if (ContainerFromIndex(index) is DocumentTab tab)
        {
            _focusIndex = index;
            UpdateTabStops();
            tab.Focus(NavigationMethod.Directional);
            SelectedIndex = index;
        }
    }

    private int Step(int current, int delta)
    {
        var count = ItemCount;
        if (count == 0)
        {
            return -1;
        }
        var index = current;
        for (var i = 0; i < count; i++)
        {
            // The tabs loop at the ends.
            index = ((index + delta) % count + count) % count;
            if (IsTabEnabled(index))
            {
                return index;
            }
        }
        return current;
    }

    private int FirstEnabled(int start, int step)
    {
        for (var i = start; i >= 0 && i < ItemCount; i += step)
        {
            if (IsTabEnabled(i))
            {
                return i;
            }
        }
        return -1;
    }

    #endregion

    #region Indicator

    private void OnListArranged()
    {
        // Passive layout changes (fonts, resizes, items) snap the card; an equal target leaves a glide in flight alone.
        UpdateIndicator(animate: false, onlyWhenMoved: true);
        UpdateOverflow();
        // The selected tab starts in view, without motion.
        RevealPending();
    }

    private void UpdateIndicator(bool animate, bool onlyWhenMoved = false)
    {
        if (_card is null || _listPanel is null)
        {
            return;
        }
        var index = SelectedIndex;
        if (index < 0 || ContainerFromIndex(index) is not { IsVisible: true } container || container.Bounds.Width <= 0)
        {
            _cardTarget = default;
            _card.Hide(animate: false);
            return;
        }
        var origin = container.TranslatePoint(default, _listPanel);
        if (origin is null)
        {
            return;
        }
        var target = new Rect(origin.Value, container.Bounds.Size).Deflate(0.5);
        // The card runs past the bottom of the list, over the strip's baseline; the viewport clips its bottom edge, so it
        // reads as open into the editor below.
        target = new Rect(target.X, target.Y, target.Width, target.Height + container.Margin.Bottom + CardIndicatorOverhang);
        if (onlyWhenMoved && _card.HasTarget && Near(target, _cardTarget))
        {
            return;
        }
        _cardTarget = target;
        _card.MoveTo(target, animate && IsLoaded, MotionSpring.Morph);
    }

    private static bool Near(Rect a, Rect b)
        => Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;

    #endregion

    #region Overflow scrolling

    private void OnViewportScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        UpdateOverflow();
        // The list's extent catches up after the list arranges; a reveal that waited for it runs now.
        RevealPending();
    }

    private void RevealPending()
    {
        if (_revealPending && SelectedIndex >= 0 && RevealIndex(SelectedIndex, _revealPendingInstant))
        {
            _revealPending = false;
        }
    }

    private void OnViewportSizeChanged(object? sender, SizeChangedEventArgs e) => UpdateOverflow();

    private void OnViewportWheel(object? sender, PointerWheelEventArgs e) => _scroll?.Stop();

    private void UpdateOverflow()
    {
        if (_viewport is null)
        {
            return;
        }
        var extent = _viewport.Extent.Width;
        var width = _viewport.Viewport.Width;
        var max = Math.Max(0, extent - width);
        var offset = _viewport.Offset.X;
        var overflow = extent > width + 1;
        var start = overflow && offset > 1;
        var end = overflow && offset < max - 1;
        if (overflow != _overflow || start != _scrolledStart || end != _scrolledEnd)
        {
            _overflow = overflow;
            _scrolledStart = start;
            _scrolledEnd = end;
            PseudoClasses.Set(OverflowPseudoClass, overflow);
            PseudoClasses.Set(ScrolledStartPseudoClass, start);
            PseudoClasses.Set(ScrolledEndPseudoClass, end);
            UpdateScrollButton(_scrollLeft, overflow, start);
            UpdateScrollButton(_scrollRight, overflow, end);
        }
        UpdateEdgeMask(width);
    }

    private void UpdateEdgeMask(double width)
    {
        if (_viewport is null)
        {
            return;
        }
        if ((!_scrolledStart && !_scrolledEnd) || width <= 0)
        {
            _viewport.OpacityMask = null;
            _edgeMaskKey = default;
            return;
        }
        var fade = Math.Round(Math.Min(0.5, EdgeFade / width), 4);
        var key = (_scrolledStart, _scrolledEnd, fade);
        if (_viewport.OpacityMask is not null && key == _edgeMaskKey)
        {
            return;
        }
        _edgeMaskKey = key;
        // A new immutable brush only when the edges or the width change; scrolling in between allocates nothing.
        var stops = new[]
        {
            new ImmutableGradientStop(0, _scrolledStart ? Colors.Transparent : Colors.Black),
            new ImmutableGradientStop(_scrolledStart ? fade : 0, Colors.Black),
            new ImmutableGradientStop(_scrolledEnd ? 1 - fade : 1, Colors.Black),
            new ImmutableGradientStop(1, _scrolledEnd ? Colors.Transparent : Colors.Black)
        };
        _viewport.OpacityMask = new ImmutableLinearGradientBrush(stops, 1, null, null, GradientSpreadMethod.Pad,
            new RelativePoint(0, 0.5, RelativeUnit.Relative), new RelativePoint(1, 0.5, RelativeUnit.Relative));
    }

    // A disabled end button (the list is scrolled to that end) is invisible and lets the pointer through.
    private static void UpdateScrollButton(AvaloniaButton? button, bool overflow, bool enabled)
    {
        if (button is null)
        {
            return;
        }
        button.IsVisible = overflow;
        button.IsEnabled = enabled;
        button.Opacity = enabled ? 1 : 0;
        button.IsHitTestVisible = enabled;
    }

    private void OnScrollLeftClick(object? sender, RoutedEventArgs e) => ScrollList(-1);

    private void OnScrollRightClick(object? sender, RoutedEventArgs e) => ScrollList(1);

    private void ScrollList(int direction)
    {
        if (_viewport is null)
        {
            return;
        }
        var from = _scroll is { IsAnimating: true } running ? running.Target : _viewport.Offset.X;
        ScrollTo(from + direction * _viewport.Viewport.Width * 0.75);
    }

    /// <summary>
    /// Scrolls the list so the tab at <paramref name="index"/> is in view (clear of the scroll buttons). False when that
    /// cannot be worked out yet: the tab is not laid out, or the viewport's extent does not cover it yet.
    /// </summary>
    private bool RevealIndex(int index, bool instant = false)
    {
        if (_viewport is null || index < 0 || ContainerFromIndex(index) is not { } container || container.Bounds.Width <= 0)
        {
            return false;
        }
        var origin = container.TranslatePoint(default, _viewport);
        if (origin is null)
        {
            return false;
        }
        var offset = _viewport.Offset.X;
        var itemLeft = origin.Value.X;
        var itemRight = itemLeft + container.Bounds.Width;
        if (offset + itemRight > _viewport.Extent.Width + 0.5)
        {
            // The scroll viewer updates its extent after the list arranges; until then a reveal would clamp to a stale end.
            return false;
        }
        var max = Math.Max(0, _viewport.Extent.Width - _viewport.Viewport.Width);
        var left = offset > 1 ? RevealInset : 0;
        var right = _viewport.Viewport.Width - (offset < max - 1 ? RevealInset : 0);
        var delta = itemLeft < left ? itemLeft - left : itemRight > right ? itemRight - right : 0;
        if (Math.Abs(delta) > 0.5)
        {
            if (instant)
            {
                _scroll?.Stop();
                _viewport.Offset = new Vector(Math.Clamp(offset + delta, 0, max), _viewport.Offset.Y);
            }
            else
            {
                ScrollTo(offset + delta);
            }
        }
        return true;
    }

    private void ScrollTo(double x)
    {
        if (_viewport is null)
        {
            return;
        }
        var max = Math.Max(0, _viewport.Extent.Width - _viewport.Viewport.Width);
        var target = Math.Clamp(x, 0, max);
        if (_scroll is null)
        {
            _scroll = new MotionValue<double>(this, _viewport.Offset.X, MotionVectors.Double);
            _scroll.Changed += value =>
            {
                _viewport?.Offset = new Vector(value, _viewport.Offset.Y);
            };
        }
        if (!_scroll.IsAnimating)
        {
            _scroll.Jump(_viewport.Offset.X);
        }
        // The smooth spring; Reduced and Off jump (AnimateTo honors the level).
        _scroll.AnimateTo(target, MotionSpec.Spring(MotionPresets.Smooth));
    }

    #endregion

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new TabsAutomationPeer(this);

    private sealed class TabsAutomationPeer : SelectingItemsControlAutomationPeer
    {
        public TabsAutomationPeer(DocumentTabs owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tab;
    }
}
