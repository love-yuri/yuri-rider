using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Yuri.Rider.Controls;

/// <summary>
/// A bar that says something is loading without saying how much: as Arc's Progress, a pill track with a 1 px border
/// and an accent fill inside the rounded clip, so its round end keeps its shape. The fill is not a share of the
/// track here but a piece of it that slides through again and again. It moves while it is shown in a tree, and
/// still elsewhere; it takes no input.
/// </summary>
public sealed class LoadingBar : Control {
    /// <summary>The fill of the track; the muted surface of the theme.</summary>
    public static readonly StyledProperty<IBrush?> TrackBrushProperty =
        AvaloniaProperty.Register<LoadingBar, IBrush?>(nameof(TrackBrush));

    /// <summary>The 1 px border of the track.</summary>
    public static readonly StyledProperty<IBrush?> TrackBorderBrushProperty =
        AvaloniaProperty.Register<LoadingBar, IBrush?>(nameof(TrackBorderBrush));

    /// <summary>The fill that slides through the track.</summary>
    public static readonly StyledProperty<IBrush?> FillBrushProperty =
        AvaloniaProperty.Register<LoadingBar, IBrush?>(nameof(FillBrush));

    /// <summary>How long the fill takes to cross the track once. Default 1.2 seconds.</summary>
    public static readonly StyledProperty<TimeSpan> CycleProperty =
        AvaloniaProperty.Register<LoadingBar, TimeSpan>(nameof(Cycle), TimeSpan.FromSeconds(1.2));

    /// <summary>How much of the track the fill is as wide as, from 0 to 1. Default 0.4.</summary>
    public static readonly StyledProperty<double> FillShareProperty =
        AvaloniaProperty.Register<LoadingBar, double>(nameof(FillShare), 0.4);

    /// <summary>The timer the fill moves by: what invalidates the bar between the frames.</summary>
    private readonly DispatcherTimer _timer;

    /// <summary>Counts from the moment the fill began to move; where it is in its cycle is read off it.</summary>
    private readonly Stopwatch _clock = new();

    /// <summary>The stroke of the track's border; made once and kept while its brush is the same.</summary>
    private IPen? _borderPen;

    /// <summary>Creates a bar that moves as soon as it is shown in a tree.</summary>
    public LoadingBar() {
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1000 / 60), DispatcherPriority.Background, OnTick);
    }

    static LoadingBar() {
        AffectsRender<LoadingBar>(TrackBrushProperty, TrackBorderBrushProperty, FillBrushProperty, FillShareProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<LoadingBar>(false);
    }

    /// <summary>The fill of the track; the muted surface of the theme.</summary>
    public IBrush? TrackBrush { get => GetValue(TrackBrushProperty); set => SetValue(TrackBrushProperty, value); }

    /// <summary>The 1 px border of the track.</summary>
    public IBrush? TrackBorderBrush { get => GetValue(TrackBorderBrushProperty); set => SetValue(TrackBorderBrushProperty, value); }

    /// <summary>The fill that slides through the track.</summary>
    public IBrush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }

    /// <summary>How long the fill takes to cross the track once.</summary>
    public TimeSpan Cycle { get => GetValue(CycleProperty); set => SetValue(CycleProperty, value); }

    /// <summary>How much of the track the fill is as wide as, from 0 to 1.</summary>
    public double FillShare { get => GetValue(FillShareProperty); set => SetValue(FillShareProperty, value); }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change) {
        base.OnPropertyChanged(change);
        if (change.Property == TrackBorderBrushProperty) {
            _borderPen = null;
        } else if (change.Property == IsVisibleProperty) {
            UpdateMovement();
        }
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnAttachedToVisualTree(e);
        UpdateMovement();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e) {
        base.OnDetachedFromVisualTree(e);
        UpdateMovement();
    }

    /// <summary>The fill moves while the bar is shown in a tree, and only then.</summary>
    private void UpdateMovement() {
        bool move = IsVisible && this.IsAttachedToVisualTree();
        if (move && !_timer.IsEnabled) {
            _clock.Restart();
            _timer.Start();
        } else if (!move && _timer.IsEnabled) {
            _timer.Stop();
        }
    }

    private void OnTick(object? sender, EventArgs e) => InvalidateVisual();

    /// <summary>
    /// The track, then the fill: a pill as wide as its share of the track, slid from one end of the track to the other
    /// (whole inside it all the way), drawn inside the clip of the track's rounded inside so that its ends stay round.
    /// </summary>
    public override void Render(DrawingContext context) {
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0) {
            return;
        }

        var radius = size.Height / 2;
        context.DrawRectangle(TrackBrush, null, new RoundedRect(new Rect(size), radius));
        var inner = new Rect(size).Deflate(1);
        if (inner.Width > 0 && inner.Height > 0 && FillBrush is not null) {
            // where the fill is in its cycle: the clock stands still while the bar is not moving
            double phase = Cycle > TimeSpan.Zero && _clock.IsRunning ? (_clock.Elapsed.TotalSeconds / Cycle.TotalSeconds) % 1 : 0;
            double width = inner.Width * Math.Clamp(FillShare, 0.01, 1);
            double x = EaseInOut(phase) * (inner.Width - width);
            using (context.PushClip(new RoundedRect(inner, inner.Height / 2))) {
                context.DrawRectangle(FillBrush, null, new RoundedRect(new Rect(inner.Left + x, inner.Top, width, inner.Height), inner.Height / 2));
            }
        }

        if (TrackBorderBrush is { } borderBrush) {
            _borderPen ??= new Pen(borderBrush, 1);
            context.DrawRectangle(null, _borderPen, new RoundedRect(new Rect(size).Deflate(0.5), radius - 0.5));
        }
    }

    /// <summary>Slows in and out of the crossing, so that the fill arrives and leaves gently.</summary>
    private static double EaseInOut(double phase) => phase < 0.5 ? 4 * phase * phase * phase : 1 - Math.Pow(-2 * phase + 2, 3) / 2;
}
