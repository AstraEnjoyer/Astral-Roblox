using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Astral.Desktop.Views;

// Only animate visible placeholders. Settle to a neutral surface on slow or unavailable previews.
public sealed class Skeleton : Control
{
    private readonly SolidColorBrush _base = new(Color.FromArgb(30, 130, 138, 158));
    private readonly LinearGradientBrush _light = new()
    {
        StartPoint = new RelativePoint(0, .25, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, .75, RelativeUnit.Relative),
        GradientStops =
        [
            new(Colors.Transparent, 0), new(Color.FromArgb(45, 255, 255, 255), .5), new(Colors.Transparent, 1)
        ]
    };
    private double _position = -1;
    private bool _inView;
    private int _version;

    public Skeleton()
    {
        ClipToBounds = true;
        IsHitTestVisible = false;
        EffectiveViewportChanged += (_, e) =>
        {
            bool visible = e.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            if (_inView == visible) return;
            _inView = visible;
            Start();
        };
        Unloaded += (_, _) => { _inView = false; _version++; };
    }

    private void Start()
    {
        int version = ++_version;
        if (!_inView || TopLevel.GetTopLevel(this) is not MainWindow window) return;
        long start = Stopwatch.GetTimestamp();
        window.RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (version != _version || !IsEffectivelyVisible) return;
            double t = Stopwatch.GetElapsedTime(start).TotalSeconds / 1.25;
            bool active = t < 5 && window.Classes.Contains("motion");
            _position = active ? -Math.Cos(Math.PI * (t % 1)) : -1;
            InvalidateVisual();
            if (active) window.RequestAnimationFrame(Frame);
        }
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(_base, new Rect(Bounds.Size));
        if (_position > -1)
            context.FillRectangle(_light, new Rect(_position * Bounds.Width, 0, Bounds.Width, Bounds.Height));
    }
}
