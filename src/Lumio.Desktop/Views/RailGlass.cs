using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Lumio.Desktop.Views;

// Sample only the rounded island beneath the controls, never the controls or the whole window.
// The themed tint also works when a rendering backend cannot supply a surface.
public sealed class RailGlass : Control
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty = Border.BackgroundProperty.AddOwner<RailGlass>();
    public IBrush? Background { get => GetValue(BackgroundProperty); set => SetValue(BackgroundProperty, value); }
    static RailGlass() => AffectsRender<RailGlass>(BackgroundProperty);

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width > 0 && Bounds.Height > 0)
            context.Custom(new Frost(new Rect(Bounds.Size), 26));
        context.DrawRectangle(Background, null, new Rect(Bounds.Size), 26, 26);
    }

    private sealed class Frost(Rect bounds, double radius) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point p) => Bounds.Contains(p);
        public void Dispose() { }
        public bool Equals(ICustomDrawOperation? other) => other is Frost frost && frost.Bounds == Bounds;

        public void Render(ImmediateDrawingContext context)
        {
            using var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>()?.Lease();
            if (lease?.SkSurface is not { } surface) return;
            var canvas = lease.SkCanvas;
            var transform = canvas.TotalMatrix;
            var rect = transform.MapRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            var area = SKRectI.Ceiling(rect);
            if (area.Left < 0 || area.Top < 0 || area.IsEmpty) return;
            using var image = surface.Snapshot(area);
            if (image == null || image.Width != area.Width || image.Height != area.Height) return;
            using var saved = new SKAutoCanvasRestore(canvas, true);
            canvas.ResetMatrix();
            var corner = (float)radius * transform.ScaleX;
            using var shape = new SKRoundRect(rect, corner, corner);
            canvas.ClipRoundRect(shape, antialias: true);
            var sigma = Math.Clamp(10 * transform.ScaleY, 1, 24);
            using var filter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp);
            // Extend edge pixels into the blur kernel. Replace the sampled pixels so
            // a translucent Windows backdrop is not composited over itself twice.
            using var shader = image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, ImageFilter = filter, BlendMode = SKBlendMode.Src };
            canvas.Translate(area.Left, area.Top);
            canvas.DrawPaint(paint);
        }
    }
}
