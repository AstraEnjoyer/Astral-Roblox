using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Astral.Desktop.Views;

/// <summary>Keep the star field's horizon inside the wide banner, even at the widest window size.</summary>
public sealed class StarBanner : Control
{
    public static readonly StyledProperty<IImage?> SourceProperty = Image.SourceProperty.AddOwner<StarBanner>();
    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    static StarBanner() => AffectsRender<StarBanner>(SourceProperty);

    public override void Render(DrawingContext context)
    {
        if (Source != null) DrawStars(context, Source, new Rect(Bounds.Size));
    }

    public static void DrawStars(DrawingContext context, IImage stars, Rect target)
    {
        if (target.Width <= 0 || target.Height <= 0) return;
        var image = stars.Size;
        double scale = Math.Max(target.Width / image.Width, target.Height / image.Height);
        var width = target.Width / scale;
        var height = target.Height / scale;
        var source = new Rect((image.Width - width) / 2, .22 * (image.Height - height), width, height);
        context.DrawImage(stars, source, target);
    }
}
