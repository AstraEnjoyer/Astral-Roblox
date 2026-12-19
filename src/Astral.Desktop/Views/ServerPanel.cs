using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;

namespace Astral.Desktop.Views;

// Measure the list at its natural height and reveal it through a moving clip.
// A response arriving mid-animation retargets from the current height.
public sealed class ServerPanel : Decorator
{
    public static readonly StyledProperty<bool> ExpandedProperty =
        AvaloniaProperty.Register<ServerPanel, bool>(nameof(Expanded));
    public bool Expanded { get => GetValue(ExpandedProperty); set => SetValue(ExpandedProperty, value); }
    static ServerPanel() => AffectsMeasure<ServerPanel>(ExpandedProperty);

    private double _height, _target, _natural;
    private int _version;
    public ServerPanel() => ClipToBounds = true;

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Child == null) return default;
        Child.IsEnabled = Expanded;
        Child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        _natural = Child.DesiredSize.Height;
        var target = Expanded ? _natural : 0;
        if (_target != target)
        {
            _target = target;
            int version = ++_version;
            if (TopLevel.GetTopLevel(this) is MainWindow window && window.Classes.Contains("motion"))
            {
                double from = _height;
                long start = Stopwatch.GetTimestamp();
                window.RequestAnimationFrame(Frame);
                void Frame(TimeSpan _)
                {
                    if (version != _version) return;
                    double t = IsLoaded && window.Classes.Contains("motion")
                        ? Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 320) : 1;
                    _height = from + (target - from) * (t * t * (3 - 2 * t));
                    InvalidateMeasure();
                    if (t < 1) window.RequestAnimationFrame(Frame);
                }
            }
            else _height = target;
        }
        return new Size(Child.DesiredSize.Width, _height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(0, 0, finalSize.Width, _natural));
        return finalSize;
    }
}
