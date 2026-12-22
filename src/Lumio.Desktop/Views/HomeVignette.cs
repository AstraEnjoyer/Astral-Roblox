using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Lumio.Desktop.Views;

// The Home gradients vary along only one axis. Keep that row or column at
// device resolution and let the parent animate opacity over the artwork.
public sealed class HomeVignette : Control
{
    public static readonly StyledProperty<ISolidColorBrush?> TintProperty =
        AvaloniaProperty.Register<HomeVignette, ISolidColorBrush?>(nameof(Tint));
    public ISolidColorBrush? Tint { get => GetValue(TintProperty); set => SetValue(TintProperty, value); }
    public LinearGradientBrush Gradient { get; set; } = new();

    private RenderTargetBitmap? _strip;
    private SolidColorBrush? _animatedTint;
    private Color _color;
    private double _opacity;

    static HomeVignette() => AffectsRender<HomeVignette>(TintProperty);

    public HomeVignette()
    {
        RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == TintProperty && TopLevel.GetTopLevel(this) != null) WatchTint(Tint);
        };
        AttachedToVisualTree += (_, e) =>
        {
            WatchTint(Tint);
            if (e.Root is TopLevel host) host.ScalingChanged += ScalingChanged;
        };
        DetachedFromVisualTree += (_, e) =>
        {
            if (e.Root is TopLevel host) host.ScalingChanged -= ScalingChanged;
            WatchTint(null);
            _strip?.Dispose();
            _strip = null;
        };
    }

    // FadePalette animates a single brush in place without replacing the resource.
    private void WatchTint(ISolidColorBrush? brush)
    {
        if (_animatedTint != null) _animatedTint.PropertyChanged -= TintChanged;
        _animatedTint = brush as SolidColorBrush;
        if (_animatedTint != null) _animatedTint.PropertyChanged += TintChanged;
    }

    private void TintChanged(object? sender, AvaloniaPropertyChangedEventArgs args) => InvalidateVisual();
    private void ScalingChanged(object? sender, EventArgs args) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        if (Tint is not { } tint || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var horizontal = Gradient.StartPoint.Point.Y == Gradient.EndPoint.Point.Y;
        var pixels = horizontal ? Bounds.Width * scale : Bounds.Height * scale;
        int length = Math.Max(1, (int)Math.Round(pixels));
        var size = horizontal ? new PixelSize(length, 1) : new PixelSize(1, length);
        if (_strip == null || _strip.PixelSize != size || _color != tint.Color || _opacity != tint.Opacity)
        {
            _strip?.Dispose();
            _strip = new RenderTargetBitmap(size);
            _color = tint.Color;
            _opacity = tint.Opacity;
            var rect = new Rect(_strip.Size);
            using var dc = _strip.CreateDrawingContext();
            using var mask = dc.PushOpacityMask(Gradient, rect);
            dc.FillRectangle(tint, rect);
        }
        context.DrawImage(_strip, new Rect(Bounds.Size));
    }
}
