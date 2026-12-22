using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Threading;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

internal sealed class HomeController(MainWindow window, MainViewModel model)
{
    private readonly DispatcherTimer _slideshow = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private bool _slideshowEligible;
    private long _lastSlideTick;
    private bool _hintShown;
    private readonly TranslateTransform _featureShift = new(), _gridShift = new();
    private readonly HomeBackdrop _backdrop = new(window, model);
    private bool _refreshQueued;
    private double _landingOffset;

    internal void SwitchHistory(bool open)
    {
        if (open == window.HomeView.InHistory) return;
        if (open) _landingOffset = window.Scroll.Offset.Y;
        window.StopScrolling();
        _backdrop.ClearHover();
        window.HomeView.ShowHistory(open);
        if (!model.Home || model.ViewingGame) return;
        window.Scroll.UpdateLayout();
        window.Scroll.Offset = new Vector(0, open ? 0 : _landingOffset);
        RevealLibrary();
        window.ScheduleThumbnails();
        if (open && !model.ReducedMotion) window.Motion.FlyIn(window.HomeView.History, 0);
        if (!open) QueueFeatureUpdate();
    }

    internal void Attach()
    {
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        expiry.Tick += (_, _) => model.Browse.ExpireThumbnails(Environment.TickCount64);
        window.Opened += (_, _) => expiry.Start();
        window.Closed += (_, _) => expiry.Stop();
        window.HomeView.HistoryRequested += SwitchHistory;
        window.HomeView.HistoryFiltered += () =>
        {
            if (!model.Home || model.ViewingGame) return;
            window.StopScrolling();
            window.Scroll.Offset = default;
            window.ScheduleThumbnails();
        };
        _backdrop.Attach();
        window.HomeView.FeatureCopy.RenderTransform = _featureShift;
        window.HomeView.Library.RenderTransform = _gridShift;
        window.HomeView.Front.SizeChanged += (_, _) => SizeHero();
        var hint = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        hint.Tick += (_, _) =>
        {
            hint.Stop();
            window.HomeView.SlideControls.Classes.Remove("hint");
        };
        window.Closed += (_, _) => hint.Stop();
        window.HomeView.SlideControls.PropertyChanged += (_, e) =>
        {
            if (e.Property != Visual.IsVisibleProperty || !window.HomeView.SlideControls.IsVisible || _hintShown) return;
            _hintShown = true;
            window.HomeView.SlideControls.Classes.Add("hint");
            hint.Start();
        };
        window.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (model.Home && !model.ViewingGame && !window.HomeView.InHistory && window.HomeView.SlideControls.IsHitTestVisible)
                window.HomeView.TrackArrows(e.GetPosition(window.HomeView.SlideControls));
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        window.PointerExited += (_, _) => window.HomeView.TrackArrows(null);
        window.HomeView.StepRequested += Advance;
        window.HomeView.BrowseRequested += () => window.ScrollTo(window.HomeView.Front.Bounds.Height);
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty ||
                e.Property == Window.IsActiveProperty)
                UpdateSlideshow();
        };
        _slideshow.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(_lastSlideTick, now).TotalSeconds;
            _lastSlideTick = now;
            if (!window.LiveHome || !window.IsActive || model.AwaitingLaunch || window.HomeView.Paused ||
                window.HomeView.Previous.IsPressed || window.HomeView.Next.IsPressed ||
                window.HomeView.Actions.IsPointerOver || window.HomeView.Actions.IsKeyboardFocusWithin ||
                window.HomeView.Picker.Flyout?.IsOpen == true || !window.SidebarCollapsed) return;
            window.HomeView.UpdateMeter(false, Math.Min(seconds, .25));
            if (window.HomeView.Progress >= 1) Advance(1);
        };
        window.Scroll.SizeChanged += (_, _) => QueueFeatureUpdate();
        window.Scroll.ScrollChanged += (_, e) =>
        {
            if (e.OffsetDelta.Y < 0) _backdrop.ScrollingUp();
            var previousShift = _gridShift.Y;
            RevealLibrary();
            if (e.OffsetDelta.Y > 0 && window.LiveHome && window.HomeView.HasFeature && !model.ReducedMotion && !window.RestoringHome)
                window.HomeView.RevealRows(window, window.Scroll, e.OffsetDelta.Y + previousShift - _gridShift.Y);
            if (window.LiveHome && window.Scroll.Offset.Y == 0 && !window.HomeView.HasFeature && window.HomeView.Rotation.Current?.HasThumbnail == true)
                QueueFeatureUpdate();
        };
        window.Loaded += (_, _) => RefreshFeature();
        model.Browse.ArtworkChanged += QueueFeatureUpdate;
        model.Browse.VisibleGames.CollectionChanged += (_, _) => QueueFeatureUpdate();
        model.Browse.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DiscoveryViewModel.Recent))
                window.HomeView.UpdateRecent(model.Browse.Recent, window.Classes.Contains("narrow"));
            if (e.PropertyName is nameof(DiscoveryViewModel.Recent) or nameof(DiscoveryViewModel.Loading)
                or nameof(DiscoveryViewModel.Displayed) or nameof(DiscoveryViewModel.SlopMode)
                or nameof(DiscoveryViewModel.Heading)) QueueFeatureUpdate();
        };
        model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Page) or nameof(MainViewModel.Experience))
            {
                _backdrop.ClearHover();
                if (!model.Home || model.ViewingGame)
                {
                    _slideshowEligible = false;
                    _slideshow.Stop();
                    _backdrop.ClearArt();
                }
                else QueueFeatureUpdate();
            }
            if (e.PropertyName is nameof(MainViewModel.ReducedMotion) or nameof(MainViewModel.Dark))
                QueueFeatureUpdate();
        };
        window.Closed += (_, _) =>
        {
            _slideshow.Stop();
            model.Browse.ArtworkChanged -= QueueFeatureUpdate;
        };
    }

    internal void SizeHero()
    {
        _featureShift.X = Math.Clamp(window.Navigation.Bounds.Width - 66, 0, 165);
        window.HomeView.Previous.Margin = new Thickness(_featureShift.X, 0, 0, 0);
        window.HomeView.Caption.MaxWidth = Math.Clamp(window.HomeView.Front.Bounds.Width - _featureShift.X - 124, 240, 680);
    }

    private void QueueFeatureUpdate()
    {
        if (_refreshQueued || window.Lifetime.IsCancellationRequested) return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            if (!window.Lifetime.IsCancellationRequested) RefreshFeature();
        }, DispatcherPriority.Loaded);
    }

    private void RefreshFeature()
    {
        if (!model.Home || model.ViewingGame || window.Scroll.Bounds.Height <= 0) return;
        if (window.HomeView.InHistory)
        {
            window.HomeView.RefreshHistory();
            _backdrop.UpdateArt();
            window.ScheduleThumbnails();
            return;
        }
        var deck = window.HomeView.Rotation;
        deck.Update(model.Browse, chooseLoaded: !window.HomeView.HasFeature);
        // Don't move the search box or displace a grid that the user has already started browsing.
        var show = window.HomeView.HasFeature || (deck.Current?.HasThumbnail == true && window.Scroll.Offset.Y < 1 &&
            !model.Browse.Search.Active && !window.HomeView.GameInput.IsFocused);
        window.HomeView.Present(show ? deck.Current : null, window.Scroll.Bounds.Height, model.ReducedMotion);
        RevealLibrary();
        window.ScheduleThumbnails();
    }

    private long _lastSwipe;
    internal bool SlideWheel(PointerWheelEventArgs e)
    {
        if (window.HomeView.InHistory || !model.Home || model.ViewingGame || !window.HomeView.HasFeature ||
            !window.HomeView.Rotation.Multiple || window.Scroll.Offset.Y > 1 ||
            e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)) return false;
        if (e.KeyModifiers == KeyModifiers.None && Math.Abs(e.Delta.X) <= Math.Abs(e.Delta.Y)) return false;
        double delta = e.KeyModifiers == KeyModifiers.Shift && e.Delta.X == 0 ? e.Delta.Y : e.Delta.X;
        if (delta == 0) return false;
        e.Handled = true;
        // A precision trackpad emits many wheel events, including an inertia tail.
        var now = Stopwatch.GetTimestamp();
        var newGesture = _lastSwipe == 0 || Stopwatch.GetElapsedTime(_lastSwipe, now).TotalMilliseconds > 180;
        _lastSwipe = now;
        if (newGesture || e.KeyModifiers == KeyModifiers.Shift) Advance(-Math.Sign(delta));
        return true;
    }

    private void Advance(int direction)
    {
        if (!window.HomeView.HasFeature || !window.HomeView.Rotation.Step(direction)) return;
        _slideshow.Stop();
        var next = window.HomeView.Rotation.Current!;
        window.HomeView.Present(next, window.Scroll.Bounds.Height, model.ReducedMotion);
        _backdrop.ChangeArt(next, direction);
        RevealLibrary();
        window.ScheduleThumbnails();
    }

    // Scrub both layers from the actual viewport position. Wheel, drag, touch and
    // scrolling back up all follow exactly the same curve, without queued animations.
    private void RevealLibrary()
    {
        if (!model.Home || model.ViewingGame) return;
        var hero = window.HomeView.HasFeature && !window.HomeView.InHistory;
        double position = hero ? Math.Clamp(window.Scroll.Offset.Y / Math.Max(1, window.Scroll.Bounds.Height), 0, 1) : 1;
        if (position >= .55) window.HomeView.TrackArrows(null);
        var reveal = position * position * (3 - 2 * position);
        var animate = hero && !model.ReducedMotion;
        window.HomeView.FeatureCopy.Opacity = animate ? 1 - Math.Min(1, reveal * 1.7) : 1;
        window.HomeView.SlideControls.Opacity = window.HomeView.FeatureCopy.Opacity;
        window.HomeView.FeatureCopy.IsHitTestVisible = window.HomeView.SlideControls.IsHitTestVisible = !hero || position < .55;
        window.HomeView.BrowseGames.Opacity = animate ? 1 - Math.Min(1, position * 1.5) : 1;
        _featureShift.Y = animate ? position * window.Scroll.Bounds.Height * .36 : 0;
        _gridShift.Y = animate ? 52 * (1 - reveal) : 0;
        window.HomeView.Library.Opacity = animate ? .44 + .56 * Math.Min(1, reveal * 1.5) : 1;
        _slideshowEligible = animate && position < .01 && window.HomeView.Rotation.Multiple;
        UpdateSlideshow();
        _backdrop.Reveal(position, reveal);
    }

    private void UpdateSlideshow()
    {
        if (!_slideshowEligible || !window.IsVisible || !window.IsActive ||
            window.WindowState == WindowState.Minimized || window.Lifetime.IsCancellationRequested)
        {
            _slideshow.Stop();
            return;
        }
        if (_slideshow.IsEnabled) return;
        // Keep the current slide and meter, excluding time spent in the background.
        _lastSlideTick = Stopwatch.GetTimestamp();
        _slideshow.Start();
    }
}
