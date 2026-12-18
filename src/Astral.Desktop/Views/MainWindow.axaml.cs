using System.Diagnostics;
using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Astral.Desktop.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly CancellationTokenSource _lifetime = new();
    private bool _collapsed;
    private CancellationTokenSource? _searchAnimation;
    private readonly TranslateTransform _markerOffset = new();
    private readonly TranslateTransform _pageOffset = new();
    private int _transition;
    private Section _previousPage;
    private IInputElement? _previousFocus;
    private long _lastScrollTick;
    private bool _scrollFramePending;
    private double _destination;
    private double _scrollPosition;

    public MainWindow() : this(App.CreateMainViewModel()) { }

    public MainWindow(MainViewModel model)
    {
        _model = model;
        _previousPage = model.Page;
        InitializeComponent();
        Pages.RenderTransform = _pageOffset;
        PageMarker.RenderTransform = _markerOffset;
        Loaded += (_, _) => PositionPage();
        Navigation.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Height != e.PreviousSize.Height) PositionPage();
        };
        if (OperatingSystem.IsWindows())
        {
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
            ExtendClientAreaTitleBarHeightHint = 0;
        }
        DataContext = model;
        model.MinimizeRequested += () => WindowState = WindowState.Minimized;
        model.ThemeChanged += ApplyTheme;
        ActualThemeVariantChanged += (_, _) => ApplyPalette();
        ApplyTheme();
        _timer.Tick += (_, _) => { _timer.Stop(); model.Notice = null; };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(model.Page))
            {
                _lastScrollTick = 0;
                Scroll.Offset = default;
                PositionPage(animate: true);
            }
            if (args.PropertyName == nameof(model.ReducedMotion) && model.ReducedMotion)
            {
                _lastScrollTick = 0;
                _searchAnimation?.Cancel();
                PositionPage();
            }
            if (args.PropertyName == nameof(model.Notice))
            {
                _timer.Stop();
                if (model.HasNotice) _timer.Start();
            }
        };
        model.Search.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName != nameof(SearchViewModel.IsOpen)) return;
            if (model.Search.IsOpen)
            {
                _previousFocus = FocusManager?.GetFocusedElement();
                _lastScrollTick = 0;
                AnimateSearch();
                Dispatcher.UIThread.Post(Spotlight.FocusInput, DispatcherPriority.Loaded);
            }
            else if (_previousFocus?.Focus() != true) Find.Focus();
        };
        model.Search.FocusSetting += name => Dispatcher.UIThread.Post(() => Reveal(name), DispatcherPriority.Loaded);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Scroll.AddHandler(PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        Scroll.AddHandler(PointerPressedEvent, (_, _) => _lastScrollTick = 0, RoutingStrategies.Tunnel);
        Scroll.AddHandler(KeyDownEvent, (_, _) => _lastScrollTick = 0, RoutingStrategies.Tunnel);
        model.Browse.Trimming += count =>
        {
            var columns = Classes.Contains("narrow") ? 3 : 4;
            var row = Pages.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("game"));
            if (row == null) return;
            var shift = (row.Bounds.Height + row.Margin.Top + row.Margin.Bottom) * (count / columns);
            _destination = Math.Max(0, _destination - shift);
            _scrollPosition = Math.Max(0, _scrollPosition - shift);
            Scroll.Offset = new Vector(0, Math.Max(0, Scroll.Offset.Y - shift));
        };
        Scroll.ScrollChanged += (_, _) => LoadNearEnd();
        model.Browse.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(DiscoveryViewModel.Loading) && !model.Browse.Loading)
                Dispatcher.UIThread.Post(LoadNearEnd);
        };
        SizeChanged += (_, _) => UpdateLayoutSize();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty)
                SizeIcon.Kind = WindowState == WindowState.Maximized ? "Restore" : "Square";
        };
        Opened += (_, _) =>
        {
            model.Browse.RefreshCommand.Execute(null);
            _ = MonitorPlayer(_lifetime.Token);
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _lastScrollTick = 0;
            _searchAnimation?.Cancel();
            _transition++;
            _lifetime.Cancel();
            model.Browse.Dispose();
        };
    }

    private async Task MonitorPlayer(CancellationToken token)
    {
        if (!_model.Supported) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        var iteration = 0;
        try
        {
            do
            {
                await _model.PollAsync(iteration == 0 || (_model.Running && iteration % 5 == 0), token);
                iteration++;
            } while (await timer.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Reveal(string name)
    {
        var target = Pages.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
        if (target == null) return;
        if (!target.Focus(NavigationMethod.Tab))
            target.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(NavigationMethod.Tab);
        target.BringIntoView();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        var search = _model.Search;
        if (e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            if (search.IsOpen) Spotlight.FocusInput();
            else search.ShowCommand.Execute(null);
        }
        else if (search.IsOpen)
        {
            switch (e.Key)
            {
                case Key.Escape: search.CloseCommand.Execute(null); break;
                case Key.Down: Spotlight.Step(1); break;
                case Key.Up: Spotlight.Step(-1); break;
                case Key.Enter: search.Activate(); break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }

    private void ApplyTheme()
    {
        var previous = ActualThemeVariant;
        RequestedThemeVariant = _model.Artwork ? ThemeVariant.Dark : (Appearance)_model.ThemeIndex switch
        {
            Appearance.Light => ThemeVariant.Light, Appearance.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default
        };
        // A changed mode already invokes ApplyPalette via ActualThemeVariantChanged.
        if (ActualThemeVariant == previous) ApplyPalette();
    }

    private void ApplyPalette()
    {
        var dark = _model.Dark = ActualThemeVariant == ThemeVariant.Dark;
        var colour = HighlightChoice.Palette.Single(c => c.Value == _model.Highlight);
        var solid = Color.Parse(colour.Colour);
        var ink = Color.Parse(dark ? colour.Dark : colour.Light);
        var family = _model.CurrentTheme;
        var palette = dark ? family.Dark : family.Light;
        Resources["Rail"] = _model.Artwork ? Brush.Parse("#960B1020") : palette.Sidebar;
        Resources["Surface"] = palette.Surface;
        Resources["Sidebar"] = palette.Sidebar;
        Resources["Ink"] = palette.Ink;
        Resources["Hover"] = palette.Hover;
        Resources["Ring"] = palette.Ring;
        Resources["Line"] = _model.Artwork ? Brush.Parse("#42FFFFFF") : palette.Line;
        Resources["Secondary"] = _model.Artwork ? Brush.Parse("#E1E5F4") : palette.Secondary;
        Resources["Muted"] = _model.Artwork ? Brush.Parse("#D7DAED") : palette.Muted;
        Resources["FlyoutPresenterBackground"] = palette.Surface;
        Resources["ComboBoxDropDownBackground"] = palette.Surface;
        Resources["Accent"] = new SolidColorBrush(ink);
        Resources["SolidAccent"] = new SolidColorBrush(solid);
        Resources["Active"] = new SolidColorBrush(ink, dark ? 0.18 : 0.105);
        Resources["Selected"] = new SolidColorBrush(ink, dark ? 0.1 : 0.05);
        Resources["SystemAccentColor"] = solid;
        Resources["ToggleSwitchFillOn"] = new SolidColorBrush(solid);
        Resources["AccentButtonBackground"] = new SolidColorBrush(solid);
    }

    // Read the actual row centre so footer spacing and compact mode need no
    // special cases. Every navigation route (including search) comes through here.
    private void PositionPage(bool animate = false)
    {
        int distance = NavigationItem.Distance(_previousPage, _model.Page);
        _previousPage = _model.Page;
        var version = ++_transition;
        var row = Navigation.GetVisualDescendants().OfType<Button>().FirstOrDefault(
            b => b.DataContext is NavigationItem { Selected: true });
        if (row == null || row.Bounds.Height == 0 ||
            row.TranslatePoint(new Point(0, row.Bounds.Height / 2), Navigation) is not { } centre) return;

        double start = _markerOffset.Y;
        double end = centre.Y - PageMarker.Height / 2;
        bool move = animate && !_model.ReducedMotion && distance != 0 && PageMarker.Opacity > 0;
        PageMarker.Opacity = 1;
        if (!move)
        {
            _markerOffset.Y = end;
            _pageOffset.Y = 0;
            Pages.Opacity = 1;
            return;
        }

        // A lower destination enters from below while the highlight travels down.
        // Restart interrupted moves at the marker's current position.
        double travel = Math.Sign(distance) * (24 + Math.Min(4, Math.Abs(distance)) * 5);
        double duration = Math.Abs(distance) > 1 ? 255 : 215;
        long started = 0;
        Draw(0);
        RequestAnimationFrame(Tick);

        void Tick(TimeSpan _)
        {
            if (version != _transition) return;
            // First layout of a newly opened page should not consume the animation.
            if (started == 0) started = Stopwatch.GetTimestamp();
            double t = Math.Min(1, Stopwatch.GetElapsedTime(started).TotalMilliseconds / duration);
            Draw(t);
            if (t < 1) RequestAnimationFrame(Tick);
        }

        void Draw(double t)
        {
            double rest = (1 - t) * (1 - t);
            _pageOffset.Y = travel * rest;
            Pages.Opacity = 1 - .67 * rest;
            _markerOffset.Y = start + (end - start) * (t * t * (3 - 2 * t));
        }
    }

    private async void AnimateSearch()
    {
        _searchAnimation?.Cancel();
        if (_model.ReducedMotion) return;
        _searchAnimation = new CancellationTokenSource();
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(195),
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame { Cue = new Cue(0), Setters =
                    { new Setter(OpacityProperty, 0.2), new Setter(TranslateTransform.YProperty, 10d) } },
                new KeyFrame { Cue = new Cue(1), Setters =
                    { new Setter(OpacityProperty, 1d), new Setter(TranslateTransform.YProperty, 0d) } }
            }
        };
        var token = _searchAnimation.Token;
        try { await animation.RunAsync(Spotlight, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (!_model.Home || _model.ReducedMotion || e.Delta.Y == 0 || e.KeyModifiers != KeyModifiers.None) return;
        var offset = Scroll.Offset.Y;
        var delta = -e.Delta.Y * 96;
        var continuing = _lastScrollTick != 0 && (_destination - offset) * delta > 0;
        _destination = Math.Clamp((continuing ? _destination : offset) + delta, 0, MaxScroll);
        e.Handled = true;

        // Respond to the first event immediately. Reversing direction drops old momentum.
        if (!continuing)
        {
            _scrollPosition = offset;
            _lastScrollTick = Stopwatch.GetTimestamp();
            StepScroll(0.18);
        }
    }

    private double MaxScroll => Math.Max(0, Scroll.Extent.Height - Scroll.Viewport.Height);

    private void ScrollFrame(TimeSpan _)
    {
        _scrollFramePending = false;
        if (_lastScrollTick == 0) return;
        var now = Stopwatch.GetTimestamp();
        double elapsed = Stopwatch.GetElapsedTime(_lastScrollTick, now).TotalMilliseconds;
        _lastScrollTick = now;
        // The same easing duration at any refresh rate, even when a frame is missed.
        StepScroll(1 - Math.Exp(-elapsed / 36));
    }

    private void StepScroll(double fraction)
    {
        _destination = Math.Min(_destination, MaxScroll);
        // Keep subpixel progress even when layout rounds the visible offset.
        var gap = _destination - _scrollPosition;
        if (Math.Abs(gap) < 1)
        {
            _lastScrollTick = 0;
            Scroll.Offset = new Vector(0, _destination);
            return;
        }

        _scrollPosition += gap * fraction;
        Scroll.Offset = new Vector(0, _scrollPosition);
        if (_scrollFramePending) return;
        _scrollFramePending = true;
        RequestAnimationFrame(ScrollFrame);
    }

    private void LoadNearEnd()
    {
        var feed = _model.Browse;
        if (_lifetime.IsCancellationRequested || !_model.Home || !feed.HasMore || feed.Loading || feed.Paused)
            return;
        var remaining = Scroll.Extent.Height - Scroll.Viewport.Height - Scroll.Offset.Y;
        if (Scroll.Viewport.Height > 0 && Scroll.Extent.Height > 0 &&
            (remaining <= 0 || (Scroll.Offset.Y > 0 && remaining < 300)))
            feed.MoreCommand.Execute(null);
    }

    private void UpdateLayoutSize()
    {
        Classes.Set("folded", _collapsed && Bounds.Width >= 970);
        Classes.Set("small", Bounds.Width < 970);
        Classes.Set("compact", _collapsed || Bounds.Width < 970);
        Classes.Set("narrow", Bounds.Width < 880 || (Bounds.Width >= 970 && Bounds.Width < 1050));
    }

    private void ToggleSidebar(object? sender, RoutedEventArgs args)
    {
        _collapsed = !_collapsed;
        UpdateLayoutSize();
    }

    private void DragWindow(object? sender, PointerPressedEventArgs args)
    {
        if (args.Source is Visual source && source.FindAncestorOfType<Button>(includeSelf: true) != null) return;
        if (!args.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (args.ClickCount == 2) MaximizeWindow(sender, args);
        else BeginMoveDrag(args);
    }

    private void CloseWindow(object? sender, RoutedEventArgs args) => Close();
    private void MinimizeWindow(object? sender, RoutedEventArgs args) => WindowState = WindowState.Minimized;
    private void MaximizeWindow(object? sender, RoutedEventArgs args) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
