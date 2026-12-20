using System.Diagnostics;
using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia;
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
    private readonly KeyGesture[] _gameGestures;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly CancellationTokenSource _lifetime = new();
    private bool _collapsed;
    private readonly TranslateTransform _markerOffset = new();
    private readonly TranslateTransform _pageOffset = new();
    private int _transition;
    private Section _previousPage;
    private IInputElement? _previousFocus;
    private long _lastScrollTick;
    private bool _scrollFramePending;
    private double _destination;
    private double _scrollPosition, _beforeGame;
    private long _returnStart;
    private double _returnFrom, _returnTarget;
    private int _railVersion;
    private Avalonia.Media.Imaging.Bitmap? _customArt;
    private DateTime _wallpaperTime;

    public MainWindow() : this(App.CreateMainViewModel()) { }

    internal HttpClient Previews { get; }

    public MainWindow(MainViewModel model, HttpClient? previews = null)
    {
        Previews = previews ?? PreviewImage.DefaultClient;
        _model = model;
        _gameGestures = model.GameShortcuts.Select(KeyGesture.Parse).ToArray();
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
            // Keep WS_CAPTION and WS_SYSMENU for DWM while extending our own title bar.
            SystemDecorations = SystemDecorations.Full;
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
            ExtendClientAreaTitleBarHeightHint = 0;
        }
        TrackCaret();
        DataContext = model;
        PreferencesView.TransparencySlider.ValueChanged += (_, _) =>
            ArtworkLayer.Opacity = 1 - PreferencesView.TransparencySlider.Value / 100;
        SubRail.IsVisible = model.InSubmenu;
        MainRail.IsVisible = !model.InSubmenu;
        ToolHost.Show(model.Page);
        ExperienceView.IsVisible = model.ViewingGame;
        FollowExperience(model.Experience);
        model.ShowResults += () =>
        {
            if (model.Page == Section.QuickPlay) Scroll.Offset = default;
        };
        model.MinimizeRequested += () => SystemCommand(Caption.Minimize);
        PreferencesView.ShadeSlider.ValueChanged += (_, _) => Shade.Opacity = PreferencesView.ShadeSlider.Value / 100;
        PreferencesView.BlurSlider.ValueChanged += (_, _) => ApplyBackdrop(PreferencesView.BlurSlider.Value);
        model.ThemeChanged += ApplyTheme;
        ActualThemeVariantChanged += (_, _) => ApplyPalette();
        ApplyTheme();
        _timer.Tick += (_, _) => { _timer.Stop(); model.Notice = null; };
        model.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(model.Experience) or nameof(model.Page))
            {
                model.Browse.StopLiveRefresh();
                ScheduleThumbnails();
            }
            if (args.PropertyName == nameof(model.Experience))
            {
                _lastScrollTick = _returnStart = 0;
                if (!ExperienceView.IsVisible && model.ViewingGame) _beforeGame = Scroll.Offset.Y;
                ExperienceView.IsVisible = model.ViewingGame;
                FollowExperience(model.Experience);
                if (model.ViewingGame) ExperienceView.Enter();
                ToTop.IsVisible = false;
                Scroll.Offset = default;
                if (!model.ViewingGame)
                {
                    var page = model.Page;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (model.Page != page || model.ViewingGame) return;
                        Scroll.UpdateLayout();
                        Scroll.Offset = new Vector(0, _beforeGame);
                    }, DispatcherPriority.Loaded);
                }
            }
            if (args.PropertyName == nameof(model.Page))
            {
                _lastScrollTick = _returnStart = 0;
                ToTop.IsVisible = false;
                Scroll.Offset = default;
                ToolHost.Show(model.Page);
                var railChanged = NavigationItem.Advanced(_previousPage) != model.IsAdvanced
                    || (_previousPage == Section.Settings) != model.Settings;
                if (railChanged)
                {
                    AnimateRail(model.InSubmenu);
                    Navigation.UpdateLayout();
                }
                PositionPage(animate: true);
            }
            if (args.PropertyName == nameof(model.ReducedMotion) && model.ReducedMotion)
            {
                _lastScrollTick = _returnStart = 0;
                AnimateSearch(model.Search.IsOpen);
                PositionPage();
            }
            if (args.PropertyName == nameof(model.Tray)) UpdateTray();
            if (args.PropertyName == nameof(model.AwaitingLaunch) && model.AwaitingLaunch)
                Dispatcher.UIThread.Post(() => StopLaunch.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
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
                _lastScrollTick = _returnStart = 0;
                AnimateSearch(true);
                Dispatcher.UIThread.Post(Spotlight.FocusInput, DispatcherPriority.Loaded);
            }
            else
            {
                AnimateSearch(false);
                if (_previousFocus?.Focus() != true) Find.Focus();
            }
        };
        model.Search.FocusSetting += name => Dispatcher.UIThread.Post(() => Reveal(name), DispatcherPriority.Loaded);
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        Scroll.AddHandler(PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        Scroll.AddHandler(PointerPressedEvent, (_, _) => _lastScrollTick = _returnStart = 0, RoutingStrategies.Tunnel);
        Scroll.AddHandler(KeyDownEvent, (_, _) => _lastScrollTick = _returnStart = 0, RoutingStrategies.Tunnel);
        _thumbnailTimer.Tick += (_, _) =>
        {
            _thumbnailTimer.Stop();
            if (model.Experience is { } game) _ = model.Browse.SetThumbnailWindow([game.SourceCard]);
            else if (!model.Home || WindowState == WindowState.Minimized) _ = model.Browse.SetThumbnailWindow([]);
            else _ = model.Browse.SetThumbnailWindow(HomeView.ThumbnailWindow(Scroll));
        };
        model.Browse.VisibleGames.CollectionChanged += (_, _) => ScheduleThumbnails();
        model.Browse.Trimming += count =>
        {
            if (model.ViewingGame || model.Browse.Search.Active || !model.Home) return;
            var columns = Classes.Contains("narrow") ? 3 : 4;
            var row = Pages.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Classes.Contains("game"));
            if (row == null) return;
            var shift = (row.Bounds.Height + row.Margin.Top + row.Margin.Bottom) * (count / columns);
            if (_returnStart != 0)
            {
                _returnFrom = Math.Max(0, Scroll.Offset.Y - shift);
                _returnStart = Stopwatch.GetTimestamp();
            }
            _destination = Math.Max(0, _destination - shift);
            _scrollPosition = Math.Max(0, _scrollPosition - shift);
            Scroll.Offset = new Vector(0, Math.Max(0, Scroll.Offset.Y - shift));
        };
        Scroll.ScrollChanged += (_, _) =>
        {
            ScheduleThumbnails();
            if (model.Settings && !model.ViewingGame && _returnStart == 0) TrackSection();
            ShowTop(model.Home && !model.ViewingGame && Scroll.Offset.Y > Math.Min(420, Scroll.Viewport.Height * .65));
            LoadNearEnd();
        };
        model.Browse.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(DiscoveryViewModel.Recent) or nameof(DiscoveryViewModel.Displayed)) ScheduleThumbnails();
            if (args.PropertyName == nameof(DiscoveryViewModel.Loading) && !model.Browse.Loading)
                Dispatcher.UIThread.Post(LoadNearEnd);
        };
        SizeChanged += (_, _) => UpdateLayoutSize();
        PropertyChanged += (_, args) =>
        {
            if (args.Property == WindowStateProperty)
            {
                ScheduleThumbnails();
                SizeIcon.Kind = WindowState == WindowState.Maximized ? "Restore" : "Square";
                Shell.CornerRadius = WindowState is WindowState.Maximized or WindowState.FullScreen ? default : new CornerRadius(14);
            }
        };
        Opened += (_, _) =>
        {
            UpdateTray();
            ScheduleThumbnails();
            if (model.CheckUpdates && model.Installed) model.CheckVersionCommand.Execute(null);
            _ = RefreshHome(_lifetime.Token);
        };
        Closed += (_, _) =>
        {
            _timer.Stop();
            _lastScrollTick = _returnStart = 0;
            StopCaret();
            _transition++;
            _thumbnailTimer.Stop();
            _lifetime.Cancel();
            _tray?.Dispose();
            model.DisconnectDiscord();
            model.UpdateClock(false);
            _customArt?.Dispose();
            ClearScene();
            model.Experience?.Dispose();
            model.QuickBrowser?.Dispose();
            model.Search.Games.Dispose();
            model.Browse.Dispose();
        };
    }

    private readonly DispatcherTimer _thumbnailTimer = new() { Interval = TimeSpan.FromMilliseconds(90) };
    internal void ScheduleThumbnails()
    {
        if (!_thumbnailTimer.IsEnabled && !_lifetime.IsCancellationRequested) _thumbnailTimer.Start();
    }

    private bool LiveHome => IsVisible && WindowState != WindowState.Minimized && _model.Home &&
        !_model.ViewingGame && !_model.Search.IsOpen && !_model.Browse.Search.Active;

    private async Task RefreshHome(CancellationToken token)
    {
        int seconds = 6;
        try
        {
            // Give the first page a chance to use recent genres before choosing a topic.
            var initialPoll = _model.PollAsync(true, token);
            if (!_model.Browse.HasRecent && !initialPoll.IsCompleted)
                await Task.WhenAny(initialPoll, Task.Delay(500, token));
            token.ThrowIfCancellationRequested();
            _ = MonitorPlayer(token);
            if (_model.Browse.VisibleGames.Count == 0 && !_model.Browse.Loading)
                _model.Browse.RefreshCommand.Execute(null);
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), token);
                if (!LiveHome) continue;
                var ok = await _model.Browse.RefreshVisibleAsync(HomeView.InView(Scroll));
                seconds = ok ? 6 : Math.Min(60, seconds * 2);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private async Task MonitorPlayer(CancellationToken token)
    {
        if (!_model.Supported) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3));
        var iteration = 1;
        try
        {
            _ = _model.UpdatePresence();
            while (await timer.WaitForNextTickAsync(token))
            {
                await _model.PollAsync(LiveHome ? iteration % 2 == 0 : _model.Running && iteration % 5 == 0, token);
                if (iteration % 5 == 0) _ = _model.UpdatePresence();
                iteration++;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void Reveal(string name)
    {
        if (_model.Settings && name is "Appearance" or "Roblox Player")
        {
            ScrollToSetting(name == "Roblox Player");
            return;
        }
        if (name == "Acrylic strength" && !_model.Acrylic) name = "Window backdrop";
        var target = Pages.GetVisualDescendants().OfType<Control>()
            .FirstOrDefault(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);
        if (target == null) return;
        if (!target.Focus(NavigationMethod.Tab))
            target.GetVisualDescendants().OfType<Button>().FirstOrDefault()?.Focus(NavigationMethod.Tab);
        target.BringIntoView(new Rect(0, -28, target.Bounds.Width, target.Bounds.Height + 56));
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_model.AwaitingLaunch)
        {
            if (e.Key == Key.Escape) { _model.CancelLaunchCommand.Execute(null); e.Handled = true; }
            return;
        }
        // Let the menu consume Escape before the surrounding page handles it.
        if (e.Key == Key.Escape && this.GetVisualDescendants().Any(c =>
            c is ComboBox { IsDropDownOpen: true } or AutoCompleteBox { IsDropDownOpen: true } or
                Button { Flyout.IsOpen: true })) return;
        var search = _model.Search;
        if (_gameGestures[_model.GameShortcut].Matches(e))
        {
            search.OpenGames();
            Spotlight.FocusInput();
        }
        else if (!search.IsOpen && _model.Home && e.Key == Key.F && e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _lastScrollTick = _returnStart = 0;
            _model.CloseExperience();
            HomeView.FocusSearch();
        }
        else if (e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control))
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
        else if (e.Key == Key.Escape && _model.ViewingGame) _model.CloseExperience();
        else if (e.Key == Key.Escape && _model.InSubmenu) _model.BackCommand.Execute(null);
        else return;
        e.Handled = true;
    }

    private void ApplyTheme()
    {
        var tools = _model.Tools;
        ArtworkLayer.Opacity = tools.ArtworkOpacity / 100d;
        Shade.Opacity = tools.Shade / 100d;
        if (tools.Font.Length == 0) ClearValue(FontFamilyProperty);
        else FontFamily = new FontFamily(tools.Font);
        if (tools.UseWallpaper && File.Exists(_model.Wallpaper))
        {
            var timestamp = File.GetLastWriteTimeUtc(_model.Wallpaper);
            if (timestamp != _wallpaperTime)
            {
                try
                {
                    using var stream = File.OpenRead(_model.Wallpaper);
                    var image = new Avalonia.Media.Imaging.Bitmap(stream);
                    _customArt?.Dispose();
                    _customArt = image;
                    _wallpaperTime = timestamp;
                }
                catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
                { _model.Notice = "Wallpaper unavailable. Using the default artwork."; }
            }
        }
        Wallpaper.Source = tools.UseWallpaper && _customArt != null ? _customArt :
            (IImage?)this.FindResource("Starlight");
        IReadOnlyList<WindowTransparencyLevel> backdrop = tools.Backdrop switch
        {
            1 => [WindowTransparencyLevel.Mica, WindowTransparencyLevel.None],
            2 when tools.AcrylicStrength > 0 => [WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.None],
            3 => [WindowTransparencyLevel.Blur, WindowTransparencyLevel.None],
            _ => [WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None]
        };
        if (!TransparencyLevelHint.SequenceEqual(backdrop)) TransparencyLevelHint = backdrop;
        var previous = ActualThemeVariant;
        RequestedThemeVariant = _model.Artwork ? ThemeVariant.Dark : (Appearance)_model.ThemeIndex switch
        {
            Appearance.Light => ThemeVariant.Light, Appearance.Dark => ThemeVariant.Dark, _ => ThemeVariant.Default
        };
        // A changed mode already invokes ApplyPalette via ActualThemeVariantChanged.
        if (ActualThemeVariant == previous) ApplyPalette();
    }

    private void ApplyBackdrop(double strength)
    {
        var palette = _model.Dark ? _model.CurrentTheme.Dark : _model.CurrentTheme.Light;
        var surface = Resources.TryGetValue("Surface", out var current) && current is IBrush brush ? brush : palette.Surface;
        var native = _model.Backdrop > 0 && OperatingSystem.IsWindows();
        var amount = strength / 100;
        // Windows controls its compositor blur. Only the image layer receives a local Gaussian blur.
        var radius = _model.Artwork && _model.Acrylic ? amount * amount * 32 : 0;
        if (radius == 0) ArtLayer.Effect = null;
        else if (ArtLayer.Effect is BlurEffect blur) blur.Radius = radius;
        else ArtLayer.Effect = new BlurEffect { Radius = radius };
        if (native && surface is ISolidColorBrush colour)
            Shell.Background = new SolidColorBrush(colour.Color, _model.Acrylic ? .48 + amount * .43 : .7);
        else Shell.Background = surface;
    }

    private void ApplyPalette()
    {
        var dark = _model.Dark = ActualThemeVariant == ThemeVariant.Dark;
        var colour = HighlightChoice.Palette.Single(c => c.Value == _model.Highlight);
        var solid = Color.Parse(colour.Colour);
        var ink = Color.Parse(dark ? colour.Dark : colour.Light);
        var family = _model.CurrentTheme;
        var palette = dark ? family.Dark : family.Light;
        Dictionary<string, IBrush> targets = new();
        targets["Surface"] = palette.Surface;
        bool glass = _model.Artwork || _model.Backdrop > 0 || _model.ViewingGame;
        targets["MenuButton"] = glass ? new SolidColorBrush(dark ? Colors.White : Colors.Black, .075) : palette.Sidebar;
        targets["MenuSurface"] = glass && palette.Surface is ISolidColorBrush menu
            ? new SolidColorBrush(menu.Color, .96) : palette.Surface;
        SceneTint.Opacity = dark ? .63 : .79;
        targets["Rail"] = _model.ViewingGame || _model.Artwork || (_model.Backdrop > 0 && OperatingSystem.IsWindows())
            ? new SolidColorBrush(Colors.Black, dark ? .23 : .065)
            : palette.Sidebar;
        targets["Sidebar"] = palette.Sidebar;
        targets["Ink"] = palette.Ink;
        targets["Hover"] = palette.Hover;
        targets["Ring"] = palette.Ring;
        targets["Line"] = _model.Artwork ? Brush.Parse("#42FFFFFF") : palette.Line;
        targets["Secondary"] = _model.Artwork ? Brush.Parse("#E1E5F4") : palette.Secondary;
        targets["Muted"] = _model.Artwork ? Brush.Parse("#D7DAED") : palette.Muted;
        targets["FlyoutPresenterBackground"] = palette.Surface;
        targets["ComboBoxDropDownBackground"] = palette.Surface;
        targets["Accent"] = new SolidColorBrush(ink);
        var accentBrush = new SolidColorBrush(solid);
        targets["SolidAccent"] = accentBrush;
        targets["SliderThumbBackgroundPointerOver"] = accentBrush;
        targets["SliderThumbBackgroundPressed"] = accentBrush;
        targets["SliderTrackValueFillPointerOver"] = accentBrush;
        targets["SliderTrackValueFillPressed"] = accentBrush;
        targets["SliderTrackFillPointerOver"] = palette.Ring;
        targets["SliderTrackFillPressed"] = palette.Ring;
        targets["Active"] = new SolidColorBrush(ink, dark ? 0.18 : 0.105);
        targets["Selected"] = new SolidColorBrush(ink, dark ? 0.1 : 0.05);
        Resources["SystemAccentColor"] = solid;
        targets["ToggleSwitchFillOn"] = new SolidColorBrush(solid);
        targets["CheckBoxCheckBackgroundFillChecked"] = new SolidColorBrush(solid);
        targets["CheckBoxCheckBackgroundFillCheckedPointerOver"] = new SolidColorBrush(solid, .9);
        targets["CheckBoxCheckBackgroundFillCheckedPressed"] = new SolidColorBrush(solid, .8);
        targets["CheckBoxCheckBackgroundStrokeUnchecked"] = palette.Ring;
        targets["CheckBoxCheckBackgroundStrokeUncheckedPointerOver"] = new SolidColorBrush(ink);
        targets["AccentButtonBackground"] = new SolidColorBrush(solid);
        FadePalette(targets);
    }

    // Read the actual row centre so footer spacing and compact mode need no
    // special cases. Every navigation route (including search) comes through here.
    private void PositionPage(bool animate = false)
    {
        int distance = NavigationItem.Distance(_previousPage, _model.Page);
        _previousPage = _model.Page;
        var version = ++_transition;
        var row = _model.Settings ? (_model.PlayerSection ? PlayerLink : AppearanceLink)
            : Navigation.GetVisualDescendants().OfType<Button>().FirstOrDefault(
            b => b.DataContext is NavigationItem { Selected: true });
        if (row == null || row.Bounds.Height == 0 ||
            row.TranslatePoint(new Point(0, row.Bounds.Height / 2), Navigation) is not { } centre)
        {
            _pageOffset.Y = 0;
            Edges.PageBlur = 0;
            PageMarker.Effect = null;
            Pages.Opacity = 1;
            return;
        }

        double start = _markerOffset.Y;
        double end = centre.Y - PageMarker.Height / 2;
        bool move = animate && !_model.ReducedMotion && distance != 0 && PageMarker.Opacity > 0;
        PageMarker.Opacity = 1;
        if (!move)
        {
            _markerOffset.Y = end;
            _pageOffset.Y = 0;
            Edges.PageBlur = 0;
            PageMarker.Effect = null;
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
            Edges.PageBlur = BlurScale * rest * 6;
            Soften(PageMarker, 12 * t * (1 - t));
            Pages.Opacity = 1 - .67 * rest;
            _markerOffset.Y = start + (end - start) * (t * t * (3 - 2 * t));
        }
    }

    // The two menus share the same column. Only the incoming one takes input.
    private void AnimateRail(bool submenu)
    {
        var version = ++_railVersion;
        MainRail.IsVisible = SubRail.IsVisible = true;
        var offset = new TranslateTransform();
        SubRail.RenderTransform = offset;
        long start = 0;
        Tick(default);

        void Tick(TimeSpan _)
        {
            if (_railVersion != version || _lifetime.IsCancellationRequested) return;
            if (start == 0) start = Stopwatch.GetTimestamp();
            var t = _model.ReducedMotion ? 1 : Math.Min(1, Stopwatch.GetElapsedTime(start).TotalMilliseconds / 220);
            var progress = 1 - Math.Pow(1 - t, 3);
            var slide = submenu ? 1 - progress : progress;
            offset.X = Navigation.Bounds.Width * slide;
            Soften(SubRail, 22 * t * (1 - t));
            Soften(MainRail, 9 * t * (1 - t));
            SubRail.Opacity = 1 - slide;
            MainRail.Opacity = slide;
            if (t < 1) RequestAnimationFrame(Tick);
            else
            {
                MainRail.IsVisible = !submenu;
                SubRail.IsVisible = submenu;
                SubRail.RenderTransform = null;
            }
        }
    }

    private void GoToSetting(object? sender, RoutedEventArgs args) => ScrollToSetting(sender == PlayerLink);

    private double PlayerAnchor
    {
        get
        {
            var heading = PreferencesView.PlayerHeading.TranslatePoint(default, Pages);
            return Math.Clamp((heading?.Y ?? 0) - 30, 0, MaxScroll);
        }
    }

    private void TrackSection()
    {
        var anchor = PlayerAnchor;
        if (anchor > 0) SelectSection(Scroll.Offset.Y >= anchor - 2);
    }

    private void SelectSection(bool player)
    {
        if (_model.PlayerSection == player) return;
        _model.PlayerSection = player;
        PositionPage();
    }

    private void ScrollToSetting(bool player)
    {
        Scroll.UpdateLayout();
        SelectSection(player);
        ScrollTo(player ? PlayerAnchor : 0);
    }

    private void BackToTop(object? sender, RoutedEventArgs args)
    {
        if (_model.Home) ScrollTo(0);
    }

    private void ScrollTo(double target)
    {
        _lastScrollTick = _returnStart = 0;
        _returnTarget = target;
        _returnFrom = Scroll.Offset.Y;
        if (_model.ReducedMotion || Math.Abs(_returnFrom - target) < 1)
        {
            Scroll.Offset = new Vector(0, target);
            return;
        }
        _returnStart = Stopwatch.GetTimestamp();
        if (_scrollFramePending) return;
        _scrollFramePending = true;
        RequestAnimationFrame(ScrollFrame);
    }

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (_model.ReducedMotion || e.Delta.Y == 0 || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Source is Visual source && source.FindAncestorOfType<ScrollViewer>(includeSelf: true) is { } nested
            && nested != Scroll && nested.Extent.Height > nested.Viewport.Height) return;
        _returnStart = 0;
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
        // Limit scroll blur to the viewport. The feed can be many screens tall.
        if (_returnStart == 0 && _lastScrollTick == 0) Edges.ScrollBlur = 0;
        if (_returnStart != 0)
        {
            var duration = Math.Clamp(300 + Math.Sqrt(Math.Abs(_returnFrom - _returnTarget)) * 3.5, 340, 680);
            var progress = Math.Min(1, Stopwatch.GetElapsedTime(_returnStart).TotalMilliseconds / duration);
            var remaining = 1 - progress;
            Scroll.Offset = new Vector(0, _returnTarget + (_returnFrom - _returnTarget) * remaining * remaining * (1 + 2 * progress));
            if (progress == 1) { _returnStart = 0; Edges.ScrollBlur = 0; }
            else
            {
                Edges.ScrollBlur = BlurScale * Math.Min(4, Math.Abs(_returnTarget - _returnFrom) / 170) * 4 * progress * remaining;
                _scrollFramePending = true;
                RequestAnimationFrame(ScrollFrame);
            }
            return;
        }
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
            Edges.ScrollBlur = 0;
            Scroll.Offset = new Vector(0, _destination);
            return;
        }

        Edges.ScrollBlur = BlurScale * Math.Min(2.8, Math.Abs(gap) / 60);
        _scrollPosition += gap * fraction;
        Scroll.Offset = new Vector(0, _scrollPosition);
        if (_scrollFramePending) return;
        _scrollFramePending = true;
        RequestAnimationFrame(ScrollFrame);
    }

    private void LoadNearEnd()
    {
        var feed = _model.Browse;
        if (_lifetime.IsCancellationRequested || !_model.Home || _model.ViewingGame || feed.Search.Active || !feed.HasMore || feed.VisibleGames.Count == 0 || feed.Loading || feed.Paused)
            return;
        var remaining = Scroll.Extent.Height - Scroll.Viewport.Height - Scroll.Offset.Y;
        if (Scroll.Viewport.Height > 0 && Scroll.Extent.Height > 0 &&
            (remaining <= 0 || (Scroll.Offset.Y > 0 && remaining < 300)))
            feed.MoreCommand.Execute(null);
    }

    private void UpdateLayoutSize()
    {
        Classes.Set("short", Bounds.Height < 740);
        Classes.Set("folded", _collapsed && Bounds.Width >= 970);
        Classes.Set("small", Bounds.Width < 970);
        if (Classes.Contains("compact") != (_collapsed || Bounds.Width < 970))
            MotionPulse(Navigation, 220, 1.3);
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

    private void CloseWindow(object? sender, RoutedEventArgs args) => SystemCommand(Caption.Close);
    private void MinimizeWindow(object? sender, RoutedEventArgs args) => SystemCommand(Caption.Minimize);
    private void MaximizeWindow(object? sender, RoutedEventArgs args) =>
        SystemCommand(WindowState == WindowState.Maximized ? Caption.Restore : Caption.Maximize);
}
