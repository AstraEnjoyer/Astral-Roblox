using System.Text.Json;
using Lumio.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

/// <summary>One cancellable search session per surface. The discovery feed keeps its own cursor and artwork.</summary>
public sealed partial class GameSearch(DiscoveryViewModel feed, IDiscovery? service,
    Func<Shortcut[]> shortcuts, bool thumbnails) : ObservableObject, IDisposable
{
    private const int Limit = 72;
    private CancellationTokenSource? _request;
    private readonly HashSet<string> _pages = [];
    private string? _cursor;
    private bool _disposed;
    private readonly List<GameCard> _owned = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Active))] private string _query = "";
    private GameCard[] _matches = [];
    [ObservableProperty] private GameCard[] _cards = [];
    public DiscoveryViewModel Browse => feed;
    internal void ApplyMode()
    {
        Cards = feed.FilterSlop ? _matches.Where(c => !c.Flagged).ToArray() : _matches;
        OnPropertyChanged(nameof(HasFlagged));
        if (_matches.Length != 0 && !Loading && !Failed)
            Status = Cards.Length == 0 ? "All matches filtered." : "";
    }
    public bool HasFlagged => _matches.Any(c => c.Flagged);
    [ObservableProperty] private string _status = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanLoad))] private bool _loading;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanLoad))] private bool _hasMore;
    [ObservableProperty] private bool _failed;
    public bool Active => !string.IsNullOrWhiteSpace(Query);
    public bool CanLoad => HasMore && !Loading;
    public Task Pending { get; private set; } = Task.CompletedTask;

    partial void OnQueryChanged(string value) => Restart(true);

    [RelayCommand] public void Clear() => Query = "";
    [RelayCommand] public void Submit() => Restart(false);

    private void Restart(bool wait)
    {
        Cancel();
        if (_disposed) return;
        var text = Query.Trim();
        _cursor = null;
        _pages.Clear();
        HasMore = Loading = Failed = false;
        Status = "";
        var old = _owned.ToArray();
        _owned.Clear();
        var place = OnlineTools.TryPlace(text, out var id);
        var local = feed.Recent.Concat(feed.Catalog)
            .Concat(shortcuts().Select(s => feed.Card(new Game(s.Place, 0, s.Name, "Pinned"))))
            .DistinctBy(c => c.Game.PlaceId);
        var terms = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var localLimit = Active ? 24 : thumbnails ? 0 : 8;
        _matches = local.Where(c => place ? c.Game.PlaceId == id :
                terms.All(t => $"{c.Name} {c.Game.Name} {c.Game.Genre}".Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Take(localLimit).ToArray();
        ApplyMode();
        foreach (var card in old) card.ReplaceThumbnail(null);
        if (!Active) return;
        if (place)
        {
            if (_matches.Length == 0)
            {
                _matches = [feed.Card(new Game(id, 0, $"Place {id}", "Roblox"))];
                ApplyMode();
            }
            return;
        }
        if (text.Contains("://") || text.Contains("privateServerLinkCode", StringComparison.OrdinalIgnoreCase))
        {
            Status = "Use a public Roblox game URL or place ID.";
            return;
        }
        if (text.Length < 2 || service == null)
        {
            if (Cards.Length == 0 && HasFlagged && feed.FilterSlop) return;
            Status = text.Length < 2 ? "Type at least two characters to search Roblox." :
                Cards.Length > 0 ? "Showing local matches." : "No local games match your search.";
            return;
        }
        _request = new CancellationTokenSource();
        Pending = LoadAsync(text, wait, _request.Token);
    }

    [RelayCommand]
    public async Task More()
    {
        if (!CanLoad || _request == null) return;
        Pending = LoadAsync(Query.Trim(), false, _request.Token);
        await Pending;
    }

    private async Task LoadAsync(string text, bool wait, CancellationToken token)
    {
        Loading = true;
        Status = "Searching Roblox…";
        Failed = false;
        try
        {
            if (wait) await Task.Delay(300, token);
            var page = await service!.SearchAsync(text, _cursor, token);
            token.ThrowIfCancellationRequested();
            var ids = _matches.Select(c => c.Game.PlaceId).ToHashSet();
            var added = page.Games.Where(g => g.PlaceId > 0 && ids.Add(g.PlaceId))
                .Take(Limit - _matches.Length).Select(g => feed.Card(g with { Genre = "Roblox" })).ToArray();
            _cursor = page.Next;
            HasMore = !string.IsNullOrWhiteSpace(_cursor) && _pages.Add(_cursor) && _matches.Length + added.Length < Limit;
            _owned.AddRange(added);
            _matches = [.._matches, ..added];
            ApplyMode();
            Status = _matches.Length == 0 ? "No games found. Try another name or place ID." :
                Cards.Length == 0 ? "All matches filtered." : "";
            if (thumbnails && added.Length > 0)
            {
                // Names and links are usable even if the metadata service is unavailable.
                foreach (var chunk in added.Chunk(24))
                {
                    token.ThrowIfCancellationRequested();
                    await feed.EnrichAsync(chunk, token);
                    token.ThrowIfCancellationRequested();
                    if (chunk.Any(c => c.Flagged)) ApplyMode();
                }
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidDataException)
        {
            if (token.IsCancellationRequested) return;
            Failed = true;
            Status = Cards.Length == 0 ? "Roblox search is unavailable. Try again." : "Live data unavailable. Showing available matches.";
        }
        finally { if (!token.IsCancellationRequested) Loading = false; }
    }

    private void Cancel()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        Pending = Task.CompletedTask;
    }

    public void Dispose()
    {
        _disposed = true;
        Cancel();
        foreach (var card in _owned) card.ReplaceThumbnail(null);
        _owned.Clear();
    }
}
