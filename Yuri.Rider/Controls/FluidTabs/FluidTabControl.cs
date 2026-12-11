// Ported from TKCode.Arc (src/TKCode.Arc/Navigation/FluidTabControl/FluidTabControl.cs), MIT license.
// Differences from upstream: the tab list is on the left of the sections and a selected section scrolls to the top
// (Arc also places the list at the top, bottom or right, and can scroll to the middle: TabPlacement and SnapAlignment);
// every section is at least as tall as the scroll area, so that each comes to the top when it is chosen and the one
// after it does not peek from under it (Arc leaves short sections short, and suggests bottom padding for the last);
// the sizes Arc reads from its tokens are the theme's; and the scroll runs on the app's motion library (Controls/Motion).

using System.Collections.Specialized;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>
/// A tab list beside one scroll area that holds the content of every tab, stacked in order (scroll-linked tabs, or a
/// scroll spy). Selecting a tab scrolls its section into place; scrolling the content selects the tab of the section
/// that reaches the top of the scroll area. As Arc's, for settings pages, long forms and documents where the person
/// reads straight through but also jumps between sections. Each section is at least as tall as the scroll area, so
/// that every section comes to the top when it is chosen.
/// <para>
/// Items are <see cref="FluidTabItem"/> containers written inline, or are generated from
/// <see cref="ItemsControl.ItemsSource"/>: <see cref="ItemsControl.ItemTemplate"/> renders the tab,
/// <see cref="IconTemplate"/> its icon and <see cref="ContentTemplate"/> its section.
/// </para>
/// </summary>
[TemplatePart(TabListPart, typeof(Border))]
[TemplatePart(TabListViewportPart, typeof(ScrollViewer))]
[TemplatePart(TabListPanelPart, typeof(TabListPanel))]
[TemplatePart(SelectionHighlightPart, typeof(GlidingIndicator))]
[TemplatePart(SelectionIndicatorPart, typeof(GlidingIndicator))]
[TemplatePart(ContentViewportPart, typeof(ScrollViewer))]
[TemplatePart(SectionsPanelPart, typeof(Panel))]
public class FluidTabControl : SelectingItemsControl
{
    /// <summary>The column of the tab list, with the hairline on the side of the sections.</summary>
    public const string TabListPart = "PART_TabList";
    /// <summary>The scroll area of the tab list.</summary>
    public const string TabListViewportPart = "PART_TabListViewport";
    /// <summary>The panel that hosts the highlight, the accent bar and the tabs.</summary>
    public const string TabListPanelPart = "PART_TabListPanel";
    /// <summary>The highlight behind the selected tab, gliding between the tabs.</summary>
    public const string SelectionHighlightPart = "PART_SelectionHighlight";
    /// <summary>The accent bar on the selected tab's side, gliding with the highlight.</summary>
    public const string SelectionIndicatorPart = "PART_SelectionIndicator";
    /// <summary>The scroll area that holds every section.</summary>
    public const string ContentViewportPart = "PART_ContentViewport";
    /// <summary>The panel the sections are stacked in.</summary>
    public const string SectionsPanelPart = "PART_SectionsPanel";

    /// <summary>Width of the accent bar on the selected tab's side (Arc: 3px).</summary>
    internal const double IndicatorThickness = 3;

    /// <summary>Space kept above and below the accent bar inside the selected tab (Arc: 9px).</summary>
    internal const double IndicatorInset = 9;

    /// <summary>Template for the section of a data item (the tab uses <see cref="ItemsControl.ItemTemplate"/>).</summary>
    public static readonly StyledProperty<IDataTemplate?> ContentTemplateProperty =
        AvaloniaProperty.Register<FluidTabControl, IDataTemplate?>(nameof(ContentTemplate));

    /// <summary>Template for the icon of a data item's tab; the item itself is the icon's data. Without it, data items have no icon.</summary>
    public static readonly StyledProperty<IDataTemplate?> IconTemplateProperty =
        AvaloniaProperty.Register<FluidTabControl, IDataTemplate?>(nameof(IconTemplate));

    /// <summary>Length of the smooth scroll to a selected section. Zero jumps. Default 480 ms.</summary>
    public static readonly StyledProperty<TimeSpan> AnimationDurationProperty =
        AvaloniaProperty.Register<FluidTabControl, TimeSpan>(nameof(AnimationDuration), TimeSpan.FromMilliseconds(480));

    /// <summary>Easing of the smooth scroll to a selected section. Default: the in-out curve.</summary>
    public static readonly StyledProperty<Easing> EasingFunctionProperty =
        AvaloniaProperty.Register<FluidTabControl, Easing>(nameof(EasingFunction), MotionEasings.InOut);

    /// <summary>Whether selecting a tab scrolls smoothly. When false, or when the motion level is below full, the scroll jumps. Default true.</summary>
    public static readonly StyledProperty<bool> IsAnimationEnabledProperty =
        AvaloniaProperty.Register<FluidTabControl, bool>(nameof(IsAnimationEnabled), true);

    /// <summary>Width of the tab list. Default 200.</summary>
    public static readonly StyledProperty<double> TabListWidthProperty =
        AvaloniaProperty.Register<FluidTabControl, double>(nameof(TabListWidth), 200);

    /// <summary>Space between two sections in the scroll area. Default 40.</summary>
    public static readonly StyledProperty<double> SectionSpacingProperty =
        AvaloniaProperty.Register<FluidTabControl, double>(nameof(SectionSpacing), 40);

    /// <summary>Padding around the stacked sections inside the scroll area. Default 24.</summary>
    public static readonly StyledProperty<Thickness> ContentPaddingProperty =
        AvaloniaProperty.Register<FluidTabControl, Thickness>(nameof(ContentPadding), new Thickness(24));

    /// <summary>
    /// The fill of the selection highlight that glides behind the selected tab. The theme sets it to the palette's
    /// subtle accent; set it (or clear it to return to the theme's) where the control sits on a background that needs
    /// another. The accent bar keeps its accent color.
    /// </summary>
    public static readonly StyledProperty<IBrush?> SelectedItemBackgroundProperty =
        AvaloniaProperty.Register<FluidTabControl, IBrush?>(nameof(SelectedItemBackground));

    /// <summary>
    /// The header and icon color of the selected tab, or null for the theme's. It holds over hover, focus and press.
    /// Inherited, so each <see cref="FluidTabItem"/> reads it from its <see cref="FluidTabControl"/>.
    /// </summary>
    public static readonly StyledProperty<IBrush?> SelectedItemForegroundProperty =
        AvaloniaProperty.Register<FluidTabControl, IBrush?>(nameof(SelectedItemForeground), inherits: true);

    /// <inheritdoc cref="ContentTemplateProperty"/>
    public IDataTemplate? ContentTemplate
    {
        get => GetValue(ContentTemplateProperty);
        set => SetValue(ContentTemplateProperty, value);
    }

    /// <inheritdoc cref="IconTemplateProperty"/>
    public IDataTemplate? IconTemplate
    {
        get => GetValue(IconTemplateProperty);
        set => SetValue(IconTemplateProperty, value);
    }

    /// <inheritdoc cref="AnimationDurationProperty"/>
    public TimeSpan AnimationDuration
    {
        get => GetValue(AnimationDurationProperty);
        set => SetValue(AnimationDurationProperty, value);
    }

    /// <inheritdoc cref="EasingFunctionProperty"/>
    public Easing EasingFunction
    {
        get => GetValue(EasingFunctionProperty);
        set => SetValue(EasingFunctionProperty, value);
    }

    /// <inheritdoc cref="IsAnimationEnabledProperty"/>
    public bool IsAnimationEnabled
    {
        get => GetValue(IsAnimationEnabledProperty);
        set => SetValue(IsAnimationEnabledProperty, value);
    }

    /// <inheritdoc cref="TabListWidthProperty"/>
    public double TabListWidth
    {
        get => GetValue(TabListWidthProperty);
        set => SetValue(TabListWidthProperty, value);
    }

    /// <inheritdoc cref="SectionSpacingProperty"/>
    public double SectionSpacing
    {
        get => GetValue(SectionSpacingProperty);
        set => SetValue(SectionSpacingProperty, value);
    }

    /// <inheritdoc cref="ContentPaddingProperty"/>
    public Thickness ContentPadding
    {
        get => GetValue(ContentPaddingProperty);
        set => SetValue(ContentPaddingProperty, value);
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

    private readonly List<ContentPresenter> _sections = new();
    private ScrollViewer? _listViewport;
    private TabListPanel? _listPanel;
    private GlidingIndicator? _highlight;
    private GlidingIndicator? _indicator;
    private ScrollViewer? _contentViewport;
    private Panel? _sectionsPanel;
    private MotionValue<double>? _contentScroll;
    private MotionValue<double>? _listScroll;
    private int _scrollIndex = -1;
    private int _pendingIndex = -1;
    private bool _pendingAnimate;
    private bool _layoutHooked;
    private bool _syncingFromScroll;
    private double _writtenOffset = double.NaN;
    private int _focusIndex = -1;
    private Rect _highlightTarget;

    static FluidTabControl()
    {
        SelectionModeProperty.OverrideDefaultValue<FluidTabControl>(SelectionMode.AlwaysSelected);
        FocusableProperty.OverrideDefaultValue<FluidTabControl>(false);
        // The control scrolls the content to the selected section and reveals the tab in its own list; the stock
        // scroll-into-view request would bubble and scroll any page the control sits in.
        AutoScrollToSelectedItemProperty.OverrideDefaultValue<FluidTabControl>(false);
    }

    /// <summary>Creates the control without tabs.</summary>
    public FluidTabControl()
    {
        ItemsView.CollectionChanged += OnItemsViewChanged;
    }

    /// <summary>
    /// Selects the tab at <paramref name="index"/> and scrolls its section into place, when the tab exists and is enabled.
    /// Selecting the tab that is already selected scrolls its section back into place.
    /// </summary>
    /// <param name="index">The tab's place in the list.</param>
    /// <returns>False when there is no such tab, or it cannot be selected.</returns>
    public bool SelectTab(int index)
    {
        if (index < 0 || index >= ItemCount || !IsTabEnabled(index))
        {
            return false;
        }
        if (index == SelectedIndex)
        {
            ScrollToSection(index, animate: true);
        }
        else
        {
            SelectedIndex = index;
        }
        return true;
    }

    #region Containers

    /// <inheritdoc />
    protected override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey) => new FluidTabItem();

    /// <inheritdoc />
    protected override bool NeedsContainerOverride(object? item, int index, out object? recycleKey)
        => NeedsContainer<FluidTabItem>(item, out recycleKey);

    /// <inheritdoc />
    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        if (container is FluidTabItem tab && !ReferenceEquals(container, item))
        {
            if (IconTemplate is { } template && item is not null)
            {
                if (!tab.IsSet(FluidTabItem.IconProperty))
                {
                    tab.Icon = item;
                }
                if (!tab.IsSet(FluidTabItem.IconTemplateProperty))
                {
                    tab.IconTemplate = template;
                }
            }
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
        if (container is FluidTabItem tab)
        {
            tab.ClearValue(FluidTabItem.IconProperty);
            tab.ClearValue(FluidTabItem.IconTemplateProperty);
        }
        UpdateTabStops();
    }

    #endregion

    #region Template

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        if (_listPanel is not null)
        {
            _listPanel.Arranged = null;
        }
        if (_listViewport is not null)
        {
            _listViewport.RemoveHandler(PointerWheelChangedEvent, OnListWheel);
        }
        if (_contentViewport is not null)
        {
            _contentViewport.SizeChanged += OnContentViewportSizeChanged;
            _contentViewport.ScrollChanged -= OnContentScrollChanged;
            _contentViewport.RemoveHandler(PointerWheelChangedEvent, OnContentUserInput);
            _contentViewport.RemoveHandler(PointerPressedEvent, OnContentUserInput);
            _contentViewport.RemoveHandler(KeyDownEvent, OnContentUserInput);
        }
        DetachSections();
        _contentScroll?.Stop();
        _listScroll?.Stop();

        base.OnApplyTemplate(e);

        _listViewport = e.NameScope.Find<ScrollViewer>(TabListViewportPart);
        _listPanel = e.NameScope.Find<TabListPanel>(TabListPanelPart);
        _highlight = e.NameScope.Find<GlidingIndicator>(SelectionHighlightPart);
        _indicator = e.NameScope.Find<GlidingIndicator>(SelectionIndicatorPart);
        _contentViewport = e.NameScope.Find<ScrollViewer>(ContentViewportPart);
        _sectionsPanel = e.NameScope.Find<Panel>(SectionsPanelPart);
        _highlightTarget = default;
        _writtenOffset = double.NaN;

        if (_listPanel is not null)
        {
            _listPanel.Arranged = OnListArranged;
        }
        if (_listViewport is not null)
        {
            _listViewport.AddHandler(PointerWheelChangedEvent, OnListWheel, RoutingStrategies.Tunnel);
        }
        if (_contentViewport is not null)
        {
            _contentViewport.SizeChanged += OnContentViewportSizeChanged;
            _contentViewport.ScrollChanged += OnContentScrollChanged;
            // Any scrolling by the person (wheel, touchpad, scroll bar, keys) takes over from a running smooth scroll.
            _contentViewport.AddHandler(PointerWheelChangedEvent, OnContentUserInput, RoutingStrategies.Tunnel, handledEventsToo: true);
            _contentViewport.AddHandler(PointerPressedEvent, OnContentUserInput, RoutingStrategies.Tunnel, handledEventsToo: true);
            _contentViewport.AddHandler(KeyDownEvent, OnContentUserInput, RoutingStrategies.Tunnel, handledEventsToo: true);
        }
        SyncSections();
        if (SelectedIndex > 0)
        {
            // The selected section starts in place, without motion.
            ScrollToSection(SelectedIndex, animate: false);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _contentScroll?.Stop();
        _listScroll?.Stop();
        UnhookLayout();
    }

    #endregion

    #region Sections

    private void OnItemsViewChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        SyncSections();
        UpdateTabStops();
    }

    /// <summary>Called by a <see cref="FluidTabItem"/> when its content, template or visibility changes.</summary>
    internal void OnTabContentChanged(FluidTabItem tab) => SyncSections();

    /// <summary>
    /// Keeps one presenter per item, in item order. A presenter whose content changes is emptied first (template, then
    /// content) and filled in a second pass (content, then template), so a control moving between sections never has two
    /// parents and a data template is never built with null.
    /// </summary>
    private void SyncSections()
    {
        if (_sectionsPanel is null)
        {
            return;
        }
        var count = ItemCount;
        for (var i = 0; i < _sections.Count; i++)
        {
            var content = i < count ? Describe(i).Content : null;
            if (!ReferenceEquals(_sections[i].Content, content))
            {
                Clear(_sections[i]);
            }
        }
        while (_sections.Count > count)
        {
            var last = _sections[^1];
            _sections.RemoveAt(_sections.Count - 1);
            _sectionsPanel.Children.Remove(last);
        }
        while (_sections.Count < count)
        {
            var presenter = new ContentPresenter();
            _sections.Add(presenter);
            _sectionsPanel.Children.Add(presenter);
        }
        for (var i = 0; i < count; i++)
        {
            var (content, template, visible) = Describe(i);
            var presenter = _sections[i];
            presenter.IsVisible = visible;
            if (content is null)
            {
                continue;
            }
            if (presenter.Content is null)
            {
                presenter.Content = content;
            }
            if (!ReferenceEquals(presenter.ContentTemplate, template))
            {
                presenter.ContentTemplate = template;
            }
        }
        FitSections();
    }

    // Every section is at least as tall as the scroll area: each comes to the top when it is chosen, and the one after
    // it does not peek from under it.
    private void FitSections()
    {
        if (_contentViewport is null || _sectionsPanel is null)
        {
            return;
        }
        var padding = _sectionsPanel.Margin;
        var height = Math.Max(0, _contentViewport.Viewport.Height - padding.Top - padding.Bottom);
        foreach (var presenter in _sections)
        {
            presenter.MinHeight = height;
        }
    }

    private void DetachSections()
    {
        foreach (var presenter in _sections)
        {
            Clear(presenter);
            _sectionsPanel?.Children.Remove(presenter);
        }
        _sections.Clear();
    }

    private static void Clear(ContentPresenter presenter)
    {
        presenter.ContentTemplate = null;
        presenter.Content = null;
    }

    private (object? Content, IDataTemplate? Template, bool Visible) Describe(int index)
    {
        var item = ItemsView[index];
        if (item is FluidTabItem tab)
        {
            return (tab.Content, tab.ContentTemplate ?? ContentTemplate, tab.IsVisible);
        }
        return (item, ContentTemplate, true);
    }

    private bool IsSectionShown(int index)
        => index >= 0 && index < _sections.Count && _sections[index].IsVisible;

    /// <summary>Top of a section in the scroll area's content (its offset when it sits at the top).</summary>
    private double SectionTop(int index) => _sections[index].Bounds.Top + (_sectionsPanel?.Margin.Top ?? 0);

    #endregion

    #region Selection

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SelectedIndexProperty)
        {
            var index = change.GetNewValue<int>();
            _focusIndex = index;
            UpdateTabStops();
            UpdateIndicator(animate: true);
            RevealTab(index);
            if (!_syncingFromScroll && index >= 0)
            {
                ScrollToSection(index, animate: true);
            }
        }
        else if (change.Property == ContentTemplateProperty)
        {
            SyncSections();
        }
    }

    /// <summary>Called by a <see cref="FluidTabItem"/> when it is pressed.</summary>
    internal void OnTabPressed(FluidTabItem tab)
    {
        var index = IndexFromContainer(tab);
        if (index >= 0 && tab.IsEffectivelyEnabled)
        {
            _focusIndex = index;
            SelectTab(index);
        }
    }

    /// <summary>Called by a <see cref="FluidTabItem"/> when it receives focus.</summary>
    internal void OnTabFocused(FluidTabItem tab)
    {
        var index = IndexFromContainer(tab);
        if (index < 0)
        {
            return;
        }
        _focusIndex = index;
        UpdateTabStops();
        RevealTab(index);
    }

    private bool IsTabEnabled(int index)
        => ContainerFromIndex(index) is not { } container || (container.IsEffectivelyEnabled && container.IsVisible);

    private void UpdateTabStops()
    {
        var count = ItemCount;
        var stop = _focusIndex >= 0 && _focusIndex < count ? _focusIndex : SelectedIndex;
        for (var i = 0; i < count; i++)
        {
            if (ContainerFromIndex(i) is FluidTabItem tab)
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
        if (e.Handled || e.Source is not Visual source || FindTab(source) is not { } tab)
        {
            base.OnKeyDown(e);
            return;
        }
        var current = IndexFromContainer(tab);
        var target = e.Key switch
        {
            Key.Up => NextEnabled(current - 1, -1),
            Key.Down => NextEnabled(current + 1, 1),
            Key.Home => NextEnabled(0, 1),
            Key.End => NextEnabled(ItemCount - 1, -1),
            _ => -2
        };
        if (target >= 0)
        {
            e.Handled = true;
            if (ContainerFromIndex(target) is FluidTabItem next)
            {
                _focusIndex = target;
                UpdateTabStops();
                next.Focus(NavigationMethod.Directional);
            }
            SelectTab(target);
            return;
        }
        if (target == -1)
        {
            // An arrow at the end of the list stays there.
            e.Handled = true;
            return;
        }
        if ((e.Key == Key.Enter || e.Key == Key.Space) && current >= 0)
        {
            e.Handled = true;
            SelectTab(current);
            return;
        }
        base.OnKeyDown(e);
    }

    private FluidTabItem? FindTab(Visual source)
    {
        for (Visual? v = source; v is not null && v != this; v = v.GetVisualParent())
        {
            if (v is FluidTabItem tab && IndexFromContainer(tab) >= 0)
            {
                return tab;
            }
            if (ReferenceEquals(v, _contentViewport))
            {
                // Keys in a section belong to the controls in it.
                return null;
            }
        }
        return null;
    }

    private int NextEnabled(int start, int step)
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

    #region Content scrolling

    /// <summary>
    /// Scrolls the content so the section at <paramref name="index"/> sits on the anchor line. Runs after layout when the
    /// sections are not laid out yet (first show, items just added or removed).
    /// </summary>
    private void ScrollToSection(int index, bool animate)
    {
        if (_contentViewport is null || _sectionsPanel is null || !IsSectionShown(index)
            || !_sectionsPanel.IsArrangeValid || !_contentViewport.IsArrangeValid)
        {
            _pendingIndex = index;
            _pendingAnimate = animate;
            HookLayout();
            return;
        }
        _pendingIndex = -1;
        _scrollIndex = index;
        var target = TargetOffset(index);
        var offset = _contentViewport.Offset.Y;
        if (_contentScroll is { IsAnimating: true } running)
        {
            if (Math.Abs(running.Target - target) < 0.5)
            {
                return;
            }
        }
        else if (Math.Abs(offset - target) < 0.5)
        {
            // Already in place: no motion, and nothing for the scroll handler to sync.
            return;
        }
        if (_contentScroll is null)
        {
            _contentScroll = new MotionValue<double>(this, offset, MotionVectors.Double);
            _contentScroll.Changed += WriteContentOffset;
        }
        if (!_contentScroll.IsAnimating)
        {
            _contentScroll.Jump(offset);
        }
        // Reduced motion drops the travel (position tweens are full-motion only).
        var smooth = animate && IsLoaded && IsAnimationEnabled && AnimationDuration > TimeSpan.Zero
            && MotionPolicy.GetEffectiveLevel(this) == MotionLevel.Full;
        if (!smooth)
        {
            _contentScroll.Jump(target);
            return;
        }
        // Every step writes the offset and so causes a layout pass; the hook follows a moving section and unhooks itself
        // after the last step.
        HookLayout();
        // Code-driven: the target is measured from the laid-out sections and is retargeted when they move, and a click
        // during the scroll continues from the current position; a ControlTheme transition on Offset can do neither.
        _contentScroll.AnimateTo(target, MotionSpec.Tween(AnimationDuration, EasingFunction));
    }

    private void WriteContentOffset(double value)
    {
        if (_contentViewport is null)
        {
            return;
        }
        _writtenOffset = value;
        _contentViewport.Offset = new Vector(_contentViewport.Offset.X, value);
    }

    private double TargetOffset(int index)
    {
        var viewport = _contentViewport!;
        var max = Math.Max(0, viewport.Extent.Height - viewport.Viewport.Height);
        // The section sits below the content padding, where the first section starts.
        var target = SectionTop(index) - (_sectionsPanel?.Margin.Top ?? 0);
        return Math.Clamp(target, 0, max);
    }

    private void HookLayout()
    {
        if (!_layoutHooked)
        {
            _layoutHooked = true;
            LayoutUpdated += OnLayoutUpdated;
        }
    }

    private void UnhookLayout()
    {
        if (_layoutHooked)
        {
            _layoutHooked = false;
            LayoutUpdated -= OnLayoutUpdated;
        }
    }

    private void UnhookLayoutWhenIdle()
    {
        if (_pendingIndex < 0 && _contentScroll is not { IsAnimating: true })
        {
            UnhookLayout();
        }
    }

    /// <summary>
    /// Subscribed only while a scroll waits for layout or runs: after layout the extent and the section bounds are final,
    /// so a waiting scroll starts and a running one follows its section if it moved (content loaded or resized).
    /// </summary>
    private void OnLayoutUpdated(object? sender, EventArgs e)
    {
        if (_pendingIndex >= 0)
        {
            var index = _pendingIndex;
            if (index < ItemCount && IsSectionShown(index) && _contentViewport is { IsArrangeValid: true } && _sectionsPanel is { IsArrangeValid: true })
            {
                ScrollToSection(index, _pendingAnimate);
            }
            else if (index >= ItemCount || !IsSectionShown(index))
            {
                _pendingIndex = -1;
            }
        }
        else if (_contentScroll is { IsAnimating: true } running && _scrollIndex >= 0 && IsSectionShown(_scrollIndex))
        {
            var target = TargetOffset(_scrollIndex);
            if (Math.Abs(running.Target - target) >= 0.5)
            {
                running.AnimateTo(target, MotionSpec.Tween(AnimationDuration, EasingFunction));
            }
        }
        UnhookLayoutWhenIdle();
    }

    private void OnContentUserInput(object? sender, RoutedEventArgs e)
    {
        if (_contentScroll is { IsAnimating: true } running)
        {
            running.Stop();
        }
        _writtenOffset = double.NaN;
    }

    private void OnContentViewportSizeChanged(object? sender, SizeChangedEventArgs e) => FitSections();

    private void OnContentScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (_contentViewport is null || _contentScroll is { IsAnimating: true } || _pendingIndex >= 0)
        {
            return;
        }
        var offset = _contentViewport.Offset.Y;
        if (!double.IsNaN(_writtenOffset))
        {
            var ours = Math.Abs(offset - _writtenOffset) < 0.5;
            _writtenOffset = double.NaN;
            if (ours)
            {
                // The last step of our own scroll: the selection is already the section that was asked for.
                return;
            }
        }
        if (Math.Abs(e.OffsetDelta.Y) < 0.01)
        {
            return;
        }
        SyncSelectionToScroll(offset);
    }

    private void SyncSelectionToScroll(double offset)
    {
        var index = SectionAt(offset);
        if (index < 0 || index == SelectedIndex || !IsTabEnabled(index))
        {
            return;
        }
        _syncingFromScroll = true;
        try
        {
            SelectedIndex = index;
        }
        finally
        {
            _syncingFromScroll = false;
        }
    }

    /// <summary>The section on the anchor line at <paramref name="offset"/>; the first at the top and the last at the bottom.</summary>
    private int SectionAt(double offset)
    {
        var viewport = _contentViewport!;
        var max = Math.Max(0, viewport.Extent.Height - viewport.Viewport.Height);
        int first = -1, last = -1;
        for (var i = 0; i < _sections.Count; i++)
        {
            if (_sections[i].IsVisible)
            {
                if (first < 0)
                {
                    first = i;
                }
                last = i;
            }
        }
        if (first < 0)
        {
            return -1;
        }
        if (offset <= 0.5)
        {
            return first;
        }
        if (max > 0.5 && offset >= max - 0.5)
        {
            return last;
        }
        var anchor = offset + (_sectionsPanel?.Margin.Top ?? 0) + 1;
        var found = first;
        for (var i = first; i <= last; i++)
        {
            if (!_sections[i].IsVisible)
            {
                continue;
            }
            if (SectionTop(i) <= anchor)
            {
                found = i;
            }
            else
            {
                break;
            }
        }
        return found;
    }

    #endregion

    #region Tab list

    private void OnListArranged()
    {
        // Passive layout changes (fonts, resizes, items) snap the indicators; an equal target leaves a glide alone.
        UpdateIndicator(animate: false, onlyWhenMoved: true);
    }

    private void UpdateIndicator(bool animate, bool onlyWhenMoved = false)
    {
        if (_highlight is null || _listPanel is null)
        {
            return;
        }
        var index = SelectedIndex;
        if (index < 0 || ContainerFromIndex(index) is not { IsVisible: true } container || container.Bounds.Height <= 0 || container.Bounds.Width <= 0)
        {
            _highlightTarget = default;
            _highlight.Hide(animate: false);
            _indicator?.Hide(animate: false);
            return;
        }
        var origin = container.TranslatePoint(default, _listPanel);
        if (origin is null)
        {
            return;
        }
        var target = new Rect(origin.Value, container.Bounds.Size);
        if (onlyWhenMoved && _highlight.HasTarget && Near(target, _highlightTarget))
        {
            return;
        }
        _highlightTarget = target;
        var glide = animate && IsLoaded;
        _highlight.MoveTo(target, glide, MotionSpring.Morph);
        if (_indicator is not null)
        {
            // The accent bar on the left edge of the selected tab.
            var inset = Math.Min(IndicatorInset, target.Height / 2 - 2);
            _indicator.MoveTo(new Rect(target.X, target.Y + inset, IndicatorThickness, Math.Max(0, target.Height - inset * 2)), glide, MotionSpring.Morph);
        }
    }

    private static bool Near(Rect a, Rect b)
        => Math.Abs(a.X - b.X) < 0.5 && Math.Abs(a.Y - b.Y) < 0.5 && Math.Abs(a.Width - b.Width) < 0.5 && Math.Abs(a.Height - b.Height) < 0.5;

    private void OnListWheel(object? sender, PointerWheelEventArgs e) => _listScroll?.Stop();

    /// <summary>Scrolls the tab list (not the page around it) so the tab at <paramref name="index"/> is fully visible.</summary>
    private void RevealTab(int index)
    {
        if (_listViewport is null || index < 0 || ContainerFromIndex(index) is not { } container)
        {
            return;
        }
        var size = container.Bounds.Height;
        if (size <= 0)
        {
            return;
        }
        var origin = container.TranslatePoint(default, _listViewport);
        if (origin is null)
        {
            return;
        }
        var viewportSize = _listViewport.Viewport.Height;
        var extentSize = _listViewport.Extent.Height;
        var max = Math.Max(0, extentSize - viewportSize);
        var offset = _listViewport.Offset.Y;
        var start = origin.Value.Y;
        var end = start + size;
        var delta = start < 0 ? start : end > viewportSize ? end - viewportSize : 0;
        if (Math.Abs(delta) <= 0.5)
        {
            return;
        }
        var target = Math.Clamp(offset + delta, 0, max);
        if (_listScroll is null)
        {
            _listScroll = new MotionValue<double>(this, offset, MotionVectors.Double);
            _listScroll.Changed += value =>
            {
                if (_listViewport is not null)
                {
                    _listViewport.Offset = new Vector(_listViewport.Offset.X, value);
                }
            };
        }
        if (!_listScroll.IsAnimating)
        {
            _listScroll.Jump(offset);
        }
        // The smooth spring (Reduced and Off jump inside AnimateTo).
        _listScroll.AnimateTo(target, MotionSpec.Spring(MotionPresets.Smooth));
    }

    #endregion

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new FluidTabControlAutomationPeer(this);

    private sealed class FluidTabControlAutomationPeer : SelectingItemsControlAutomationPeer
    {
        public FluidTabControlAutomationPeer(FluidTabControl owner) : base(owner)
        {
        }

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Tab;
    }
}
