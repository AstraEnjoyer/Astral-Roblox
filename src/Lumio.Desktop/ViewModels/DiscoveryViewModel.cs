using System.Collections.ObjectModel;
using System.Text.Json;
using Lumio.Core;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Lumio.Desktop.ViewModels;

public sealed partial class GameCard : ObservableObject
{
    public Game Game { get; }
    [ObservableProperty] private bool _flagged;
    public GameDetails? Details { get; private set; }
    private long _updated;
    internal GameDetails? FreshDetails => Details is { Thumbnail: not null } &&
        Environment.TickCount64 - _updated < 30_000 ? Details : null;
    internal Uri? LoadedThumbnail { get; private set; }
    public bool HasThumbnail => _thumbnail != null;
    public IRelayCommand Open { get; }
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _detail;
    private Bitmap? _thumbnail;
    public bool ShowPlaceholder => _thumbnail == null;
    public IImage? Cover => _thumbnail;

    public GameCard(Game game, Action<long> open, Action<GameCard>? inspect = null)
    {
        Game = game;
        Flagged = GameFilter.Matches(game.PlaceId, game.Name);
        _name = game.Name;
        _detail = game.Genre;
        Open = new RelayCommand(() => { if (inspect != null) inspect(this); else open(game.PlaceId); });
    }

    public void Apply(GameDetails details)
    {
        Details = details;
        _updated = Environment.TickCount64;
        if (Name != details.Name || (details.RootPlaceId > 0 && details.RootPlaceId != Game.PlaceId))
            Flagged |= GameFilter.Matches(details.RootPlaceId, details.Name);
        Name = details.Name;
        Detail = $"{(string.IsNullOrWhiteSpace(details.Genre) ? Game.Genre : details.Genre)}  ·  {details.Playing:N0} playing";
    }

    public void ReplaceThumbnail(Bitmap? image, Uri? url = null)
    {
        if (ReferenceEquals(_thumbnail, image)) return;
        var previous = _thumbnail;
        LoadedThumbnail = image == null ? null : url;
        _thumbnail = image;
        OnPropertyChanged(nameof(Cover));
        if (previous == null || image == null) OnPropertyChanged(nameof(ShowPlaceholder));
        previous?.Dispose();
    }
}

public sealed record RecentStack(GameCard[] Games)
{
    public GameCard Front => Games[0];
    public GameCard Middle => Games[1];
    public GameCard Back => Games[^1];
    public bool HasBack => Games.Length > 2;
    public string Caption => $"+{Games.Length} games";
}

public sealed partial class DiscoveryViewModel : ObservableObject, IDisposable
{
    private const int BatchSize = 12, MaxCards = 96;
    internal bool NextBatchWouldTrim => VisibleGames.Count + BatchSize > MaxCards;
    private readonly IDiscovery? _service;
    private readonly Action<long> _open;
    private readonly CancellationTokenSource _lifetime = new();
    internal GameArtwork Artwork { get; } = new();
    private readonly SemaphoreSlim _downloads = new(3);
    private long[] _placeIds = [];
    private GameCard[] _history = [];
    private HashSet<GameCard>? _wanted;
    private readonly Dictionary<GameCard, CancellationTokenSource> _requests = [];

    private readonly GameFeed? _feed;
    private readonly Func<string[]> _interests;
    [ObservableProperty] private bool _personalize = true;
    partial void OnPersonalizeChanged(bool value) => Rank();
    private Recommendations Profile() => new(Personalize ? Recent : [], Personalize ? _interests() : []);

    private void Rank(GameCard[]? batch = null)
    {
        var profile = Profile();
        Heading = profile.Active ? "For you" : "Discover";
        if (!profile.Active) return;
        var cards = batch ?? VisibleGames.ToArray();
        if (cards.Length == 0) return;
        var start = VisibleGames.IndexOf(cards[0]);
        if (start < 0 || !VisibleGames.Skip(start).Take(cards.Length).SequenceEqual(cards)) return;
        int index = start;
        foreach (var card in cards.OrderByDescending(profile.Score))
        {
            int old = VisibleGames.IndexOf(card);
            if (old != index) VisibleGames.Move(old, index);
            index++;
        }
    }
    private readonly GameCard[] _localIndex;
    public event Action<int>? Trimming;
    internal event Action? ArtworkChanged;
    // Keep local name searches available without seeding the live feed.
    public IEnumerable<GameCard> Catalog => VisibleGames.Concat(_localIndex).DistinctBy(c => c.Game.PlaceId);
    [ObservableProperty] private bool _paused;
    [ObservableProperty] private string _heading = "Discover";
    public ObservableCollection<GameCard> VisibleGames { get; } = [];
    [ObservableProperty] private bool _loading;
    [ObservableProperty] private bool _offline;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    private GameCard[] _recent = [];
    public bool HasRecent => Recent.Length != 0;

    private readonly Func<Shortcut[]> _shortcuts;
    public string[] SlopModes { get; } = ["Blur slop", "Filter slop", "Show slop"];
    private int _slopMode;
    public bool BlurSlop => SlopMode == 0;
    public bool FilterSlop => SlopMode == 1;
    public int SlopMode
    {
        get => _slopMode;
        set
        {
            if (value < 0 || value >= SlopModes.Length || !SetProperty(ref _slopMode, value)) return;
            OnPropertyChanged(nameof(BlurSlop));
            OnPropertyChanged(nameof(FilterSlop));
            Search.ApplyMode();
        }
    }
    public GameSearch Search { get; }
    public IEnumerable<GameCard> Displayed => Search.Active ? Search.Cards : VisibleGames;
    public Action<GameCard>? Inspect { get; init; }
    internal GameCard Card(Game game) => new(game, _open, card =>
    {
        if (Inspect != null) Inspect(card);
        else _open(card.Game.PlaceId);
    });
    public GameSearch CreateSearch(bool thumbnails = false) => new(this, _service, _shortcuts, thumbnails);

    public DiscoveryViewModel(IDiscovery? service, Action<long> open, Func<string[]>? interests = null,
        Func<Shortcut[]>? shortcuts = null)
    {
        _service = service;
        _open = open;
        _shortcuts = shortcuts ?? (() => []);
        Search = CreateSearch(true);
        Search.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(GameSearch.Active) or nameof(GameSearch.Cards))
                OnPropertyChanged(nameof(Displayed));
        };
        _interests = interests ?? (() => []);
        _feed = service == null ? null : new GameFeed(service);
        _localIndex = Game.Catalog.Select(Card).ToArray();
        HasMore = _feed != null;
        Offline = _feed == null;
        Rank();
    }

    private CancellationTokenSource? _recentRequest;
    public Task RecentLoad { get; private set; } = Task.CompletedTask;
    [ObservableProperty] private string _recentStatus = "";

    public void SetRecent(long[] ids)
    {
        var places = ids.Where(id => id > 0).Distinct().Take(16).ToArray();
        if (places.SequenceEqual(_placeIds)) return;
        _placeIds = places;
        // Own separate cards so feed eviction and search cancellation cannot remove recent art.
        var previous = _history;
        _history = places.Select(id => previous.FirstOrDefault(c => c.Game.PlaceId == id) ??
            Card(Catalog.FirstOrDefault(c => c.Game.PlaceId == id)?.Game ??
                new Game(id, 0, $"Place {id}", "Roblox"))).ToArray();
        foreach (var old in previous.Except(_history)) Release(old);
        PublishRecent();
        Rank();
        RefreshRecent();
    }

    private void PublishRecent()
    {
        // Joins arrive newest first. Preserve the newest playable place within each universe.
        var universes = new HashSet<long>();
        var roots = new HashSet<long>();
        var next = _history.Where(card =>
        {
            long universe = card.Details?.UniverseId is > 0 ? card.Details.UniverseId : card.Game.UniverseId;
            long root = card.Details?.RootPlaceId is > 0 ? card.Details.RootPlaceId : card.Game.PlaceId;
            bool newRoot = roots.Add(root);
            return (universe <= 0 || universes.Add(universe)) && newRoot;
        }).ToArray();
        if (Recent.SequenceEqual(next)) return;
        foreach (var removed in Recent.Except(next)) Release(removed);
        Recent = next;
    }

    [RelayCommand]
    private void RefreshRecent()
    {
        StopLiveRefresh();
        _recentRequest?.Cancel();
        _recentRequest?.Dispose();
        _recentRequest = null;
        RecentStatus = "";
        if (_service == null || !HasRecent || _lifetime.IsCancellationRequested) return;
        _recentRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        RecentLoad = LoadRecent(_history, _recentRequest.Token);
    }

    private async Task LoadRecent(GameCard[] cards, CancellationToken token)
    {
        RecentStatus = "Loading game details…";
        try
        {
            await EnrichAsync(cards, token);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidDataException) { }
        if (token.IsCancellationRequested) return;
        RecentStatus = Recent.Any(c => c.Details == null || c.Details.Thumbnail == null)
            ? "Some game details are unavailable." : "";
    }

    [RelayCommand]
    private async Task More()
    {
        if (Loading || !HasMore || _feed == null || _lifetime.IsCancellationRequested) return;
        StopLiveRefresh();
        Paused = false;
        Loading = true;
        var token = _lifetime.Token;
        try
        {
            // Resolve recent genres before choosing the first search topic, including on reconnect.
            if (VisibleGames.Count == 0 && Personalize && !RecentLoad.IsCompleted)
                await Task.WhenAny(RecentLoad, Task.Delay(1000, token));
            token.ThrowIfCancellationRequested();
            var interests = Profile().Topics;
            var games = await _feed.NextAsync(BatchSize, interests, token);
            token.ThrowIfCancellationRequested();
            Offline = false;
            HasMore = _feed.HasMore;
            if (games.Length == 0)
            {
                Paused = HasMore;
                return;
            }
            Heading = Profile().Active ? "For you" : "Discover";
            var cards = games.Select(Card).ToArray();
            foreach (var card in cards) VisibleGames.Add(card);
            if (VisibleGames.Count > MaxCards)
            {
                // Twelve is a whole number of rows at both supported column counts.
                Trimming?.Invoke(BatchSize);
                for (var i = 0; i < BatchSize; i++)
                {
                    Release(VisibleGames[0]);
                    VisibleGames.RemoveAt(0);
                }
            }
            await UpdateDetails(cards, token);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            if (token.IsCancellationRequested) return;
            Offline = VisibleGames.Count == 0;
            Paused = !Offline;
        }
        finally { Loading = false; }
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (Loading || _service == null || _lifetime.IsCancellationRequested) return;
        if (RecentLoad.IsCompleted) RefreshRecent();
        if (VisibleGames.Count == 0 || Paused) { await More(); return; }
        Loading = true;
        try
        {
            foreach (var batch in VisibleGames.ToArray().Chunk(24))
                if (!await UpdateDetails(batch, _lifetime.Token)) break;
        }
        finally { Loading = false; }
    }

    // A metadata outage should not discard genuine Roblox search results.
    private async Task<bool> UpdateDetails(GameCard[] cards, CancellationToken token)
    {
        try { return await EnrichAsync(cards, token); }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            return false;
        }
    }

    private CancellationTokenSource? _live;
    internal void StopLiveRefresh() => _live?.Cancel();

    // Poll only the visible batch and the recent games grid. Never reorder an active grid.
    public async Task<bool> RefreshVisibleAsync(IEnumerable<GameCard> visible)
    {
        if (_service == null || _lifetime.IsCancellationRequested || _live != null || Loading ||
            Search.Active) return true;
        if (Offline)
        {
            await Refresh();
            return !Offline;
        }
        if (!RecentLoad.IsCompleted) return true;
        var cards = Recent.Concat(visible.Where(VisibleGames.Contains).Take(16)).Distinct().ToArray();
        if (cards.Length == 0) return true;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _live = request;
        try
        {
            var ok = await EnrichAsync(cards, request.Token, live: true);
            if (ok && Recent.All(c => c.Details != null && c.HasThumbnail)) RecentStatus = "";
            return ok;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            return request.IsCancellationRequested;
        }
        finally { _live = null; }
    }

    internal async Task<bool> EnrichAsync(GameCard[] cards, CancellationToken token, bool live = false)
    {
        var details = await _service!.FetchAsync(cards.Select(c => c.Game).DistinctBy(g => g.PlaceId).ToArray(), token);
        token.ThrowIfCancellationRequested();

        var byPlace = details.DistinctBy(x => x.PlaceId).ToDictionary(x => x.PlaceId);
        foreach (var card in cards)
            if (byPlace.TryGetValue(card.Game.PlaceId, out var item)) card.Apply(item);
        // A title can change between search and the games API response.
        foreach (var card in cards)
            if (card.Flagged && VisibleGames.Remove(card)) Release(card);
        bool history = ReferenceEquals(cards, _history);
        if (history || live) PublishRecent();
        if (!live)
        {
            if (history) Rank();
            else if (cards.Any(VisibleGames.Contains)) Rank(cards.Where(VisibleGames.Contains).ToArray());
        }
        ArtworkChanged?.Invoke();
        await Task.WhenAll((history ? Recent : cards).Where(c => (!_history.Contains(c) || Recent.Contains(c))
            && (!c.Flagged || Recent.Contains(c) || (!FilterSlop && Search.Cards.Contains(c))))
            .Select(card => EnsureThumbnail(card, token)));
        return details.Length > 0;
    }

    private readonly Dictionary<GameCard, long> _offscreen = [];

    internal void ExpireThumbnails(long now)
    {
        Artwork.Expire(now);
        if (_offscreen.Count == 0) return;
        // Dictionary.Remove preserves active enumerators on .NET 10.
        foreach (var (card, since) in _offscreen)
            if (now - since >= 60_000) Release(card);
    }

    private void Release(GameCard card)
    {
        _offscreen.Remove(card);
        if (_requests.Remove(card, out var pending)) pending.Cancel();
        card.ReplaceThumbnail(null);
    }

    // Retain decoded covers for reverse scrolling. Removed games still release immediately.
    public Task SetThumbnailWindow(IEnumerable<GameCard> cards, long? timestamp = null)
    {
        if (_lifetime.IsCancellationRequested) return Task.CompletedTask;
        var next = cards.ToHashSet();
        var previous = _wanted;
        _wanted = next;
        long now = timestamp ?? Environment.TickCount64;
        foreach (var card in next) _offscreen.Remove(card);
        foreach (var card in previous as IEnumerable<GameCard> ?? VisibleGames.Concat(Recent))
        {
            if (next.Contains(card)) continue;
            if (card.HasThumbnail) _offscreen.TryAdd(card, now);
            else Release(card);
        }
        // Cached covers complete synchronously. Only collect outstanding or failed loads.
        List<Task>? loads = null;
        foreach (var card in next)
        {
            if (previous?.Contains(card) == true) continue;
            var load = EnsureThumbnail(card, _lifetime.Token);
            if (!load.IsCompletedSuccessfully) (loads ??= []).Add(load);
        }
        return loads == null ? Task.CompletedTask : Task.WhenAll(loads);
    }

    private async Task EnsureThumbnail(GameCard card, CancellationToken token)
    {
        if (card.Flagged && FilterSlop && !Recent.Contains(card)) return;
        if (_service == null || token.IsCancellationRequested || card.Details?.Thumbnail is not { } url ||
            card.LoadedThumbnail == url || (_wanted != null && !_wanted.Contains(card)) || _requests.ContainsKey(card)) return;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token);
        _requests[card] = request;
        token = request.Token;
        bool acquired = false;
        try
        {
            await _downloads.WaitAsync(token);
            acquired = true;
            // Keep source resolution for the opening rotation, smaller decodes down the feed.
            var bitmap = await Artwork.LoadAsync(_service, url,
                () => Recent.Contains(card) || VisibleGames.Take(12).Contains(card) ? 768 : 384, token);
            if (token.IsCancellationRequested || card.Details?.Thumbnail != url) bitmap.Dispose();
            else
            {
                card.ReplaceThumbnail(bitmap, url);
                ArtworkChanged?.Invoke();
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            // Keep the existing thumbnail or placeholder until a later refresh.
        }
        finally
        {
            if (acquired) _downloads.Release();
            if (_requests.GetValueOrDefault(card) == request) _requests.Remove(card);
        }
    }

    public void Dispose()
    {
        Search.Dispose();
        foreach (var card in _offscreen.Keys) card.ReplaceThumbnail(null);
        _offscreen.Clear();
        _lifetime.Cancel();
        Artwork.Clear();
        _recentRequest?.Dispose();
        foreach (var card in VisibleGames.Concat(Recent)) card.ReplaceThumbnail(null);
        _lifetime.Dispose();
    }
}
