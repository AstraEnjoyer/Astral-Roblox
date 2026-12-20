using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Tests;

public class HomeRebuildTests : Fixture
{
    [Theory]
    [InlineData("🌱 [UPDATE] Grow a Garden!", true)]
    [InlineData("Steal a Car (NEW)", true)]
    [InlineData("Raise an Egg", true)]
    [InlineData("Escape Brain Rot!", true)]
    [InlineData("Plants vs Brainrots", true)]
    [InlineData("Build a Boat for Treasure", false)]
    [InlineData("Work at a Pizza Place", false)]
    [InlineData("Once a Hero", false)]
    public void ShortImperativesAndBrainrotAreRecognized(string title, bool expected) =>
        Assert.Equal(expected, GameFilter.Matches(10, title));

    private sealed class Games : IDiscovery
    {
        public List<long> Metadata { get; } = [];
        public List<string> Topics { get; } = [];
        public Task<GamePage> SearchAsync(string topic, string? cursor, CancellationToken token)
        {
            Topics.Add(topic);
            return Task.FromResult(new GamePage([
                new(109983668079237, 1, "Renamed", topic),
                new(20, 2, "Build a Castle", topic),
                new(30, 3, "Survivors", topic),
                new(40, 4, "Night Terrors", topic),
                new(50, 5, "Other place", topic)], null));
        }

        public Task<GameDetails[]> FetchAsync(Game[] games, CancellationToken token)
        {
            Metadata.AddRange(games.Select(g => g.PlaceId));
            return Task.FromResult(games.Select(g => new GameDetails(g.PlaceId, g.Name, 1, null)
            {
                UniverseId = g.PlaceId == 123 ? 5 : g.UniverseId,
                Genre = g.PlaceId == 30 ? "Survival" : "Horror",
                Subgenre = g.PlaceId == 30 ? "Adventure" : "Escape"
            }).ToArray());
        }

        public Task<byte[]> DownloadAsync(Uri uri, CancellationToken token) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ExcludesBeforeMetadataAndRanksRecentGenreAboveClicksAndReplays()
    {
        var service = new Games();
        using var feed = new DiscoveryViewModel(service, _ => { }, () => Enumerable.Repeat("Survival", 16).ToArray());
        feed.SetRecent([123]);
        await feed.RecentLoad;
        await feed.MoreCommand.ExecuteAsync(null);
        Assert.Equal("Escape", service.Topics.First());
        Assert.Equal([40L, 30L, 50L], feed.VisibleGames.Select(c => c.Game.PlaceId));
        Assert.DoesNotContain(20, service.Metadata);
        Assert.DoesNotContain(109983668079237, service.Metadata);
    }

    [Fact]
    public async Task SearchModePersistsAndNeverEnablesFeedMatches()
    {
        var service = new Games();
        var main = new MainViewModel(Store, PlayerService, service);
        using var feed = main.Browse;
        feed.Search.Query = "castle";
        feed.Search.Submit();
        await feed.Search.Pending;
        Assert.True(feed.BlurSlop);
        Assert.True(feed.Search.HasFlagged);
        Assert.Equal(5, feed.Search.Cards.Length);
        feed.SlopMode = 1;
        Assert.Equal(3, feed.Search.Cards.Length);
        main.Search.OpenGames();
        main.Search.Query = "109983668079237";
        Assert.Empty(main.Search.Results);
        feed.SlopMode = 0;
        Assert.True(Assert.Single(main.Search.Results).Blurred);
        feed.SlopMode = 2;
        Assert.False(Assert.Single(main.Search.Results).Blurred);
        Assert.Equal(5, feed.Search.Cards.Length);
        Assert.Single(service.Topics);
        Assert.Equal(2, Store.Load().SlopMode);
        feed.Search.Clear();
        await feed.MoreCommand.ExecuteAsync(null);
        Assert.DoesNotContain(feed.VisibleGames, card => card.Flagged);
    }
}
