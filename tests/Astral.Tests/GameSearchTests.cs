using Astral.Core;
using Astral.Desktop.ViewModels;

namespace Astral.Tests;

public class GameSearchTests
{
    private sealed class DiscoveryStub : IDiscovery
    {
        public readonly List<(string Query, string? Cursor)> Calls = [];
        public readonly TaskCompletionSource<GamePage> Slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token)
        {
            Calls.Add((topic, cursor));
            if (topic == "slow") return Slow.Task;
            if (topic == "offline") throw new HttpRequestException();
            Game first = new(123, 456, "Pizza Galaxy", topic, -1);
            return Task.FromResult(new GamePage(cursor == null
                ? [Game.Catalog.Last(), first, first]
                : [first, new(124, 457, "Pizza Express", topic, -1)], "page2"));
        }

        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token) =>
            Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, 104, null)).ToArray());
        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task HomeMatchesImmediatelyMergesDistinctRobloxPagesAndKeepsFeed()
    {
        var stub = new DiscoveryStub();
        long opened = 0;
        using var feed = new DiscoveryViewModel(stub, p => opened = p);
        var original = feed.VisibleGames.ToArray();
        var search = feed.Search;
        search.Query = "piz";
        search.Query = "pizza";
        Assert.Empty(stub.Calls);
        Assert.Equal(192800, Assert.Single(feed.Displayed).Game.PlaceId);
        await search.Pending;
        Assert.Equal("pizza", Assert.Single(stub.Calls).Query);
        Assert.Contains("104 playing", search.Cards.Last().Detail);
        Assert.True(search.CanLoad);
        await search.More();
        Assert.False(search.CanLoad);
        Assert.Equal("page2", stub.Calls.Last().Cursor);
        Assert.Equal([192800L, 123L, 124L], search.Cards.Select(c => c.Game.PlaceId));
        search.Cards.Last().Open.Execute(null);
        Assert.Equal(124, opened);
        search.Clear();
        Assert.Same(feed.VisibleGames, feed.Displayed);
        Assert.Equal(original, feed.Displayed);
    }

    [Fact]
    public async Task StaleResponseCannotReplaceResultsOrClearOfflineState()
    {
        var stub = new DiscoveryStub();
        using var feed = new DiscoveryViewModel(stub, _ => { }, shortcuts: () => [new(987, "Offline Adventure")]);
        var search = feed.Search;
        search.Query = "slow";
        search.Submit();
        var slow = search.Pending;
        search.Query = "offline";
        search.Submit();
        await search.Pending;
        stub.Slow.SetResult(new GamePage(Game.Catalog, "page2"));
        await slow;
        Assert.True(search.Failed);
        Assert.False(search.Loading);
        Assert.Equal(987, Assert.Single(search.Cards).Game.PlaceId);
        Assert.False(search.CanLoad);
    }

    [Fact]
    public void PlaceIdsAndLinksStayLocal()
    {
        var stub = new DiscoveryStub();
        using var feed = new DiscoveryViewModel(stub, _ => { });
        using var games = feed.CreateSearch();
        games.Query = "https://www.roblox.com/games/123/Title?privateServerLinkCode=secret";
        games.Submit();
        Assert.Equal(123, Assert.Single(games.Cards).Game.PlaceId);
        games.Query = "192800";
        games.Submit();
        Assert.Equal("Work at a Pizza Place", Assert.Single(games.Cards).Name);
        games.Query = "https://example.com/games/123";
        games.Submit();
        Assert.Empty(games.Cards);
        Assert.Empty(stub.Calls);
    }
}
