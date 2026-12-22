using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Input;
using Avalonia.Threading;
using Lumio.Desktop.ViewModels;

namespace Lumio.Desktop.Views;

public partial class MainWindow
{
    private readonly DispatcherTimer _slideshow = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private long _lastSlideTick;
    private bool _hintShown, _previewingGrid;
    private readonly TranslateTransform _featureShift = new(), _gridShift = new();
    private readonly TranslateTransform _arriving = new(), _departing = new(), _captionShift = new();
    private GameCard? _hover, _art;
    private double _reveal, _slideBlur;
    private int _slideVersion;
    private bool _refreshQueued;
    private int _fadeVersion;
    private double _artTarget = 1;

    private double _landingOffset;

    private void SwitchHistory(bool open)
    {
        if (open == HomeView.InHistory) return;
        if (open) _landingOffset = Scroll.Offset.Y;
        _lastScrollTick = _returnStart = 0;
        _hover = null;
        HomeView.ShowHistory(open);
        if (!_model.Home || _model.ViewingGame) return;
        Scroll.UpdateLayout();
        Scroll.Offset = new Vector(0, open ? 0 : _landingOffset);
        RevealLibrary();
        ScheduleThumbnails();
        if (open && !_model.ReducedMotion) FlyIn(HomeView.History, 0);
        if (!open) QueueFeatureUpdate();
    }

    private void InitializeHome()
    {
        var expiry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        expiry.Tick += (_, _) => _model.Browse.ExpireThumbnails(Environment.TickCount64);
        Opened += (_, _) => expiry.Start();
        Closed += (_, _) => expiry.Stop();
        HomeView.HistoryRequested += SwitchHistory;
        HomeView.HistoryFiltered += () =>
        {
            if (!_model.Home || _model.ViewingGame) return;
            _lastScrollTick = _returnStart = 0;
            Scroll.Offset = default;
            ScheduleThumbnails();
        };
        StageArt.DataContext = LeavingArt.DataContext = null;
        StageArt.RenderTransform = _arriving;
        LeavingArt.RenderTransform = _departing;
        HomeView.FeatureCopy.RenderTransform = _featureShift;
        HomeView.Library.RenderTransform = _gridShift;
        HomeView.Caption.RenderTransform = _captionShift;
        HomeView.Front.SizeChanged += (_, _) => SizeHero();
        var hint = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.4) };
        hint.Tick += (_, _) =>
        {
            hint.Stop();
            HomeView.SlideControls.Classes.Remove("hint");
        };
        Closed += (_, _) => hint.Stop();
        HomeView.SlideControls.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty || !HomeView.SlideControls.IsVisible || _hintShown) return;
            _hintShown = true;
            HomeView.SlideControls.Classes.Add("hint");
            hint.Start();
        };
        AddHandler(PointerMovedEvent, (_, e) =>
        {
            if (_model.Home && !_model.ViewingGame && !HomeView.InHistory && HomeView.SlideControls.IsHitTestVisible)
                HomeView.TrackArrows(e.GetPosition(HomeView.SlideControls));
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerExited += (_, _) => HomeView.TrackArrows(null);
        HomeView.StepRequested += Advance;
        HomeView.BrowseRequested += () => ScrollTo(HomeView.Front.Bounds.Height);
        HomeView.HoverChanged += card =>
        {
            _hover = card;
            if (card != null) _previewingGrid = true;
            // Coalesce exit and enter when the pointer crosses directly between tiles.
            if (card == null) Dispatcher.UIThread.Post(UpdateArt, DispatcherPriority.Background);
            else UpdateArt();
        };
        _slideshow.Tick += (_, _) =>
        {
            var now = Stopwatch.GetTimestamp();
            double seconds = Stopwatch.GetElapsedTime(_lastSlideTick, now).TotalSeconds;
            _lastSlideTick = now;
            if (!LiveHome || !IsActive || _model.AwaitingLaunch || HomeView.Paused ||
                HomeView.Previous.IsPressed || HomeView.Next.IsPressed ||
                HomeView.Actions.IsPointerOver || HomeView.Actions.IsKeyboardFocusWithin ||
                HomeView.Picker.Flyout?.IsOpen == true || !_collapsed) return;
            HomeView.UpdateMeter(false, Math.Min(seconds, .25));
            if (HomeView.Progress >= 1) Advance(1);
        };
        Scroll.SizeChanged += (_, _) => QueueFeatureUpdate();
        Scroll.ScrollChanged += (_, e) =>
        {
            if (e.OffsetDelta.Y < 0 && _hover == null) _previewingGrid = false;
            var previousShift = _gridShift.Y;
            RevealLibrary();
            if (e.OffsetDelta.Y > 0 && LiveHome && HomeView.HasFeature && !_model.ReducedMotion && !_restoringHome)
                HomeView.RevealRows(this, Scroll, e.OffsetDelta.Y + previousShift - _gridShift.Y);
            if (LiveHome && Scroll.Offset.Y == 0 && !HomeView.HasFeature && HomeView.Rotation.Current?.HasThumbnail == true)
                QueueFeatureUpdate();
        };
        Loaded += (_, _) => RefreshFeature();
        _model.Browse.ArtworkChanged += QueueFeatureUpdate;
        _model.Browse.VisibleGames.CollectionChanged += (_, _) => QueueFeatureUpdate();
        _model.Browse.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DiscoveryViewModel.Recent))
                HomeView.UpdateRecent(_model.Browse.Recent, Classes.Contains("narrow"));
            if (e.PropertyName is nameof(DiscoveryViewModel.Recent) or nameof(DiscoveryViewModel.Loading)
                or nameof(DiscoveryViewModel.Displayed) or nameof(DiscoveryViewModel.SlopMode)
                or nameof(DiscoveryViewModel.Heading)) QueueFeatureUpdate();
        };
        _model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Page) or nameof(MainViewModel.Experience))
            {
                _hover = null;
                if (!_model.Home || _model.ViewingGame)
                {
                    _slideshow.Stop();
                    ClearArt();
                }
                else QueueFeatureUpdate();
            }
            if (e.PropertyName is nameof(MainViewModel.ReducedMotion) or nameof(MainViewModel.Dark))
                QueueFeatureUpdate();
        };
        Closed += (_, _) =>
        {
            _slideVersion++;
            _slideshow.Stop();
            _model.Browse.ArtworkChanged -= QueueFeatureUpdate;
        };
    }

    private void SizeHero()
    {
        _featureShift.X = Math.Clamp(Navigation.Bounds.Width - 66, 0, 165);
        HomeView.Previous.Margin = new Thickness(_featureShift.X, 0, 0, 0);
        HomeView.Caption.MaxWidth = Math.Clamp(HomeView.Front.Bounds.Width - _featureShift.X - 124, 240, 680);
    }

    private void QueueFeatureUpdate()
    {
        if (_refreshQueued || _lifetime.IsCancellationRequested) return;
        _refreshQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            _refreshQueued = false;
            if (!_lifetime.IsCancellationRequested) RefreshFeature();
        }, DispatcherPriority.Loaded);
    }

    private void RefreshFeature()
    {
        if (!_model.Home || _model.ViewingGame || Scroll.Bounds.Height <= 0) return;
        if (HomeView.InHistory)
        {
            HomeView.RefreshHistory();
            UpdateArt();
            ScheduleThumbnails();
            return;
        }
        var deck = HomeView.Rotation;
        deck.Update(_model.Browse, chooseLoaded: !HomeView.HasFeature);
        // Don't move the search box or displace a grid that the user has already started browsing.
        var show = HomeView.HasFeature || (deck.Current?.HasThumbnail == true && Scroll.Offset.Y < 1 &&
            !_model.Browse.Search.Active && !HomeView.GameInput.IsFocused);
        HomeView.Present(show ? deck.Current : null, Scroll.Bounds.Height, _model.ReducedMotion);
        RevealLibrary();
        ScheduleThumbnails();
    }

    private long _lastSwipe;
    private bool SlideWheel(PointerWheelEventArgs e)
    {
        if (HomeView.InHistory || !_model.Home || _model.ViewingGame || !HomeView.HasFeature ||
            !HomeView.Rotation.Multiple || Scroll.Offset.Y > 1 ||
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
        if (!HomeView.HasFeature || !HomeView.Rotation.Step(direction)) return;
        _slideshow.Stop();
        var next = HomeView.Rotation.Current!;
        HomeView.Present(next, Scroll.Bounds.Height, _model.ReducedMotion);
        ChangeArt(next, direction);
        RevealLibrary();
        ScheduleThumbnails();
    }

    // Scrub both layers from the actual viewport position. Wheel, drag, touch and
    // scrolling back up all follow exactly the same curve, without queued animations.
    private void RevealLibrary()
    {
        if (!_model.Home || _model.ViewingGame) return;
        var hero = HomeView.HasFeature && !HomeView.InHistory;
        double position = hero ? Math.Clamp(Scroll.Offset.Y / Math.Max(1, Scroll.Bounds.Height), 0, 1) : 1;
        if (position < .1) _previewingGrid = false;
        if (position >= .55) HomeView.TrackArrows(null);
        _reveal = position * position * (3 - 2 * position);
        var animate = hero && !_model.ReducedMotion;
        HomeView.FeatureCopy.Opacity = animate ? 1 - Math.Min(1, _reveal * 1.7) : 1;
        HomeView.SlideControls.Opacity = HomeView.FeatureCopy.Opacity;
        HomeView.FeatureCopy.IsHitTestVisible = HomeView.SlideControls.IsHitTestVisible = !hero || position < .55;
        HomeView.BrowseGames.Opacity = animate ? 1 - Math.Min(1, position * 1.5) : 1;
        _featureShift.Y = animate ? position * Scroll.Bounds.Height * .36 : 0;
        _gridShift.Y = animate ? 52 * (1 - _reveal) : 0;
        HomeView.Library.Opacity = animate ? .44 + .56 * Math.Min(1, _reveal * 1.5) : 1;
        if (hero && position < .01 && HomeView.Rotation.Multiple && !_model.ReducedMotion)
        {
            if (!_slideshow.IsEnabled)
            {
                _lastSlideTick = Stopwatch.GetTimestamp();
                _slideshow.Start();
            }
        }
        else _slideshow.Stop();
        // Both gradients follow the same eased viewport position as the grid shade.
        HorizontalVignette.Opacity = VerticalVignette.Opacity = .78 + .22 * _reveal;
        GridShade.Opacity = _reveal * (_model.Dark ? .72 : .79);
        UpdateArt();
    }

    private void UpdateArt()
    {
        if (_lifetime.IsCancellationRequested || !_model.Home || _model.ViewingGame) return;
        var hovered = _hover is { HasThumbnail: true } && (!_hover.Flagged ||
            !_model.Browse.Search.Active || (!_model.Browse.BlurSlop && !_model.Browse.FilterSlop));
        // An unloaded preview or a gap between tiles should only expose the theme.
        // Re-enable the hero when the user scrolls back toward it.
        bool hero = !_previewingGrid && HomeView.HasFeature && _reveal < 1;
        var card = hovered ? _hover : hero ? HomeView.Rotation.Current : null;
        bool resume = _artTarget == 0;
        // The parent opacity also contributes to the vignette. Only hover previews
        // need a timed fade, otherwise the gradients trail a scroll reversal.
        bool scrollingHero = !hovered && !_previewingGrid && HomeView.HasFeature && !HomeView.InHistory;
        if (scrollingHero)
        {
            _fadeVersion++;
            _artTarget = ArtLayers.Opacity = 1 - _reveal;
            if (card == null && _art != null) ClearArt();
        }
        else FadeArt(hovered ? 1 : 0);
        if (card == null) return;
        if (card != _art || resume) ChangeArt(card, 0, immediate: scrollingHero);
        else ApplyArtBlur();
    }

    private void FadeArt(double target)
    {
        if (target == _artTarget && (!_model.ReducedMotion || ArtLayers.Opacity == target)) return;
        _artTarget = target;
        int version = ++_fadeVersion;
        // Freeze both images and their blur on exit. Only the opacity of the
        // shaded composite should change until it reaches the theme underneath.
        if (target == 0) _slideVersion++;
        double from = ArtLayers.Opacity;
        long start = Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _fadeVersion || _lifetime.IsCancellationRequested) return;
            double t = from == target || _model.ReducedMotion ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 260);
            ArtLayers.Opacity = target + (from - target) * Math.Pow(1 - t, 3);
            if (t < 1) RequestAnimationFrame(Frame);
            else if (target == 0) ClearArt();
        }
    }

    private void ClearArt()
    {
        _slideVersion++;
        _fadeVersion++;
        _artTarget = ArtLayers.Opacity = 0;
        _art = null;
        HomeStage.IsVisible = false;
        StageArt.DataContext = LeavingArt.DataContext = null;
        StageArt.Effect = LeavingArt.Effect = null;
        _slideBlur = _captionShift.X = 0;
        HomeView.Caption.Opacity = 1;
        Soften(HomeView.Caption, 0);
    }

    private void ApplyArtBlur()
    {
        double radius = Math.Max(_hover == null ? 0 : 12, 22 * _reveal) + _slideBlur;
        if (radius < .1) StageArt.Effect = null;
        else if (StageArt.Effect is BlurEffect blur) blur.Radius = radius;
        else StageArt.Effect = new BlurEffect { Radius = radius };
    }

    private void ChangeArt(GameCard next, int direction, bool immediate = false)
    {
        int version = ++_slideVersion;
        // Never promote a partially faded slide to a fully opaque hover backdrop.
        var previous = _previewingGrid && _art == HomeView.Rotation.Current && _hover != null ? null : _art;
        bool same = _art == next;
        double outgoing = StageArt.Opacity;
        if (same) previous = null;
        _art = next;
        LeavingArt.DataContext = previous;
        StageArt.DataContext = next;
        HomeStage.IsVisible = true;
        long start = Stopwatch.GetTimestamp();
        bool slide = direction != 0;
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (version != _slideVersion || _lifetime.IsCancellationRequested) return;
            double t = immediate || _model.ReducedMotion ? 1 :
                Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / (slide ? 570 : 235));
            double p = t * t * (3 - 2 * t);
            var distance = direction * HomeStage.Bounds.Width;
            _departing.X = -distance * p;
            _arriving.X = distance * (1 - p);
            _slideBlur = slide ? BlurScale * 15 * 4 * t * (1 - t) : 0;
            ApplyArtBlur();
            LeavingArt.Effect = StageArt.Effect;
            LeavingArt.Opacity = slide ? 1 : outgoing;
            StageArt.Opacity = slide ? 1 : same ? outgoing + (1 - outgoing) * p : p;
            _captionShift.X = direction * 56 * (1 - p);
            HomeView.Caption.Opacity = slide ? Math.Min(1, p * 2) : 1;
            Soften(HomeView.Caption, slide ? 8 * (1 - p) : 0);
            if (t < 1) RequestAnimationFrame(Frame);
            else
            {
                LeavingArt.DataContext = null;
                LeavingArt.Effect = null;
            }
        }
    }
}
