using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Astral.Desktop.Views;

// Text-free miniatures share a 256 × 128 coordinate system. Only the content
// pane slides, so the window chrome stays sharp even during a transition.
public sealed class ThemePreview : Control
{
    public static readonly StyledProperty<IBrush> AccentProperty =
        AvaloniaProperty.Register<ThemePreview, IBrush>(nameof(Accent), Brushes.MediumSlateBlue);
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Appearance Mode { get; set; }

    private sealed record Palette(IBrush Canvas, IBrush Rail, IBrush Card, IBrush Ink, IBrush Faint);
    private static readonly Palette Light = new(Brush.Parse("#F7F8FC"), Brush.Parse("#E9EBF3"),
        Brush.Parse("#E5E8F1"), Brush.Parse("#777E95"), Brush.Parse("#B7BDCF"));
    private static readonly Palette Dark = new(Brush.Parse("#23242B"), Brush.Parse("#17181F"),
        Brush.Parse("#343640"), Brush.Parse("#C4C8D8"), Brush.Parse("#656A7C"));
    private static readonly IBrush[] Tiles = [Brush.Parse("#A49AE6"), Brush.Parse("#F4B18A"),
        Brush.Parse("#72C7BC"), Brush.Parse("#89A9EB")];
    private static readonly LinearGradientBrush Sky = new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, .4, RelativeUnit.Relative),
        GradientStops = [new(Color.Parse("#29285D"), 0), new(Color.Parse("#8476D9"), .65),
            new(Color.Parse("#FFAF9E"), 1)]
    };
    private static readonly StreamGeometry Split = StreamGeometry.Parse("M161 0H256V128H95Z");
    private static readonly StreamGeometry Mountains = StreamGeometry.Parse(
        "M70 56L103 42L118 47L142 36L163 49L183 41V56Z");
    private static readonly IBrush Ridge = Brush.Parse("#BF3E367F");

    // Only the two sliding pages need snapshots. The System card uses both palettes.
    private readonly Dictionary<(Palette, Section), RenderTargetBitmap> _layers = [];
    private static readonly Rect ContentBounds = new(-2, 18, 187, 110);
    private int _from;
    private int _to;
    private double _offset;

    static ThemePreview() => AffectsRender<ThemePreview>(AccentProperty);

    public ThemePreview()
    {
        DetachedFromVisualTree += (_, _) => ClearLayers();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == AccentProperty || e.Property == IsVisibleProperty) ClearLayers();
        };
    }

    private void ClearLayers()
    {
        foreach (var image in _layers.Values) image.Dispose();
        _layers.Clear();
    }

    internal void SetFrame(int from, int to, double offset)
    {
        if (offset == 0 || from != _from || to != _to) ClearLayers();
        (_from, _to, _offset) = (from, to, offset);
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size availableSize) =>
        new(0, double.IsFinite(availableSize.Width) ? availableSize.Width / 2 : 128);

    public override void Render(DrawingContext context)
    {
        using var scale = context.PushTransform(Matrix.CreateScale(Bounds.Width / 256, Bounds.Height / 128));
        DrawWindow(context, Mode == Appearance.Dark ? Dark : Light);
        if (Mode == Appearance.System)
        {
            using var split = context.PushGeometryClip(Split);
            DrawWindow(context, Dark);
        }
    }

    private void DrawWindow(DrawingContext c, Palette p)
    {
        Box(c, p.Canvas, 0, 0, 256, 128, 0);
        Box(c, p.Rail, 0, 0, 53, 128, 0);
        Dot(c, Accent, 11, 11, 4.5);
        Box(c, p.Ink, 19, 9, 21, 4);
        var pages = NavigationItem.Pages;
        double step = Math.Min(12, 88d / pages.Count);
        for (int i = 0; i < pages.Count; i++)
        {
            double y = NavigationItem.IsFooter(pages[i]) ? 118 - (pages.Count - 1 - i) * step : 27 + i * step;
            bool active = i == (Math.Abs(_offset) < .5 ? _from : _to);
            if (active)
            {
                using var tint = c.PushOpacity(.22);
                Dot(c, Accent, 11, y, 5.2);
            }
            Dot(c, active ? Accent : p.Faint, 11, y, 2.5);
            Box(c, active ? Accent : p.Faint, 19, y - 1.5, 18 + i * 7 % 11, 3);
        }

        var current = pages[Math.Abs(_offset) < .5 ? _from : _to];
        Box(c, p.Ink, 63, 9, 14 + current.ToString().Length * 4, 5);
        for (int i = 0; i < 3; i++) Dot(c, p.Faint, 230 + i * 7, 11, 1.6);
        using var clip = c.PushClip(new Rect(53, 0, 203, 128));
        if (_offset == 0)
        {
            using var origin = c.PushTransform(Matrix.CreateTranslation(63, 0));
            DrawPage(c, p, current);
            return;
        }

        // Reuse one rendering per page for all frames and blur samples of this slide.
        var outgoing = Layer(p, pages[_from]);
        var incoming = Layer(p, pages[_to]);
        DrawPages(0);

        // Two low-opacity horizontal samples fade in with motion and vanish at rest.
        double spread = 1.65 * Math.Sin(Math.PI * Math.Abs(_offset));
        using var blur = c.PushOpacity(.13);
        DrawPages(-spread);
        DrawPages(spread);

        void DrawPages(double delta)
        {
            using var translate = c.PushTransform(Matrix.CreateTranslation(63 - 203 * _offset + delta, 0));
            c.DrawImage(outgoing, ContentBounds);
            using var next = c.PushTransform(Matrix.CreateTranslation(203 * Math.Sign(_offset), 0));
            c.DrawImage(incoming, ContentBounds);
        }
    }

    private RenderTargetBitmap Layer(Palette palette, Section page)
    {
        if (_layers.TryGetValue((palette, page), out var layer)) return layer;
        // Bound the temporary texture size independently of the window and monitor DPI.
        const int scale = 2;
        layer = new RenderTargetBitmap(PixelSize.FromSize(ContentBounds.Size, scale));
        using (var context = layer.CreateDrawingContext())
        using (context.PushTransform(Matrix.CreateTranslation(-ContentBounds.X, -ContentBounds.Y)
                                     * Matrix.CreateScale(scale, scale)))
            DrawPage(context, palette, page);
        _layers.Add((palette, page), layer);
        return layer;
    }

    private void DrawPage(DrawingContext c, Palette p, Section page)
    {
        switch (page)
        {
            case Section.Home:
                Banner();
                for (int i = 0; i < 2; i++)
                {
                    Box(c, p.Card, i * 94, 62, 89, 17, 4);
                    Dot(c, Tiles[i + 1], i * 94 + 10, 70.5, 4);
                    Box(c, p.Faint, i * 94 + 19, 69, 35, 3);
                }
                Box(c, p.Ink, 0, 87, 36, 4);
                for (int i = 0; i < 4; i++)
                {
                    Box(c, Tiles[i], i * 47, 97, 42, 21, 4);
                    Box(c, p.Faint, i * 47, 122, 27, 3);
                }
                break;

            case Section.Profiles:
                Box(c, Accent, 148, 22, 35, 9);
                Box(c, p.Faint, 0, 25, 55, 3);
                for (int i = 0; i < 3; i++)
                {
                    int x = i * 63;
                    if (i == 0) Box(c, Accent, x - 1, 37, 59, 40, 6);
                    Box(c, p.Card, x, 38, 57, 38, 5);
                    Dot(c, Tiles[i], x + 11, 49, 5);
                    Box(c, p.Ink, x + 6, 59, 31, 4);
                    Box(c, p.Faint, x + 6, 67, 40, 3);
                }
                Rows(84, 3, 0, 12);
                break;

            case Section.Activity:
                Box(c, p.Card, 0, 22, 183, 99, 6);
                Box(c, p.Faint, 13, 35, 1, 72);
                for (int i = 0; i < 4; i++)
                {
                    int y = 35 + 24 * i;
                    Dot(c, Tiles[i], 13.5, y, 4);
                    Box(c, p.Ink, 26, y - 5, 36 + i * 6, 4);
                    Box(c, p.Faint, 26, y + 3, 76 - i * 7, 3);
                    Box(c, p.Faint, 150, y - 2, 24, 3);
                }
                break;

            case Section.Settings:
                for (int i = 0; i < 3; i++)
                {
                    int x = i * 63;
                    Box(c, p.Card, x, 22, 57, 38, 5);
                    Box(c, i == 1 ? Dark.Rail : Brushes.White, x + 4, 26, 49, 23, 3);
                    Box(c, i == 1 ? Dark.Card : Light.Card, x + 4, 26, i == 2 ? 26 : 11, 23, 2);
                    Box(c, p.Ink, x + 5, 53, 20, 3);
                }
                Box(c, p.Ink, 7, 71, 47, 3);
                for (int i = 0; i < 4; i++) Dot(c, Tiles[i], 138 + 12 * i, 73, 4);
                Rows(84, 2);
                break;

            case Section.About:
                Banner();
                Box(c, p.Ink, 0, 67, 94, 5);
                Box(c, p.Faint, 0, 81, 168, 3);
                Box(c, p.Faint, 0, 90, 125, 3);
                Box(c, p.Faint, 0, 106, 154, 3);
                break;

            case Section.Graphics:
            default: // Use the settings layout until a new section has its own miniature.
                Box(c, p.Faint, 0, 23, 83, 3);
                Rows(34, 5);
                break;
        }

        void Banner()
        {
            Box(c, Sky, 0, 22, 183, 34, 5);
            Dot(c, Brushes.Bisque, 153, 33, 6);
            using (c.PushClip(new RoundedRect(new Rect(0, 22, 183, 34), 5)))
                c.DrawGeometry(Ridge, null, Mountains);
            Box(c, Brushes.White, 9, 31, 48, 4);
            Box(c, Brushes.White, 9, 41, page == Section.Home ? 27 : 34, page == Section.Home ? 7 : 3, 2);
        }

        void Rows(int top, int count, int toggles = 2, int height = 18)
        {
            Box(c, p.Card, 0, top, 183, count * height, 5);
            for (int i = 0; i < count; i++)
            {
                int y = top + i * height + height / 2;
                Box(c, p.Ink, 8, y - 2, 39 + i * 11 % 25, 4);
                if (toggles == 0) Box(c, p.Faint, 143, y - 1.5, 32, 3);
                else if (i < count - toggles) Box(c, p.Faint, 133, y - 5, 42, 10);
                else
                {
                    Box(c, i == count - 1 ? p.Faint : Accent, 158, y - 4.5, 17, 9, 5);
                    Dot(c, Brushes.White, i == count - 1 ? 163 : 170, y, 3);
                }
            }
        }
    }

    private static void Box(DrawingContext c, IBrush fill, double x, double y, double w, double h, double r = 3) =>
        c.DrawRectangle(fill, null, new Rect(x, y, w, h), r, r);

    private static void Dot(DrawingContext c, IBrush fill, double x, double y, double r) =>
        c.DrawEllipse(fill, null, new Point(x, y), r, r);
}
