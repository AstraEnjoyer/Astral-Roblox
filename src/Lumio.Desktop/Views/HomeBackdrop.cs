using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Threading;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class HomeBackdrop(MainWindow window, MainViewModel model)
{
    private readonly TranslateTransform _arriving = new(), _departing = new(), _captionShift = new();
    private GameCard? _hover, _art;
    private bool _previewingGrid;
    private double _reveal, _slideBlur;
    private int _slideVersion;
    private int _fadeVersion;
    private double _artTarget = 1;

    internal void Attach()
    {
        window.StageArt.DataContext = window.LeavingArt.DataContext = null;
        window.StageArt.RenderTransform = _arriving;
        window.LeavingArt.RenderTransform = _departing;
        window.HomeView.Caption.RenderTransform = _captionShift;
        window.HomeView.HoverChanged += card =>
        {
            _hover = card;
            if (card != null) _previewingGrid = true;
            // Coalesce exit and enter when the pointer crosses directly between tiles.
            if (card == null) Dispatcher.UIThread.Post(UpdateArt, DispatcherPriority.Background);
            else UpdateArt();
        };
    }

    internal void ClearHover() => _hover = null;

    internal void ScrollingUp()
    {
        if (_hover == null) _previewingGrid = false;
    }

    internal void Reveal(double position, double reveal)
    {
        if (position < .1) _previewingGrid = false;
        _reveal = reveal;
        // Both gradients follow the same eased viewport position as the grid shade.
        window.HorizontalVignette.Opacity = window.VerticalVignette.Opacity = .78 + .22 * _reveal;
        window.GridShade.Opacity = _reveal * (model.Dark ? .72 : .79);
        UpdateArt();
    }

    internal void UpdateArt()
    {
        if (window.Lifetime.IsCancellationRequested || !model.Home || model.ViewingGame) return;
        var hovered = _hover is { HasThumbnail: true } && (!_hover.Flagged ||
            !model.Browse.Search.Active || (!model.Browse.BlurSlop && !model.Browse.FilterSlop));
        // An unloaded preview or a gap between tiles should only expose the theme.
        // Re-enable the hero when the user scrolls back toward it.
        bool hero = !_previewingGrid && window.HomeView.HasFeature && _reveal < 1;
        var card = hovered ? _hover : hero ? window.HomeView.Rotation.Current : null;
        bool resume = _artTarget == 0;
        // The parent opacity also contributes to the vignette. Only hover previews
        // need a timed fade, otherwise the gradients trail a scroll reversal.
        bool scrollingHero = !hovered && !_previewingGrid && window.HomeView.HasFeature && !window.HomeView.InHistory;
        if (scrollingHero)
        {
            _fadeVersion++;
            _artTarget = window.ArtLayers.Opacity = 1 - _reveal;
            if (card == null && _art != null) ClearArt();
        }
        else FadeArt(hovered ? 1 : 0);
        if (card == null) return;
        if (card != _art || resume) ChangeArt(card, 0, immediate: scrollingHero);
        else ApplyArtBlur();
    }

    private void FadeArt(double target)
    {
        if (target == _artTarget && (!model.ReducedMotion || window.ArtLayers.Opacity == target)) return;
        _artTarget = target;
        int version = ++_fadeVersion;
        // Freeze both images and their blur on exit. Only the opacity of the
        // shaded composite should change until it reaches the theme underneath.
        if (target == 0) _slideVersion++;
        double from = window.ArtLayers.Opacity;
        long start = Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _fadeVersion || window.Lifetime.IsCancellationRequested) return;
            double t = from == target || model.ReducedMotion ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 260);
            window.ArtLayers.Opacity = target + (from - target) * Math.Pow(1 - t, 3);
            if (t < 1) window.RequestAnimationFrame(Frame);
            else if (target == 0) ClearArt();
        }
    }

    internal void ClearArt()
    {
        _slideVersion++;
        _fadeVersion++;
        _artTarget = window.ArtLayers.Opacity = 0;
        _art = null;
        window.HomeStage.IsVisible = false;
        window.StageArt.DataContext = window.LeavingArt.DataContext = null;
        window.StageArt.Effect = window.LeavingArt.Effect = null;
        _slideBlur = _captionShift.X = 0;
        window.HomeView.Caption.Opacity = 1;
        window.Motion.Soften(window.HomeView.Caption, 0);
    }

    private void ApplyArtBlur()
    {
        double radius = Math.Max(_hover == null ? 0 : 12, 22 * _reveal) + _slideBlur;
        if (radius < .1) window.StageArt.Effect = null;
        else if (window.StageArt.Effect is BlurEffect blur) blur.Radius = radius;
        else window.StageArt.Effect = new BlurEffect { Radius = radius };
    }

    internal void ChangeArt(GameCard next, int direction, bool immediate = false)
    {
        int version = ++_slideVersion;
        // Never promote a partially faded slide to a fully opaque hover backdrop.
        var previous = _previewingGrid && _art == window.HomeView.Rotation.Current && _hover != null ? null : _art;
        bool same = _art == next;
        double outgoing = window.StageArt.Opacity;
        if (same) previous = null;
        _art = next;
        window.LeavingArt.DataContext = previous;
        window.StageArt.DataContext = next;
        window.HomeStage.IsVisible = true;
        long start = Stopwatch.GetTimestamp();
        bool slide = direction != 0;
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _slideVersion || window.Lifetime.IsCancellationRequested) return;
            double t = immediate || model.ReducedMotion ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / (slide ? 570 : 235));
            double p = t * t * (3 - 2 * t);
            var distance = direction * window.HomeStage.Bounds.Width;
            _departing.X = -distance * p;
            _arriving.X = distance * (1 - p);
            _slideBlur = slide ? window.Motion.BlurScale * 15 * 4 * t * (1 - t) : 0;
            ApplyArtBlur();
            window.LeavingArt.Effect = window.StageArt.Effect;
            window.LeavingArt.Opacity = slide ? 1 : outgoing;
            window.StageArt.Opacity = slide ? 1 : same ? outgoing + (1 - outgoing) * p : p;
            _captionShift.X = direction * 56 * (1 - p);
            window.HomeView.Caption.Opacity = slide ? Math.Min(1, p * 2) : 1;
            window.Motion.Soften(window.HomeView.Caption, slide ? 8 * (1 - p) : 0);
            if (t < 1) window.RequestAnimationFrame(Frame);
            else
            {
                window.LeavingArt.DataContext = null;
                window.LeavingArt.Effect = null;
            }
        }
    }
}
