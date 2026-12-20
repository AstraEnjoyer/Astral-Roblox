using Lumio.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Lumio.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        HistoryScroll.AddHandler(PointerWheelChangedEvent, HistoryWheel, RoutingStrategies.Tunnel);
    }

    internal IEnumerable<GameCard> InView(ScrollViewer viewport)
    {
        var bounds = new Rect(viewport.Bounds.Size);
        for (int i = 0; i < DiscoverCards.ItemCount; i++)
        {
            if (DiscoverCards.ContainerFromIndex(i) is { DataContext: GameCard card } tile &&
                tile.TranslatePoint(default, viewport) is { } origin &&
                bounds.Intersects(new Rect(origin, tile.Bounds.Size))) yield return card;
        }
    }

    internal IEnumerable<GameCard> ThumbnailWindow(ScrollViewer viewport, bool preload = true)
    {
        var bounds = new Rect(viewport.Bounds.Size);
        foreach (var (list, region) in new[]
        {
            (DiscoverCards, preload ? bounds.Inflate(new Thickness(0, 180, 0, Math.Clamp(bounds.Height, 400, 1100))) : bounds),
            (RecentCards, preload ? bounds.Inflate(new Thickness(150, 120)) : bounds)
        })
        {
            if (!list.IsEffectivelyVisible) continue;
            for (int i = 0; i < list.ItemCount; i++)
                if (list.ContainerFromIndex(i) is { DataContext: GameCard card } tile &&
                    tile.TranslatePoint(default, viewport) is { } origin &&
                    region.Intersects(new Rect(origin, tile.Bounds.Size))) yield return card;
        }
    }

    private double _goal;
    private bool _sliding;
    private void HistoryWheel(object? sender, PointerWheelEventArgs e)
    {
        var delta = e.Delta.X != 0 ? e.Delta.X : e.KeyModifiers == KeyModifiers.Shift ? e.Delta.Y : 0;
        if (delta == 0 || HistoryScroll.ScrollBarMaximum.X <= 0) return;
        e.Handled = true;
        AnimateHistory(-delta * 130, 225);
    }

    private int _slide;
    private void HistoryChanged(object? sender, ScrollChangedEventArgs e)
    {
        (TopLevel.GetTopLevel(this) as MainWindow)?.ScheduleThumbnails();
        HistoryLeft.IsVisible = HistoryScroll.Offset.X > 1;
        HistoryRight.IsVisible = HistoryScroll.ScrollBarMaximum.X - HistoryScroll.Offset.X > 1;
    }

    private void Slide(object? sender, RoutedEventArgs e)
        => AnimateHistory((sender == HistoryLeft ? -1 : 1) * HistoryScroll.Viewport.Width, 340);

    private void AnimateHistory(double distance, int duration)
    {
        var version = ++_slide;
        var from = HistoryScroll.Offset.X;
        var origin = _sliding && (_goal - from) * distance > 0 ? _goal : from;
        var to = _goal = Math.Clamp(origin + distance,
            0, HistoryScroll.ScrollBarMaximum.X);
        if (TopLevel.GetTopLevel(this) is not MainWindow window) return;
        _sliding = true;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (_slide != version || !IsLoaded) return;
            var t = window.Classes.Contains("motion") ?
                Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / duration) : 1;
            HistoryScroll.Offset = new Vector(from + (to - from) * (1 - Math.Pow(1 - t, 3)), 0);
            if (t < 1) window.RequestAnimationFrame(Frame);
            else _sliding = false;
        }
    }

    public void FocusSearch()
    {
        GameInput.Focus();
        GameInput.SelectAll();
        GameInput.BringIntoView(new Rect(0, -36, GameInput.Bounds.Width, GameInput.Bounds.Height + 72));
    }

    private void SearchKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel model) return;
        if (e.Key == Key.Escape) model.Browse.Search.Clear();
        else if (e.Key == Key.Enter) model.Browse.Search.Submit();
        else return;
        e.Handled = true;
    }

    private void ClearSearch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model) model.Browse.Search.Clear();
        GameInput.Focus();
    }

    // Avalonia runs Button.Command after Click. Closing here would detach its binding first.
    private void HidePicker(object? sender, RoutedEventArgs e) =>
        Dispatcher.UIThread.Post(() => Picker.Flyout?.Hide());
}
