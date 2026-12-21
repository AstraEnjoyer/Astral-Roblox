using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Lumio.Core;
using Lumio.Desktop.Services;
using Lumio.Desktop.ViewModels;

namespace Lumio.Tests;

public class ToolkitTests : Fixture
{
    [Fact]
    public void DirectJoinsPassOneArgumentToTheSelectedPlayerWithoutShellAssociation()
    {
        var player = new Player(Path.Combine(Root, "Roblox Versions", "version-selected"));
        const long place = 123456789012345;
        var server = Guid.Parse("692aea8a-78b6-4db6-9ca6-d401957812cc");
        const string link = "roblox://experiences/start?placeId=123456789012345";
        foreach (var (info, argument) in new[]
        {
            (player.AppStart(), "--app"),
            (player.JoinStart(place, null), link),
            (player.JoinStart(place, server), link + "&gameInstanceId=" + server)
        })
        {
            Assert.False(info.UseShellExecute);
            Assert.Equal(player.Executable, info.FileName);
            Assert.Equal(player.Directory, info.WorkingDirectory);
            Assert.Equal(argument, Assert.Single(info.ArgumentList));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => player.JoinStart(0, null));
        var bootstrapper = new Bootstrapper(new ClientSettings(Root));
        Assert.Throws<InvalidOperationException>(() => bootstrapper.Join(player, place, server));
    }

    private const string Sky = "FFlagDebugSkyGray";
    private string XmlPath => Path.Combine(Root, GlobalSettings.Filename);

    [Fact]
    public void ProfileQualityOverridesAndRestoresGlobalWithoutTouchingTheFpsCap()
    {
        var service = new GlobalSettings(Root);
        service.Apply(Root, [], true);
        File.WriteAllText(XmlPath, """
        <roblox><Item class="UserGameSettings"><Properties>
          <int name="FramerateCap">60</int><bool name="MaxQualityEnabled">false</bool>
        </Properties></Item></roblox>
        """);
        Dictionary<string, string> globals = new() { ["FramerateCap"] = "144", ["MaxQualityEnabled"] = "True" };
        service.Apply(Root, globals, Profile.Create(Preset.Performance).Graphics.MaxQuality);
        Assert.Equal("False", GlobalSettings.Read(XmlPath)["MaxQualityEnabled"]);
        service.Apply(Root, globals, Profile.Create(Preset.Balanced).Graphics.MaxQuality);
        Assert.Equal("True", GlobalSettings.Read(XmlPath)["MaxQualityEnabled"]);
        service.Apply(Root, new() { ["FramerateCap"] = "144" }, Profile.Create(Preset.Quality).Graphics.MaxQuality);
        Assert.Equal("144", GlobalSettings.Read(XmlPath)["FramerateCap"]);
        Assert.Equal("True", GlobalSettings.Read(XmlPath)["MaxQualityEnabled"]);
        service.Apply(Root, []);
        Assert.Equal("False", GlobalSettings.Read(XmlPath)["MaxQualityEnabled"]);
        Assert.Equal("60", GlobalSettings.Read(XmlPath)["FramerateCap"]);
    }

    [Fact]
    public void OnlyPinnedFlagsReachProfilesOrFiles()
    {
        Assert.Equal(18, PlayerOptions.Flags.Select(s => s.Name).Distinct().Count());
        foreach (var spec in PlayerOptions.Flags.Concat(PlayerOptions.Globals)) Assert.Equal(spec.Default, spec.Normalize(spec.Default));
        var path = Path.Combine(Root, "flags.json");
        File.WriteAllText(path, """{"FFlagDebugSkyGray":true,"DFIntTextureQualityOverride":3}""");
        var data = PlayerOptions.Import(PlayerOptions.Flags, path);
        Assert.Equal("True", data[Sky]);
        Assert.Equal("3", data["DFIntTextureQualityOverride"]);
        File.WriteAllText(path, """{"FFlagDebugSkyGray":true,"DFIntTaskSchedulerTargetFps":240}""");
        Assert.Throws<InvalidDataException>(() => PlayerOptions.Import(PlayerOptions.Flags, path));
        File.WriteAllText(path, """{"FFlagDebugSkyGray":true,"FFlagDebugSkyGray":false}""");
        Assert.ThrowsAny<JsonException>(() => PlayerOptions.Import(PlayerOptions.Flags, path));
        foreach (var (key, value) in new[] { (Sky.ToLowerInvariant(), "true"), (Sky, "1"), ("DFIntTextureQualityOverride", "4"),
            ("FIntDebugForceMSAASamples", "3"), ("DFIntDebugFRMQualityLevelOverride", "5.5") })
        {
            var bad = new Graphics { Flags = new() { [key] = value } };
            Assert.Throws<InvalidDataException>(() => new ClientSettings(Root).Apply(Path.Combine(Root, "version-fake"), bad));
        }
        Assert.False(Directory.Exists(Path.Combine(Root, "overrides")));
    }

    [Fact]
    public void GlobalSettingsRoundTripPreservesOtherFieldsAndExternalEdits()
    {
        File.WriteAllText(XmlPath, """
        <roblox><Item class="UserGameSettings"><Properties>
          <int name="FramerateCap">60</int><bool name="Fullscreen">false</bool>
          <Vector2 name="MouseSensitivityThirdPerson"><X>1</X><Y>2</Y></Vector2>
          <string name="Other">leave alone</string>
        </Properties></Item></roblox>
        """);
        var service = new GlobalSettings(Root);
        service.Apply(Root, new() { ["FramerateCap"] = "240", ["Fullscreen"] = "true", ["MouseSensitivityThirdPerson.Y"] = "0.35" });
        var after = GlobalSettings.Read(XmlPath);
        Assert.Equal("240", after["FramerateCap"]);
        Assert.Equal("0.35", after["MouseSensitivityThirdPerson.Y"]);
        Assert.Equal("1", after["MouseSensitivityThirdPerson.X"]);
        var doc = XDocument.Load(XmlPath);
        doc.Descendants("int").Single().Value = "120";
        doc.Save(XmlPath);
        service.Apply(Root, []);
        var result = GlobalSettings.Read(XmlPath);
        Assert.Equal("120", result["FramerateCap"]);
        Assert.Equal("False", result["Fullscreen"]);
        Assert.Equal("2", result["MouseSensitivityThirdPerson.Y"]);
        Assert.Contains("leave alone", File.ReadAllText(XmlPath));
    }

    [Fact]
    public void GlobalSettingsFailClosedForMalformedOrMissingProperties()
    {
        var globals = new GlobalSettings(Root);
        var values = new Dictionary<string, string> { ["FramerateCap"] = "120", ["Fullscreen"] = "true" };
        Assert.Throws<InvalidDataException>(() => globals.Apply(Root, values));
        const string source = """<roblox><Item class="UserGameSettings"><Properties><int name="FramerateCap">60</int></Properties></Item></roblox>""";
        File.WriteAllText(XmlPath, source);
        Assert.Throws<InvalidDataException>(() => globals.Apply(Root, values));
        Assert.Equal(source, File.ReadAllText(XmlPath));
        File.WriteAllText(XmlPath, "<!DOCTYPE roblox []>" + source);
        Assert.Throws<System.Xml.XmlException>(() => globals.Apply(Root, values));
    }

    [Fact]
    public void ProfileOverridesAreIsolatedAndBasicGraphicsTakesBackOnlyChangedKeys()
    {
        var vm = new MainViewModel(Store, PlayerService);
        vm.Page = Section.FastFlags;
        var rows = vm.Groups.SelectMany(g => g.Rows).ToArray();
        Assert.Equal(18, rows.Length);
        rows.Single(r => r.Spec.Name == Sky).Enabled = true;
        rows.Single(r => r.Spec.Name == "DFFlagDisableDPIScale").Enabled = true;
        Assert.Equal(2, Store.Load().Current.Graphics.Overrides().Count);
        vm.Page = Section.Graphics;
        vm.GraySky = true;
        vm.GraySky = false;
        var data = Store.Load();
        Assert.Equal(Profile.Create(Preset.Performance).Graphics.Overrides(), data.Profiles[1].Graphics.Overrides());
        Assert.False(data.Current.Graphics.Overrides().ContainsKey(Sky));
        Assert.Equal("True", data.Current.Graphics.Overrides()["DFFlagDisableDPIScale"]);
    }

    [Theory]
    [InlineData("../a.png")]
    [InlineData("content/textures/../../ClientSettings/ClientAppSettings.json")]
    [InlineData("content/textures/file.exe")]
    [InlineData("content/textures/file:other.png")]
    [InlineData("C:/content/fonts/x.ttf")]
    [InlineData("content/textures/.. /file.png")]
    public void RejectsUnsafeZipContents(string path)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        using (var entry = zip.CreateEntry(path).Open()) entry.Write(CursorArt.Render(0, "#ffffff", "#555555"));
        memory.Position = 0;
        Assert.Throws<InvalidDataException>(() => AssetLibrary.ReadPack(memory));
    }

    [Fact]
    public void GeneratedPacksHonourTargetsAndOrderAndRestoreOnlyOwnedFiles()
    {
        var library = new AssetLibrary(Root);
        var build = Path.Combine(Root, "version-sample");
        var path = Path.Combine(build, AssetLibrary.Lock);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "original");
        var red = CursorArt.Render(2, "#ff0000", "#000000");
        var blue = CursorArt.Render(3, "#0000ff", "#ffffff");
        var a = library.Save("red", new() { [AssetLibrary.Lock] = red });
        var b = library.Save("blue", new() { [AssetLibrary.Lock] = blue });
        library.Apply(build, [a, b], ModTarget.Studio);
        Assert.Equal("original", File.ReadAllText(path));
        library.Apply(build, [a, b], ModTarget.Player);
        Assert.Equal(blue, File.ReadAllBytes(path));
        library.Apply(build, [a, b with { Enabled = false }], ModTarget.Player);
        Assert.Equal(red, File.ReadAllBytes(path));
        library.Apply(build, [], ModTarget.Player);
        Assert.Equal("original", File.ReadAllText(path));
        library.Apply(build, [a], ModTarget.Player);
        File.WriteAllText(path, "external edit");
        library.Apply(build, [], ModTarget.Player);
        Assert.Equal("external edit", File.ReadAllText(path));
        Assert.Throws<InvalidDataException>(() => library.Save("bad", new() { [AssetLibrary.Arrow] = "MZ"u8.ToArray() }));
    }

    [Fact]
    public async Task QuickPlayPinsAndBackupsPersistWithoutExportingHistory()
    {
        var vm = new MainViewModel(Store, PlayerService) { Page = Section.QuickPlay, GameQuery = "2753915549" };
        await vm.FindGamesCommand.ExecuteAsync(null);
        var row = Assert.Single(vm.Matches);
        row.Pin.Execute(null);
        row.Play.Execute(null);
        Assert.Equal(2753915549L, PlayerService.OpenedPlace);
        var data = Store.Load();
        Assert.Single(data.Tools.Shortcuts);
        var path = Path.Combine(Root, "backup.json");
        await vm.BackupFile(path, false);
        Assert.DoesNotContain("Adventure", File.ReadAllText(path));
        vm.Shortcuts.Single().Pin.Execute(null);
        Assert.Empty(Store.Load().Tools.Shortcuts);
        await vm.BackupFile(path, true);
        Assert.Single(Store.Load().Tools.Shortcuts);
        OnlineTools.SaveShortcut(row.Place.Place, path + ".url");
        Assert.Contains("https://www.roblox.com/games/2753915549", File.ReadAllText(path + ".url"));
    }

    [Fact]
    public async Task ServerBrowserFiltersFullAndOrdersByReportedPing()
    {
        var mock = new HttpClient(new Response("""
        {"nextPageCursor":"abc","data":[
          {"id":"692aea8a-78b6-4db6-9ca6-d401957812aa","playing":3,"maxPlayers":8,"ping":135},
          {"id":"692aea8a-78b6-4db6-9ca6-d401957812bb","playing":8,"maxPlayers":8,"ping":30},
          {"id":"692aea8a-78b6-4db6-9ca6-d401957812cc","playing":4,"maxPlayers":8,"ping":58}]}
        """));
        var page = await new OnlineTools(mock).ServersAsync(42, "next");
        Assert.Equal(2, page.Data.Length);
        Assert.Equal(58, page.Data[0].Ping);
        Assert.Equal("abc", page.NextPageCursor);
        Assert.Equal("roblox://experiences/start?placeId=42&gameInstanceId=692aea8a-78b6-4db6-9ca6-d401957812cc",
            OnlineTools.Join(42, page.Data[0].Id));
        Assert.Throws<ArgumentOutOfRangeException>(() => OnlineTools.Join(-2));
    }

    [Fact]
    public async Task LaunchConfirmationNeverStartsPlayerUntilApproved()
    {
        PlayerService.Installation = new Player("version-test");
        PlayerService.SupportsPlayer = true;
        var vm = new MainViewModel(Store, PlayerService) { ConfirmLaunch = true };
        await vm.LaunchCommand.ExecuteAsync(null);
        Assert.True(vm.AwaitingLaunch);
        Assert.Null(PlayerService.Launched);
        vm.CancelLaunchCommand.Execute(null);
        Assert.False(vm.AwaitingLaunch);
        Assert.Null(PlayerService.Launched);
        await vm.LaunchCommand.ExecuteAsync(null);
        await vm.ApproveLaunchCommand.ExecuteAsync(null);
        Assert.False(vm.AwaitingLaunch);
        Assert.NotNull(PlayerService.Launched);
    }

    [Fact]
    public async Task FilteredMigrationOnlyKeepsAllowedValidValuesAndLeavesSourceUntouched()
    {
        const string json = """{"FFlagDebugSkyGray":true,"DFIntTaskSchedulerTargetFps":240,"DFIntTextureQualityOverride":99}""";
        var source = Path.Combine(Root, "existing.json");
        File.WriteAllText(source, json);
        var vm = new MainViewModel(Store, PlayerService) { Page = Section.FastFlags };
        await vm.CleanImport(source);
        Assert.Equal("True", Assert.Single(Store.Load().Current.Graphics.Overrides()).Value);
        Assert.Contains("Skipped 2", vm.Notice);
        Assert.Equal(json, File.ReadAllText(source));
        vm.ShiftMode = 2;
        vm.Page = Section.GlobalSettings;
        var rows = vm.Groups.SelectMany(g => g.Rows).ToArray();
        Assert.Equal(26, rows.Length);
        Assert.Equal(1, rows.Single(r => r.Spec.Name == "ControlMode").Number);
        var fps = rows.Single(r => r.Spec.Name == "FramerateCap");
        fps.Enabled = true;
        fps.Number = -1;
        Assert.Equal("-1", Store.Load().Tools.Globals["FramerateCap"]);
        fps.Number = 0;
        Assert.Equal("-1", Store.Load().Tools.Globals["FramerateCap"]);
    }

    [Fact]
    public void RejoinReadsLatestInstanceOnlyAndAcceptsPublicPlaceUrls()
    {
        var log = Path.Combine(Root, "Player-test.log");
        var server = Guid.NewGuid();
        File.WriteAllText(log, $"Joining game 'older' place 5\nJoining game '{server}' place 7");
        Assert.Equal((7L, server), PlayHistory.LastServer(Root));
        Assert.Equal([7L, 5L], PlayHistory.Read(Root));
        File.AppendAllText(log, "\nJoining game 'malformed' place 9");
        Assert.Equal(Guid.Empty, PlayHistory.LastServer(Root).Server);
        Assert.True(OnlineTools.TryPlace("https://www.roblox.com/games/123/Title?ref=sample", out var id));
        Assert.Equal(123, id);
        Assert.False(OnlineTools.TryPlace("https://www.roblox.com.example.org/games/123", out _));
        Assert.False(OnlineTools.TryPlace("https://example.org/123", out _));
    }

    [Fact]
    public void PacksPreflightAllFilesBeforeReplacingAnything()
    {
        var lib = new AssetLibrary(Root);
        var build = Path.Combine(Root, "version-demo");
        var path = Path.Combine(build, AssetLibrary.Lock);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "baseline");
        var image = CursorArt.Render(2, "#112233", "#eeff22");
        var pack = lib.Save("test", new() { [AssetLibrary.Lock] = image, [AssetLibrary.Arrow] = image });
        Assert.Throws<InvalidDataException>(() => lib.Apply(build, [pack], ModTarget.Player));
        Assert.Equal("baseline", File.ReadAllText(path));
        var wheel = CursorArt.Tint(image, "#aa2233", "#aa2233");
        Assert.False(image.SequenceEqual(wheel));
        var actual = lib.Save("first", new() { [AssetLibrary.Lock] = wheel });
        lib.Apply(build, [actual], ModTarget.Player);
        File.Delete(path);
        lib.Apply(build, [], ModTarget.Player);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task CommunityPackRequiresApprovedHostAndExactChecksum()
    {
        var client = new OnlineTools(new HttpClient(new Response("fake")));
        var lib = new AssetLibrary(Root);
        var pack = new CommunityPack("pack", "author", "description", "https://example.org/pack.zip", new string('F', 64));
        await Assert.ThrowsAsync<InvalidDataException>(() => client.DownloadAsync(pack, lib));
        var failure = await Assert.ThrowsAsync<InvalidDataException>(() =>
            client.DownloadAsync(pack with { Download = "https://cdn.froststrap.xyz/Download/test.zip" }, lib));
        Assert.Contains("checksum", failure.Message);
        Assert.False(Directory.Exists(lib.Folder));
    }

    private sealed class Response(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
    }
}
