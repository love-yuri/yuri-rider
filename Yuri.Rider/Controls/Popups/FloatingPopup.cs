// Ported from TKCode.Arc (src/TKCode.Arc.Core/Primitives/Popups: ArcPopup.cs, ArcPopupFrame.cs and ArcPopupMotions.cs),
// MIT license. Differences from upstream: named FloatingPopup and PopupFrame (a Yuri.Rider.Controls.Popup would replace
// Avalonia's Popup in every file under a Yuri.Rider.Controls namespace, as ChromeWindow's header says of Window); no
// ArcZoom, so the frame hosts the surface as it is; no placement at the pointer and no viewport host, so a surface
// flips and slides inside the window it opens in; one shadow (the ShadowFloating resource) instead of the two token
// resources. How much moves follows MotionPolicy (Yuri.Rider.Motion).

using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>
/// Anchored popup for the app's floating surfaces (menus, the list of a select): Avalonia's <see cref="Popup"/> with
/// Arc's placement (the requested side, <see cref="MarginToAnchor"/> kept whichever way the positioner flips), Arc's
/// floating shadow drawn by a <see cref="PopupFrame"/> around the surface, and Arc's enter / exit motion played on that
/// frame. The surface is hosted in the window's overlay layer. The child should be a <see cref="Border"/> or a
/// templated surface, so the shadow follows its corner radius.
/// </summary>
/// <remarks>
/// <see cref="Popup.Placement"/> is rewritten to <see cref="PlacementMode.Custom"/>; the requested side is kept in
/// <see cref="RequestedPlacement"/>. Closing with an exit motion keeps <see cref="Popup.IsOpen"/> true until the motion
/// finished (the value is coerced), so the host only goes away once the surface is gone; opening again during the exit
/// reverses it from where the surface is.
/// </remarks>
public class FloatingPopup : Popup
{
    /// <summary>Distance the surface travels toward its anchor while entering (Arc popover and menu: 5, tooltip: 3).</summary>
    public static readonly StyledProperty<double> EnterOffsetProperty =
        AvaloniaProperty.Register<FloatingPopup, double>(nameof(EnterOffset), 4);

    /// <summary>Scale the surface grows from while entering.</summary>
    public static readonly StyledProperty<double> EnterScaleProperty =
        AvaloniaProperty.Register<FloatingPopup, double>(nameof(EnterScale), 0.97);

    /// <summary>When true the next open only fades (the warm-up window of tooltips and hover cards).</summary>
    public static readonly StyledProperty<bool> IsInstantProperty =
        AvaloniaProperty.Register<FloatingPopup, bool>(nameof(IsInstant));

    /// <summary>
    /// When true the popup closes without an exit motion at the Full motion level (a select's list vanishes as the
    /// value is committed); Reduced still fades out.
    /// </summary>
    public static readonly StyledProperty<bool> IsExitInstantProperty =
        AvaloniaProperty.Register<FloatingPopup, bool>(nameof(IsExitInstant));

    /// <summary>Gap between the surface and its anchor along the placement side (Arc's <c>sideOffset</c>).</summary>
    public static readonly StyledProperty<double> MarginToAnchorProperty =
        AvaloniaProperty.Register<FloatingPopup, double>(nameof(MarginToAnchor), 8);

    /// <summary>
    /// Whether the popup plays its <see cref="OpenMotion"/> and <see cref="CloseMotion"/>. Code that animates the
    /// <see cref="PopupFrame"/> itself sets it false (with animation priority, which wins over the value the popup
    /// derives from the motion level).
    /// </summary>
    public static readonly StyledProperty<bool> IsMotionEnabledProperty =
        AvaloniaProperty.Register<FloatingPopup, bool>(nameof(IsMotionEnabled), true);

    /// <summary>The side the popup was asked to open on (<see cref="Popup.Placement"/> itself is Custom).</summary>
    public static readonly StyledProperty<PlacementMode?> RequestedPlacementProperty =
        AvaloniaProperty.Register<FloatingPopup, PlacementMode?>(nameof(RequestedPlacement));

    /// <summary>The floating shadow drawn around the surface; the app's <c>ShadowFloating</c> resource unless it is set.</summary>
    public static readonly StyledProperty<BoxShadows> ShadowProperty =
        AvaloniaProperty.Register<FloatingPopup, BoxShadows>(nameof(Shadow));

    /// <inheritdoc cref="EnterOffsetProperty"/>
    public double EnterOffset
    {
        get => GetValue(EnterOffsetProperty);
        set => SetValue(EnterOffsetProperty, value);
    }

    /// <inheritdoc cref="EnterScaleProperty"/>
    public double EnterScale
    {
        get => GetValue(EnterScaleProperty);
        set => SetValue(EnterScaleProperty, value);
    }

    /// <inheritdoc cref="IsInstantProperty"/>
    public bool IsInstant
    {
        get => GetValue(IsInstantProperty);
        set => SetValue(IsInstantProperty, value);
    }

    /// <inheritdoc cref="IsExitInstantProperty"/>
    public bool IsExitInstant
    {
        get => GetValue(IsExitInstantProperty);
        set => SetValue(IsExitInstantProperty, value);
    }

    /// <inheritdoc cref="MarginToAnchorProperty"/>
    public double MarginToAnchor
    {
        get => GetValue(MarginToAnchorProperty);
        set => SetValue(MarginToAnchorProperty, value);
    }

    /// <inheritdoc cref="IsMotionEnabledProperty"/>
    public bool IsMotionEnabled
    {
        get => GetValue(IsMotionEnabledProperty);
        set => SetValue(IsMotionEnabledProperty, value);
    }

    /// <inheritdoc cref="RequestedPlacementProperty"/>
    public PlacementMode? RequestedPlacement
    {
        get => GetValue(RequestedPlacementProperty);
        set => SetValue(RequestedPlacementProperty, value);
    }

    /// <inheritdoc cref="ShadowProperty"/>
    public BoxShadows Shadow
    {
        get => GetValue(ShadowProperty);
        set => SetValue(ShadowProperty, value);
    }

    /// <summary>Motion played on the frame when the popup opens (null: it appears at once).</summary>
    public PopupMotion? OpenMotion { get; set; }

    /// <summary>Motion played on the frame before the popup closes (null: it closes at once).</summary>
    public PopupMotion? CloseMotion { get; set; }

    /// <summary>True when the last placement put the surface on the opposite vertical side of the requested one.</summary>
    public bool IsVerticalFlipped { get; private set; }

    /// <summary>True when the last placement put the surface on the opposite horizontal side of the requested one.</summary>
    public bool IsHorizontalFlipped { get; private set; }

    /// <summary>Raised when <see cref="IsVerticalFlipped"/> or <see cref="IsHorizontalFlipped"/> changes.</summary>
    public event EventHandler? PositionFlipped;

    static FloatingPopup()
    {
        // Defaults, not local values: popups declared in a ControlTemplate set these with template priority, which a
        // local value set in the constructor would silently override.
        IsLightDismissEnabledProperty.OverrideDefaultValue<FloatingPopup>(true);
        // The surfaces sit a few pixels from their anchor while their floating shadow spreads 28–68 px. In the window's
        // overlay layer the shadow is only paint: it covers nothing of the anchor and takes none of its pointer input.
        ShouldUseOverlayLayerProperty.OverrideDefaultValue<FloatingPopup>(true);
        // Coerce rather than react: Popup makes the assigned child its logical child before a changed handler runs, so
        // a handler could no longer move that child into a frame.
        ChildProperty.OverrideMetadata<FloatingPopup>(new StyledPropertyMetadata<Control?>(coerce: static (popup, child) =>
            popup is FloatingPopup floating ? floating.HostChild(child) : child));
        // Closing with an exit motion keeps the popup open until the motion finished.
        IsOpenProperty.OverrideMetadata<FloatingPopup>(new StyledPropertyMetadata<bool>(coerce: static (popup, open) =>
            popup is FloatingPopup floating ? floating.CoerceIsOpen(open) : open));
    }

    private PopupFrame? _frame;
    private MotionValue<double>? _opacity;
    private MotionValue<Vector>? _translate;
    private MotionValue<double>? _scale;
    private readonly MatrixTransform _motionTransform = new();
    private PopupMotion? _playing;
    private bool _frameMoved;
    private bool _exiting;
    private bool _finishingExit;
    private bool _awaitingRest;
    private int _motionGeneration;
    private TopLevel? _dismissTopLevel;
    private bool _forcedNativeWindow;

    /// <summary>Creates the popup closed, asked to open below its anchor.</summary>
    public FloatingPopup()
    {
        // The shadow follows the resource through one observable, which resolves once the popup is in a tree.
        Bind(ShadowProperty, this.GetResourceObservable("ShadowFloating"), Avalonia.Data.BindingPriority.Style);
        SetCurrentValue(RequestedPlacementProperty, PlacementMode.Bottom);
        SetCurrentValue(PlacementProperty, PlacementMode.Custom);
        CustomPopupPlacementCallback = HandlePlacement;
        Opened += HandleOpened;
        Closed += HandleClosed;
        UpdateMotions();
    }

    /// <summary>
    /// The surface that was assigned to <see cref="Popup.Child"/>. Assigned surfaces are hosted in a
    /// <see cref="PopupFrame"/>; code that needs the surface itself reads this instead of <see cref="Popup.Child"/>.
    /// </summary>
    public Control? Surface => Child is PopupFrame frame ? frame.Surface : Child;

    /// <summary>Runs the placement again (after the surface or its anchor changed while open).</summary>
    public void Reposition()
    {
        if (!IsOpen)
        {
            return;
        }
        // Offset changes are the public way to make the popup run its placement again.
        var offset = VerticalOffset;
        SetCurrentValue(VerticalOffsetProperty, offset + 1);
        SetCurrentValue(VerticalOffsetProperty, offset);
    }

    #region Frame

    /// <summary>The element <see cref="Popup.Child"/> actually holds for an assigned surface (reused while it is the same surface).</summary>
    private Control? HostChild(Control? surface)
    {
        if (surface is null or PopupFrame)
        {
            // Release the previous surface so another popup (or the same one later) can host it.
            if (surface is null && _frame is not null)
            {
                _frame.Surface = null;
            }
            return surface;
        }
        if (_frame is null)
        {
            _frame = new PopupFrame();
            _opacity = new MotionValue<double>(_frame, 1, MotionVectors.Double);
            _translate = new MotionValue<Vector>(_frame, default, MotionVectors.Vector);
            _scale = new MotionValue<double>(_frame, 1, MotionVectors.Double);
            _opacity.Changed += _ => ApplyMotion();
            _translate.Changed += _ => ApplyMotion();
            _scale.Changed += _ => ApplyMotion();
            SyncShadow(ShouldUseOverlayLayer);
        }
        if (!ReferenceEquals(_frame.Surface, surface))
        {
            _frame.Surface = null;
            _frame.Surface = surface;
        }
        return _frame;
    }

    /// <summary>
    /// A native popup window (<c>PopupRoot</c>) has no layer for popups: Avalonia only switches that layer on in a
    /// <c>Window</c>, and the switch is internal. A popup anchored inside one would throw ("no overlay layer is found")
    /// when it asks for the overlay layer, so for this open it becomes a native popup window itself.
    /// </summary>
    private void AvoidOverlayLayerInPopupWindow()
    {
        if (!ShouldUseOverlayLayer || (PlacementTarget ?? Parent as Control) is not { } target ||
            TopLevel.GetTopLevel(target) is not PopupRoot)
        {
            return;
        }
        _forcedNativeWindow = true;
        SetCurrentValue(ShouldUseOverlayLayerProperty, false);
    }

    /// <summary>
    /// Gives the frame its shadow. A native popup window clips to its size, so there the frame also takes the room the
    /// shadow needs as its margin. In the overlay layer nothing clips the popup host: the shadow is painted past the
    /// host's bounds and takes no layout room.
    /// </summary>
    private void SyncShadow(bool overlay)
    {
        if (_frame is null)
        {
            return;
        }
        _frame.BoxShadow = Shadow;
        _frame.Margin = overlay ? default : PopupFrame.RoomFor(Shadow);
    }

    #endregion

    #region Placement

    /// <summary>
    /// Runs first, before the margin to the anchor is applied and flips are predicted: a popup anchored somewhere
    /// else than its target (a submenu, beside the whole menu) changes <see cref="CustomPopupPlacement.AnchorRectangle"/>
    /// here.
    /// </summary>
    protected virtual void AdjustPlacementAnchor(CustomPopupPlacement placement)
    {
    }

    /// <summary>
    /// Runs after the placement was resolved (requested side, margin to anchor, flips). Subclasses adjust the final
    /// <paramref name="placement"/> here (motion origins from the flipped side). Offsets and the anchor rectangle are
    /// in the window's client coordinates and place the surface itself; <see cref="CustomPopupPlacement.PopupSize"/>
    /// includes the shadow room <paramref name="shadow"/> around it.
    /// </summary>
    protected virtual void OnPlacementResolved(CustomPopupPlacement placement, Thickness shadow, double marginToAnchor,
                                               bool isOverlayHost, bool flipX, bool flipY)
    {
    }

    /// <summary>True when the surface sits in a native popup window (overlay hosting reports false).</summary>
    protected bool IsHostedInPopupWindow(bool isOverlayHost) =>
        !isOverlayHost && Child is { } child && TopLevel.GetTopLevel(child) is PopupRoot;

    private void HandlePlacement(CustomPopupPlacement placement)
    {
        var requested = RequestedPlacement is { } side && side != PlacementMode.Custom ? side : PlacementMode.Bottom;
        var topLevel = TopLevel.GetTopLevel(placement.Target);
        var isOverlayHost = !(Child is { } child && TopLevel.GetTopLevel(child) is PopupRoot);
        // The shadow room is the frame's margin. The host may or may not leave its child's margin out when it places
        // the popup (that depends on the host's template), so the surface is placed here and only a position is handed
        // to the host (see the end of this method).
        var room = Child is PopupFrame frame ? frame.Margin : placement.Deflate;
        var margin = MarginToAnchor;
        (placement.Anchor, placement.Gravity) = AnchorAndGravity(requested);
        AdjustPlacementAnchor(placement);
        GrowAnchor(placement, requested, margin, isOverlayHost ? default : room);
        var surfaceSize = placement.PopupSize.Deflate(room);
        var bounds = topLevel is null ? (Rect?)null : ConstraintBounds(topLevel, isOverlayHost);
        var (_, flipX, flipY) = bounds is { } predicted ? Resolve(placement, surfaceSize, predicted) : (default, false, false);
        OnPlacementResolved(placement, room, margin, isOverlayHost, flipX, flipY);
        if (bounds is { } final)
        {
            // Flip and slide the surface (without its shadow room) the way the positioner would, then pin the host
            // there: whatever room the host leaves out, the surface lands on the resolved rectangle and the shadow
            // spreads around it. Only resizing a surface that does not fit is left to the positioner.
            (var surface, flipX, flipY) = Resolve(placement, surfaceSize, final);
            var hostRoom = placement.Deflate;
            placement.Anchor = PopupAnchor.TopLeft;
            placement.Gravity = PopupGravity.BottomRight;
            placement.AnchorRectangle = new Rect(surface.X + hostRoom.Left - room.Left, surface.Y + hostRoom.Top - room.Top, 1, 1);
            placement.Offset = default;
            // The host (shadow room included) may reach past the bounds while the surface fits: the positioner
            // resizes only when the surface itself does not fit.
            var resize = PopupPositionerConstraintAdjustment.None;
            if ((placement.ConstraintAdjustment & PopupPositionerConstraintAdjustment.ResizeX) != 0 && !FitsX(surface, final))
            {
                resize |= PopupPositionerConstraintAdjustment.ResizeX;
            }
            if ((placement.ConstraintAdjustment & PopupPositionerConstraintAdjustment.ResizeY) != 0 && !FitsY(surface, final))
            {
                resize |= PopupPositionerConstraintAdjustment.ResizeY;
            }
            placement.ConstraintAdjustment = resize;
        }
        if (flipX != IsHorizontalFlipped || flipY != IsVerticalFlipped)
        {
            IsHorizontalFlipped = flipX;
            IsVerticalFlipped = flipY;
            PositionFlipped?.Invoke(this, EventArgs.Empty);
        }
    }

    private (PopupAnchor Anchor, PopupGravity Gravity) AnchorAndGravity(PlacementMode placement) => placement switch
    {
        PlacementMode.Top => (PopupAnchor.Top, PopupGravity.Top),
        PlacementMode.Left => (PopupAnchor.Left, PopupGravity.Left),
        PlacementMode.Right => (PopupAnchor.Right, PopupGravity.Right),
        PlacementMode.Center => (PopupAnchor.None, PopupGravity.None),
        PlacementMode.AnchorAndGravity => (PlacementAnchor, PlacementGravity),
        PlacementMode.TopEdgeAlignedLeft => (PopupAnchor.TopLeft, PopupGravity.TopRight),
        PlacementMode.TopEdgeAlignedRight => (PopupAnchor.TopRight, PopupGravity.TopLeft),
        PlacementMode.BottomEdgeAlignedLeft => (PopupAnchor.BottomLeft, PopupGravity.BottomRight),
        PlacementMode.BottomEdgeAlignedRight => (PopupAnchor.BottomRight, PopupGravity.BottomLeft),
        PlacementMode.LeftEdgeAlignedTop => (PopupAnchor.TopLeft, PopupGravity.BottomLeft),
        PlacementMode.LeftEdgeAlignedBottom => (PopupAnchor.BottomLeft, PopupGravity.TopLeft),
        PlacementMode.RightEdgeAlignedTop => (PopupAnchor.TopRight, PopupGravity.BottomRight),
        PlacementMode.RightEdgeAlignedBottom => (PopupAnchor.BottomRight, PopupGravity.TopLeft),
        _ => (PopupAnchor.Bottom, PopupGravity.Bottom)
    };

    private static bool IsVertical(PlacementMode placement) => placement is PlacementMode.Top or PlacementMode.Bottom or
        PlacementMode.TopEdgeAlignedLeft or PlacementMode.TopEdgeAlignedRight or
        PlacementMode.BottomEdgeAlignedLeft or PlacementMode.BottomEdgeAlignedRight;

    private static bool IsHorizontal(PlacementMode placement) => placement is PlacementMode.Left or PlacementMode.Right or
        PlacementMode.LeftEdgeAlignedTop or PlacementMode.LeftEdgeAlignedBottom or
        PlacementMode.RightEdgeAlignedTop or PlacementMode.RightEdgeAlignedBottom;

    /// <summary>
    /// The anchor grows by the margin on both sides of the placement axis and the offset along that axis stays the plain
    /// popup offset, so whichever side the positioner picks, the surface lands <paramref name="margin"/> away. A native
    /// popup window carries its shadow inside the window, so there the anchor also grows by the shadow facing it: the
    /// window must not cover the anchor (it would take its pointer input), and the visible gap is margin + shadow.
    /// </summary>
    private static void GrowAnchor(CustomPopupPlacement placement, PlacementMode requested, double margin, Thickness windowShadow)
    {
        var anchor = placement.AnchorRectangle;
        if (IsVertical(requested))
        {
            var above = margin + windowShadow.Bottom;
            var below = margin + windowShadow.Top;
            placement.AnchorRectangle = new Rect(anchor.X, anchor.Y - above, anchor.Width, anchor.Height + above + below);
        }
        else if (IsHorizontal(requested))
        {
            var before = margin + windowShadow.Right;
            var after = margin + windowShadow.Left;
            placement.AnchorRectangle = new Rect(anchor.X - before, anchor.Y, anchor.Width + before + after, anchor.Height);
        }
    }

    /// <summary>
    /// The rectangle the surface flips and slides within: the window's client area without its safe-area insets.
    /// </summary>
    private static Rect ConstraintBounds(TopLevel topLevel, bool isOverlayHost)
    {
        if (!isOverlayHost && topLevel.Screens?.ScreenFromTopLevel(topLevel) is { } screen)
        {
            // A native popup window may leave the window: it stays on the screen's working area.
            var area = screen.WorkingArea;
            return new Rect(topLevel.PointToClient(area.TopLeft), topLevel.PointToClient(area.BottomRight));
        }
        var insets = topLevel.InsetsManager?.SafeAreaPadding ?? default;
        return new Rect(topLevel.ClientSize).Deflate(insets);
    }

    /// <summary>
    /// Where the positioner's rules put a surface of <paramref name="size"/>: on the requested side, flipped to the
    /// opposite side when it does not fit there but fits there, then slid inside <paramref name="bounds"/> (each as the
    /// constraint adjustment allows; horizontal first, as the positioner does).
    /// </summary>
    private static (Rect Surface, bool FlipX, bool FlipY) Resolve(CustomPopupPlacement placement, Size size, Rect bounds)
    {
        var adjustment = placement.ConstraintAdjustment;
        var rect = Unconstrained(placement, placement.Anchor, placement.Gravity, size);
        var flipX = false;
        var flipY = false;
        if ((adjustment & PopupPositionerConstraintAdjustment.FlipX) != 0 && !FitsX(rect, bounds))
        {
            var flipped = Unconstrained(placement, FlipX(placement.Anchor), FlipX(placement.Gravity), size);
            if (FitsX(flipped, bounds))
            {
                rect = rect.WithX(flipped.X);
                flipX = true;
            }
        }
        if ((adjustment & PopupPositionerConstraintAdjustment.SlideX) != 0)
        {
            rect = rect.WithX(Math.Max(rect.X, bounds.X));
            if (rect.Right > bounds.Right)
            {
                rect = rect.WithX(bounds.Right - rect.Width);
            }
        }
        if ((adjustment & PopupPositionerConstraintAdjustment.FlipY) != 0 && !FitsY(rect, bounds))
        {
            var flipped = Unconstrained(placement, FlipY(placement.Anchor), FlipY(placement.Gravity), size);
            if (FitsY(flipped, bounds))
            {
                rect = rect.WithY(flipped.Y);
                flipY = true;
            }
        }
        if ((adjustment & PopupPositionerConstraintAdjustment.SlideY) != 0)
        {
            rect = rect.WithY(Math.Max(rect.Y, bounds.Y));
            if (rect.Bottom > bounds.Bottom)
            {
                rect = rect.WithY(bounds.Bottom - rect.Height);
            }
        }
        return (rect, flipX, flipY);
    }

    private static bool FitsX(Rect rect, Rect bounds) => rect.X >= bounds.X && rect.Right <= bounds.Right;

    private static bool FitsY(Rect rect, Rect bounds) => rect.Y >= bounds.Y && rect.Bottom <= bounds.Bottom;

    private static Rect Unconstrained(CustomPopupPlacement placement, PopupAnchor anchor, PopupGravity gravity, Size size)
    {
        var rect = placement.AnchorRectangle;
        var x = (anchor & PopupAnchor.Left) != 0 ? rect.X : (anchor & PopupAnchor.Right) != 0 ? rect.Right : rect.X + rect.Width / 2;
        var y = (anchor & PopupAnchor.Top) != 0 ? rect.Y : (anchor & PopupAnchor.Bottom) != 0 ? rect.Bottom : rect.Y + rect.Height / 2;
        x += (gravity & PopupGravity.Left) != 0 ? -size.Width : (gravity & PopupGravity.Right) != 0 ? 0 : -size.Width / 2;
        y += (gravity & PopupGravity.Top) != 0 ? -size.Height : (gravity & PopupGravity.Bottom) != 0 ? 0 : -size.Height / 2;
        return new Rect(new Point(x, y) + placement.Offset, size);
    }

    private static PopupAnchor FlipX(PopupAnchor anchor) => (anchor & PopupAnchor.HorizontalMask) switch
    {
        PopupAnchor.Left => (anchor & ~PopupAnchor.HorizontalMask) | PopupAnchor.Right,
        PopupAnchor.Right => (anchor & ~PopupAnchor.HorizontalMask) | PopupAnchor.Left,
        _ => anchor
    };

    private static PopupAnchor FlipY(PopupAnchor anchor) => (anchor & PopupAnchor.VerticalMask) switch
    {
        PopupAnchor.Top => (anchor & ~PopupAnchor.VerticalMask) | PopupAnchor.Bottom,
        PopupAnchor.Bottom => (anchor & ~PopupAnchor.VerticalMask) | PopupAnchor.Top,
        _ => anchor
    };

    private static PopupGravity FlipX(PopupGravity gravity) =>
        (gravity & (PopupGravity.Left | PopupGravity.Right)) switch
        {
            PopupGravity.Left => (gravity & ~PopupGravity.Left) | PopupGravity.Right,
            PopupGravity.Right => (gravity & ~PopupGravity.Right) | PopupGravity.Left,
            _ => gravity
        };

    private static PopupGravity FlipY(PopupGravity gravity) =>
        (gravity & (PopupGravity.Top | PopupGravity.Bottom)) switch
        {
            PopupGravity.Top => (gravity & ~PopupGravity.Top) | PopupGravity.Bottom,
            PopupGravity.Bottom => (gravity & ~PopupGravity.Bottom) | PopupGravity.Top,
            _ => gravity
        };

    #endregion

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property == PlacementProperty && change.GetNewValue<PlacementMode>() is var placement &&
            placement != PlacementMode.Custom)
        {
            // The side is resolved here (margin, flips): keep the requested one and let the positioner call back.
            SetCurrentValue(RequestedPlacementProperty, placement);
            SetCurrentValue(PlacementProperty, PlacementMode.Custom);
        }
        if (change.Property == PlacementProperty || change.Property == RequestedPlacementProperty || change.Property == EnterOffsetProperty ||
            change.Property == EnterScaleProperty || change.Property == IsInstantProperty || change.Property == IsExitInstantProperty ||
            change.Property == MotionPolicy.LevelProperty || change.Property == PlacementTargetProperty)
        {
            UpdateMotions();
        }
        if (change.Property == IsOpenProperty && change.GetNewValue<bool>())
        {
            // Motion level can change while closed (inherited from the placement target).
            UpdateMotions();
            AvoidOverlayLayerInPopupWindow();
            SyncShadow(ShouldUseOverlayLayer);
        }
        else if (change.Property == ShadowProperty || change.Property == ShouldUseOverlayLayerProperty)
        {
            SyncShadow(IsOpen ? IsUsingOverlayLayer : ShouldUseOverlayLayer);
        }
        else if (change.Property == MarginToAnchorProperty || change.Property == RequestedPlacementProperty)
        {
            Reposition();
        }
        base.OnPropertyChanged(change);
    }

    private void UpdateMotions()
    {
        var level = Level();
        IsMotionEnabled = level != MotionLevel.Off;
        var (origin, direction) = OriginFor(RequestedPlacement ?? Placement);
        var fadeOnly = level == MotionLevel.Reduced || IsInstant;
        var offset = direction * EnterOffset;
        // Arc's pickers and selects: opacity on the fast enter tween, travel and scale on the snappy spring (it settles
        // with a slight overshoot, which a 160 ms tween on the transform loses). A menu replaces these with its own.
        OpenMotion = new PopupEnterMotion(origin, offset, EnterScale, fadeOnly,
            duration: fadeOnly ? MotionPresets.Instant : MotionPresets.Fast,
            transformSpec: fadeOnly ? null : MotionSpec.Spring(MotionSpring.Snappy));
        CloseMotion = IsExitInstant && level == MotionLevel.Full
            ? null
            : new PopupExitMotion(origin, 0.98, level == MotionLevel.Reduced);
    }

    private MotionLevel Level() =>
        PlacementTarget is { } target ? MotionPolicy.GetEffectiveLevel(target) : MotionPolicy.GetEffectiveLevel(this);

    /// <summary>Transform origin on the anchor side and the direction the surface travels from.</summary>
    internal static (RelativePoint Origin, Vector Direction) OriginFor(PlacementMode placement) => placement switch
    {
        PlacementMode.Top or PlacementMode.TopEdgeAlignedLeft or PlacementMode.TopEdgeAlignedRight
            => (new RelativePoint(0.5, 1, RelativeUnit.Relative), new Vector(0, 1)),
        PlacementMode.Left or PlacementMode.LeftEdgeAlignedTop or PlacementMode.LeftEdgeAlignedBottom
            => (new RelativePoint(1, 0.5, RelativeUnit.Relative), new Vector(1, 0)),
        PlacementMode.Right or PlacementMode.RightEdgeAlignedTop or PlacementMode.RightEdgeAlignedBottom
            => (new RelativePoint(0, 0.5, RelativeUnit.Relative), new Vector(-1, 0)),
        _ => (new RelativePoint(0.5, 0, RelativeUnit.Relative), new Vector(0, -1))
    };

    #region Motion

    // Code-driven (MotionValue) because ControlTheme transitions cannot express it: the motion runs on the frame the
    // popup creates around its surface (outside any template), the popup may only close after the exit played, and an
    // open during the exit reverses from the values on screen.

    /// <summary>True when <paramref name="motion"/> can play now (motion on, frame on screen).</summary>
    private bool CanAnimate(PopupMotion? motion) =>
        motion is not null && IsMotionEnabled && _frame is { } frame && TopLevel.GetTopLevel(frame) is not null &&
        Level() != MotionLevel.Off;

    private bool CoerceIsOpen(bool open)
    {
        if (open)
        {
            if (_exiting)
            {
                // Opened again during the exit: the popup never closed, the surface comes back from where it is.
                _exiting = false;
                var generation = ++_motionGeneration;
                Dispatcher.UIThread.Post(() =>
                {
                    if (generation == _motionGeneration && IsOpen)
                    {
                        PlayEnter(fromCurrent: true);
                    }
                });
            }
            return true;
        }
        // The host is already gone (light dismiss, Close(), a detached anchor) or the exit finished.
        if (_finishingExit || _frame is not { } frame || !IsInsidePopup(frame))
        {
            return false;
        }
        if (_exiting)
        {
            return true;
        }
        if (!CanAnimate(CloseMotion))
        {
            return false;
        }
        _exiting = true;
        var exit = ++_motionGeneration;
        // Started outside the coercion: the motion values write the frame and may finish at once.
        Dispatcher.UIThread.Post(() => PlayExit(exit));
        return true;
    }

    private void HandleOpened(object? sender, EventArgs e)
    {
        SyncShadow(IsUsingOverlayLayer);
        HookLightDismiss();
        HookAnchorTracking();
        if (!CanAnimate(OpenMotion))
        {
            StopMotion();
            return;
        }
        PlayEnter(fromCurrent: false);
    }

    private void HandleClosed(object? sender, EventArgs e)
    {
        if (_forcedNativeWindow)
        {
            _forcedNativeWindow = false;
            SetCurrentValue(ShouldUseOverlayLayerProperty, true);
        }
        _exiting = false;
        _motionGeneration++;
        UnhookLightDismiss();
        UnhookAnchorTracking();
        StopMotion();
    }

    private void PlayEnter(bool fromCurrent)
    {
        if (OpenMotion is not { } motion || !CanAnimate(motion) || _opacity is null || _translate is null || _scale is null)
        {
            StopMotion();
            return;
        }
        _motionGeneration++;
        _playing = motion;
        if (!fromCurrent)
        {
            _opacity.Jump(motion.Fades ? 0 : 1);
            _translate.Jump(motion.FadeOnly ? default : motion.Offset);
            _scale.Jump(motion.FadeOnly ? 1 : motion.Scale);
        }
        _opacity.AnimateTo(1, motion.OpacitySpec);
        _translate.AnimateTo(default, motion.TransformSpec);
        _scale.AnimateTo(1, motion.TransformSpec);
        AwaitRest();
    }

    private void PlayExit(int generation)
    {
        if (generation != _motionGeneration || !_exiting)
        {
            return;
        }
        if (CloseMotion is not { } motion || !CanAnimate(motion) || _opacity is null || _translate is null || _scale is null)
        {
            FinishExit();
            return;
        }
        _playing = motion;
        _opacity.AnimateTo(motion.Fades ? 0 : 1, motion.OpacitySpec);
        _translate.AnimateTo(motion.FadeOnly ? default : motion.Offset, motion.TransformSpec);
        _scale.AnimateTo(motion.FadeOnly ? 1 : motion.Scale, motion.TransformSpec);
        AwaitRest();
    }

    // The end of a motion is seen on the frame that writes the final values (all three at their targets), not through
    // the values' tasks: those complete on the thread pool, which may run late, while frames keep going. What follows
    // is posted, so the frame's last values are written first.

    private void AwaitRest()
    {
        _awaitingRest = true;
        CheckRest();
    }

    private void CheckRest()
    {
        if (!_awaitingRest || _opacity is null || _translate is null || _scale is null ||
            _opacity.Value != _opacity.Target || _translate.Value != _translate.Target || _scale.Value != _scale.Target)
        {
            return;
        }
        _awaitingRest = false;
        var generation = _motionGeneration;
        Dispatcher.UIThread.Post(() =>
        {
            if (generation != _motionGeneration)
            {
                return;
            }
            if (_exiting)
            {
                FinishExit();
            }
            else
            {
                // At rest: hand the frame back without a transform (nothing is left behind).
                ResetFrame();
            }
        });
    }

    /// <summary>Lets the coerced IsOpen fall to its requested value (false), which closes the host.</summary>
    private void FinishExit()
    {
        _exiting = false;
        _finishingExit = true;
        try
        {
            CoerceValue(IsOpenProperty);
        }
        finally
        {
            _finishingExit = false;
        }
    }

    private void StopMotion()
    {
        _awaitingRest = false;
        if (_frameMoved)
        {
            _opacity?.Jump(1);
            _translate?.Jump(default);
            _scale?.Jump(1);
        }
        ResetFrame();
    }

    private void ApplyMotion()
    {
        if (_frame is not { } frame || _opacity is null || _translate is null || _scale is null)
        {
            return;
        }
        var scale = _scale.Value;
        var translate = _translate.Value;
        frame.Opacity = Math.Clamp(_opacity.Value, 0, 1);
        frame.RenderTransformOrigin = _playing?.Origin ?? RelativePoint.TopLeft;
        _motionTransform.Matrix = Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(translate.X, translate.Y);
        if (!ReferenceEquals(frame.RenderTransform, _motionTransform))
        {
            frame.RenderTransform = _motionTransform;
        }
        _frameMoved = true;
        CheckRest();
    }

    /// <summary>Clears what the popup's own motion wrote on the frame (frames animated by other code are left alone).</summary>
    private void ResetFrame()
    {
        if (!_frameMoved || _frame is not { } frame)
        {
            return;
        }
        _frameMoved = false;
        frame.Opacity = 1;
        if (ReferenceEquals(frame.RenderTransform, _motionTransform))
        {
            frame.RenderTransform = null;
        }
    }

    #endregion

    #region Anchor tracking

    // Avalonia places the popup again when its anchor changes size, not when the anchor moves in the window (a page
    // scrolling under an open menu). The surface stays on its anchor: after every layout pass the anchor's place in
    // the window is compared with the last one.

    private Control? _trackedAnchor;
    private Rect _trackedRect;

    private void HookAnchorTracking()
    {
        UnhookAnchorTracking();
        if (PlacementTarget is not { } anchor)
        {
            return;
        }
        _trackedAnchor = anchor;
        _trackedRect = AnchorRect(anchor);
        anchor.LayoutUpdated += HandleAnchorLayoutUpdated;
    }

    private void UnhookAnchorTracking()
    {
        if (_trackedAnchor is { } anchor)
        {
            anchor.LayoutUpdated -= HandleAnchorLayoutUpdated;
            _trackedAnchor = null;
        }
    }

    private void HandleAnchorLayoutUpdated(object? sender, EventArgs e)
    {
        if (_trackedAnchor is not { } anchor || !IsOpen)
        {
            return;
        }
        var rect = AnchorRect(anchor);
        if (rect == _trackedRect)
        {
            return;
        }
        _trackedRect = rect;
        Reposition();
    }

    private static Rect AnchorRect(Control anchor) =>
        TopLevel.GetTopLevel(anchor) is { } topLevel && anchor.TransformToVisual(topLevel) is { } transform
            ? new Rect(anchor.Bounds.Size).TransformToAABB(transform)
            : default;

    #endregion

    #region Light dismiss

    // Avalonia dismisses a light-dismiss popup from a transparent layer under the popups, closing the host at once. Arc
    // handles presses on that layer first, so the popup leaves with its exit motion (it closes through IsOpen).
    // Popups that pass the dismissing press through to the content below keep Avalonia's handling.

    private void HookLightDismiss()
    {
        UnhookLightDismiss();
        if (!IsLightDismissEnabled || OverlayDismissEventPassThrough)
        {
            return;
        }
        var anchor = PlacementTarget ?? Parent as Visual;
        if (anchor is null || TopLevel.GetTopLevel(anchor) is not { } topLevel)
        {
            return;
        }
        _dismissTopLevel = topLevel;
        topLevel.AddHandler(InputElement.PointerPressedEvent, HandleTopLevelPressed, RoutingStrategies.Tunnel, true);
    }

    private void UnhookLightDismiss()
    {
        if (_dismissTopLevel is { } topLevel)
        {
            topLevel.RemoveHandler(InputElement.PointerPressedEvent, HandleTopLevelPressed);
            _dismissTopLevel = null;
        }
    }

    private void HandleTopLevelPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!IsOpen || !IsLightDismissEnabled || OverlayDismissEventPassThrough || !IsLightDismissLayer(e.Source))
        {
            return;
        }
        e.Handled = true;
        SetCurrentValue(IsOpenProperty, false);
    }

    /// <summary>
    /// The light-dismiss layer is the transparent border a <see cref="VisualLayerManager"/> shows over its content
    /// while a light-dismiss popup is open (the content child is the only other border it hosts directly).
    /// </summary>
    private static bool IsLightDismissLayer(object? source) =>
        source is Border border && border.GetVisualParent() is VisualLayerManager manager && !ReferenceEquals(manager.Child, border);

    #endregion
}

/// <summary>
/// The element a <see cref="FloatingPopup"/> puts between its popup host and its surface. It draws the floating shadow
/// around the surface with the surface's corner radius, carries the popup's motion (its <c>Opacity</c> and
/// <c>RenderTransform</c>, so the shadow fades, travels and scales with the surface) and lays the surface out in a slot
/// that nothing else touches. In the window's overlay layer the shadow is painted past the frame's bounds; in a native
/// popup window, which clips to its size, the frame's <c>Margin</c> is the room the shadow needs.
/// </summary>
public sealed class PopupFrame : Border
{
    private readonly Panel _slot = new();

    /// <summary>Creates an empty frame.</summary>
    public PopupFrame()
    {
        Child = _slot;
    }

    /// <summary>The popup surface this frame hosts.</summary>
    public Control? Surface
    {
        get => _slot.Children.Count > 0 ? _slot.Children[0] : null;
        set
        {
            if (Surface is { } previous)
            {
                previous.PropertyChanged -= HandleSurfacePropertyChanged;
            }
            _slot.Children.Clear();
            if (value is not null)
            {
                _slot.Children.Add(value);
                value.PropertyChanged += HandleSurfacePropertyChanged;
            }
            SyncCornerRadius();
        }
    }

    /// <summary>
    /// In the window's overlay layer the shadow is painted past the host's bounds, so nothing between this frame and its
    /// <see cref="OverlayPopupHost"/> may clip. Fluent's host template (a <see cref="LayoutTransformControl"/>) clips by
    /// default: the shadow would be cut to a hard rectangle, darkening the corners below the rounded ones. The host is
    /// created for each opening, so the values set here do not outlive it.
    /// </summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // A native popup window has no overlay host above the frame (it is the root), so this only acts in the overlay layer.
        if (this.FindAncestorOfType<OverlayPopupHost>() is not { } host)
        {
            return;
        }
        for (var visual = this.GetVisualParent(); visual is not null; visual = visual.GetVisualParent())
        {
            visual.ClipToBounds = false;
            if (ReferenceEquals(visual, host))
            {
                break;
            }
        }
    }

    /// <summary>Room the outer (non-inset) shadows in <paramref name="shadows"/> spread to on each side, in whole pixels.</summary>
    internal static Thickness RoomFor(BoxShadows shadows)
    {
        double left = 0, top = 0, right = 0, bottom = 0;
        foreach (var shadow in shadows)
        {
            if (shadow.IsInset)
            {
                continue;
            }
            // Skia's blur fades out within the blur radius; spread grows the shadow shape itself.
            var reach = Math.Max(0, shadow.Blur) + shadow.Spread;
            left = Math.Max(left, reach - shadow.OffsetX);
            right = Math.Max(right, reach + shadow.OffsetX);
            top = Math.Max(top, reach - shadow.OffsetY);
            bottom = Math.Max(bottom, reach + shadow.OffsetY);
        }
        return new Thickness(Math.Ceiling(left), Math.Ceiling(top), Math.Ceiling(right), Math.Ceiling(bottom));
    }

    private void HandleSurfacePropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Border.CornerRadiusProperty || e.Property == TemplatedControl.CornerRadiusProperty)
        {
            SyncCornerRadius();
        }
    }

    private void SyncCornerRadius()
    {
        CornerRadius = Surface switch
        {
            Border border => border.CornerRadius,
            TemplatedControl templated => templated.CornerRadius,
            _ => default
        };
    }
}

/// <summary>
/// One half (enter or exit) of a <see cref="FloatingPopup"/>'s motion, played on the popup's <see cref="PopupFrame"/> so
/// the floating shadow moves with the surface. The motion runs between the resting pose (opacity 1, no transform) and
/// a hidden pose: <see cref="Offset"/> of travel and <see cref="Scale"/> around <see cref="Origin"/>, faded out when
/// <see cref="Fades"/>. An enter starts at the hidden pose and settles at rest; an exit leaves rest for the hidden pose.
/// Opacity and transform may run on different curves (<see cref="OpacitySpec"/>, <see cref="TransformSpec"/>).
/// </summary>
public abstract class PopupMotion
{
    /// <summary>Transform origin, relative to the surface.</summary>
    public RelativePoint Origin { get; set; } = new(0.5, 0, RelativeUnit.Relative);

    /// <summary>Translation of the hidden pose (toward the anchor).</summary>
    public Vector Offset { get; set; }

    /// <summary>Uniform scale of the hidden pose.</summary>
    public double Scale { get; protected set; } = 1;

    /// <summary>When true only the opacity animates (reduced motion, warm-up opens).</summary>
    public bool FadeOnly { get; set; }

    /// <summary>When true the hidden pose is transparent.</summary>
    public bool Fades { get; set; } = true;

    /// <summary>Timing of the opacity.</summary>
    public abstract MotionSpec OpacitySpec { get; }

    /// <summary>Timing of the travel and scale.</summary>
    public abstract MotionSpec TransformSpec { get; }
}

/// <summary>
/// Enter: origin-aware scale + offset + fade. The opacity runs Arc's enter (fast, ease enter); the travel and scale
/// run on the curve given for them (Arc's pickers and selects: the snappy spring), else on the opacity's tween.
/// </summary>
public sealed class PopupEnterMotion : PopupMotion
{
    private readonly MotionSpec _spec;
    private readonly MotionSpec _transformSpec;

    /// <summary>Creates the enter motion.</summary>
    /// <param name="origin">Transform origin of the scale, relative to the surface.</param>
    /// <param name="offset">Travel toward the anchor.</param>
    /// <param name="scale">Scale the surface grows from.</param>
    /// <param name="fadeOnly">Only the opacity animates.</param>
    /// <param name="duration">Duration of the opacity.</param>
    /// <param name="easing">Curve of the opacity.</param>
    /// <param name="transformSpec">Timing of the travel and scale; the opacity's when null.</param>
    public PopupEnterMotion(RelativePoint origin, Vector offset, double scale = 0.97, bool fadeOnly = false,
                            TimeSpan? duration = null, Easing? easing = null, MotionSpec? transformSpec = null)
    {
        Origin = origin;
        Offset = offset;
        Scale = scale;
        FadeOnly = fadeOnly;
        _spec = MotionSpec.Tween(duration ?? MotionPresets.Fast, easing ?? MotionEasings.Enter);
        _transformSpec = transformSpec ?? _spec;
    }

    /// <inheritdoc />
    public override MotionSpec OpacitySpec => _spec;

    /// <inheritdoc />
    public override MotionSpec TransformSpec => _transformSpec;
}

/// <summary>Exit: shorter than the enter, fades and shrinks slightly toward the origin.</summary>
public sealed class PopupExitMotion : PopupMotion
{
    private readonly MotionSpec _spec;

    /// <summary>Creates the exit motion.</summary>
    /// <param name="origin">Transform origin of the scale, relative to the surface.</param>
    /// <param name="scale">Scale the surface shrinks to.</param>
    /// <param name="fadeOnly">Only the opacity animates.</param>
    /// <param name="duration">Duration of the fade.</param>
    public PopupExitMotion(RelativePoint origin, double scale = 0.98, bool fadeOnly = false, TimeSpan? duration = null)
    {
        Origin = origin;
        Scale = scale;
        FadeOnly = fadeOnly;
        _spec = MotionSpec.Tween(duration ?? MotionPresets.Instant, MotionEasings.Standard);
    }

    /// <inheritdoc />
    public override MotionSpec OpacitySpec => _spec;

    /// <inheritdoc />
    public override MotionSpec TransformSpec => _spec;
}
