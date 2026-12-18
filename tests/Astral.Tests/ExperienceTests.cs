using System.Net;
using Astral.Core;
using Astral.Desktop.ViewModels;
using Avalonia.Headless.XUnit;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.Input;

namespace Astral.Tests;

public sealed class ExperienceTests : Fixture
{
    private sealed class Responses(Func<Uri, string> reply, byte[]? image = null) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var uri = request.RequestUri!;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = uri.Host == "t0.rbxcdn.com" && image != null
                    ? new ByteArrayContent(image) : new StringContent(reply(uri))
            });
        }
    }

    [AvaloniaFact]
    public async Task RecentSubplaceGetsPublicNameAndCoverAndKeepsOriginalJoinTarget()
    {
        using var asset = AssetLoader.Open(new Uri("avares://Astral/Assets/Discovery.png"));
        using var image = new MemoryStream();
        asset.CopyTo(image);
        var instance = Guid.NewGuid();
        using var http = new HttpClient(new Responses(uri => uri.AbsolutePath switch
        {
            "/universes/v1/places/456/universe" => """{"universeId":901}""",
            "/universes/v1/places/457/universe" => throw new HttpRequestException(),
            "/v1/games" when uri.Query == "?universeIds=901" =>
                """{"data":[{"id":901,"rootPlaceId":123,"name":"Orbital","playing":42,"creator":{"name":"Test"},"description":"Explore","maxPlayers":16,"visits":100}]}""",
            "/v1/games/multiget/thumbnails" =>
                """{"data":[{"universeId":901,"thumbnails":[{"state":"Completed","imageUrl":"https://t0.rbxcdn.com/test"}]}]}""",
            "/v1/games/456/servers/Public" => $$"""{"data":[{"id":"{{instance}}","playing":2,"maxPlayers":16,"ping":40}]}""",
            _ => throw new Xunit.Sdk.XunitException(uri.AbsoluteUri)
        }, image.ToArray()));
        PlayerService.Installation = new Player("version-test");
        PlayerService.SupportsPlayer = true;
        var model = new MainViewModel(Store, PlayerService, new Discovery(http));
        using var browse = model.Browse;
        browse.SetRecent([456, 456, 457]);
        await browse.RecentLoad;
        Assert.Equal(2, browse.Recent.Length);
        Assert.Equal("Place 457", browse.Recent[1].Name);
        var card = browse.Recent[0];
        Assert.True(card.HasThumbnail);
        var cover = card.Cover;
        browse.RefreshRecentCommand.Execute(null);
        await browse.RecentLoad;
        Assert.Same(cover, card.Cover);
        Assert.Equal("Orbital", card.Name);
        card.Open.Execute(null);
        var experience = Assert.IsType<ExperienceViewModel>(model.Experience);
        await experience.Pending;
        Assert.Equal("Explore", experience.Description);
        Assert.Contains("Test", experience.Byline);
        Assert.Null(PlayerService.Joined);
        await experience.PlayCommand.ExecuteAsync(null);
        Assert.Equal((456L, (Guid?)null), PlayerService.Joined);
        await experience.ToggleServersCommand.ExecuteAsync(null);
        var row = Assert.Single(experience.Servers);
        await Assert.IsAssignableFrom<IAsyncRelayCommand>(row.Join).ExecuteAsync(null);
        Assert.Equal((456L, (Guid?)instance), PlayerService.Joined);
        Assert.Null(PlayerService.OpenedPlace);
        experience.Pin.Execute(null);
        Assert.Equal(456L, Assert.Single(Store.Load().Tools.Shortcuts).Place);
        experience.Back.Execute(null);
        Assert.False(model.ViewingGame);
    }

    [Fact]
    public async Task UnavailableExperienceStillProvidesRetryAndNoBrowserFallback()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Browse.Catalog.First().Open.Execute(null);
        var experience = Assert.IsType<ExperienceViewModel>(model.Experience);
        await experience.ToggleServersCommand.ExecuteAsync(null);
        Assert.Contains("unavailable", experience.ServerStatus);
        await experience.PlayCommand.ExecuteAsync(null);
        Assert.Null(PlayerService.OpenedPlace);
        Assert.Null(PlayerService.Joined);
        Assert.NotNull(model.Notice);
        model.CloseExperience();
    }
}
