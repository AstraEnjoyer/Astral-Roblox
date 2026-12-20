using Astral.Core;
using Astral.Desktop.ViewModels;

namespace Astral.Tests;

public class FeedTests : Fixture
{
    [Fact]
    public async Task LongFeedUsesCursorsDeduplicatesAndBoundsCards()
    {
        var service = new Pages();
        using var browse = new DiscoveryViewModel(service, _ => { });
        var seen = browse.VisibleGames.Select(c => c.Game.UniverseId).ToHashSet();
        browse.VisibleGames.CollectionChanged += (_, e) =>
        {
            if (e.NewItems == null) return;
            foreach (GameCard card in e.NewItems) Assert.True(seen.Add(card.Game.UniverseId));
        };
        for (var i = 0; i < 35; i++) await browse.MoreCommand.ExecuteAsync(null);
        Assert.True(service.UsedCursor);
        Assert.True(seen.Count > 350);
        Assert.InRange(browse.VisibleGames.Count, 80, 96);
    }

    [Fact]
    public async Task RankingMixesPreferredGamesWithOtherGenres()
    {
        var feed = new GameFeed(new Pages());
        var games = await feed.NextAsync(12, ["Racing"], default);
        Assert.Equal(6, games.Count(g => g.Genre == "Racing"));
    }

    [Fact]
    public void LocalInterestsPersistAndClear()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Browse.Catalog.Single(c => c.Name == "DOORS").Open.Execute(null);
        var restored = new MainViewModel(Store, PlayerService);
        Assert.Equal("For you", restored.Browse.Heading);
        Assert.Empty(restored.Browse.VisibleGames);
        Assert.True(restored.CanClearHistory);
        restored.ClearHistoryCommand.Execute(null);
        Assert.Empty(Store.Load().Interests);
    }

    [Fact]
    public async Task SearchOnlyAcceptsGamesWithPlaceIds()
    {
        using var client = new HttpClient(new SearchHandler());
        var result = await new Discovery(client).SearchAsync("Obby", "next+page", default);
        Assert.Equal("abc", result.Next);
        Assert.Equal(456L, Assert.Single(result.Games).PlaceId);
    }

    private class SearchHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Contains("pageToken=next%2Bpage", request.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage
            {
                Content = new StringContent("""
                {"searchResults":[{"contentGroupType":"Game","contents":[
                  {"name":"One","rootPlaceId":"456","universeId":123},
                  {"name":"Bad","universeId":42}]}],"nextPageToken":"abc"}
                """)
            });
        }
    }

    private class Pages : IDiscovery
    {
        private int _page;
        public bool UsedCursor { get; private set; }
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token)
        {
            UsedCursor |= cursor != null;
            var games = Enumerable.Range(_page++ * 12 + 1, 13)
                .Select(i => new Game(i, i, $"Game {i}", _page % 2 == 0 ? "Racing" : "Other")).ToArray();
            return Task.FromResult(new GamePage(games, _page.ToString()));
        }
        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, 10, null)).ToArray());
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }
}
