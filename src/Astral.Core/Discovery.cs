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

public sealed record GameDetails(long PlaceId, string Name, int Playing, Uri? Thumbnail);

public interface IDiscovery
{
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

    private sealed record Metadata(long Id, long RootPlaceId, string Name, int Playing);
    private sealed record Thumbnail(string State, string ImageUrl);
    private sealed record Images(long UniverseId, Thumbnail[] Thumbnails);
    private sealed record Results<T>(T[] Data);

    public async Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token)
    {
        if (games.Length == 0) return [];
        var ids = string.Join(',', games.Select(g => g.UniverseId));
        var metadata = await client.GetFromJsonAsync<Results<Metadata>>(
            $"https://games.roblox.com/v1/games?universeIds={ids}", token).ConfigureAwait(false);
        if (metadata?.Data is not { Length: > 0 }) return [];
        var thumbnails = new Dictionary<long, Uri>();
        try
        {
            var response = await client.GetFromJsonAsync<Results<Images>>(
                "https://thumbnails.roblox.com/v1/games/multiget/thumbnails?universeIds=" + ids +
                "&countPerUniverse=1&defaults=true&size=768x432&format=Png&isCircular=false", token).ConfigureAwait(false);
            foreach (var entry in response?.Data ?? [])
            {
                var image = entry?.Thumbnails?.FirstOrDefault(t => t?.State == "Completed");
                if (Uri.TryCreate(image?.ImageUrl, UriKind.Absolute, out var url) && IsThumbnail(url))
                    thumbnails[entry!.UniverseId] = url;
            }
        }
        catch (Exception e) when (!token.IsCancellationRequested && e is HttpRequestException or JsonException or OperationCanceledException)
        {
            // Player counts are useful even when the thumbnail service is unavailable.
        }
        return metadata.Data.Where(m => m is { Playing: >= 0 } && !string.IsNullOrWhiteSpace(m.Name)
                && games.Any(g => g.PlaceId == m.RootPlaceId && g.UniverseId == m.Id))
            .Select(m => new GameDetails(m.RootPlaceId, m.Name, m.Playing, thumbnails.GetValueOrDefault(m.Id))).ToArray();
    }

    private static bool IsThumbnail(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort && uri.IdnHost.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase);

    public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => IsThumbnail(uri)
        ? client.GetByteArrayAsync(uri, token)
        : throw new InvalidDataException("Unexpected thumbnail host.");
}
