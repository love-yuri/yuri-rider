using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Styling;

namespace Yuri.Rider.Controls;

/// <summary>
/// Draws a stroked glyph (<see cref="Icons"/>, a 24 × 24 grid). <see cref="StrokeThickness"/> is in units of that grid, so
/// the stroke scales with <see cref="Size"/>. The stroke takes <see cref="Foreground"/>, which is inherited
/// (<c>TextElement.Foreground</c>); where nothing above the glyph sets one, it takes the frame's text color
/// (<c>ChromeForeground</c>) so it never draws invisibly.
/// </summary>
public class Glyph : Control
{
    /// <summary>The outline to draw; nothing while it is null.</summary>
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<Glyph, Geometry?>(nameof(Data));

    /// <summary>The width and the height of the glyph; 16 by default.</summary>
    public static readonly StyledProperty<double> SizeProperty =
        AvaloniaProperty.Register<Glyph, double>(nameof(Size), 16);

    /// <summary>The width of the stroke, in units of the glyph's 24 × 24 grid.</summary>
    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<Glyph, double>(nameof(StrokeThickness), 1.75);

    /// <summary>The brush of the stroke: the foreground of the text, which the glyph inherits.</summary>
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Glyph>();

    /// <summary>The frame's text color, bound only while <see cref="Foreground"/> is null, so it follows the theme.</summary>
    private static readonly StyledProperty<IBrush?> FallbackForegroundProperty =
        AvaloniaProperty.Register<Glyph, IBrush?>("FallbackForeground");

    static Glyph()
    {
        AffectsMeasure<Glyph>(SizeProperty);
        AffectsRender<Glyph>(DataProperty, StrokeThicknessProperty, ForegroundProperty, FallbackForegroundProperty);
        // Null rather than TextElement's black when nothing above the glyph sets a Foreground: the glyph then takes the
        // frame's text color, which black is not in the dark theme. An inherited or explicit Foreground still wins.
        ForegroundProperty.OverrideDefaultValue<Glyph>(null);
        IsHitTestVisibleProperty.OverrideDefaultValue<Glyph>(false);
    }

    /// <summary>The outline to draw; nothing while it is null.</summary>
    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    /// <summary>The width and the height of the glyph; 16 by default.</summary>
    public double Size
    {
        get => GetValue(SizeProperty);
        set => SetValue(SizeProperty, value);
    }

    /// <summary>The width of the stroke, in units of the glyph's 24 × 24 grid.</summary>
    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    /// <summary>
    /// The stroke brush. Inherited like <c>TextElement.Foreground</c>, but null (not black) when nothing above the glyph sets
    /// one; while it is null the glyph draws with the frame's text color instead.
    /// </summary>
    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    private IDisposable? _fallbackBinding;
    private Pen? _pen;
    private IBrush? _penBrush;
    private double _penThickness;

    /// <inheritdoc />
    protected override Size MeasureOverride(Size availableSize) => new(Size, Size);

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UpdateFallback();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _fallbackBinding?.Dispose();
        _fallbackBinding = null;
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ForegroundProperty)
        {
            UpdateFallback();
        }
        else if (change.Property == ThemeVariantScope.ActualThemeVariantProperty && Foreground is null)
        {
            // The last-resort brush (no frame color in reach) follows the light or dark variant.
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Binds the frame's text color while the glyph is in a tree and has no Foreground of its own or from above; most glyphs
    /// inherit one and never bind.
    /// </summary>
    private void UpdateFallback()
    {
        var wanted = Foreground is null && VisualRoot is not null;
        if (wanted && _fallbackBinding is null)
        {
            _fallbackBinding = Bind(FallbackForegroundProperty,
                this.GetResourceObservable("ChromeForeground", static value => value as IBrush));
        }
        else if (!wanted && _fallbackBinding is not null)
        {
            _fallbackBinding.Dispose();
            _fallbackBinding = null;
            ClearValue(FallbackForegroundProperty);
        }
    }

    /// <summary>
    /// The brush the stroke takes: <see cref="Foreground"/>, else the frame's text color, else black (white on a dark
    /// theme variant) when there is none in reach.
    /// </summary>
    private IBrush EffectiveForeground =>
        Foreground
        ?? GetValue(FallbackForegroundProperty)
        ?? (ActualThemeVariant == ThemeVariant.Dark ? Brushes.White : Brushes.Black);

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var data = Data;
        if (data is null)
        {
            return;
        }
        var brush = EffectiveForeground;
        if (_pen is null || !ReferenceEquals(_penBrush, brush) || Math.Abs(_penThickness - StrokeThickness) > double.Epsilon)
        {
            _pen = new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
            _penBrush = brush;
            _penThickness = StrokeThickness;
        }
        var scale = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        var offsetX = (Bounds.Width - 24 * scale) / 2;
        var offsetY = (Bounds.Height - 24 * scale) / 2;
        using (context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offsetX, offsetY)))
        {
            context.DrawGeometry(null, _pen, data);
        }
    }
}
