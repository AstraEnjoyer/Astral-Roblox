using System.Text.Json;
using System.Text.Json.Nodes;
using Lumio.Core;
using Lumio.Desktop.ViewModels;

namespace Lumio.Tests;

public class CoreTests : Fixture
{
    [Theory]
    [InlineData(Destination.Repository, "https://github.com/AstraEnjoyer/Lumio-For-Roblox")]
    [InlineData(Destination.Releases, "https://github.com/AstraEnjoyer/Lumio-For-Roblox/releases/latest")]
    public void GitHubLinksUseLumio(Destination destination, string expected) =>
        Assert.Equal(expected, Bootstrapper.DestinationUrl(destination));

    private string Build => Path.Combine(Root, "version-1234");
    private string Target => Path.Combine(Build, "ClientSettings", "ClientAppSettings.json");
    private JsonObject Read() => JsonNode.Parse(File.ReadAllText(Target))!.AsObject();

    private void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Target)!);
        File.WriteAllText(Target, json);
    }

    [Theory]
    [InlineData("Astral", "Lumio")]
    [InlineData("Custom title", "Custom title")]
    public void RebrandKeepsSettingsRecoveryDataAndCustomTitles(string title, string expected)
    {
        var old = Path.Combine(Root, "Astral");
        var settings = new Preferences { Active = 2, Tools = new() { Seconds = 120, WindowTitle = title } };
        new PreferenceStore(old).Save(settings);
        var path = Path.Combine(old, "preferences.json");
        var json = JsonNode.Parse(File.ReadAllText(path))!;
        json["Artwork"] = true;
        json["Tools"]!["UseWallpaper"] = true;
        File.WriteAllText(path, json.ToJsonString());
        Directory.CreateDirectory(Path.Combine(old, "asset-backups"));
        File.WriteAllText(Path.Combine(old, "asset-backups", "original.bak"), "original");
        var current = PreferenceStore.DataDirectory(Root);
        Assert.Equal(Path.Combine(Root, "Lumio"), current);
        Assert.Equal("original", File.ReadAllText(Path.Combine(current, "asset-backups", "original.bak")));
        var restored = new PreferenceStore(current).Load();
        Assert.Equal(2, restored.Active);
        Assert.Equal(120, restored.Tools.Seconds);
        Assert.Equal(expected, restored.Tools.WindowTitle);
        Assert.Equal(expected, PreferenceStore.Import(Path.Combine(current, "preferences.json"), restored).Tools.WindowTitle);
        new PreferenceStore(old).Save(new Preferences());
        Assert.Equal(120, new PreferenceStore(PreferenceStore.DataDirectory(Root)).Load().Tools.Seconds);
    }

    [Fact]
    public void PresetsUpgradeUntouchedProfilesAndRespectLaterOptOut()
    {
        var settings = new Preferences();
        var key = "DFIntDebugFRMQualityLevelOverride";
        settings.Profiles[1] = settings.Profiles[1] with { Graphics = settings.Profiles[1].Graphics with { Flags = null, MaxQuality = null } };
        settings.Profiles[2] = settings.Profiles[2] with { Graphics = new Graphics(Texture.Medium) };
        Store.Save(settings);
        var file = Path.Combine(Root, "preferences.json");
        var old = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        old.Remove("ProfileDefaultsVersion");
        File.WriteAllText(file, old.ToJsonString());
        var upgraded = Store.Load();
        Assert.Equal("1", upgraded.Profiles[1].Graphics.Overrides()[key]);
        Assert.Equal(Texture.Medium, upgraded.Profiles[2].Graphics.Texture);
        Assert.True(upgraded.Profiles[2].Graphics.MaxQuality);
        Assert.False(upgraded.Profiles[1].Graphics.MaxQuality);
        Store.Save(settings);
        Assert.False(Store.Load().Profiles[1].Graphics.Overrides().ContainsKey(key));
        Assert.Equal("21", Profile.Create(Preset.Quality).Graphics.Overrides()[key]);
    }

    [Fact]
    public void DefaultsDoNotTouchAnUnmanagedInstallation()
    {
        new ClientSettings(Root).Apply(Build, new());
        Assert.False(File.Exists(Target));
    }

    [Fact]
    public void SwitchingProfilesRoundTripsUnrelatedAndPreexistingValues()
    {
        const string original = """{"DFIntTextureQualityOverride":2,"FIntDebugForceMSAASamples":null,"other":[1,2]}""";
        Write(original);
        var settings = new ClientSettings(Root);
        settings.Apply(Build, Profile.Create(Preset.Performance).Graphics);
        Assert.Equal("0", Read()["FIntFRMMaxGrassDistance"]!.GetValue<string>());
        settings.Apply(Build, Profile.Create(Preset.Quality).Graphics);
        Assert.False(Read().ContainsKey("FIntFRMMaxGrassDistance"));
        Assert.Equal("3", Read()["DFIntTextureQualityOverride"]!.GetValue<string>());
        new ClientSettings(Root).Apply(Build, new());
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(original), Read()));
    }

    [Fact]
    public void ExternalChangesSurviveRestore()
    {
        var settings = new ClientSettings(Root);
        settings.Apply(Build, new(GraySky: true));
        Write("""{"FFlagDebugSkyGray":"False","newValue":123}""");
        settings.Apply(Build, new());
        Assert.Equal("False", Read()["FFlagDebugSkyGray"]!.GetValue<string>());
        Assert.Equal(123, Read()["newValue"]!.GetValue<int>());
    }

    [Fact]
    public void InvalidRobloxJsonIsNeverReplaced()
    {
        Write("bad json");
        Assert.ThrowsAny<JsonException>(() => new ClientSettings(Root).Apply(Build, new(Texture.Low)));
        Assert.Equal("bad json", File.ReadAllText(Target));
    }

    [Fact]
    public void DetectionSkipsNonPlayerDirectoriesAndSelectsLatestExecutable()
    {
        Directory.CreateDirectory(Build);
        Assert.Null(Player.Find(Root));
        var old = Path.Combine(Root, "version-old");
        Directory.CreateDirectory(old);
        File.WriteAllText(new Player(old).Executable, "");
        File.SetLastWriteTimeUtc(new Player(old).Executable, DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(new Player(Build).Executable, "");
        Assert.Equal(Build, Player.Find(Root)?.Directory);
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("{\"Active\":-1}")]
    [InlineData("{\"Profiles\":[null,null,null]}")]
    public void InvalidPreferencesAreQuarantined(string json)
    {
        File.WriteAllText(Path.Combine(Root, "preferences.json"), json);
        Assert.Throws<InvalidDataException>(() => Store.Load());
        Assert.Single(Directory.GetFiles(Root, "*.invalid"));
        Assert.Equal(Preset.Balanced, Store.Load().Current.Preset);
    }

    [Fact]
    public void CustomProfilesAreIndependentAndSurviveReload()
    {
        var model = new MainViewModel(Store, PlayerService);
        model.Choices[1].Select.Execute(null);
        model.NewName = "  My profile  ";
        model.CreateProfileCommand.Execute(null);
        model.TextureIndex = (int)Texture.High;
        model.ThemeIndex = (int)Appearance.Dark;
        var reloaded = new MainViewModel(Store, PlayerService);
        Assert.Equal(1, reloaded.ThemeIndex);
        Assert.Equal("My profile", reloaded.ActiveName);
        Assert.Equal((int)Texture.High, reloaded.TextureIndex);
        reloaded.NewName = "my PROFILE";
        reloaded.CreateProfileCommand.Execute(null);
        Assert.Equal(4, reloaded.Choices.Length);
        reloaded.DeleteProfileCommand.Execute(null);
        Assert.Equal(3, reloaded.Choices.Length);
        reloaded.Choices[1].Select.Execute(null);
        Assert.Equal((int)Texture.Low, reloaded.TextureIndex);
    }

    [Fact]
    public async Task MissingPlayerRunsSetupThenRefreshesBeforeLaunching()
    {
        PlayerService.SupportsPlayer = true;
        var model = new MainViewModel(Store, PlayerService);
        var minimized = false;
        model.MinimizeRequested += () => minimized = true;
        await model.LaunchCommand.ExecuteAsync(null);
        Assert.True(model.Installed);
        Assert.Null(PlayerService.Launched);
        Assert.False(minimized);
        await model.CheckVersionCommand.ExecuteAsync(null);
        Assert.Equal("Up to date", model.PlayerStatus);
        model.Choices[2].Select.Execute(null);
        await model.LaunchCommand.ExecuteAsync(null);
        Assert.True(minimized);
        Assert.Equal(Texture.Maximum, PlayerService.Launched?.Texture);
        Assert.Equal("Started Roblox Player", Store.Load().History[0].Title);
    }

    [Fact]
    public async Task FailedInstallerNeverLaunchesPlayer()
    {
        PlayerService.SupportsPlayer = PlayerService.Fail = true;
        var model = new MainViewModel(Store, PlayerService);
        await model.LaunchCommand.ExecuteAsync(null);
        Assert.Contains("Untrusted installer", model.Notice);
        Assert.False(model.Busy);
        Assert.Null(PlayerService.Launched);
    }

    [Fact]
    public async Task LaunchFailureDoesNotMinimizeOrReportSuccess()
    {
        PlayerService.Installation = new(Build);
        PlayerService.SupportsPlayer = PlayerService.Fail = true;
        var model = new MainViewModel(Store, PlayerService);
        var minimized = false;
        model.MinimizeRequested += () => minimized = true;
        await model.LaunchCommand.ExecuteAsync(null);
        Assert.False(minimized);
        Assert.Equal("Launch failed", model.History[0].Title);
        Assert.False(model.Busy);
    }
}
