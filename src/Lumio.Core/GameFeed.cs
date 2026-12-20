using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumio.Core;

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
            .Select(hit => new Game(hit.RootPlaceId!.Value, hit.UniverseId!.Value, hit.Name!, topic))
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
            "Survival", "Sports & Racing", "Fighting", "Tower Defense", "Sandbox", "Music & Rhythm"])
        .Distinct().OrderBy(_ => Random.Shared.Next()).Select(n => new Topic(n)));
    // Search narrower subgenres only when relevant. Never send arbitrary history text.
    private readonly HashSet<string> _unusedTopics = new(StringComparer.OrdinalIgnoreCase)
    {
        "Escape", "Action RPG", "Open World Action", "Battle Royale", "Survival Horror", "Battlegrounds",
        "Incremental Simulator", "Pet Care", "Vehicle Sim", "Drawing", "Rhythm", "Education"
    };
    private int _round;
    private readonly HashSet<long> _seen = [];
    private readonly List<Game> _pool = [];

    public bool HasMore => _topics.Count != 0 || _pool.Count != 0;

    public async Task<Game[]> NextAsync(int count, IEnumerable<string> interests, CancellationToken token)
    {
        var preferred = interests.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var name in preferred)
            if (_unusedTopics.Remove(name)) _topics.Enqueue(new Topic(name));
        // Cycle the top three available interests, returning to the strongest every other page.
        var matches = preferred.Select(name => _topics.FirstOrDefault(t =>
            t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))).OfType<Topic>().Distinct().Take(3).ToArray();
        var index = (_round % 4) switch { 1 => 1, 3 => 2, _ => 0 };
        var match = matches.ElementAtOrDefault(index) ?? matches.FirstOrDefault();
        if (match != null && _pool.Count < count * 2)
        {
            _round++;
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
            // Discard matches before buffering candidates or requesting any game details or images.
            _pool.AddRange(page.Games.Where(g => !GameFilter.Matches(g.PlaceId, g.Name) && _seen.Add(g.UniverseId)));
        }

        var weights = preferred
            .Select((genre, i) => (genre, weight: preferred.Length - i))
            .ToDictionary(p => p.genre, p => p.weight, StringComparer.OrdinalIgnoreCase);
        var ranked = _pool.Where(g => weights.ContainsKey(g.Genre))
            .OrderByDescending(g => weights[g.Genre]).Take(count * 3 / 4).ToList();
        foreach (var game in ranked) _pool.Remove(game);
        // Reserve a quarter of a full page for discovery, falling back when one side runs out.
        var other = _pool.OrderBy(g => weights.ContainsKey(g.Genre)).Take(count - ranked.Count).ToArray();
        foreach (var game in other) _pool.Remove(game);
        return [..ranked, ..other];
    }
}
