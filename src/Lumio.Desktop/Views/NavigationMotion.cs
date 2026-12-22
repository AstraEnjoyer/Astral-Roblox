using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class NavigationMotion(MainWindow window, MainViewModel model)
{
    private readonly TranslateTransform _markerOffset = new();
    private readonly TranslateTransform _pageOffset = new();
    private int _transition;
    private Section _previousPage = model.Page;
    private int _railVersion;

    internal void Attach(Action sizeHero)
    {
        window.Pages.RenderTransform = _pageOffset;
        window.PageMarker.RenderTransform = _markerOffset;
        window.Loaded += (_, _) => PositionPage();
        window.Navigation.SizeChanged += (_, e) =>
        {
            window.PageMarker.Width = Math.Max(0, e.NewSize.Width - 26);
            // Keep the hero's actions exposed while the floating menu opens over the page.
            sizeHero();
            if (e.NewSize.Height != e.PreviousSize.Height && _previousPage == model.Page) PositionPage();
        };
        window.MainRail.SizeChanged += RealignMarker;
        window.SubRail.SizeChanged += RealignMarker;
    }

    internal void Stop() => _transition++;

    internal void ChangePage()
    {
        var railChanged = NavigationItem.Advanced(_previousPage) != model.IsAdvanced
            || (_previousPage == Section.Settings) != model.Settings;
        if (railChanged)
        {
            AnimateRail(model.InSubmenu);
            window.Navigation.UpdateLayout();
        }
        PositionPage(animate: true);
    }

    private void RealignMarker(object? sender, SizeChangedEventArgs e)
    {
        // A centred group moves when short windows hide the two external links.
        // Do not consume the previous page before its directional transition starts.
        if (e.HeightChanged && model.Page == _previousPage && (model.InSubmenu ? sender == window.SubRail : sender == window.MainRail))
            PositionPage();
    }

    // Read the actual row centre so footer spacing and compact mode need no
    // special cases. Every navigation route (including search) comes through here.
    internal void PositionPage(bool animate = false)
    {
        int distance = NavigationItem.Distance(_previousPage, model.Page);
        _previousPage = model.Page;
        var version = ++_transition;
        var row = model.Settings ? (model.PlayerSection ? window.PlayerLink : window.AppearanceLink)
            : window.Navigation.GetVisualDescendants().OfType<Button>().FirstOrDefault(
            b => b.DataContext is NavigationItem { Selected: true });
        if (row == null || row.Bounds.Height == 0 ||
            row.TranslatePoint(new Point(0, row.Bounds.Height / 2), window.Navigation) is not { } centre)
        {
            _pageOffset.Y = 0;
            window.Edges.PageBlur = 0;
            window.PageMarker.Effect = null;
            window.Pages.Opacity = 1;
            return;
        }

        double start = _markerOffset.Y;
        double end = centre.Y - window.PageMarker.Height / 2;
        bool move = animate && !model.ReducedMotion && distance != 0 && window.PageMarker.Opacity > 0;
        window.PageMarker.Opacity = 1;
        if (!move)
        {
            _markerOffset.Y = end;
            _pageOffset.Y = 0;
            window.Edges.PageBlur = 0;
            window.PageMarker.Effect = null;
            window.Pages.Opacity = 1;
            return;
        }

        // A lower destination enters from below while the highlight travels down.
        // Restart interrupted moves at the marker's current position.
        double travel = Math.Sign(distance) * (24 + Math.Min(4, Math.Abs(distance)) * 5);
        double duration = Math.Abs(distance) > 1 ? 255 : 215;
        long started = 0;
        Draw(0);
        window.RequestAnimationFrame(Tick);

        void Tick(TimeSpan _)
        {
            if (version != _transition) return;
            // First layout of a newly opened page should not consume the animation.
            if (started == 0) started = Stopwatch.GetTimestamp();
            double t = Math.Min(1, Stopwatch.GetElapsedTime(started).TotalMilliseconds / duration);
            Draw(t);
            if (t < 1) window.RequestAnimationFrame(Tick);
        }

        void Draw(double t)
        {
            double rest = (1 - t) * (1 - t);
            _pageOffset.Y = travel * rest;
            window.Edges.PageBlur = window.Motion.BlurScale * rest * 6;
            window.Motion.Soften(window.PageMarker, 12 * t * (1 - t));
            window.Pages.Opacity = 1 - .67 * rest;
            _markerOffset.Y = start + (end - start) * (t * t * (3 - 2 * t));
        }
    }

    // The two menus share the same column. Only the incoming one takes input.
    private void AnimateRail(bool submenu)
    {
        var version = ++_railVersion;
        window.MainRail.IsVisible = window.SubRail.IsVisible = true;
        var offset = new TranslateTransform();
        window.SubRail.RenderTransform = offset;
        long start = 0;
        Tick(default);

        void Tick(TimeSpan _)
        {
            if (_railVersion != version || window.Lifetime.IsCancellationRequested) return;
            if (start == 0) start = Stopwatch.GetTimestamp();
            var t = model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 220);
            var progress = 1 - Math.Pow(1 - t, 3);
            var slide = submenu ? 1 - progress : progress;
            offset.X = window.Navigation.Bounds.Width * slide;
            window.Motion.Soften(window.SubRail, 22 * t * (1 - t));
            window.Motion.Soften(window.MainRail, 9 * t * (1 - t));
            window.SubRail.Opacity = 1 - slide;
            window.MainRail.Opacity = slide;
            if (t < 1) window.RequestAnimationFrame(Tick);
            else
            {
                window.MainRail.IsVisible = !submenu;
                window.SubRail.IsVisible = submenu;
                window.SubRail.RenderTransform = null;
            }
        }
    }
}
