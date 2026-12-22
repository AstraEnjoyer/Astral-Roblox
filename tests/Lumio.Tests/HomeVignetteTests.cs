using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Lumio.Desktop.Views;

namespace Lumio.Tests;

public class HomeVignetteTests
{
    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void CachedStripMatchesFullMaskAcrossResizeAndTintChanges(bool horizontal)
    {
        var tint = new SolidColorBrush(Color.Parse("#102339"));
        var gradient = new LinearGradientBrush
        {
            StartPoint = horizontal ? new RelativePoint(0, .5, RelativeUnit.Relative) : new RelativePoint(.5, 0, RelativeUnit.Relative),
            EndPoint = horizontal ? new RelativePoint(1, .5, RelativeUnit.Relative) : new RelativePoint(.5, 1, RelativeUnit.Relative),
            GradientStops = { new(Color.Parse("#ED000000"), 0), new(Colors.Transparent, .28), new(Color.Parse("#E6000000"), 1) }
        };
        var cached = new Border { Child = new HomeVignette { Tint = tint, Gradient = gradient } };
        var reference = new Border { Background = tint, OpacityMask = gradient };
        var window = new Window { Width = 211, Height = 131, Background = Brushes.Coral };
        RenderOptions.SetRequiresFullOpacityHandling(window, true);
        window.Show();
        try
        {
            // Keep the same control attached through each change so a stale strip is visible.
            byte[][] Frames(Border layer)
            {
                window.Content = layer;
                window.Width = 211;
                window.Height = 131;
                tint.Color = Color.Parse("#102339");
                var original = Capture();
                layer.Opacity = .89;
                var faded = Capture();
                tint.Color = Color.Parse("#FFF8ED");
                var recolored = Capture();
                window.Width = 277;
                window.Height = 185;
                return [original, faded, recolored, Capture()];
            }

            byte[] Capture()
            {
                window.UpdateLayout();
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                using var stream = new MemoryStream();
                frame.Save(stream);
                return stream.ToArray();
            }

            var expected = Frames(reference);
            var actual = Frames(cached);
            Assert.NotEqual(expected[1], expected[2]);
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], actual[i]);
        }
        finally { window.Close(); }
    }
}
