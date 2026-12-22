using System.Diagnostics;
using Lumio.Core;
using Lumio.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Lumio.Desktop.Views;

public partial class PreferencesPage : UserControl
{
    public static readonly StyledProperty<bool> ReduceMotionProperty =
        AvaloniaProperty.Register<PreferencesPage, bool>(nameof(ReduceMotion));
    public bool ReduceMotion { get => GetValue(ReduceMotionProperty); set => SetValue(ReduceMotionProperty, value); }

    private readonly DispatcherTimer _dwell = new() { Interval = TimeSpan.FromSeconds(3) };
    private Section? _displayed;
    private int _index;
    private int _version;
    private bool _sliding;
    private bool _offscreen;

    internal event Action<double>? PreviewBackdrop;

    public PreferencesPage() => this.LoadOnFirstShow(LoadContent);

    private void LoadContent()
    {
        InitializeComponent();
        BlurSlider.ValueChanged += (_, _) => PreviewBackdrop?.Invoke(BlurSlider.Value);
        _dwell.Tick += (_, _) => Advance(1);
        LightPreview.EffectiveViewportChanged += (_, args) =>
        {
            var outside = !args.EffectiveViewport.Intersects(new Rect(LightPreview.Bounds.Size));
            if (outside == _offscreen) return;
            _offscreen = outside;
            Settle();
        };
        Loaded += (_, _) => ResetPage();
        if (IsLoaded) ResetPage();
        Unloaded += (_, _) => Stop();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty)
            {
                ResetPage();
            }
            if (e.Property == ReduceMotionProperty) Settle();
        };
    }

    private void ResetPage()
    {
        _index = 0;
        Settle();
        if (IsVisible && IsLoaded) RefreshFonts();
    }

    private void Stop()
    {
        _version++;
        _dwell.Stop();
        _sliding = false;
    }

    private void Settle()
    {
        Stop();
        Display(_index, 0);
        if (!ReduceMotion && IsLoaded && IsEffectivelyVisible && !_offscreen) _dwell.Start();
    }

    private void Previous(object? sender, RoutedEventArgs args) => Advance(-1);
    private void Next(object? sender, RoutedEventArgs args) => Advance(1);

    private void Advance(int direction)
    {
        if (_sliding) return;
        _dwell.Stop();
        var count = NavigationItem.Pages.Count;
        int next = (_index + direction + count) % count;
        if (ReduceMotion || TopLevel.GetTopLevel(this) is not { } host)
        {
            _index = next;
            Settle();
            return;
        }

        _sliding = true;
        var version = _version;
        var start = Stopwatch.GetTimestamp();
        host.RequestAnimationFrame(Tick);

        void Tick(TimeSpan _)
        {
            if (version != _version) return;
            double t = Stopwatch.GetElapsedTime(start).TotalMilliseconds / 540;
            if (t >= 1)
            {
                _index = next;
                Settle();
                return;
            }
            Display(next, direction * t * t * (3 - 2 * t));
            host.RequestAnimationFrame(Tick);
        }
    }

    private void Display(int next, double offset)
    {
        var pages = NavigationItem.Pages;
        var page = pages[Math.Abs(offset) < .5 ? _index : next];
        if (page != _displayed)
        {
            PreviewTitle.Text = $"Preview · {NavigationItem.Label(page)}";
            _displayed = page;
        }
        LightPreview.SetFrame(_index, next, offset);
        DarkPreview.SetFrame(_index, next, offset);
        SystemPreview.SetFrame(_index, next, offset);
    }

    private MainViewModel Model => (MainViewModel)DataContext!;
    private string[]? _fonts;

    private void RefreshFonts()
    {
        if (DataContext is not MainViewModel) return;
        _fonts ??= ["Inter (default)", ..FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order()];
        Fonts.SelectionChanged -= ChangeFont;
        Fonts.ItemsSource = _fonts;
        Fonts.SelectedIndex = Math.Max(0, Array.IndexOf(_fonts, Model.Tools.Font));
        Fonts.SelectionChanged += ChangeFont;
    }

    private void ChangeFont(object? sender, SelectionChangedEventArgs args)
    {
        if (Fonts.SelectedIndex >= 0) Model.SetFont(Fonts.SelectedIndex == 0 ? "" : _fonts![Fonts.SelectedIndex]);
    }
}
