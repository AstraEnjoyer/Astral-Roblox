using System.Diagnostics;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Astral.Desktop.Views;

public sealed class Gallery : Grid
{
    public static readonly StyledProperty<IImage?> SourceProperty = Image.SourceProperty.AddOwner<Gallery>();
    public IImage? Source { get => GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    private readonly Image _old = new() { Stretch = Stretch.UniformToFill };
    private readonly Image _current = new() { Stretch = Stretch.UniformToFill };
    private int _version;

    public Gallery()
    {
        ClipToBounds = true;
        Children.Add(_old);
        Children.Add(_current);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SourceProperty) return;
        int version = ++_version;
        var previous = _current.Source;
        _current.Source = Source;
        _current.RenderTransform = null;
        _old.Source = null;
        if (previous == null || Source == null || Bounds.Width <= 0 ||
            DataContext is not ExperienceViewModel { SlideDirection: not 0 } game ||
            TopLevel.GetTopLevel(this) is not MainWindow window || !window.Classes.Contains("motion")) return;
        var incoming = new TranslateTransform();
        var outgoing = new TranslateTransform();
        _old.Source = previous;
        _old.RenderTransform = outgoing;
        _current.RenderTransform = incoming;
        int direction = game.SlideDirection;
        long start = Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _version) return;
            double t = IsEffectivelyVisible && window.Classes.Contains("motion")
                ? Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 320) : 1;
            incoming.X = direction * Bounds.Width * Math.Pow(1 - t, 3);
            outgoing.X = incoming.X - direction * Bounds.Width;
            if (t < 1) window.RequestAnimationFrame(Frame);
            else { _old.Source = null; _current.RenderTransform = null; }
        }
    }
}
