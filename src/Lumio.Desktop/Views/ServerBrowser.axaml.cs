using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Input;
using Avalonia.Interactivity;
using Lumio.Desktop.ViewModels;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Lumio.Desktop.Views;

public partial class ServerBrowser : UserControl
{
    private ServerBrowserModel? _browser;
    public ServerBrowser()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ServerBrowserModel);
        Loaded += (_, _) => Attach(DataContext as ServerBrowserModel);
        Unloaded += (_, _) => Attach(null);
        SizeChanged += (_, _) => LayoutCards();
        List.AddHandler(PointerWheelChangedEvent, Wheel, RoutingStrategies.Tunnel);
        List.AddHandler(PointerPressedEvent, (_, _) => StopScroll(), RoutingStrategies.Tunnel);
        List.AddHandler(KeyDownEvent, (_, _) => StopScroll(), RoutingStrategies.Tunnel);
        List.ScrollChanged += async (_, e) =>
        {
            if (_browser is { More: true } browser && e.OffsetDelta.Y > 0 &&
                List.ScrollBarMaximum.Y - List.Offset.Y < 300)
                await browser.LoadAsync(true);
        };
    }

    private int _motion;
    private double _target;
    private bool _moving;

    private void Wheel(object? sender, PointerWheelEventArgs e)
    {
        if (_browser?.Expanded != true || e.KeyModifiers != KeyModifiers.None || e.Delta.Y == 0 ||
            TopLevel.GetTopLevel(this) is not MainWindow window || !window.Classes.Contains("motion")) return;
        var from = List.Offset.Y;
        var delta = -e.Delta.Y * 96;
        var start = _moving && (_target - from) * delta > 0 ? _target : from;
        _target = Math.Clamp(start + delta, 0, List.ScrollBarMaximum.Y);
        if (_target == from) return;
        e.Handled = true;
        _moving = true;
        // Respond before the first frame, then ease the remaining distance.
        from += (_target - from) * .16;
        List.Offset = new Vector(0, from);
        var version = ++_motion;
        var time = Stopwatch.GetTimestamp();
        void Step(TimeSpan _)
        {
            if (version != _motion) return;
            var t = Math.Min(1, Stopwatch.GetElapsedTime(time).TotalMilliseconds / 190);
            if (!window.Classes.Contains("motion")) t = 1;
            List.Offset = new Vector(0, _target + (from - _target) * Math.Pow(1 - t, 3));
            if (t < 1) window.RequestAnimationFrame(Step);
            else _moving = false;
        }
        window.RequestAnimationFrame(Step);
    }

    private void StopScroll()
    {
        ++_motion;
        _moving = false;
    }

    private void Attach(ServerBrowserModel? browser)
    {
        if (_browser == browser) return;
        if (_browser != null) _browser.PropertyChanged -= Changed;
        StopScroll();
        _browser = browser;
        if (browser == null) return;
        browser.PropertyChanged += Changed;
        List.Offset = default;
        LayoutCards();
    }

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ServerBrowserModel.Expanded) or nameof(ServerBrowserModel.Order)
            or nameof(ServerBrowserModel.ExcludeFull))
        {
            StopScroll();
            List.Offset = default;
            LayoutCards();
        }
    }

    private void LayoutCards()
    {
        if (_browser == null) return;
        _browser.Columns = Bounds.Width >= 825 ? 3 : Bounds.Width >= 545 ? 2 : 1;
        List.MaxHeight = _browser.Expanded ? 450 : double.PositiveInfinity;
        List.VerticalScrollBarVisibility = _browser.Expanded ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
    }
}
