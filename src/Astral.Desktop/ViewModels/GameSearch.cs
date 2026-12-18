using System.Text.Json;
using Astral.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

/// <summary>One cancellable search session per surface. The discovery feed keeps its own cursor and artwork.</summary>
public sealed partial class GameSearch(DiscoveryViewModel feed, IDiscovery? service, Action<long> open,
    Func<Shortcut[]> shortcuts, bool thumbnails) : ObservableObject, IDisposable
{
    private const int Limit = 72;
    private CancellationTokenSource? _request;
    private readonly HashSet<string> _pages = [];
    private string? _cursor;
    private bool _disposed;
    private readonly List<GameCard> _owned = [];

    [ObservableProperty, NotifyPropertyChangedFor(nameof(Active))] private string _query = "";
    [ObservableProperty] private GameCard[] _cards = [];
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
            .Concat(shortcuts().Select(s => new GameCard(new Game(s.Place, 0, s.Name, "Pinned", -1), open)))
            .DistinctBy(c => c.Game.PlaceId);
        var terms = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var localLimit = Active ? 24 : thumbnails ? 0 : 8;
        Cards = local.Where(c => place ? c.Game.PlaceId == id :
                terms.All(t => $"{c.Name} {c.Game.Name} {c.Game.Genre}".Contains(t, StringComparison.OrdinalIgnoreCase)))
            .Take(localLimit).ToArray();
        foreach (var card in old) card.ReplaceThumbnail(null);
        if (!Active) return;
        if (place)
        {
            if (Cards.Length == 0) Cards = [new GameCard(new Game(id, 0, $"Place {id}", "Open on Roblox", -1), open)];
            return;
        }
        if (text.Contains("://") || text.Contains("privateServerLinkCode", StringComparison.OrdinalIgnoreCase))
        {
            Status = "Use a public Roblox game URL or place ID.";
            return;
        }
        if (text.Length < 2 || service == null)
        {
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
            var ids = Cards.Select(c => c.Game.PlaceId).ToHashSet();
            var added = page.Games.Where(g => g.PlaceId > 0 && ids.Add(g.PlaceId))
                .Take(Limit - Cards.Length).Select(g => new GameCard(g with { Genre = "Roblox" }, open)).ToArray();
            _cursor = page.Next;
            HasMore = !string.IsNullOrWhiteSpace(_cursor) && _pages.Add(_cursor) && Cards.Length + added.Length < Limit;
            _owned.AddRange(added);
            if (added.Length > 0) Cards = [..Cards, ..added];
            Status = Cards.Length == 0 ? "No games found. Try another name or place ID." : "";
            if (thumbnails && added.Length > 0)
            {
                // Names and links are usable even if the metadata service is unavailable.
                foreach (var chunk in added.Chunk(24))
                {
                    token.ThrowIfCancellationRequested();
                    await feed.EnrichAsync(chunk, token);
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
