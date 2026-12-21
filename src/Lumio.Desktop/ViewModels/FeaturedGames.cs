namespace Lumio.Desktop.ViewModels;

// A small, stable rotation. Refer to the original cards so live details, image ownership
// and the Play target always refer to the same game as the corresponding grid tile.
internal sealed class FeaturedGames
{
    private GameCard[] _cards = [];
    private int _index;
    public GameCard? Current => _cards.Length == 0 ? null : _cards[_index];
    public int Count => _cards.Length;
    public int Index => _index;
    public bool Multiple => _cards.Length > 1;

    public void Update(DiscoveryViewModel browse, bool chooseLoaded)
    {
        var previous = Current;
        var roots = new HashSet<long>();
        var universes = new HashSet<long>();
        bool Eligible(GameCard card)
        {
            if (card.Flagged || card.Details?.Thumbnail == null) return false;
            var root = card.Details.RootPlaceId > 0 ? card.Details.RootPlaceId : card.Game.PlaceId;
            var id = card.Details.UniverseId > 0 ? card.Details.UniverseId : card.Game.UniverseId;
            return roots.Add(root) && (id == 0 || universes.Add(id));
        }

        var recent = browse.Recent.Where(Eligible).ToArray();
        var feed = browse.VisibleGames.Where(Eligible).Take(12).ToArray();
        var next = new List<GameCard>(12);
        for (int i = 0; next.Count < 12 && (i < recent.Length || i < feed.Length); i++)
        {
            if (i < recent.Length) next.Add(recent[i]);
            if (i < feed.Length && next.Count < 12) next.Add(feed[i]);
        }
        _cards = next.ToArray();
        _index = Math.Max(0, Array.IndexOf(_cards, previous));
        if ((chooseLoaded || previous != Current) && Current is { HasThumbnail: false })
        {
            var ready = Array.FindIndex(_cards, c => c.HasThumbnail);
            if (ready >= 0) _index = ready;
        }
    }

    private int Offset(int delta) => (_index + delta + _cards.Length) % _cards.Length;

    public bool Step(int direction)
    {
        for (int i = 1; i < _cards.Length; i++)
        {
            int index = Offset(direction * i);
            if (!_cards[index].HasThumbnail) continue;
            _index = index;
            return true;
        }
        return false;
    }

    public IEnumerable<GameCard> Window(bool preload)
    {
        if (Current == null) yield break;
        yield return Current;
        if (preload && Multiple)
        {
            yield return _cards[Offset(1)];
            if (_cards.Length > 2) yield return _cards[Offset(-1)];
        }
    }
}
