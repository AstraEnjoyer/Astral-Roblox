using System.Net;
using Astral.Core;
using Astral.Desktop.Services;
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

    [Fact]
    public async Task PublicAvatarAndInventoryUseOnlyRecognisedAssets()
    {
        using var http = new HttpClient(new Responses(uri => uri.AbsolutePath switch
        {
            "/v1/usernames/users" => """{"data":[{"id":4}]}""",
            "/v1/users/avatar-3d" => """{"state":"Completed","imageUrl":"https://t1.rbxcdn.com/scene"}""",
            "/scene" => """{"obj":"https://t1.rbxcdn.com/model","mtl":"https://t1.rbxcdn.com/materials"}""",
            "/model" => "v 0 0 0\nv 1 0 0\nv 0 1 0\nusemtl hat\nf 1 2 3",
            "/materials" => "newmtl hat\nKd 1 0 0",
            "/v2/users/4/inventory/8" => """{"data":[{"assetId":15,"name":"Star"}],"nextPageCursor":"next"}""",
            "/v1/search/items/details" => """{"data":[{"id":4,"itemType":"Bundle"},{"id":5,"name":"Cap"}]}""",
            _ => throw new Xunit.Sdk.XunitException(uri.AbsoluteUri)
        }));
        var api = new AvatarApi(http);
        using var model = new AvatarViewModel(api) { Username = "Example" };
        await model.LoadCommand.ExecuteAsync(null);
        Assert.Equal("hat", Assert.Single(model.Parts));
        Assert.Contains(model.Mesh.Render(48, 0, 0, 1, model.Edits), p => p != 0);
        model.HidePartCommand.Execute(null);
        Assert.All(model.Mesh.Render(48, 0, 0, 1, model.Edits), p => Assert.Equal(0, p));
        var inventory = await api.ItemsAsync(4, 8, "", null, default);
        Assert.Equal(15L, Assert.Single(inventory.Items).Id);
        Assert.Equal("next", inventory.Next);
        Assert.Equal("Cap", Assert.Single((await api.ItemsAsync(0, -1, "cap", null, default)).Items).Name);
        Assert.Throws<InvalidDataException>(() => AvatarMesh.Parse(new("f 1 2 3", "", [])));
    }

    [Fact]
    public async Task RejectUntrustedScene()
    {
        using var http = new HttpClient(new Responses(_ =>
            """{"state":"Completed","imageUrl":"https://rbxcdn.com.example.com/scene"}"""));
        await Assert.ThrowsAsync<InvalidDataException>(() => new AvatarApi(http).AvatarAsync(4, default));
    }
}
