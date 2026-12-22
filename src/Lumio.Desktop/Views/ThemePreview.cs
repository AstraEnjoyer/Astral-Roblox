using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Lumio.Desktop.Views;

// Text-free miniatures share a 256 × 128 coordinate system. Only the content
// pane slides, so the window chrome stays sharp even during a transition.
public sealed class ThemePreview : Control
{
    public static readonly StyledProperty<IBrush> AccentProperty =
        AvaloniaProperty.Register<ThemePreview, IBrush>(nameof(Accent), Brushes.CornflowerBlue);
    public IBrush Accent { get => GetValue(AccentProperty); set => SetValue(AccentProperty, value); }
    public Appearance Mode { get; set; }

    public static readonly StyledProperty<ThemeFamily> FamilyProperty =
        AvaloniaProperty.Register<ThemePreview, ThemeFamily>(nameof(Family), ThemeFamily.All[0]);
    public ThemeFamily Family { get => GetValue(FamilyProperty); set => SetValue(FamilyProperty, value); }

    private static readonly Section[] MainPages = NavigationItem.Pages.Where(p => !NavigationItem.Advanced(p)).ToArray();
    private static readonly Section[] AdvancedPages = NavigationItem.Pages.Where(NavigationItem.Advanced).ToArray();
    private static readonly IBrush[] Tiles = [Brush.Parse("#A49AE6"), Brush.Parse("#F4B18A"),
        Brush.Parse("#72C7BC"), Brush.Parse("#89A9EB")];
    private static readonly StreamGeometry Split = StreamGeometry.Parse("M161 0H256V128H95Z");
    // Only the two sliding pages need snapshots. The System card uses both palettes.
    private readonly Dictionary<(ThemePalette, Section), RenderTargetBitmap> _layers = [];
    private static readonly Rect ContentBounds = new(-2, 18, 187, 110);
    private int _from;
    private int _to;
    private double _offset;

    static ThemePreview() => AffectsRender<ThemePreview>(AccentProperty, FamilyProperty);

    public ThemePreview()
    {
        DetachedFromVisualTree += (_, _) => ClearLayers();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == AccentProperty || e.Property == FamilyProperty || e.Property == IsVisibleProperty) ClearLayers();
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
        DrawWindow(context, Mode == Appearance.Dark ? Family.Dark : Family.Light);
        if (Mode == Appearance.System)
        {
            using var split = context.PushGeometryClip(Split);
            DrawWindow(context, Family.Dark);
        }
    }

    private void DrawWindow(DrawingContext c, ThemePalette p)
    {
        Box(c, p.Surface, 0, 0, 256, 128, 0);
        var accent = Family.Name == ColourScheme.Mono ? p.Ink : Accent;
        Dot(c, accent, 11, 11, 4.5);
        Box(c, p.Secondary, 19, 9, 21, 4);
        var pages = NavigationItem.Pages;
        var current = pages[Math.Abs(_offset) < .5 ? _from : _to];
        var rail = NavigationItem.Advanced(current) ? AdvancedPages : MainPages;
        double step = Math.Min(12, 88d / rail.Length);
        var count = rail.Count(s => !NavigationItem.IsFooter(s));
        Box(c, p.Sidebar, 2, 19, 49, (count - 1) * step + 16, 8);
        if (count < rail.Length) Box(c, p.Sidebar, 2, 110 - step, 49, 16 + step, 8);
        for (int i = 0; i < rail.Length; i++)
        {
            double y = NavigationItem.IsFooter(rail[i]) ? 118 - (rail.Length - 1 - i) * step : 27 + i * step;
            bool active = rail[i] == current;
            if (active) Box(c, accent, 4, y - 5, 45, 10, 5);
            Dot(c, active ? p.Surface : p.Ring, 11, y, 2.5);
            Box(c, active ? p.Surface : p.Ring, 19, y - 1.5, 18 + i * 7 % 11, 3);
        }

        Box(c, p.Secondary, 63, 9, 14 + current.ToString().Length * 4, 5);
        for (int i = 0; i < 3; i++) Dot(c, p.Ring, 230 + i * 7, 11, 1.6);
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
        double spread = (TopLevel.GetTopLevel(this) as MainWindow)?.Motion.BlurScale * 4.7 * Math.Sin(Math.PI * Math.Abs(_offset)) ?? 0;
        if (spread <= 0) return;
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

    private RenderTargetBitmap Layer(ThemePalette palette, Section page)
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

    private void DrawPage(DrawingContext c, ThemePalette p, Section page)
    {
        var accent = Family.Name == ColourScheme.Mono ? p.Ink : Accent;
        switch (page)
        {
            case Section.Home:
                Box(c, p.Sidebar, 0, 22, 183, 101, 7);
                Dot(c, p.Line, 134, 68, 34);
                Dot(c, p.Ring, 139, 62, 23);
                Box(c, p.Secondary, 12, 46, 26, 3);
                Box(c, p.Ink, 12, 55, 80, 10);
                Box(c, p.Muted, 12, 71, 49, 3);
                Box(c, accent, 12, 83, 34, 13, 7);
                Box(c, p.Ring, 50, 83, 40, 13, 7);
                for (int i = 0; i < 3; i++) Dot(c, p.Secondary, 174, 61 + i * 10, 3);
                break;

            case Section.Profiles:
                Box(c, accent, 148, 22, 35, 9);
                Box(c, p.Ring, 0, 25, 55, 3);
                for (int i = 0; i < 3; i++)
                {
                    int x = i * 63;
                    if (i == 0) Box(c, accent, x - 1, 37, 59, 40, 6);
                    Box(c, p.Line, x, 38, 57, 38, 5);
                    Dot(c, Tiles[i], x + 11, 49, 5);
                    Box(c, p.Secondary, x + 6, 59, 31, 4);
                    Box(c, p.Ring, x + 6, 67, 40, 3);
                }
                Rows(84, 3, 0, 12);
                break;

            case Section.Statistics:
                for (int i = 0; i < 3; i++) Box(c, p.Line, i * 62, 22, 58, 18, 4);
                for (int i = 0; i < 7; i++)
                {
                    int height = 10 + (i * 19 % 29);
                    Box(c, accent, 4 + i * 26, 84 - height, 17, height, 3);
                }
                for (int i = 0; i < 30 * 7; i++)
                    Box(c, i % 5 < 2 ? accent : p.Line, i % 30 * 6, 91 + i / 30 * 5, 4, 4, 1);
                break;

            case Section.Activity:
                Box(c, p.Line, 0, 22, 183, 99, 6);
                Box(c, p.Ring, 13, 35, 1, 72);
                for (int i = 0; i < 4; i++)
                {
                    int y = 35 + 24 * i;
                    Dot(c, Tiles[i], 13.5, y, 4);
                    Box(c, p.Secondary, 26, y - 5, 36 + i * 6, 4);
                    Box(c, p.Ring, 26, y + 3, 76 - i * 7, 3);
                    Box(c, p.Ring, 150, y - 2, 24, 3);
                }
                break;

            case Section.Settings:
                for (int i = 0; i < 3; i++)
                {
                    int x = i * 63;
                    Box(c, p.Line, x, 22, 57, 38, 5);
                    Box(c, i == 1 ? Family.Dark.Sidebar : Family.Light.Surface, x + 4, 26, 49, 23, 3);
                    Box(c, i == 1 ? Family.Dark.Line : Family.Light.Line, x + 4, 26, i == 2 ? 26 : 11, 23, 2);
                    Box(c, p.Secondary, x + 5, 53, 20, 3);
                }
                Box(c, p.Secondary, 7, 71, 47, 3);
                for (int i = 0; i < 4; i++) Dot(c, Tiles[i], 138 + 12 * i, 73, 4);
                Rows(84, 2);
                break;

            case Section.About:
                Header();
                Box(c, p.Secondary, 0, 67, 94, 5);
                Box(c, p.Ring, 0, 81, 168, 3);
                Box(c, p.Ring, 0, 90, 125, 3);
                Box(c, p.Ring, 0, 106, 154, 3);
                break;

            case Section.Customize:
                Box(c, p.Line, 0, 23, 183, 30, 5);
                for (int i = 0; i < 4; i++) Dot(c, i == 1 ? accent : p.Secondary, 22 + i * 46, 38, 6);
                Rows(59, 3, 0);
                break;
            case Section.QuickPlay:
            case Section.Mods:
            case Section.Deployment:
                Box(c, p.Line, 0, 23, 128, 15, 4);
                Box(c, accent, 135, 23, 48, 15, 4);
                Rows(47, 4, 1);
                break;
            case Section.GlobalSettings:
            case Section.FastFlags:
                Rows(23, 3, 1);
                Rows(85, 2);
                break;
            case Section.Graphics:
            default: // Use the settings layout until a new section has its own miniature.
                Box(c, p.Ring, 0, 23, 83, 3);
                Rows(34, 5);
                break;
        }

        void Header()
        {
            Box(c, p.Line, 0, 22, 183, 34, 5);
            Box(c, p.Secondary, 10, 36, 45, 5);
        }

        void Rows(int top, int count, int toggles = 2, int height = 18)
        {
            Box(c, p.Line, 0, top, 183, count * height, 5);
            for (int i = 0; i < count; i++)
            {
                int y = top + i * height + height / 2;
                Box(c, p.Secondary, 8, y - 2, 39 + i * 11 % 25, 4);
                if (toggles == 0) Box(c, p.Ring, 143, y - 1.5, 32, 3);
                else if (i < count - toggles) Box(c, p.Ring, 133, y - 5, 42, 10);
                else
                {
                    Box(c, i == count - 1 ? p.Ring : accent, 158, y - 4.5, 17, 9, 5);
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
