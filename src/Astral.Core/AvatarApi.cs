using System.Net.Http.Json;

namespace Astral.Core;

public sealed record AvatarItem(long Id, string Name, string? ItemType = null, int? Price = null, long? AssetId = null);
public sealed record AvatarAssets(AvatarItem[] Items, string? Next);
public sealed record ModelFiles(string Geometry, string Materials, Dictionary<string, byte[]> Images);

/// <summary>Read-only public Roblox services. No sessions or login cookies.</summary>
public sealed class AvatarApi(HttpClient client)
{
    public static AvatarApi Create() => new(new HttpClient(new HttpClientHandler
        { AllowAutoRedirect = false, UseCookies = false })
        { MaxResponseContentBufferSize = 8 * 1024 * 1024, Timeout = TimeSpan.FromSeconds(12) });

    private sealed record User(long Id);
    private sealed record Listing<T>(T[] Data, string? NextPageCursor);
    private sealed record Outfit(AvatarItem[] Assets);
    private sealed record ImageResult(string State, string? ImageUrl, long TargetId);
    private sealed record Manifest(string Obj, string Mtl, string[]? Textures);

    public async Task<long> ResolveAsync(string name, CancellationToken token)
    {
        name = name.Trim();
        if (long.TryParse(name, out var id) && id > 0) return id;
        if (name.Length is < 2 or > 20 || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
            throw new InvalidDataException("Enter a Roblox username or numeric user ID.");
        using var response = await client.PostAsJsonAsync("https://users.roblox.com/v1/usernames/users",
            new { usernames = new[] { name }, excludeBannedUsers = true }, token);
        response.EnsureSuccessStatusCode();
        var users = await response.Content.ReadFromJsonAsync<Listing<User>>(token);
        return users?.Data?.FirstOrDefault() is { Id: > 0 } user ? user.Id : throw new InvalidDataException("Username not found.");
    }

    public async Task<AvatarAssets> ItemsAsync(long user, int category, string keyword, string? cursor, CancellationToken token)
    {
        if (category == 0)
        {
            var outfit = await client.GetFromJsonAsync<Outfit>($"https://avatar.roblox.com/v1/users/{user}/avatar", token);
            return new(ValidItems(outfit?.Assets), null);
        }
        var address = category == -1
            ? $"https://catalog.roblox.com/v1/search/items/details?Category=11&Limit=10&Keyword={Uri.EscapeDataString(keyword.Trim())}"
            : $"https://inventory.roblox.com/v2/users/{user}/inventory/{category}?limit=10&sortOrder=Desc";
        if (!string.IsNullOrEmpty(cursor)) address += "&cursor=" + Uri.EscapeDataString(cursor);
        var page = await client.GetFromJsonAsync<Listing<AvatarItem>>(address, token);
        return new(ValidItems(page?.Data), page?.NextPageCursor);
    }

    private static AvatarItem[] ValidItems(AvatarItem[]? items) => (items ?? [])
        .Where(i => i != null && (i.AssetId ?? i.Id) > 0 && i.ItemType is not "Bundle")
        .Select(i => i with { Id = i.AssetId ?? i.Id, Name = string.IsNullOrWhiteSpace(i.Name) ? $"Item {i.AssetId ?? i.Id}" : i.Name })
        .DistinctBy(i => i.Id).Take(40).ToArray();

    public async Task<Dictionary<long, Uri>> ThumbnailsAsync(AvatarItem[] items, CancellationToken token)
    {
        var ids = string.Join(',', items.Select(i => i.Id));
        var results = await client.GetFromJsonAsync<Listing<ImageResult>>(
            $"https://thumbnails.roblox.com/v1/assets?assetIds={ids}&size=150x150&format=Png&isCircular=false", token);
        var urls = new Dictionary<long, Uri>();
        foreach (var r in results?.Data ?? [])
            if (r is { State: "Completed" } && Uri.TryCreate(r.ImageUrl, UriKind.Absolute, out var url) && Discovery.IsThumbnail(url))
                urls[r.TargetId] = url;
        return urls;
    }

    public Task<byte[]> ImageAsync(Uri url, CancellationToken token) => Discovery.IsThumbnail(url)
        ? client.GetByteArrayAsync(url, token) : throw new InvalidDataException("Unexpected image host.");

    private static Uri Cdn(string? key)
    {
        if (Uri.TryCreate(key, UriKind.Absolute, out var url) && Discovery.IsThumbnail(url)) return url;
        if (key is not { Length: >= 32 and <= 160 } || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Unexpected model resource.");
        int shard = 31;
        foreach (var c in key.Take(32)) shard ^= c;
        return new Uri($"https://t{shard % 8}.rbxcdn.com/{key}");
    }

    public async Task<ModelFiles> AvatarAsync(long user, CancellationToken token)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            var result = await client.GetFromJsonAsync<ImageResult>($"https://thumbnails.roblox.com/v1/users/avatar-3d?userId={user}", token);
            if (result?.State == "Pending") { await Task.Delay(900, token); continue; }
            if (result is not { State: "Completed", ImageUrl: not null }) break;
            var scene = await client.GetFromJsonAsync<Manifest>(Cdn(result.ImageUrl), token);
            if (scene == null) break;
            var geometry = await client.GetStringAsync(Cdn(scene.Obj), token);
            var materials = await client.GetStringAsync(Cdn(scene.Mtl), token);
            Dictionary<string, byte[]> images = [];
            int bytes = 0;
            foreach (var texture in (scene.Textures ?? []).Distinct().Take(12))
            {
                var data = await ImageAsync(Cdn(texture), token);
                if ((bytes += data.Length) > 20_000_000) throw new InvalidDataException("Model textures too large.");
                images[texture] = data;
            }
            return new(geometry, materials, images);
        }
        throw new InvalidDataException("Roblox has no 3D preview for this user yet.");
    }
}
