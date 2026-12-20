using System.Collections.ObjectModel;
using System.Text.Json;
using Astral.Core;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Desktop.ViewModels;

public sealed partial class GameCard : ObservableObject
{
    private static readonly Lazy<Bitmap> Atlas = new(() =>
    {
        using var stream = AssetLoader.Open(new Uri("avares://Astral/Assets/Discovery.png"));
        return new Bitmap(stream);
    });
    private CroppedBitmap? _illustration;

    public Game Game { get; }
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
    public bool HasArt => Game.Tile >= 0;
    public bool ShowPlaceholder => !HasArt && _thumbnail == null;
    public IImage? Cover
    {
        get
        {
            if (_thumbnail != null || !HasArt) return _thumbnail;
            return _illustration ??= new CroppedBitmap
            {
                Source = Atlas.Value,
                SourceRect = new PixelRect(384 * (Game.Tile % 4) + 4, 256 * (Game.Tile / 4) + 4, 376, 248)
            };
        }
    }

    public GameCard(Game game, Action<long> open, Action<GameCard>? inspect = null)
    {
        Game = game;
        _name = game.Name;
        _detail = game.Genre;
        Open = new RelayCommand(() => { if (inspect != null) inspect(this); else open(game.PlaceId); });
    }

    public void Apply(GameDetails details)
    {
        Details = details;
        _updated = Environment.TickCount64;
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
        if (!HasArt && (previous == null || image == null)) OnPropertyChanged(nameof(ShowPlaceholder));
        previous?.Dispose();
    }
}

public sealed partial class DiscoveryViewModel : ObservableObject, IDisposable
{
    private readonly IDiscovery? _service;
    private readonly Action<long> _open;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _downloads = new(3);
    private long[] _placeIds = [];
    private GameCard[] _history = [];
    private HashSet<GameCard>? _wanted;
    private readonly Dictionary<GameCard, CancellationTokenSource> _requests = [];
    private const int BatchSize = 8;

    private readonly GameFeed? _feed;
    private readonly Func<string[]> _interests;
    [ObservableProperty] private bool _personalize = true;
    partial void OnPersonalizeChanged(bool value) => Rank();
    private Recommendations Profile() => new(Personalize ? Recent : [], Personalize ? _interests() : []);

    private void Rank(GameCard[]? batch = null)
    {
        var profile = Profile();
        Heading = profile.Active ? "For you" : "Discover";
        if (batch == null)
        {
            // Promote matching bundled games even if they were originally on page two.
            var ordered = Game.Catalog.Select(g => _builtIn.First(c => c.Game == g))
                .OrderByDescending(profile.Score).ToArray();
            ordered.CopyTo(_builtIn, 0);
            if (VisibleGames.Count == _builtInCount && VisibleGames.All(c => c.HasArt))
            {
                if (VisibleGames.SequenceEqual(ordered.Take(_builtInCount))) return;
                VisibleGames.Clear();
                foreach (var card in ordered.Take(_builtInCount)) VisibleGames.Add(card);
                return;
            }
        }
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
    private readonly GameCard[] _builtIn;
    private int _builtInCount;
    public event Action<int>? Trimming;
    public IEnumerable<GameCard> Catalog => _builtIn.Concat(VisibleGames.Where(c => !c.HasArt));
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
        var interestsNow = _interests();
        if (interestsNow.Length > 0) Heading = "For you";
        _builtIn = Game.Catalog.OrderByDescending(g => interestsNow.Count(i => i == g.Genre))
            .Select(Card).ToArray();
        AddBatch();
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
                new Game(id, 0, $"Place {id}", "Roblox", -1))).ToArray();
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
        }).Take(8).ToArray();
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
            // History can resolve after the initial grid request, promoting unseen bundled cards.
            if (_refreshed && Personalize)
            {
                var missing = VisibleGames.Where(c => c.HasArt && c.Details == null).ToArray();
                if (missing.Length > 0) await EnrichAsync(missing, token);
            }
        }
        catch (Exception e) when (e is HttpRequestException or IOException or JsonException or OperationCanceledException or InvalidDataException) { }
        if (token.IsCancellationRequested) return;
        RecentStatus = Recent.Any(c => c.Details == null || c.Details.Thumbnail == null)
            ? "Some game details are unavailable." : "";
    }

    private GameCard[] AddBatch()
    {
        var batch = _builtIn.Skip(_builtInCount).Take(BatchSize).ToArray();
        _builtInCount += batch.Length;
        foreach (var game in batch) VisibleGames.Add(game);
        HasMore = _builtInCount < _builtIn.Length || _feed?.HasMore == true;
        return batch;
    }

    [RelayCommand]
    private async Task More()
    {
        if (Loading || !HasMore) return;
        StopLiveRefresh();
        if (_builtInCount < _builtIn.Length)
        {
            var batch = AddBatch();
            if (!Offline) await LoadAsync(batch);
            return;
        }
        if (_feed == null || _lifetime.IsCancellationRequested) return;
        Paused = false;
        Loading = true;
        var token = _lifetime.Token;
        try
        {
            var interests = Profile().Topics;
            var games = await _feed.NextAsync(12, interests, token);
            token.ThrowIfCancellationRequested();
            HasMore = _feed.HasMore;
            if (games.Length == 0)
            {
                Paused = HasMore;
                return;
            }
            Heading = Profile().Active ? "For you" : "Discover";
            var cards = games.Select(Card).ToArray();
            foreach (var card in cards) VisibleGames.Add(card);
            if (VisibleGames.Count > 96)
            {
                // Twelve is a whole number of rows at both supported column counts.
                Trimming?.Invoke(12);
                for (var i = 0; i < 12; i++)
                {
                    Release(VisibleGames[0]);
                    VisibleGames.RemoveAt(0);
                }
            }
            await LoadAsync(cards);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException
                                  or IOException or InvalidDataException)
        {
            if (!token.IsCancellationRequested) Paused = true;
        }
        finally { Loading = false; }
    }

    private bool _refreshed;
    [RelayCommand]
    private async Task Refresh()
    {
        if (Loading) return;
        _refreshed = true;
        RefreshRecent();
        if (Paused) { await More(); return; }
        foreach (var batch in VisibleGames.ToArray().Chunk(24))
        {
            await LoadAsync(batch);
            if (Offline) break;
        }
    }

    private async Task LoadAsync(GameCard[] cards)
    {
        if (_service == null || _lifetime.IsCancellationRequested) return;
        var token = _lifetime.Token;
        Offline = false;
        Loading = true;
        try
        {
            var available = await EnrichAsync(cards, token);
            if (!token.IsCancellationRequested) Offline = !available;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException or IOException)
        {
            if (!token.IsCancellationRequested) Offline = true;
        }
        finally { Loading = false; }
    }

    private CancellationTokenSource? _live;
    internal void StopLiveRefresh() => _live?.Cancel();

    // Poll only the visible batch and the small history strip. Never reorder an active grid.
    public async Task<bool> RefreshVisibleAsync(IEnumerable<GameCard> visible)
    {
        if (_service == null || _lifetime.IsCancellationRequested || _live != null || Loading ||
            !RecentLoad.IsCompleted || Search.Active) return true;
        var cards = Recent.Concat(visible.Where(VisibleGames.Contains).Take(16)).Distinct().ToArray();
        if (cards.Length == 0) return true;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _live = request;
        try
        {
            var ok = await EnrichAsync(cards, request.Token, live: true);
            if (ok && cards.Any(VisibleGames.Contains)) Offline = false;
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
        bool history = ReferenceEquals(cards, _history);
        if (history || live) PublishRecent();
        if (!live)
        {
            if (history) Rank();
            else if (cards.Length > 0 && VisibleGames.Contains(cards[0])) Rank(cards);
        }
        await Task.WhenAll((history ? Recent : cards).Where(c => !_history.Contains(c) || Recent.Contains(c))
            .Select(card => EnsureThumbnail(card, token)));
        return details.Length > 0;
    }

    private void Release(GameCard card)
    {
        if (_requests.Remove(card, out var pending)) pending.Cancel();
        card.ReplaceThumbnail(null);
    }

    // Keep metadata and image URLs, but bound decoded images to the viewport plus a small buffer.
    public Task SetThumbnailWindow(IEnumerable<GameCard> cards)
    {
        if (_lifetime.IsCancellationRequested) return Task.CompletedTask;
        var next = cards.ToHashSet();
        var previous = _wanted;
        _wanted = next;
        foreach (var card in (previous as IEnumerable<GameCard> ?? Catalog.Concat(Recent)).Except(next))
            Release(card);
        return Task.WhenAll(next.Where(card => previous?.Contains(card) != true)
            .Select(card => EnsureThumbnail(card, _lifetime.Token)));
    }

    private async Task EnsureThumbnail(GameCard card, CancellationToken token)
    {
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
            var bytes = await _service.DownloadAsync(url, token);
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, 384);
            }, token);
            if (token.IsCancellationRequested || card.Details?.Thumbnail != url) bitmap.Dispose();
            else card.ReplaceThumbnail(bitmap, url);
        }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            // Each card retains its bundled artwork if its own image cannot load.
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
        _lifetime.Cancel();
        _recentRequest?.Dispose();
        foreach (var card in Catalog.Concat(Recent)) card.ReplaceThumbnail(null);
        _lifetime.Dispose();
    }
}
