using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;

namespace Astral.Core;

public sealed record CommunityPack(string Name, string Author, string Description, string Download, string Sha256, string? Thumbnail = null)
{
    public Uri? Preview => Uri.TryCreate(Thumbnail, UriKind.Absolute, out var uri) &&
        OnlineTools.IsModPreview(uri) ? uri : null;
}
public enum ServerOrder { BestPing, MostPlayers, LeastPlayers }
public sealed record PublicPlayer(long Id, long UserId);
public sealed record Server(Guid Id, int Playing, int MaxPlayers, int? Ping, double? Fps)
{
    public PublicPlayer[]? Players { get; init; }
    public string[]? PlayerTokens { get; init; }
    public string Summary => $"{Playing} / {MaxPlayers} players" + (Ping > 0 ? $"   ·   {Ping} ms" : "")
        + (Fps > 0 ? $"   ·   {Fps:0} FPS" : "");
}
public sealed record ServerPage(Server[] Data, string? NextPageCursor);

public sealed class OnlineTools(HttpClient client)
{
    private const string Config = "https://raw.githubusercontent.com/Froststrap/config/8257f68ed23cf83862bce6a7586f87d2d1090577";
    private sealed record Catalog(CommunityPack[] CommunityMods);
    private sealed record Release(string ClientVersionUpload, string Version);

    public static OnlineTools Create() => new(new HttpClient(new HttpClientHandler
        { UseCookies = false, AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 64 * 1024 * 1024 });

    public async Task<string[]> ChannelsAsync() =>
        (await client.GetFromJsonAsync<string[]>($"{Config}/Channels.json") ?? [])
            .Where(Toolkit.Identifier).Distinct().Order().ToArray();

    public async Task<string> ReleaseAsync(string channel, bool studio)
    {
        if (!Toolkit.Identifier(channel)) throw new InvalidDataException("Invalid channel.");
        string product = studio ? "WindowsStudio64" : "WindowsPlayer";
        var suffix = channel == "LIVE" ? "" : "/channel/" + channel;
        var release = await client.GetFromJsonAsync<Release>(
            $"https://clientsettingscdn.roblox.com/v2/client-version/{product}{suffix}");
        if (release?.ClientVersionUpload?.StartsWith("version-", StringComparison.Ordinal) != true ||
            !Toolkit.Identifier(release.ClientVersionUpload)) throw new InvalidDataException("Channel unavailable.");
        return $"{channel}   ·   {release.Version}   ·   {release.ClientVersionUpload}";
    }

    public async Task<CommunityPack[]> CatalogAsync() =>
        (await client.GetFromJsonAsync<Catalog>($"{Config}/Data.json"))?.CommunityMods?
            .Where(p => p is { Name.Length: > 0 and <= 100, Sha256.Length: 64 } && ValidUrl(p.Download)).ToArray() ?? [];

    private static bool ValidUrl(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.IsDefaultPort && uri.Host == "cdn.froststrap.xyz" && uri.AbsolutePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);

    public async Task<AssetPack> DownloadAsync(CommunityPack pack, AssetLibrary library)
    {
        if (!ValidUrl(pack.Download)) throw new InvalidDataException("Untrusted mod host.");
        var bytes = await client.GetByteArrayAsync(pack.Download);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(pack.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Pack checksum mismatch. Download discarded.");
        using var stream = new MemoryStream(bytes);
        return library.Save(pack.Name, AssetLibrary.ReadPack(stream)) with { Enabled = false };
    }

    public async Task<ServerPage> ServersAsync(long place, string? cursor, CancellationToken token = default, ServerOrder order = ServerOrder.BestPing, bool excludeFull = true, int limit = 50)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(place);
        var url = $"https://games.roblox.com/v1/games/{place}/servers/Public?sortOrder={(order == ServerOrder.LeastPlayers ? "Asc" : "Desc")}&excludeFullGames={excludeFull.ToString().ToLowerInvariant()}&limit={limit}";
        if (!string.IsNullOrEmpty(cursor)) url += "&cursor=" + Uri.EscapeDataString(cursor);
        var page = await client.GetFromJsonAsync<ServerPage>(url, token);
        if (page?.Data == null) throw new InvalidDataException("Server list unavailable.");
        var valid = page.Data.Where(s => s != null && s.Id != Guid.Empty && s.Playing >= 0 &&
            s.MaxPlayers > 0 && (!excludeFull || s.Playing < s.MaxPlayers));
        return page with { Data = valid.OrderBy(s => SortKey(s, order)).ToArray() };
    }

    public static int SortKey(Server s, ServerOrder order) => order switch
    {
        ServerOrder.MostPlayers => -s.Playing,
        ServerOrder.LeastPlayers => s.Playing,
        _ => s.Ping is > 0 ? s.Ping.Value : int.MaxValue
    };

    public static bool IsModPreview(Uri uri) => uri.IsAbsoluteUri && uri.Scheme == "https"
        && uri.IsDefaultPort && uri.Host == "cdn.froststrap.xyz" && uri.UserInfo.Length == 0
        && uri.AbsolutePath.StartsWith("/Thumbnails/", StringComparison.OrdinalIgnoreCase)
        && (uri.AbsolutePath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
            uri.AbsolutePath.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase));

    private record Portrait(string RequestId, string State, string? ImageUrl);
    private record Portraits(Portrait[] Data);

    // Roblox's opaque public player tokens stay in memory only. Match responses
    // by request ID because Roblox may omit or reorder unavailable thumbnails.
    public async Task<Dictionary<string, Uri>> PortraitsAsync(string[] tokens, CancellationToken token)
    {
        var keys = tokens.Where(t => t is { Length: > 0 and <= 2048 }).Distinct().Take(100).ToArray();
        Dictionary<string, Uri> urls = [];
        var pending = Enumerable.Range(0, keys.Length).ToArray();
        for (int attempt = 0; pending.Length > 0 && attempt < 3; attempt++)
        {
            if (attempt > 0) await Task.Delay(400 * attempt, token);
            var requests = pending.Select(i =>
            {
                long id = 0;
                bool user = keys[i].StartsWith("user:", StringComparison.Ordinal) &&
                    long.TryParse(keys[i].AsSpan(5), out id) && id > 0;
                return new { requestId = i.ToString(), targetId = user ? id : 0,
                    token = user ? "" : keys[i], type = "AvatarHeadShot", size = "150x150",
                    format = "Png", isCircular = false };
            }).ToArray();
            // Send a bounded JSON body with a known Content-Length, including on HTTP/1.1.
            using var body = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(requests));
            body.Headers.ContentType = new("application/json");
            using var response = await client.PostAsync("https://thumbnails.roblox.com/v1/batch", body, token);
            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync<Portraits>(token);
            List<int> retry = [];
            foreach (var item in page?.Data ?? [])
            {
                if (item == null || !int.TryParse(item.RequestId, out var i) || !pending.Contains(i)) continue;
                if (item.State is "Pending" or "InReview") retry.Add(i);
                if (item.State == "Completed" && Uri.TryCreate(item.ImageUrl, UriKind.Absolute, out var url)
                    && Discovery.IsThumbnail(url)) urls[keys[i]] = url;
            }
            pending = retry.Distinct().ToArray();
        }
        return urls;
    }

    private record Universe(long UniverseId);
    private record Location(long Id, string Name);
    private record Locations(Location[] Data);

    public async Task<Shortcut[]> PlacesAsync(long place)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(place);
        var universe = await client.GetFromJsonAsync<Universe>($"https://apis.roblox.com/universes/v1/places/{place}/universe");
        if (universe is not { UniverseId: > 0 }) throw new InvalidDataException("No public universe found.");
        var page = await client.GetFromJsonAsync<Locations>(
            $"https://develop.roblox.com/v1/universes/{universe.UniverseId}/places?limit=100&sortOrder=Asc");
        return page?.Data?.Where(p => p is { Id: > 0, Name.Length: > 0 and <= 120 } && p.Id != place)
            .Select(p => new Shortcut(p.Id, p.Name)).ToArray() ?? [];
    }

    public static bool TryPlace(string input, out long place)
    {
        if (long.TryParse(input, out place) && place > 0) return true;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Scheme != "https"
            || uri.Host is not ("www.roblox.com" or "roblox.com")) return false;
        var parts = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "games" && long.TryParse(parts[1], out place) && place > 0;
    }

    public static string Join(long place, Guid? instance = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(place);
        return $"roblox://experiences/start?placeId={place}" + (instance == null ? "" : $"&gameInstanceId={instance:D}");
    }

    public static void SaveShortcut(long place, string path)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(place);
        if (!path.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use a .url extension.");
        File.WriteAllText(path, $"[InternetShortcut]\r\nURL=https://www.roblox.com/games/{place}\r\n");
    }
}
