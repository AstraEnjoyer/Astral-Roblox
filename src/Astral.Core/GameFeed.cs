using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Astral.Core;

public sealed record GamePage(Game[] Games, string? Next);

public sealed partial class Discovery
{
    private readonly Guid _session = Guid.NewGuid();
    private sealed record SearchPage(Group[]? SearchResults, string? NextPageToken);
    private sealed record Group(string? ContentGroupType, Hit[]? Contents);
    private sealed record Hit(long? UniverseId, long? RootPlaceId, string? Name);
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public async Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token)
    {
        var url = $"https://apis.roblox.com/search-api/omni-search?sessionId={_session}&searchQuery={Uri.EscapeDataString(topic)}";
        if (cursor != null) url += "&pageToken=" + Uri.EscapeDataString(cursor);
        var page = await client.GetFromJsonAsync<SearchPage>(url, Web, token).ConfigureAwait(false);
        if (page?.SearchResults == null) throw new InvalidDataException("Missing game results.");
        var games = page.SearchResults
            .Where(group => group?.ContentGroupType is "Game" or "Games")
            .SelectMany(group => group.Contents ?? [])
            .Where(hit => hit is { RootPlaceId: > 0, UniverseId: > 0 } && !string.IsNullOrWhiteSpace(hit.Name))
            .Select(hit => new Game(hit.RootPlaceId!.Value, hit.UniverseId!.Value, hit.Name!, topic, -1))
            .DistinctBy(game => game.UniverseId).ToArray();
        return new(games, string.IsNullOrWhiteSpace(page.NextPageToken) ? null : page.NextPageToken);
    }
}

/// <summary>Rotate through public searches. Choose from the returned games locally.</summary>
public sealed class GameFeed(IDiscovery service)
{
    private sealed class Topic(string name)
    {
        public string Name { get; } = name;
        public string? Cursor { get; set; }
        public HashSet<string> Used { get; } = [];
    }

    private readonly Queue<Topic> _topics = new(Game.Catalog.Select(g => g.Genre)
        .Concat(["Racing", "Tycoon", "Puzzle", "Sports", "Building", "Exploration", "Parkour", "Strategy",
            "Shooter", "RPG", "Party & Casual", "Roleplay & Avatar Sim", "Social", "Platformer",
            "Survival", "Sports & Racing", "Puzzle", "Fighting", "Tower Defense", "Sandbox", "Music & Rhythm"])
        .Distinct().OrderBy(_ => Random.Shared.Next()).Select(n => new Topic(n)));
    private readonly HashSet<long> _seen = new(Game.Catalog.Select(g => g.UniverseId));
    private readonly List<Game> _pool = [];

    public bool HasMore => _topics.Count != 0 || _pool.Count != 0;

    public async Task<Game[]> NextAsync(int count, IEnumerable<string> interests, CancellationToken token)
    {
        var preferred = interests.ToArray();
        // Start with a matching topic while retaining a rotating exploration queue.
        var match = preferred.Select(name => _topics.FirstOrDefault(t =>
            t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(t => t != null);
        if (match != null && _pool.Count < count * 2)
        {
            var rest = _topics.Where(t => t != match).ToArray();
            _topics.Clear();
            _topics.Enqueue(match);
            foreach (var topic in rest) _topics.Enqueue(topic);
        }
        // Bound the work of a single scroll, even when upstream pages overlap.
        for (var attempts = 0; attempts < 3 && _topics.Count > 0; attempts++)
        {
            var needVariety = attempts == 1 && _pool.Select(g => g.Genre).Distinct().Count() == 1;
            if (_pool.Count >= count * 2 && !needVariety) break;
            var topic = _topics.Peek();
            GamePage page;
            try { page = await service.SearchAsync(topic.Name, topic.Cursor, token); }
            catch (Exception e) when (_pool.Count > 0 && e is HttpRequestException or JsonException or InvalidDataException)
            {
                break;
            }
            token.ThrowIfCancellationRequested();
            _topics.Dequeue();
            if (page.Next is { } next && topic.Used.Add(next))
            {
                topic.Cursor = next;
                _topics.Enqueue(topic);
            }
            _pool.AddRange(page.Games.Where(g => _seen.Add(g.UniverseId)));
        }

        var weights = preferred.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select((genre, i) => (genre, weight: preferred.Length - i))
            .ToDictionary(p => p.genre, p => p.weight, StringComparer.OrdinalIgnoreCase);
        var ranked = _pool.OrderByDescending(g => weights.GetValueOrDefault(g.Genre)).Take(count / 2).ToList();
        foreach (var game in ranked) _pool.Remove(game);
        // Keep half the slots for exploration, including less familiar genres.
        var other = _pool.Take(count - ranked.Count).ToArray();
        _pool.RemoveRange(0, other.Length);
        return ranked.Concat(other).OrderBy(_ => Random.Shared.Next()).ToArray();
    }
}
