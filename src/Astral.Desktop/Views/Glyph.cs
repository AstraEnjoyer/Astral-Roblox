using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Astral.Desktop.Views;

// Sidebar icons have a second silhouette for the selected state. All glyphs share a 24-unit view box and inherit the text color of their control.
public class Glyph : Control
{
    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<Glyph>();
    public static readonly StyledProperty<string> KindProperty =
        AvaloniaProperty.Register<Glyph, string>(nameof(Kind), "Star");
    public IBrush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }

    private static readonly Dictionary<string, StreamGeometry> Icons = new Dictionary<string, string>
    {
        ["Avatar"] = "M5 21V19C5 12 19 12 19 19V21ZM7.6 7a4.4 4.4 0 1 0 8.8 0a4.4 4.4 0 1 0 -8.8 0",
        ["Home"] = "M3 10L12 2.8 21 10V19Q21 21 19 21H15V14H9V21H5Q3 21 3 19Z",
        ["Layers"] = "M2 7L12 2L22 7L12 12Z M2 12L12 17L22 12 M2 17L12 22L22 17",
        ["Sliders"] = "M3 6H7 M11 6H21 M3 12H14 M18 12H21 M3 18H5 M9 18H21 M7 6a2 2 0 1 0 4 0a2 2 0 1 0 -4 0 M14 12a2 2 0 1 0 4 0a2 2 0 1 0 -4 0 M5 18a2 2 0 1 0 4 0a2 2 0 1 0 -4 0",
        ["Monitor"] = "M4 3.5H20Q22 3.5 22 5.5V15Q22 17 20 17H4Q2 17 2 15V5.5Q2 3.5 4 3.5ZM12 17V21M8 21H16",
        ["History"] = "M3 4V9H8M3.4 8.5A9 9 0 1 1 3.5 15M12 7V12L15.5 14",
        ["Settings"] = "M10 2H14L14.8 4.6L17 5.9L19.7 5.3L21.7 8.7L19.8 10.8V13.2L21.7 15.3L19.7 18.7L17 18.1L14.8 19.4L14 22H10L9.2 19.4L7 18.1L4.3 18.7L2.3 15.3L4.2 13.2V10.8L2.3 8.7L4.3 5.3L7 5.9L9.2 4.6Z M8.6 12a3.4 3.4 0 1 0 6.8 0a3.4 3.4 0 1 0 -6.8 0",
        ["Info"] = "M2.5 12a9.5 9.5 0 1 0 19 0a9.5 9.5 0 1 0 -19 0 M12 11V16 M12 7.8V8",
        ["External"] = "M5 19L19 5M6 5H19V18",
        ["Globe"] = "M2.5 12a9.5 9.5 0 1 0 19 0a9.5 9.5 0 1 0 -19 0M2.5 12H21.5M12 2.5C6.8 6 6.8 18 12 21.5C17.2 18 17.2 6 12 2.5",
        ["Pulse"] = "M2 12H7L10 3L14 21L17 12H22",
        ["Panel"] = "M5 3.5H19Q22 3.5 22 6.5V17.5Q22 20.5 19 20.5H5Q2 20.5 2 17.5V6.5Q2 3.5 5 3.5ZM9 4V20",
        ["Moon"] = "M20.8 14A9.3 9.3 0 0 1 10 3.2A8.4 8.4 0 1 0 20.8 14Z",
        ["Sun"] = "M7.5 12a4.5 4.5 0 1 0 9 0a4.5 4.5 0 1 0 -9 0 M12 1V3M12 21V23M1 12H3M21 12H23M4 4L5.5 5.5M18.5 18.5L20 20M4 20L5.5 18.5M18.5 5.5L20 4",
        ["Refresh"] = "M20.5 9A9 9 0 0 0 3 11M21 4V9H16M3.5 15A9 9 0 0 0 21 13M3 20V15H8",
        ["Arrow"] = "M4 12H20M13 5L20 12L13 19",
        ["Chevron"] = "M9 6L15 12L9 18",
        ["Check"] = "M5 12L10 17L19 7",
        ["Bolt"] = "M14 2L3 14H11L10 22L21 10H13Z",
        ["Gem"] = "M2 9L7 3H17L22 9L12 21Z M2 9H22 M12 21L8 9L12 3L16 9L12 21",
        ["Box"] = "M12 2L21 7V17L12 22L3 17V7ZM3 7L12 12L21 7M12 12V22M7.5 4.5L16.5 9.5",
        ["Minimize"] = "M3 4H21V20H3ZM7 16H17",
        ["Star"] = "M12 2Q13 11 22 12Q13 13 12 22Q11 13 2 12Q11 11 12 2Z",
        ["Close"] = "M5 5L19 19M5 19L19 5",
        ["Plus"] = "M4 12H20M12 4V20",
        ["Dash"] = "M4 12H20",
        ["Search"] = "M3 10.5a7.5 7.5 0 1 0 15 0a7.5 7.5 0 1 0 -15 0 M16 16L21 21",
        ["Gamepad"] = "M7 5H17Q20 5 21 10L22 16Q22 21 18 19L15 16H9L6 19Q2 21 2 16L3 10Q4 5 7 5ZM6 10H10M8 8V12M15.5 11H15.6M18 9H18.1",
        ["Friends"] = "M3 20V18Q3 14 8 14H10Q15 14 15 18V20 M5 7.5a4 4 0 1 0 8 0a4 4 0 1 0 -8 0 M16 4Q22 7 16 11 M18 14Q22 15 22 20",
        ["Restore"] = "M5 9H15V19H5Z M9 6V5H19V15H18",
        ["Down"] = "M6 9L12 15L18 9",
        ["Square"] = "M5 5H19V19H5Z"
    }.ToDictionary(p => p.Key, p => StreamGeometry.Parse(p.Value));

    public static readonly StyledProperty<bool> FilledProperty = AvaloniaProperty.Register<Glyph, bool>(nameof(Filled));
    public bool Filled { get => GetValue(FilledProperty); set => SetValue(FilledProperty, value); }

    // Closed paths with negative space keep hands, facets and counters legible at 20 px.
    private static readonly Dictionary<string, StreamGeometry> Solid = new Dictionary<string, string>
    {
        ["Avatar"] = "M3 21V19C3 11 21 11 21 19V21ZM6.8 7a5.2 5.2 0 1 0 10.4 0a5.2 5.2 0 1 0 -10.4 0",
        ["Home"] = "M2 10Q2 9 3 8.3L10.7 2.3Q12 1.4 13.3 2.3L21 8.3Q22 9 22 10V19Q22 22 19 22H14.4V15H9.6V22H5Q2 22 2 19Z",
        ["Layers"] = "M1 7L12 1.5L23 7L12 12.5Z M1 12L4.5 10.3L12 14L19.5 10.3L23 12L12 17.5Z M1 17L4.5 15.3L12 19L19.5 15.3L23 17L12 22.5Z",
        ["Monitor"] = "M4 2.5H20Q23 2.5 23 5.5V15Q23 18 20 18H13.5V20H17V22H7V20H10.5V18H4Q1 18 1 15V5.5Q1 2.5 4 2.5Z M10 14H14V15.5H10Z",
        ["Gem"] = "M2 8L7 2H10.5L7 8Z M9 8L12 2L15 8Z M17 8L13.5 2H17L22 8Z M1.5 10H7L10.5 21Z M9 10H15L12 22Z M17 10H22.5L13.5 21Z",
        ["Bolt"] = "M14.5 1L1.5 15H10L8.8 23L22.5 9H14Z",
        ["History"] = "M3 6A10 10 0 1 1 2.3 14H5A7.5 7.5 0 1 0 6 7.5L9 10H1V2Z M11 7H13V11.5L16.5 14L15 16L11 13Z",
        ["Box"] = "M2 8.5L11 13.2V23L2 18Z M13 13.2L22 8.5V18L13 23Z M2.5 6.7L7 4.2L16 9.2L12 11.5Z M9 3L12 1.4L21.5 6.7L18 8.3Z",
        ["Globe"] = "M1 11A11 11 0 0 1 9 1.4Q5.7 5 5.6 11Z M7.6 11Q8 4 12 1Q16 4 16.4 11Z M18.4 11Q18.3 5 15 1.4A11 11 0 0 1 23 11Z M1 13H5.6Q5.7 19 9 22.6A11 11 0 0 1 1 13Z M7.6 13H16.4Q16 20 12 23Q8 20 7.6 13Z M18.4 13H23A11 11 0 0 1 15 22.6Q18.3 19 18.4 13Z",
        ["Sun"] = "M5.5 12a6.5 6.5 0 1 0 13 0a6.5 6.5 0 1 0 -13 0 M11 0H13V4H11Z M11 20H13V24H11Z M0 11H4V13H0Z M20 11H24V13H20Z M3 4.5L4.5 3L7 5.5L5.5 7Z M17 18.5L18.5 17L21 19.5L19.5 21Z M17 5.5L19.5 3L21 4.5L18.5 7Z M3 19.5L5.5 17L7 18.5L4.5 21Z",
        ["Sliders"] = "M2 5H6A3 3 0 0 1 12 5H22V7H12A3 3 0 0 1 6 7H2Z M2 11H13A3 3 0 0 1 19 11H22V13H19A3 3 0 0 1 13 13H2Z M2 17H4A3 3 0 0 1 10 17H22V19H10A3 3 0 0 1 4 19H2Z",
        ["Pulse"] = "M1 11H6L9.8 1H11L14.5 17L17 11H23V13.5H18.5L15 23H13.5L10 7L7.8 13.5H1Z",
        ["Settings"] = "M9.5 1H14.5L15.5 4L17.5 5L20.2 4.4L23 9L20.8 11V13L23 15L20.2 19.6L17.5 19L15.5 20L14.5 23H9.5L8.5 20L6.5 19L3.8 19.6L1 15L3.2 13V11L1 9L3.8 4.4L6.5 5L8.5 4Z M8.3 12a3.7 3.7 0 1 0 7.4 0a3.7 3.7 0 1 0 -7.4 0",
        ["Info"] = "M1.5 12a10.5 10.5 0 1 0 21 0a10.5 10.5 0 1 0 -21 0 M10.7 10.5H13.3V17.6H10.7Z M10.5 7.4a1.5 1.5 0 1 0 3 0a1.5 1.5 0 1 0 -3 0"
    }.ToDictionary(p => p.Key, p => StreamGeometry.Parse(p.Value));

    private int _animation;
    private double _lift;
    static Glyph() => AffectsRender<Glyph>(KindProperty, ForegroundProperty, FilledProperty);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != FilledProperty) return;
        var run = ++_animation;
        Effect = null;
        _lift = 0;
        if (!Filled || TopLevel.GetTopLevel(this) is not Window window || !window.Classes.Contains("motion")) return;
        long start = 0;
        window.RequestAnimationFrame(Frame);

        void Frame(TimeSpan _)
        {
            if (run != _animation) return;
            if (start == 0) start = Stopwatch.GetTimestamp();
            var t = window.Classes.Contains("motion") ? Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 265) : 1;
            if (window is MainWindow main) main.Soften(this, 6 * t * (1 - t));
            _lift = t < 1 ? Math.Sin(t * Math.PI) * (1 - t) * 1.72 : 0;
            InvalidateVisual();
            if (t < 1) window.RequestAnimationFrame(Frame);
        }
    }

    public override void Render(DrawingContext context)
    {
        var scale = 1 + .09 * _lift;
        var transform = Matrix.CreateTranslation(-12, -12) * Matrix.CreateScale(scale, scale)
            * Matrix.CreateTranslation(12, 12 - 1.65 * _lift) * Matrix.CreateScale(Bounds.Width / 24, Bounds.Height / 24);
        using var frame = context.PushTransform(transform);
        if (Filled && Solid.TryGetValue(Kind, out var solid)) context.DrawGeometry(Foreground, null, solid);
        else context.DrawGeometry(null, new Pen(Foreground, Kind == "Check" ? 3 : 1.85,
            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Icons[Kind]);
    }
}
