using System.ComponentModel;
using System.Diagnostics;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Astral.Desktop.Views;

public partial class MainWindow
{
    private ExperienceViewModel? _game;
    private RenderTargetBitmap? _scene, _previousScene;
    private IImage? _lastCover;
    private int _sceneVersion;

    private void FollowExperience(ExperienceViewModel? game)
    {
        if (_game == game) return;
        if (_game != null) _game.PropertyChanged -= CoverChanged;
        _game = game;
        if (game != null) game.PropertyChanged += CoverChanged;
        ApplyPalette();
        ShowScene(game?.Cover);
    }

    private void CoverChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExperienceViewModel.Cover)) ShowScene(_game?.Cover);
    }

    private void ShowScene(IImage? cover)
    {
        if (ReferenceEquals(_lastCover, cover)) return;
        _lastCover = cover;
        // A small independent copy survives disposal of the gallery during the exit fade.
        if (cover != null)
        {
            var copy = new RenderTargetBitmap(new PixelSize(288, 162));
            using (var context = copy.CreateDrawingContext())
                context.DrawImage(cover, new Rect(0, 0, 288, 162));
            ReleasePrevious();
            PreviousScene.Source = _previousScene = _scene;
            SceneImage.Source = _scene = copy;
        }
        int version = ++_sceneVersion;
        long start = Stopwatch.GetTimestamp();
        double from = GameScene.Opacity, to = cover == null ? 0 : 1;
        double imageFrom = cover == null ? SceneImage.Opacity : _previousScene == null ? 1 : 0;
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _sceneVersion) return;
            double t = _model.ReducedMotion || (from == to && imageFrom == 1) ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 350);
            double progress = 1 - Math.Pow(1 - t, 3);
            GameScene.Opacity = from + (to - from) * progress;
            SceneImage.Opacity = imageFrom + (1 - imageFrom) * progress;
            if (t < 1) RequestAnimationFrame(Frame);
            else if (to == 0) ReleaseScene();
            else ReleasePrevious();
        }
    }

    private void ReleasePrevious()
    {
        PreviousScene.Source = null;
        _previousScene?.Dispose();
        _previousScene = null;
    }

    private void ReleaseScene()
    {
        ReleasePrevious();
        SceneImage.Source = null;
        _scene?.Dispose();
        _scene = null;
    }

    private void ClearScene()
    {
        _sceneVersion++;
        if (_game != null) _game.PropertyChanged -= CoverChanged;
        ReleaseScene();
    }

    // Reuse mutable brushes through the transition. Resource lookups and bindings only
    // change once, including when the user selects a second theme mid-fade.
    private int _paletteVersion;
    private void FadePalette(Dictionary<string, IBrush> targets)
    {
        int version = ++_paletteVersion;
        List<(SolidColorBrush Brush, Color From, Color To, double Start, double End)> changes = [];
        foreach (var (key, target) in targets)
        {
            if (IsVisible && !_model.ReducedMotion && target is ISolidColorBrush to &&
                Resources.TryGetValue(key, out var old) && old is ISolidColorBrush from &&
                (from.Color != to.Color || from.Opacity != to.Opacity))
            {
                var brush = new SolidColorBrush(from.Color, from.Opacity);
                Resources[key] = brush;
                changes.Add((brush, from.Color, to.Color, from.Opacity, to.Opacity));
            }
            else Resources[key] = target;
        }
        ApplyBackdrop(_model.AcrylicStrength);
        if (changes.Count == 0) return;
        var start = Stopwatch.GetTimestamp();
        RequestAnimationFrame(Frame);
        void Frame(TimeSpan _)
        {
            if (version != _paletteVersion || _lifetime.IsCancellationRequested) return;
            double t = _model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 235);
            double amount = t * t * (3 - 2 * t);
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
            foreach (var (brush, a, b, first, last) in changes)
            {
                brush.Color = Color.FromArgb(Mix(a.A, b.A), Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B));
                brush.Opacity = first + (last - first) * amount;
            }
            if (_model.Backdrop > 0 && OperatingSystem.IsWindows() && Shell.Background is SolidColorBrush shell &&
                Resources["Surface"] is ISolidColorBrush surface)
                shell.Color = surface.Color;
            if (t < 1) RequestAnimationFrame(Frame);
        }
    }
}
