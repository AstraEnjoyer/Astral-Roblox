using Lumio.Desktop.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Lumio.Desktop.Views;

public partial class HomePage : UserControl
{
    public HomePage()
    {
        InitializeComponent();
        Caption.DataContext = null;
        FeatureCopy.Margin = new Thickness(0, 10, 0, 4);
    }

    internal bool InHistory => History.IsVisible;
    internal event Action<bool>? HistoryRequested;
    internal event Action? HistoryFiltered;
    private GameCard[] _recent = [];
    private int _capacity;

    internal void UpdateRecent(GameCard[] recent, bool narrow)
    {
        var capacity = narrow ? 6 : 8;
        if (ReferenceEquals(_recent, recent) && capacity == _capacity) return;
        Classes.Remove("peeking");
        _recent = recent;
        _capacity = capacity;
        RecentCards.ItemsSource = recent.Length <= capacity ? recent :
            recent.Take(capacity - 1).Cast<object>().Append(new RecentStack(recent[(capacity - 1)..])).ToArray();
        if (InHistory && recent.Length == 0) HistoryRequested?.Invoke(false);
        else if (InHistory) RefreshHistory();
    }

    private void PeekHistory(object? sender, PointerEventArgs e) => Classes.Set("peeking", true);
    private void LeaveHistory(object? sender, PointerEventArgs e) => Classes.Remove("peeking");
    private void OpenHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke(true);
    private void CloseHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke(false);
    private void SearchHistory(object? sender, RoutedEventArgs e) => FocusSearch();
    private void FilterHistory(object? sender, TextChangedEventArgs e)
    {
        if (!InHistory) return;
        RefreshHistory();
        HistoryFiltered?.Invoke();
    }

    internal void RefreshHistory()
    {
        if (!InHistory) return;
        var query = HistoryInput.Text?.Trim() ?? "";
        var matches = _recent.Where(c => c.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToArray();
        if (HistoryCards.ItemsSource is not GameCard[] existing || !existing.SequenceEqual(matches))
            HistoryCards.ItemsSource = matches;
        NoMatches.IsVisible = matches.Length == 0;
    }

    internal void ShowHistory(bool open)
    {
        _preview = null;
        Classes.Remove("peeking");
        Landing.IsVisible = !open;
        History.IsVisible = open;
        if (open) RefreshHistory();
        else
        {
            HistoryInput.Text = "";
            HistoryCards.ItemsSource = null;
        }
    }

    internal IEnumerable<GameCard> InView(ScrollViewer viewport)
    {
        var bounds = new Rect(viewport.Bounds.Size);
        if (NearFeature(viewport) && Rotation.Current is { } current) yield return current;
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
        if (NearFeature(viewport) && DataContext is MainViewModel { Browse.Search.Active: false })
            foreach (var card in Rotation.Window(preload)) yield return card;
        foreach (var (list, region) in new[]
        {
            (DiscoverCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, Math.Clamp(bounds.Height, 400, 1100))) : bounds),
            (HistoryCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, 480)) : bounds),
            (RecentCards, preload ? bounds.Inflate(new Thickness(0, 0, 0, 480)) : bounds)
        })
        {
            if (!list.IsEffectivelyVisible) continue;
            for (int i = 0; i < list.ItemCount; i++)
                if (list.ContainerFromIndex(i) is { } tile &&
                    tile.TranslatePoint(default, viewport) is { } origin &&
                    region.Intersects(new Rect(origin, tile.Bounds.Size)))
                {
                    if (tile.DataContext is GameCard card) yield return card;
                    if (tile.DataContext is RecentStack stack)
                    {
                        yield return stack.Front;
                        yield return stack.Middle;
                        if (stack.HasBack) yield return stack.Back;
                    }
                }
        }
    }

    // Use the row layout before transforms so the entrance itself cannot retrigger a card.
    internal void RevealRows(MainWindow window, ScrollViewer viewport, double travel)
    {
        Reveal(RecentCards);
        Reveal(DiscoverCards);

        void Reveal(ItemsControl list)
        {
            if (!list.IsEffectivelyVisible || list.TranslatePoint(default, viewport) is not { } origin ||
                list.ContainerFromIndex(0) is not { } first || first.Bounds.Height <= 0) return;
            var columns = window.Classes.Contains("narrow") ? 3 : 4;
            var height = first.Bounds.Height;
            var firstRow = Math.Max(0, (int)Math.Floor(-origin.Y / height));
            for (int i = firstRow * columns; i < list.ItemCount; i += columns)
            {
                var y = origin.Y + i / columns * height;
                if (y >= viewport.Bounds.Height) break;
                if (y + travel < viewport.Bounds.Height) continue;
                for (int col = 0; col < columns && i + col < list.ItemCount; col++)
                    if (list.ContainerFromIndex(i + col) is { } tile)
                        window.Motion.FlyIn(tile, 45 + col * 42);
            }
        }
    }

    internal FeaturedGames Rotation { get; } = new();
    internal bool HasFeature => Caption.IsVisible;
    internal bool Paused { get; private set; }
    internal event Action<int>? StepRequested;
    internal event Action? BrowseRequested;
    internal event Action<GameCard?>? HoverChanged;
    private Button? _preview;

    private bool NearFeature(ScrollViewer viewport) =>
        !InHistory && viewport.Offset.Y < viewport.Bounds.Height;

    internal void Present(GameCard? card, double height, bool reduced)
    {
        var visible = card != null;
        Front.Height = visible ? height : double.NaN;
        Library.MinHeight = visible ? height : 0;
        Caption.DataContext = card;
        Launch.IsVisible = !visible;
        FeatureCopy.Margin = visible ? new Thickness(Rotation.Multiple ? 64 : 6, 0, 60, 54) : new Thickness(0, 10, 0, 4);
        BrowseGames.IsVisible = Caption.IsVisible = PlayFeatured.IsVisible = ViewGame.IsVisible = visible;
        ViewGame.Command = card?.Open;
        PlayFeatured.CommandParameter = card;
        SlideControls.IsVisible = visible && Rotation.Multiple;
        Pause.IsHitTestVisible = Pause.Focusable = !reduced;
        UpdateMeter(reduced);
        if (card != null && DataContext is MainViewModel model)
            SourceLabel.Text = model.Browse.Recent.Contains(card) ? "RECENTLY PLAYED" : model.Browse.Heading.ToUpperInvariant();
    }

    private void PreviewCard(object? sender, PointerEventArgs e)
    {
        if (sender is not Button { DataContext: GameCard card } button) return;
        _preview = button;
        HoverChanged?.Invoke(card);
    }

    private void LeaveCard(object? sender, PointerEventArgs e)
    {
        if (sender != _preview) return;
        _preview = null;
        HoverChanged?.Invoke(null);
    }

    private void Step(object? sender, RoutedEventArgs e) => StepRequested?.Invoke(sender == Previous ? -1 : 1);
    private void BrowseBelow(object? sender, RoutedEventArgs e) => BrowseRequested?.Invoke();

    private void TogglePause(object? sender, RoutedEventArgs e)
    {
        Paused = !Paused;
        var label = Paused ? "Resume slideshow" : "Pause slideshow";
        AutomationProperties.SetName(Pause, label);
        ToolTip.SetTip(Pause, label);
    }

    private GameCard? _timedCard;
    internal double Progress { get; private set; }

    internal void UpdateMeter(bool reduced, double elapsed = 0)
    {
        if (_timedCard != Rotation.Current || reduced) Progress = 0;
        _timedCard = Rotation.Current;
        Progress = Math.Min(1, Progress + elapsed / 8);
        Meter.Show(Rotation.Count, Rotation.Index, reduced ? 1 : Progress);
    }

    internal void TrackArrows(Point? pointer)
    {
        if (!SlideControls.IsVisible) return;
        Track(Previous);
        Track(Next);

        void Track(Button arrow)
        {
            var centre = arrow.Bounds.Center;
            bool near = pointer is { } p && Math.Abs(p.X - centre.X) < 108 && Math.Abs(p.Y - centre.Y) < 114;
            arrow.Classes.Set("near", near);
        }
    }

    public void FocusSearch()
    {
        if (InHistory)
        {
            HistoryInput.Focus();
            HistoryInput.SelectAll();
            return;
        }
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
