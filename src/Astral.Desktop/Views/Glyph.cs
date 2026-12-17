using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Astral.Desktop.Views;

// Stroked icons share a 24-unit view box and inherit the text color of their control.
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
        ["Friends"] = "M3 20V18Q3 14 8 14H10Q15 14 15 18V20 M5 7.5a4 4 0 1 0 8 0a4 4 0 1 0 -8 0 M16 4Q22 7 16 11 M18 14Q22 15 22 20",
        ["Restore"] = "M5 9H15V19H5Z M9 6V5H19V15H18",
        ["Down"] = "M6 9L12 15L18 9",
        ["Square"] = "M5 5H19V19H5Z"
    }.ToDictionary(p => p.Key, p => StreamGeometry.Parse(p.Value));

    static Glyph() => AffectsRender<Glyph>(KindProperty, ForegroundProperty);

    public override void Render(DrawingContext context)
    {
        var pen = new Pen(Foreground, Kind == "Check" ? 3 : 1.85,
            lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(Bounds.Width / 24, Bounds.Height / 24)))
            context.DrawGeometry(null, pen, Icons[Kind]);
    }
}
