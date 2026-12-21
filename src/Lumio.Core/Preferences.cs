using System.Text.Json;
using System.Text.Json.Serialization;

namespace Lumio.Core;

public enum Texture { Automatic, Low, Medium, High, Maximum }
public enum Renderer { Automatic, Direct3D11, Vulkan }
public enum Antialiasing { Automatic, Off, X2, X4 }
public enum Preset { Balanced, Performance, Quality, Custom }
public enum Appearance { Light, Dark, System }
public enum ColourScheme { Classic, Ocean, Forest, Dune, Iris, Bloom, Mono }
public enum Highlight { Violet, Blue, Teal, Green, Amber, Rose }

public sealed record Graphics(Texture Texture = Texture.Automatic, Renderer Renderer = Renderer.Automatic,
    Antialiasing Antialiasing = Antialiasing.Automatic, bool GraySky = false, bool HideGrass = false)
{
    public bool? MaxQuality { get; init; }
    public Dictionary<string, string>? Flags { get; init; }

    // Presets and deserialized profiles own independent dictionaries with the same values.
    public bool Equals(Graphics? other) => other != null && Texture == other.Texture &&
        Renderer == other.Renderer && Antialiasing == other.Antialiasing && GraySky == other.GraySky &&
        HideGrass == other.HideGrass && MaxQuality == other.MaxQuality && (Flags?.Count ?? 0) == (other.Flags?.Count ?? 0) &&
        (Flags == null || Flags.All(pair => other.Flags?.GetValueOrDefault(pair.Key) == pair.Value));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Texture);
        hash.Add(Renderer);
        hash.Add(Antialiasing);
        hash.Add(GraySky);
        hash.Add(HideGrass);
        hash.Add(MaxQuality);
        if (Flags != null)
            foreach (var pair in Flags.OrderBy(pair => pair.Key, StringComparer.Ordinal)) hash.Add(pair);
        return hash.ToHashCode();
    }

    public Dictionary<string, string> Overrides()
    {
        Dictionary<string, string> values = [];
        if (Texture != Texture.Automatic)
        {
            values["DFFlagTextureQualityOverrideEnabled"] = "True";
            values["DFIntTextureQualityOverride"] = ((int)Texture - 1).ToString();
        }
        if (Renderer != Renderer.Automatic)
        {
            values["FFlagDebugGraphicsPreferD3D11"] = (Renderer == Renderer.Direct3D11).ToString();
            values["FFlagDebugGraphicsPreferVulkan"] = (Renderer == Renderer.Vulkan).ToString();
        }
        if (Antialiasing != Antialiasing.Automatic)
            values["FIntDebugForceMSAASamples"] = Antialiasing switch
            {
                Antialiasing.X4 => "4", Antialiasing.X2 => "2", _ => "0"
            };
        if (GraySky) values["FFlagDebugSkyGray"] = "True";
        if (HideGrass)
        {
            values["FIntFRMMinGrassDistance"] = "0";
            values["FIntFRMMaxGrassDistance"] = "0";
        }
        foreach (var pair in PlayerOptions.Validate(PlayerOptions.Flags, Flags ?? [])) values[pair.Key] = pair.Value;
        return values;
    }
}

public sealed record Profile(string Name, Preset Preset, Graphics Graphics)
{
    public static Profile Create(Preset preset) => new(preset.ToString(), preset, preset switch
    {
        Preset.Performance => new(Texture.Low, Antialiasing: Antialiasing.Off, HideGrass: true)
        {
            MaxQuality = false,
            Flags = new() { ["DFIntDebugFRMQualityLevelOverride"] = "1", ["FIntGrassMovementReducedMotionFactor"] = "100" }
        },
        Preset.Quality => new(Texture.Maximum, Antialiasing: Antialiasing.X4)
        {
            MaxQuality = true,
            Flags = new() { ["DFIntDebugFRMQualityLevelOverride"] = "21", ["DFFlagDisableDPIScale"] = "True" }
        },
        _ => new()
    });
}

public sealed record ActivityEntry(DateTimeOffset Timestamp, string Title, string Detail);

public sealed record Preferences
{
    public Profile[] Profiles { get; init; } = [Profile.Create(Preset.Balanced), Profile.Create(Preset.Performance),
        Profile.Create(Preset.Quality)];
    public Toolkit Tools { get; init; } = new();
    public int Active { get; init; }
    public int SlopMode { get; init; }
    public int GameShortcut { get; init; }
    public int ProfileDefaultsVersion { get; init; } = 2;
    public bool Minimize { get; init; } = true;
    public bool ReducedMotion { get; init; }
    public Appearance Theme { get; init; }
    public ColourScheme Scheme { get; init; }
    public Highlight Highlight { get; init; } = Highlight.Blue;
    public string[] Interests { get; init; } = [];
    public ActivityEntry[] History { get; init; } = [];
    [JsonIgnore] public Profile Current => Profiles[Active];

    public Preferences Log(string title, string detail) => this with
    {
        History = History.Prepend(new(DateTimeOffset.Now, title, detail)).Take(50).ToArray()
    };

    public bool IsValid() => Profiles is { Length: >= 3 } && Active >= 0 && Active < Profiles.Length
        && SlopMode is >= 0 and <= 2 && GameShortcut is >= 0 and <= 3 && Enum.IsDefined(Theme) && Enum.IsDefined(Scheme) && Enum.IsDefined(Highlight)
        && Tools != null && Tools.Valid() && History != null && History.All(x => x != null)
        && Profiles.Select((p, i) => p is { Graphics: { } g } && !string.IsNullOrWhiteSpace(p.Name)
            && p.Preset == (i < 3 ? (Preset)i : Preset.Custom)
            && PlayerOptions.Valid(PlayerOptions.Flags, g.Flags) && Enum.IsDefined(g.Texture) && Enum.IsDefined(g.Renderer) && Enum.IsDefined(g.Antialiasing)).All(x => x);
}

public sealed class PreferenceStore(string directory)
{
    public string Folder { get; } = directory;
    private readonly string _path = Path.Combine(directory, "preferences.json");

    public static string DataDirectory(string local)
    {
        var current = Path.Combine(local, "Lumio");
        var previous = Path.Combine(local, "Astral");
        if (!Directory.Exists(current) && Directory.Exists(previous))
        {
            // Move packs and recovery records together. Keep using the old folder if locked.
            try { Directory.Move(previous, current); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return previous;
            }
        }
        return current;
    }

    private static Preferences UpgradeTitle(Preferences value) =>
        value.Tools.WindowTitle == "Astral"
            ? value with { Tools = value.Tools with { WindowTitle = "Lumio" } }
            : value;

    public Preferences Load()
    {
        if (!File.Exists(_path)) return new();
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(_path));
            var settings = document.RootElement.Deserialize<Preferences>(JsonFile.Options);
            if (settings?.IsValid() == true)
            {
                if (!document.RootElement.TryGetProperty(nameof(Preferences.ProfileDefaultsVersion), out var version))
                {
                    // Only update untouched legacy presets. An explicitly cleared flag stays cleared after saving.
                    foreach (var preset in new[] { Preset.Performance, Preset.Quality })
                    {
                        var current = Profile.Create(preset);
                        var legacy = current with { Graphics = current.Graphics with { Flags = null, MaxQuality = null } };
                        if (settings.Profiles[(int)preset] == legacy) settings.Profiles[(int)preset] = current;
                    }
                }
                if (version.ValueKind == JsonValueKind.Undefined || settings.ProfileDefaultsVersion < 2)
                {
                    foreach (var preset in new[] { Preset.Performance, Preset.Quality })
                    {
                        var previous = settings.Profiles[(int)preset];
                        // Preserve an explicit global preference from an older installation.
                        bool? max = settings.Tools.Globals.ContainsKey("MaxQualityEnabled") ? null : preset == Preset.Quality;
                        settings.Profiles[(int)preset] = previous with { Graphics = previous.Graphics with { MaxQuality = max } };
                    }
                    settings = settings with { ProfileDefaultsVersion = 2 };
                }
                return UpgradeTitle(settings);
            }
        }
        catch (JsonException) { }
        File.Move(_path, _path + $".{Guid.NewGuid():N}.invalid");
        throw new InvalidDataException("Lumio saved a copy of the unreadable preferences and loaded defaults.");
    }

    public static void Export(string path, Preferences preferences) =>
        JsonFile.Write(path, preferences with
        {
            History = [], Interests = [], Tools = preferences.Tools with { Packs = [], Seconds = 0, DailySeconds = [] }
        });

    public static Preferences Import(string path, Preferences current)
    {
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Backup exceeds 1 MB.");
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("Profiles", out _))
            throw new InvalidDataException("Select a Lumio preferences backup.");
        var backup = JsonSerializer.Deserialize<Preferences>(json, JsonFile.Options);
        if (backup?.IsValid() != true) throw new InvalidDataException("Invalid Lumio preferences.");
        backup = UpgradeTitle(backup);
        return backup with
        {
            History = current.History, Interests = current.Interests,
            Tools = backup.Tools with
            {
                Seconds = current.Tools.Seconds, DailySeconds = current.Tools.DailySeconds,
                Packs = current.Tools.Packs,
                PlayerBuild = current.Tools.PlayerBuild, StudioBuild = current.Tools.StudioBuild
            }
        };
    }

    public void Save(Preferences preferences) => JsonFile.Write(_path, preferences);
}

internal static class JsonFile
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true, Converters = { new JsonStringEnumConverter() }
    };

    internal static void Write<T>(string path, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
            File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
