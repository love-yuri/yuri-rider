// Ported from TKCode.Arc (src/TKCode.Arc/Toggles/Switch/Switch.cs), MIT license. Differences from upstream: the focus ring
// is in the template (under the track) and shows from the keyboard (:focus-visible), where Arc builds it when first
// needed; the window in which a value that arrives with a new data context does not play the stretch is kept here with a
// flag of the data-context updates instead of Arc's ArcMotion settle.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Yuri.Rider.Motion;

namespace Yuri.Rider.Controls;

/// <summary>
/// Arc switch: a tactile toggle for settings that take effect immediately. While pressed the thumb widens toward the
/// other side (its far edge stays where it is); on release it glides across on a critically damped spring. Toggles that
/// did not come from a press (the keyboard, code) play a brief stretch instead. <see cref="ToggleButton.IsChecked" /> is
/// two-way and never null.
/// </summary>
public class Switch : ToggleButton
{
    /// <summary>The thumb's width in pixels; wider while the switch is pressed (the theme styles it).</summary>
    public static readonly StyledProperty<double> ThumbWidthProperty =
        AvaloniaProperty.Register<Switch, double>(nameof(ThumbWidth), 18);

    /// <summary>
    /// The thumb's horizontal offset in pixels. Styled per state (off, checked, pressed) so the glide is a plain
    /// transition; it drives the thumb host's render transform (wired in <see cref="OnApplyTemplate" />). A render-only
    /// offset (instead of a margin) keeps a toggle out of the measure pass.
    /// </summary>
    public static readonly StyledProperty<double> ThumbOffsetProperty =
        AvaloniaProperty.Register<Switch, double>(nameof(ThumbOffset), 0);

    /// <inheritdoc cref="ThumbWidthProperty" />
    public double ThumbWidth
    {
        get => GetValue(ThumbWidthProperty);
        set => SetValue(ThumbWidthProperty, value);
    }

    /// <inheritdoc cref="ThumbOffsetProperty" />
    public double ThumbOffset
    {
        get => GetValue(ThumbOffsetProperty);
        set => SetValue(ThumbOffsetProperty, value);
    }

    private Border? _thumb;
    private ScaleTransform? _thumbScale;
    private TranslateTransform? _thumbOffset;
    private MotionValue<double>? _stretch;
    private long _releasedAt = long.MinValue;
    private bool _inDataContextUpdate;

    /// <summary>Avalonia's <c>ToggleButton</c> styles every subclass as one; this has its own theme.</summary>
    protected override Type StyleKeyOverride => typeof(Switch);

    static Switch()
    {
        // A view model's error on IsChecked reaches the switch (Avalonia's ToggleButton does not ask for it).
        IsCheckedProperty.OverrideMetadata<Switch>(new StyledPropertyMetadata<bool?>(enableDataValidation: true));
    }

    /// <inheritdoc />
    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        // Set here, not through a TemplateBinding in the template: a transform has no templated parent, so the binding
        // would never resolve and the thumb would stay at the off position.
        _thumbOffset = new TranslateTransform(ThumbOffset, 0);
        var thumbHost = e.NameScope.Find<Panel>("PART_ThumbHost");
        if (thumbHost is not null)
        {
            thumbHost.RenderTransform = _thumbOffset;
        }
        _thumb = e.NameScope.Find<Border>("PART_Thumb");
        // The stretch (a scale transform and its motion value) is built on the first keyboard or code toggle: most
        // switches are only ever pressed, and a new template starts it over.
        _thumbScale = null;
        _stretch = null;
    }

    /// <summary>The thumb's rendered horizontal offset in pixels (read from the host's transform, so tests see what is drawn).</summary>
    public double ThumbOffsetX => _thumbOffset?.X ?? 0;

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (IsPressed && IsEnabled)
        {
            _releasedAt = Environment.TickCount64;
        }
        base.OnPointerReleased(e);
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        if (e.Key == Key.Space && IsPressed && IsEnabled)
        {
            _releasedAt = Environment.TickCount64;
        }
        base.OnKeyUp(e);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ThumbOffsetProperty && _thumbOffset is not null)
        {
            _thumbOffset.X = ThumbOffset;
        }
        if (change.Property == IsCheckedProperty && IsLoaded && !_inDataContextUpdate)
        {
            PlayStretch();
        }
    }

    /// <summary>A value that arrives with a new data context is not a toggle: the thumb jumps, no stretch.</summary>
    protected override void OnDataContextBeginUpdate()
    {
        base.OnDataContextBeginUpdate();
        _inDataContextUpdate = true;
    }

    /// <inheritdoc />
    protected override void OnDataContextEndUpdate()
    {
        base.OnDataContextEndUpdate();
        _inDataContextUpdate = false;
    }

    /// <summary>
    /// The 1 → 1.16 → 1 stretch for toggles that did not come from a press. Done in code (not in the theme) because it
    /// depends on how recently the thumb was released, which styles cannot express.
    /// </summary>
    private async void PlayStretch()
    {
        if (_thumb is null || MotionPolicy.GetEffectiveLevel(this) != MotionLevel.Full)
        {
            return;
        }
        var fromPress = Environment.TickCount64 - _releasedAt < 250;
        if (fromPress)
        {
            return;
        }
        if (_stretch is null)
        {
            var scale = new ScaleTransform();
            _thumbScale = scale;
            _thumb.RenderTransform = scale;
            _stretch = new MotionValue<double>(_thumb, 1, MotionVectors.Double);
            _stretch.Changed += v => scale.ScaleX = v;
        }
        var stretch = _stretch;
        await stretch.AnimateTo(1.16, MotionSpec.Tween(TimeSpan.FromSeconds(0.136), MotionEasings.Standard));
        await stretch.AnimateTo(1.0, MotionSpec.Tween(TimeSpan.FromSeconds(0.204), MotionEasings.InOut));
    }
}
