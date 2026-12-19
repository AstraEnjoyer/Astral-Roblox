using System.Text.RegularExpressions;

namespace Astral.Desktop.ViewModels;

// Keep history local. Only known public search topics are ever sent to Roblox.
internal sealed class Recommendations
{
    private readonly Dictionary<string, double> _genres = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, double> _words = new();
    private readonly Dictionary<string, double> _creators = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<long> _played = [];
    private static readonly HashSet<string> Noise = new("the and you your for with from are this that have will can game games new update updates roblox like play join our more all get now codes group follow free friends fun welcome".Split(' '));

    private static IEnumerable<string> Terms(string? text) =>
        Regex.Matches(text ?? "", @"\p{L}{3,}").Select(m => m.Value.ToLowerInvariant())
            .Where(w => !Noise.Contains(w)).Distinct().Take(60);

    public static string Genre(GameCard card)
    {
        var genre = card.Details?.Genre;
        if (string.IsNullOrWhiteSpace(genre) || genre is "All" or "All Genres") genre = card.Game.Genre;
        return genre is "Roblox" or "All" or "All Genres" ? "" : genre;
    }

    public Recommendations(IEnumerable<GameCard> recent, IEnumerable<string> history)
    {
        void Add(Dictionary<string, double> map, string key, double weight)
        {
            if (key.Length > 0) map[key] = map.GetValueOrDefault(key) + weight;
        }

        foreach (var genre in history) Add(_genres, genre, .18);
        double weight = 1;
        foreach (var card in recent)
        {
            _played.Add(card.Game.PlaceId);
            if (card.Details != null || card.Game.UniverseId > 0)
            {
                Add(_genres, Genre(card), weight);
                if (card.Details?.Subgenre is { } sub) Add(_genres, sub, weight * .75);
                foreach (var word in Terms(card.Name)) Add(_words, word, weight);
                foreach (var word in Terms(card.Details?.Description)) Add(_words, word, weight * .35);
                if (card.Details?.Creator is { } creator) Add(_creators, creator, weight);
            }
            weight *= .88;
        }
    }

    public bool Active => _genres.Count + _words.Count + _creators.Count > 0;
    public string[] Topics => _genres.OrderByDescending(p => p.Value).Select(p => p.Key).ToArray();

    public double Score(GameCard card)
    {
        if (!Active) return 0;
        double Match(string? text) => Terms(text).Sum(w => _words.GetValueOrDefault(w));
        var title = Match(card.Name);
        var description = Match(card.Details?.Description);
        var creator = _creators.GetValueOrDefault(card.Details?.Creator ?? "");
        return 12 * _genres.GetValueOrDefault(Genre(card))
            + 7 * _genres.GetValueOrDefault(card.Details?.Subgenre ?? "") + Math.Min(3, title * 2)
            + Math.Min(2, description * .5) + Math.Min(2, creator * 2)
            - (_played.Contains(card.Game.PlaceId) ? 100 : 0);
    }
}
