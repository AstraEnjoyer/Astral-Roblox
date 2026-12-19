using Astral.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Astral.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage() => InitializeComponent();

    private int _slide;
    private void HistoryChanged(object? sender, ScrollChangedEventArgs e)
    {
        HistoryLeft.IsVisible = HistoryScroll.Offset.X > 1;
        HistoryRight.IsVisible = HistoryScroll.ScrollBarMaximum.X - HistoryScroll.Offset.X > 1;
    }

    private void Slide(object? sender, RoutedEventArgs e)
    {
        var version = ++_slide;
        var from = HistoryScroll.Offset.X;
        var to = Math.Clamp(from + (sender == HistoryLeft ? -1 : 1) * HistoryScroll.Viewport.Width,
            0, HistoryScroll.ScrollBarMaximum.X);
        if (TopLevel.GetTopLevel(this) is not MainWindow window) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Frame(default);
        void Frame(TimeSpan _)
        {
            if (_slide != version || !IsLoaded) return;
            var t = window.Classes.Contains("motion") ?
                Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds / 340) : 1;
            HistoryScroll.Offset = new Vector(from + (to - from) * (1 - Math.Pow(1 - t, 3)), 0);
            if (t < 1) window.RequestAnimationFrame(Frame);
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
