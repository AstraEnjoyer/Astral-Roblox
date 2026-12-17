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
    private static readonly Lazy<Bitmap> Atlas = new(() => new Bitmap(
        AssetLoader.Open(new Uri("avares://Astral/Assets/Discovery.png"))));

    public Game Game { get; }
    public IRelayCommand Open { get; }
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _detail;
    [ObservableProperty] private IImage? _thumbnail;
    public bool HasArt => Game.Tile >= 0;
    public IImage? Illustration => !HasArt ? null : new CroppedBitmap
    {
        Source = Atlas.Value,
        SourceRect = new PixelRect(384 * (Game.Tile % 4) + 4, 256 * (Game.Tile / 4) + 4, 376, 248)
    };

    public GameCard(Game game, Action<long> open)
    {
        Game = game;
        _name = game.Name;
        _detail = game.Genre;
        Open = new RelayCommand(() => open(game.PlaceId));
    }

    public void Apply(GameDetails details)
    {
        Name = details.Name;
        Detail = $"{Game.Genre}  ·  {details.Playing:N0} playing";
    }

    public void Release()
    {
        (Thumbnail as IDisposable)?.Dispose();
        Thumbnail = null;
    }
}

public sealed partial class DiscoveryViewModel : ObservableObject, IDisposable
{
    private readonly IDiscovery? _service;
    private readonly Action<long> _open;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly SemaphoreSlim _downloads = new(3);
    private long[] _placeIds = [];
    private const int BatchSize = 8;

    public GameCard[] Catalog { get; }
    public ObservableCollection<GameCard> VisibleGames { get; } = [];
    [ObservableProperty] private bool _loading;
    [ObservableProperty] private bool _offline;
    [ObservableProperty] private bool _hasMore;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRecent))]
    private GameCard[] _recent = [];
    public bool HasRecent => Recent.Length != 0;

    public DiscoveryViewModel(IDiscovery? service, Action<long> open)
    {
        _service = service;
        _open = open;
        Catalog = Game.Catalog.Select(g => new GameCard(g, open)).ToArray();
        AddBatch();
    }

    public void SetRecent(long[] ids)
    {
        if (ids.SequenceEqual(_placeIds)) return;
        _placeIds = ids;
        Recent = ids.Select(id => Catalog.FirstOrDefault(card => card.Game.PlaceId == id) ??
            new GameCard(new Game(id, 0, $"Place {id}", "Roblox", -1), _open)).ToArray();
    }

    private GameCard[] AddBatch()
    {
        var batch = Catalog.Skip(VisibleGames.Count).Take(BatchSize).ToArray();
        foreach (var game in batch) VisibleGames.Add(game);
        HasMore = VisibleGames.Count < Catalog.Length;
        return batch;
    }

    [RelayCommand]
    private async Task More()
    {
        if (Loading || !HasMore) return;
        var batch = AddBatch();
        if (!Offline) await LoadAsync(batch);
    }

    [RelayCommand]
    private async Task Refresh()
    {
        if (!Loading) await LoadAsync(VisibleGames.ToArray());
    }

    private async Task LoadAsync(GameCard[] cards)
    {
        if (_service == null || _lifetime.IsCancellationRequested) return;
        var token = _lifetime.Token;
        Offline = false;
        Loading = true;
        try
        {
            var details = await _service.FetchAsync(cards.Select(c => c.Game).ToArray(), token);
            token.ThrowIfCancellationRequested();
            Offline = details.Length == 0;
            var tasks = new List<Task>();
            foreach (var card in cards)
            {
                var item = details.FirstOrDefault(x => x.PlaceId == card.Game.PlaceId);
                if (item == null) continue;
                card.Apply(item);
                if (item.Thumbnail != null) tasks.Add(LoadThumbnail(card, item.Thumbnail, token));
            }
            await Task.WhenAll(tasks);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException or IOException)
        {
            if (!token.IsCancellationRequested) Offline = true;
        }
        finally { Loading = false; }
    }

    private async Task LoadThumbnail(GameCard card, Uri url, CancellationToken token)
    {
        await _downloads.WaitAsync(token);
        try
        {
            var bytes = await _service!.DownloadAsync(url, token);
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, 512);
            }, token);
            if (token.IsCancellationRequested) bitmap.Dispose();
            else
            {
                card.Release();
                card.Thumbnail = bitmap;
            }
        }
        catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException
            or InvalidDataException or ArgumentException or InvalidOperationException)
        {
            // Each card retains its bundled artwork if its own image cannot load.
        }
        finally { _downloads.Release(); }
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        foreach (var card in Catalog) card.Release();
        _lifetime.Dispose();
    }
}
