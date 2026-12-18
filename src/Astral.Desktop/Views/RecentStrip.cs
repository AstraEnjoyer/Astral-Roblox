using Avalonia;
using Avalonia.Controls;

namespace Astral.Desktop.Views;

// A single horizontal row with the same cell size as the discovery grid,
// even when the history contains fewer games than a full row.
public sealed class RecentStrip : Panel
{
    public static readonly StyledProperty<double> ViewportWidthProperty =
        AvaloniaProperty.Register<RecentStrip, double>(nameof(ViewportWidth));
    public static readonly StyledProperty<int> ColumnsProperty =
        AvaloniaProperty.Register<RecentStrip, int>(nameof(Columns), 4);
    public double ViewportWidth { get => GetValue(ViewportWidthProperty); set => SetValue(ViewportWidthProperty, value); }
    public int Columns { get => GetValue(ColumnsProperty); set => SetValue(ColumnsProperty, value); }

    static RecentStrip() => AffectsMeasure<RecentStrip>(ViewportWidthProperty, ColumnsProperty);
    private double CellWidth => ViewportWidth / Math.Max(1, Columns);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(CellWidth, availableSize.Height);
        double height = 0;
        foreach (var child in Children)
        {
            child.Measure(size);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(size.Width * Children.Count, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = CellWidth;
        for (int i = 0; i < Children.Count; i++)
            Children[i].Arrange(new Rect(i * width, 0, width, finalSize.Height));
        return finalSize;
    }
}
