// Ported from TKCode.Arc (src/TKCode.Arc/Content/ArcWindow/WindowCaptionButtons.cs and WindowCaptionButton.cs), MIT
// license. Differences from upstream: no full-screen button, no Rectangle shape of the buttons, no IsPreview (buttons that
// drive nothing), and the geometry is the theme's own (literal sizes), not tokens; the glyphs are the app's Icons.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using AvaloniaButton = Avalonia.Controls.Button;
using AvaloniaWindow = Avalonia.Controls.Window;

namespace Yuri.Rider.Controls;

/// <summary>
/// What minimize and maximize show while the window does not allow them (see
/// <see cref="WindowCaptionButtons.UnavailableCaptionButtons"/>).
/// </summary>
public enum UnavailableCaptionButtonMode
{
    /// <summary>The button stays in place, disabled.</summary>
    Disable,

    /// <summary>The button is hidden; the other buttons close up.</summary>
    Hide
}

/// <summary>
/// Minimize, maximize / restore and close for a window whose content reaches the top (a <see cref="ChromeWindow"/>), placed
/// wherever the app draws its own header. The buttons drive the window they are in and follow it: maximize shows restore
/// while the window is maximized and is disabled while the window cannot grow (<c>CanResize</c> or <c>CanMaximize</c>
/// false), minimize while <c>CanMinimize</c> is false; with <see cref="UnavailableCaptionButtons"/> set to <c>Hide</c> they
/// are hidden instead. On Windows they tell the system what they are, so the maximize button opens Snap Layouts, and the
/// system's own tooltips show over them in place of the app's. <see cref="TitleBar"/> draws its own caption buttons with
/// this control; show one set per window.
/// </summary>
[TemplatePart(MinimizeButtonPart, typeof(AvaloniaButton))]
[TemplatePart(MaximizeButtonPart, typeof(AvaloniaButton))]
[TemplatePart(CloseButtonPart, typeof(AvaloniaButton))]
[TemplatePart(MaximizeGlyphPart, typeof(Glyph))]
[PseudoClasses(MaximizedPseudoClass)]
public class WindowCaptionButtons : TemplatedControl
{
    /// <summary>The minimize button.</summary>
    public const string MinimizeButtonPart = "PART_MinimizeButton";
    /// <summary>The maximize button, which restores while the window is maximized.</summary>
    public const string MaximizeButtonPart = "PART_MaximizeButton";
    /// <summary>The close button.</summary>
    public const string CloseButtonPart = "PART_CloseButton";
    /// <summary>The maximize button's glyph, which follows the window state.</summary>
    public const string MaximizeGlyphPart = "PART_MaximizeGlyph";

    /// <summary>Set while the window is maximized: the maximize button shows restore.</summary>
    public const string MaximizedPseudoClass = ":maximized";

    /// <summary>
    /// Set while the buttons carry caption roles where the system shows its own tooltips over them (Windows): the theme
    /// then leaves its tooltips off, so only one shows.
    /// </summary>
    internal const string SystemCaptionTipsPseudoClass = ":system-caption-tips";

    /// <summary>Width and height of minimize, maximize and close (Arc: 30 px).</summary>
    internal const double ButtonSize = 30;

    /// <summary>Between two buttons (Arc: 4 px).</summary>
    internal const double ButtonSpacing = 4;

    /// <summary>
    /// The minimize and close glyphs (Arc: 15 px). Even, like the other two: a 30 px button centers an even glyph on a
    /// whole pixel, so the three line up (a 15 px one lands half a pixel low, a 13 px one half a pixel high).
    /// </summary>
    internal const double GlyphSize = 16;

    /// <summary>The maximize square is drawn smaller than the other glyphs so it reads at the same weight (Arc: 13 px).</summary>
    internal const double MaximizeGlyphSize = 14;

    /// <summary>The restore glyph (two squares; Arc: 14 px).</summary>
    internal const double RestoreGlyphSize = 16;

    /// <summary>Shows the minimize button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowMinimizeButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowMinimizeButton), true);

    /// <summary>Shows the maximize / restore button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowMaximizeButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowMaximizeButton), true);

    /// <summary>Shows the close button. True by default.</summary>
    public static readonly StyledProperty<bool> ShowCloseButtonProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, bool>(nameof(ShowCloseButton), true);

    /// <summary>
    /// What minimize and maximize show while the window does not allow them (<c>CanMinimize</c>, or <c>CanResize</c> and
    /// <c>CanMaximize</c>, false): <c>Disable</c> (the default) keeps them disabled, <c>Hide</c> hides them. Inherited, so it
    /// can be set on the window (<see cref="ChromeWindow"/>) or a <see cref="TitleBar"/>.
    /// </summary>
    public static readonly StyledProperty<UnavailableCaptionButtonMode> UnavailableCaptionButtonsProperty =
        AvaloniaProperty.Register<WindowCaptionButtons, UnavailableCaptionButtonMode>(nameof(UnavailableCaptionButtons),
            inherits: true);

    private AvaloniaWindow? _window;
    private AvaloniaButton? _minimize;
    private AvaloniaButton? _maximize;
    private AvaloniaButton? _close;
    private Glyph? _maximizeGlyph;
    private bool _systemShowsCaptionTips = OperatingSystem.IsWindows();

    /// <inheritdoc cref="ShowMinimizeButtonProperty"/>
    public bool ShowMinimizeButton
    {
        get => GetValue(ShowMinimizeButtonProperty);
        set => SetValue(ShowMinimizeButtonProperty, value);
    }

    /// <inheritdoc cref="ShowMaximizeButtonProperty"/>
    public bool ShowMaximizeButton
    {
        get => GetValue(ShowMaximizeButtonProperty);
        set => SetValue(ShowMaximizeButtonProperty, value);
    }

    /// <inheritdoc cref="ShowCloseButtonProperty"/>
    public bool ShowCloseButton
    {
        get => GetValue(ShowCloseButtonProperty);
        set => SetValue(ShowCloseButtonProperty, value);
    }

    /// <inheritdoc cref="UnavailableCaptionButtonsProperty"/>
    public UnavailableCaptionButtonMode UnavailableCaptionButtons
    {
        get => GetValue(UnavailableCaptionButtonsProperty);
        set => SetValue(UnavailableCaptionButtonsProperty, value);
    }

    /// <summary>
    /// Whether the system shows its own tooltip over a button that carries a caption role. Windows does (it answers the
    /// non-client hit test with HTMINBUTTON, HTMAXBUTTON or HTCLOSE and shows its localized tooltip there), so the app's
    /// tooltip stays off for those buttons and only one shows.
    /// </summary>
    internal bool SystemShowsCaptionTips
    {
        get => _systemShowsCaptionTips;
        set
        {
            if (_systemShowsCaptionTips != value)
            {
                _systemShowsCaptionTips = value;
                SyncRoles();
            }
        }
    }

    /// <summary>The window the buttons drive, or null (not in a window).</summary>
    internal AvaloniaWindow? Window => _window;

    /// <summary>
    /// The buttons of a <see cref="TitleBar"/>'s template: the bar decides which window they drive (only its own window's,
    /// and only while it draws them), so they never look for one themselves.
    /// </summary>
    private bool IsInTitleBar => TemplatedParent is TitleBar;

    /// <summary>Maximizes a normal window and restores a maximized one; does nothing when the window cannot be maximized.</summary>
    internal static void ToggleMaximize(AvaloniaWindow? window)
    {
        if (window is null || !window.CanResize || !window.CanMaximize)
        {
            return;
        }
        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    /// <summary>Called by the hosting <see cref="TitleBar"/>: the window to drive, or null for none.</summary>
    internal void Drive(AvaloniaWindow? window) => Attach(window);

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Unhook(_minimize, OnMinimizeClick);
        Unhook(_maximize, OnMaximizeClick);
        Unhook(_close, OnCloseClick);

        _minimize = e.NameScope.Find<AvaloniaButton>(MinimizeButtonPart);
        _maximize = e.NameScope.Find<AvaloniaButton>(MaximizeButtonPart);
        _close = e.NameScope.Find<AvaloniaButton>(CloseButtonPart);
        _maximizeGlyph = e.NameScope.Find<Glyph>(MaximizeGlyphPart);
        Hook(_minimize, OnMinimizeClick);
        Hook(_maximize, OnMaximizeClick);
        Hook(_close, OnCloseClick);
        SyncRoles();
        SyncButtons();
        SyncState();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!IsInTitleBar)
        {
            Attach(TopLevel.GetTopLevel(this) as AvaloniaWindow);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Attach(null);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowMinimizeButtonProperty || change.Property == ShowMaximizeButtonProperty
            || change.Property == UnavailableCaptionButtonsProperty)
        {
            SyncButtons();
        }
    }

    private void Attach(AvaloniaWindow? window)
    {
        if (ReferenceEquals(window, _window))
        {
            return;
        }
        _window?.PropertyChanged -= OnWindowPropertyChanged;
        _window = window;
        window?.PropertyChanged += OnWindowPropertyChanged;
        SyncRoles();
        SyncButtons();
        SyncState();
    }

    /// <summary>
    /// While the buttons drive a window they tell the system what they are: on Windows a press on them is the system's
    /// minimize, maximize or close, and pointing at maximize opens Snap Layouts on Windows 11. Elsewhere the roles let the
    /// press through to the buttons. Buttons that drive nothing have no role. Where the system shows its own tooltip over a
    /// button with a role (<see cref="SystemShowsCaptionTips"/>), the theme's tooltips are turned off
    /// (<see cref="SystemCaptionTipsPseudoClass"/>, read by the theme), so the two never show together.
    /// </summary>
    private void SyncRoles()
    {
        var driven = _window is not null;
        SetRole(_minimize, driven ? WindowDecorationsElementRole.MinimizeButton : WindowDecorationsElementRole.None);
        SetRole(_maximize, driven ? WindowDecorationsElementRole.MaximizeButton : WindowDecorationsElementRole.None);
        SetRole(_close, driven ? WindowDecorationsElementRole.CloseButton : WindowDecorationsElementRole.None);
        // The theme gives the buttons the app's tooltips only without this pseudo class.
        PseudoClasses.Set(SystemCaptionTipsPseudoClass, driven && SystemShowsCaptionTips);
    }

    private static void SetRole(AvaloniaButton? button, WindowDecorationsElementRole role)
    {
        if (button is not null)
        {
            WindowDecorationProperties.SetElementRole(button, role);
        }
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == AvaloniaWindow.WindowStateProperty)
        {
            SyncState();
        }
        else if (e.Property == AvaloniaWindow.CanResizeProperty
                 || e.Property == AvaloniaWindow.CanMaximizeProperty
                 || e.Property == AvaloniaWindow.CanMinimizeProperty)
        {
            SyncButtons();
        }
    }

    /// <summary>Maximize shows restore while the window is maximized: glyph here, tooltip and name in the theme.</summary>
    private void SyncState()
    {
        var state = _window?.WindowState ?? WindowState.Normal;
        PseudoClasses.Set(MaximizedPseudoClass, state == WindowState.Maximized);
        if (_maximizeGlyph is not null)
        {
            _maximizeGlyph.Data = state == WindowState.Maximized ? Icons.Copy : Icons.Square;
            _maximizeGlyph.Size = state == WindowState.Maximized ? RestoreGlyphSize : MaximizeGlyphSize;
        }
    }

    /// <summary>
    /// The buttons follow what the window allows: a button the window does not allow is disabled, or hidden with
    /// <see cref="UnavailableCaptionButtonMode.Hide"/>. With no window to drive they stay enabled and shown.
    /// </summary>
    private void SyncButtons()
    {
        var window = _window;
        var hide = UnavailableCaptionButtons == UnavailableCaptionButtonMode.Hide;
        var canMinimize = window is null || window.CanMinimize;
        var canMaximize = window is null || (window.CanResize && window.CanMaximize);
        if (_minimize is not null)
        {
            _minimize.IsEnabled = canMinimize;
            _minimize.IsVisible = ShowMinimizeButton && (canMinimize || !hide);
        }
        if (_maximize is not null)
        {
            _maximize.IsEnabled = canMaximize;
            _maximize.IsVisible = ShowMaximizeButton && (canMaximize || !hide);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        _window?.WindowState = WindowState.Minimized;
    }

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize(_window);

    private void OnCloseClick(object? sender, RoutedEventArgs e) => _window?.Close();

    private static void Hook(AvaloniaButton? button, EventHandler<RoutedEventArgs> handler)
    {
        button?.Click += handler;
    }

    private static void Unhook(AvaloniaButton? button, EventHandler<RoutedEventArgs> handler)
    {
        button?.Click -= handler;
    }
}
