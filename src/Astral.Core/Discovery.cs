using System.Net.Http.Json;
using System.Text.Json;

namespace Astral.Core;

public sealed record Game(long PlaceId, long UniverseId, string Name, string Genre, int Tile)
{
    // Place IDs are canonical. Never attach metadata for an unrelated root place.
    public static readonly Game[] Catalog =
    [
        new(2753915549, 994732206, "Blox Fruits", "Adventure", 0),
        new(4924922222, 1686885941, "Brookhaven RP", "Roleplay", 1),
        new(6516141723, 2440500124, "DOORS", "Horror", 2),
        new(920587237, 383310974, "Adopt Me!", "Roleplay", 3),
        new(13772394625, 4777817887, "Blade Ball", "Action", 4),
        new(6872265039, 2619619496, "BedWars", "Action", 5),
        new(16732694052, 5750914919, "Fisch", "Adventure", 6),
        new(3351674303, 1202096104, "Driving Empire", "Simulation", 7),
        new(1962086868, 703124385, "Tower of Hell", "Obby", 8),
        new(189707, 65241, "Natural Disaster Survival", "Survival", 9),
        new(15101393044, 5203828273, "Dress To Impress", "Fashion", 10),
        new(1537690962, 601130232, "Bee Swarm Simulator", "Simulation", 11),
        new(3956818381, 1345139198, "Ninja Legends", "Adventure", 12),
        new(4623386862, 1451439645, "Piggy", "Horror", 13),
        new(537413528, 210851291, "Build A Boat For Treasure", "Adventure", 14),
        new(192800, 47545, "Work at a Pizza Place", "Simulation", 15)
    ];
}

public sealed record GameDetails(long PlaceId, string Name, int Playing, Uri? Thumbnail)
{
    public long UniverseId { get; init; }
    public Uri[] Gallery { get; init; } = [];
    public long RootPlaceId { get; init; }
    public string? Description { get; init; }
    public string? Creator { get; init; }
    public string? Subgenre { get; init; }
    public string? Genre { get; init; }
    public long? Visits { get; init; }
    public long? Favorites { get; init; }
    public int? MaxPlayers { get; init; }
    public DateTimeOffset? Created { get; init; }
    public DateTimeOffset? Updated { get; init; }
}

public interface IDiscovery
{
    Task<ServerPage> ServersAsync(long place, string? cursor, CancellationToken token, ServerOrder order = ServerOrder.BestPing, bool excludeFull = true, int limit = 50) =>
        Task.FromException<ServerPage>(new HttpRequestException());
    Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token);
    Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token);
    Task<byte[]> DownloadAsync(Uri uri, CancellationToken token);
}

public sealed partial class Discovery(HttpClient client) : IDiscovery
{
    public static Discovery Create() => new(new HttpClient(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 3 * 1024 * 1024 });

    private sealed record Creator(string? Name);
    private sealed record Universe(long UniverseId);
    private sealed record Metadata(long Id, long RootPlaceId, string Name, int Playing, string? Description,
        Creator? Creator, string? Genre, long? Visits, long? FavoritedCount, int? MaxPlayers,
        DateTimeOffset? Created, DateTimeOffset? Updated, string? GenreL1, string? GenreL2)
    {
        [System.Text.Json.Serialization.JsonPropertyName("genre_l1")] public string? Category { get; init; }
        [System.Text.Json.Serialization.JsonPropertyName("genre_l2")] public string? Subcategory { get; init; }
    }

    public Task<ServerPage> ServersAsync(long place, string? cursor, CancellationToken token, ServerOrder order = ServerOrder.BestPing, bool excludeFull = true, int limit = 50) =>
        new OnlineTools(client).ServersAsync(place, cursor, token, order, excludeFull, limit);

    // A log entry can be a subplace. Resolve its universe but keep the original join target.
    private readonly SemaphoreSlim _lookups = new(3);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, long> _universes = new();
    private async Task<Game?> Resolve(Game game, CancellationToken token)
    {
        if (game.UniverseId > 0) return game;
        if (_universes.TryGetValue(game.PlaceId, out var id)) return game with { UniverseId = id };
        await _lookups.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var result = await client.GetFromJsonAsync<Universe>(
                $"https://apis.roblox.com/universes/v1/places/{game.PlaceId}/universe", token).ConfigureAwait(false);
            if (result is not { UniverseId: > 0 }) return null;
            if (_universes.Count >= 128) _universes.Clear();
            _universes.TryAdd(game.PlaceId, result.UniverseId);
            return game with { UniverseId = result.UniverseId };
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or JsonException or OperationCanceledException)
        { return null; }
        finally { _lookups.Release(); }
    }
    private sealed record Thumbnail(string State, string ImageUrl);
    private sealed record Images(long UniverseId, Thumbnail[] Thumbnails);
    private sealed record Results<T>(T[] Data);

    public async Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token)
    {
        if (games.Length == 0) return [];
        var resolved = await Task.WhenAll(games.Where(g => g.PlaceId > 0).DistinctBy(g => g.PlaceId)
            .Select(g => Resolve(g, token))).ConfigureAwait(false);
        var places = resolved.OfType<Game>().ToArray();
        if (places.Length == 0) return [];
        var ids = string.Join(',', places.Select(g => g.UniverseId).Distinct());
        var metadata = await client.GetFromJsonAsync<Results<Metadata>>(
            $"https://games.roblox.com/v1/games?universeIds={ids}", token).ConfigureAwait(false);
        if (metadata?.Data is not { Length: > 0 }) return [];
        var thumbnails = new Dictionary<long, Uri[]>();
        try
        {
            var response = await client.GetFromJsonAsync<Results<Images>>(
                "https://thumbnails.roblox.com/v1/games/multiget/thumbnails?universeIds=" + ids +
                "&countPerUniverse=5&defaults=true&size=768x432&format=Png&isCircular=false", token).ConfigureAwait(false);
            foreach (var entry in response?.Data ?? [])
            {
                if (entry?.Thumbnails == null) continue;
                thumbnails[entry.UniverseId] = entry.Thumbnails.Where(t => t?.State == "Completed")
                    .Select(t => Uri.TryCreate(t.ImageUrl, UriKind.Absolute, out var url) ? url : null)
                    .OfType<Uri>().Where(IsThumbnail).Distinct().Take(5).ToArray();
            }
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or JsonException or OperationCanceledException)
        {
            // Player counts are useful even when the thumbnail service is unavailable.
        }
        var byUniverse = metadata.Data.Where(m => m is { RootPlaceId: > 0, Playing: >= 0 }
                && !string.IsNullOrWhiteSpace(m.Name)).DistinctBy(m => m.Id).ToDictionary(m => m.Id);
        var details = new List<GameDetails>();
        foreach (var game in places)
        {
            if (!byUniverse.TryGetValue(game.UniverseId, out var m)) continue;
            // Known root IDs must still match. Only an authoritative place lookup can map a subplace.
            if (game.PlaceId != m.RootPlaceId && games.Any(g => g.PlaceId == game.PlaceId && g.UniverseId > 0)) continue;
            var gallery = thumbnails.GetValueOrDefault(m.Id) ?? [];
            details.Add(new(game.PlaceId, m.Name, m.Playing, gallery.FirstOrDefault())
            {
                Gallery = gallery, UniverseId = m.Id, RootPlaceId = m.RootPlaceId, Description = m.Description,
                Creator = m.Creator?.Name, Genre = m.Category ?? m.GenreL1 ?? m.Genre,
                Subgenre = m.Subcategory ?? m.GenreL2, Visits = m.Visits, Favorites = m.FavoritedCount,
                MaxPlayers = m.MaxPlayers, Created = m.Created, Updated = m.Updated
            });
        }
        return details.ToArray();
    }

    internal static bool IsThumbnail(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort && uri.IdnHost.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase);

    public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => IsThumbnail(uri)
        ? client.GetByteArrayAsync(uri, token)
        : throw new InvalidDataException("Unexpected thumbnail host.");
}
