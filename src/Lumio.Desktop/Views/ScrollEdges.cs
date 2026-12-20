using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.VisualTree;
using SkiaSharp;

namespace Lumio.Desktop.Views;

/// <summary>Overlay for a sibling vertical viewport. Only soften an edge if there is more content past it.</summary>
public sealed class ScrollEdges : Control
{
    private ScrollViewer? _viewer;
    private double _top, _bottom, _height;

    private double _pageBlur, _scrollBlur;
    internal double PageBlur { set { if (_pageBlur != value) { _pageBlur = value; InvalidateVisual(); } } }
    internal double ScrollBlur { set { if (_scrollBlur != value) { _scrollBlur = value; InvalidateVisual(); } } }

    public ScrollEdges()
    {
        IsHitTestVisible = false;
        SizeChanged += (_, _) => Update();
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        if (Parent is not Panel panel) return;
        _viewer = panel.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        if (_viewer == null) return;
        _viewer.ScrollChanged += Changed;
        Update();
    }

    protected override void OnUnloaded(RoutedEventArgs e)
    {
        if (_viewer != null)
        {
            _viewer.ScrollChanged -= Changed;
            _viewer.OpacityMask = null;
            _viewer = null;
        }
        _top = _bottom = _height = 0;
        base.OnUnloaded(e);
    }

    private void Changed(object? sender, ScrollChangedEventArgs e) => Update();

    private void Update()
    {
        if (_viewer == null || Bounds.Height <= 0) return;
        var h = Bounds.Height;
        double depth = Math.Min(24, h * .055);
        var top = Math.Clamp(_viewer.Offset.Y, 0, depth);
        var bottom = Math.Clamp(_viewer.Extent.Height - _viewer.Viewport.Height - _viewer.Offset.Y, 0, depth);
        if (top == _top && bottom == _bottom && h == _height) return;
        (_top, _bottom, _height) = (top, bottom, h);
        // The mask fades through to the window backdrop, including translucent windows.
        _viewer.OpacityMask = top + bottom == 0 ? null : new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new(top > 0 ? Colors.Transparent : Colors.Black, 0),
                new(Color.FromArgb(172, 0, 0, 0), top * .52 / h),
                new(Colors.Black, top / h),
                new(Colors.Black, 1 - bottom / h),
                new(Color.FromArgb(172, 0, 0, 0), 1 - bottom * .52 / h),
                new(bottom > 0 ? Colors.Transparent : Colors.Black, 1)
            }
        };
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var spread = Math.Max(_pageBlur, _scrollBlur);
        if (spread > .25) context.Custom(new BlurStrip(new Rect(Bounds.Size), false, spread));
        if (_top >= 4) context.Custom(new BlurStrip(new Rect(0, 0, Bounds.Width, _top), true));
        if (_bottom >= 4) context.Custom(new BlurStrip(new Rect(0, Bounds.Height - _bottom, Bounds.Width, _bottom), false));
    }

    // Only sample visible pixels. During vertical movement blend two low-opacity samples
    // along the direction of travel, independent of the length of the feed.
    private sealed class BlurStrip(Rect bounds, bool top, double spread = 0) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => false;
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease?.SkSurface is not { } surface) return;
            var canvas = lease.SkCanvas;
            var matrix = canvas.TotalMatrix;
            var rect = matrix.MapRect(new SKRect((float)bounds.X, (float)bounds.Y, (float)bounds.Right, (float)bounds.Bottom));
            var area = new SKRectI((int)Math.Ceiling(rect.Left), (int)Math.Ceiling(rect.Top),
                (int)Math.Floor(rect.Right), (int)Math.Floor(rect.Bottom));
            if (area.Width <= 0 || area.Height <= 1 || area.Left < 0 || area.Top < 0) return;
            using var image = surface.Snapshot(area);
            if (image == null || image.Width != area.Width || image.Height != area.Height) return;
            if (spread > 0)
            {
                using var saved = new SKAutoCanvasRestore(canvas, true);
                canvas.ResetMatrix();
                canvas.ClipRect(new SKRect(area.Left, area.Top, area.Right, area.Bottom));
                float shift = (float)spread * matrix.ScaleY;
                using var sample = new SKPaint
                {
                    Color = SKColors.White.WithAlpha((byte)(38 * Math.Min(1, spread))),
                    FilterQuality = SKFilterQuality.Low
                };
                canvas.DrawImage(image, area.Left, area.Top - shift, sample);
                canvas.DrawImage(image, area.Left, area.Top + shift, sample);
                return;
            }
            using var source = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            using var falloff = SKShader.CreateLinearGradient(
                new SKPoint(0, top ? 0 : area.Height), new SKPoint(0, top ? area.Height : 0),
                [new SKColor(0, 0, 0, 220), SKColors.Transparent], null, SKShaderTileMode.Clamp);
            using var gradient = SKShader.CreateCompose(source, falloff, SKBlendMode.DstIn);
            var radius = Math.Clamp(1.8f * matrix.ScaleY, 1, 6);
            using var filter = SKImageFilter.CreateBlur(radius, radius, SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = gradient, ImageFilter = filter };
            using var restore = new SKAutoCanvasRestore(canvas, true);
            canvas.ResetMatrix();
            canvas.Translate(area.Left, area.Top);
            canvas.ClipRect(new SKRect(0, 0, area.Width, area.Height));
            canvas.DrawRect(0, 0, area.Width, area.Height, paint);
        }
    }
}
