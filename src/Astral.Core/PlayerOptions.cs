using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace Astral.Core;

/// <summary>The same constraints drive editing, importing, persistence and writing to the client.</summary>
public sealed record OptionSpec(string Group, string Name, string Label, string Type = "bool",
    decimal Min = 0, decimal Max = 1, decimal Initial = 1, decimal Step = 1)
{
    public bool Boolean => Type == "bool";
    public string Key => Name.Split('.')[0];
    public string Default => Boolean ? "True" : Initial.ToString(CultureInfo.InvariantCulture);

    public string Normalize(string value)
    {
        if (Boolean && bool.TryParse(value, out var b)) return b.ToString();
        if (!Boolean && decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var d) && d >= Min && d <= Max &&
            (Step < 1 || d == decimal.Truncate(d)) &&
            (Name != "FramerateCap" || d != 0) &&
            (Name != "FIntDebugForceMSAASamples" || d is 0 or 1 or 2 or 4 or 8))
            return d.ToString("G29", CultureInfo.InvariantCulture);
        throw new InvalidDataException($"Invalid value for {Name}.");
    }
}

public static class PlayerOptions
{
    // Pinned. A remote configuration or a mod must never be able to extend this list.
    public static readonly IReadOnlyList<OptionSpec> Flags = Array.AsReadOnly<OptionSpec>([
        new("Rendering", "DFFlagDisableDPIScale", "Preserve native resolution"),
        new("Rendering", "FFlagHandleAltEnterFullscreenManually", "Handle Alt + Enter manually"),
        new("Rendering", "FFlagDebugGraphicsPreferD3D11", "Prefer Direct3D 11"),
        new("Rendering", "FFlagDebugGraphicsPreferOpenGL", "Prefer OpenGL"),
        new("Rendering", "FFlagDebugGraphicsPreferVulkan", "Prefer Vulkan"),
        new("Quality", "DFIntDebugFRMQualityLevelOverride", "Graphics quality", "int", 1, 21, 10),
        new("Quality", "FIntDebugForceMSAASamples", "MSAA samples · 0, 1, 2, 4 or 8", "int", 0, 8, 4),
        new("Quality", "DFFlagTextureQualityOverrideEnabled", "Override texture quality"),
        new("Quality", "DFIntTextureQualityOverride", "Texture quality", "int", 0, 3, 3),
        new("Environment", "DFFlagDebugPauseVoxelizer", "Pause lighting voxelizer"),
        new("Environment", "FFlagDebugSkyGray", "Gray sky"),
        new("Environment", "FIntFRMMinGrassDistance", "Minimum grass distance", "int", 0, 100000, 0),
        new("Environment", "FIntFRMMaxGrassDistance", "Maximum grass distance", "int", 0, 100000, 0),
        new("Environment", "FIntGrassMovementReducedMotionFactor", "Grass motion reduction", "int", 0, 100, 100),
        ..new[] { "", "L12", "L23", "L34" }.Select((suffix, i) =>
            new OptionSpec("Geometry", "DFIntCSGLevelOfDetailSwitchingDistance" + suffix,
                $"Level of detail · distance {i + 1}", "int", 0, 100000, 100))
    ]);

    public static readonly IReadOnlyList<OptionSpec> Globals = Array.AsReadOnly<OptionSpec>([
        new("Graphics", "FramerateCap", "FPS limit", "int", -1, 1000, 144),
        new("Graphics", "SavedQualityLevel", "Quality level · 0 for automatic", "token", 0, 10, 0),
        new("Graphics", "Fullscreen", "Fullscreen"),
        new("Graphics", "MaxQualityEnabled", "Maximum quality"),
        new("Graphics", "VignetteEnabled", "Vignette"),
        new("Graphics", "VignetteEnabledCustomOption", "Custom vignette option"),
        new("Audio", "MasterVolume", "Player volume", "float", 0, 1, 1, .05m),
        new("Audio", "MasterVolumeStudio", "Studio volume", "float", 0, 1, 1, .05m),
        new("Audio", "PartyVoiceVolume", "Party volume", "float", 0, 1, 1, .05m),
        new("Audio", "VoiceChatVolume", "Voice volume", "float", 0, 1, 1, .05m),
        new("Input", "ControlMode", "Shift Lock · 1 to enable", "token"),
        new("Input", "MouseSensitivity", "Mouse sensitivity", "float", .001m, 100, 1, .05m),
        ..new[] { "First", "Third" }.SelectMany(view => new[] { "X", "Y" }.Select(axis =>
            new OptionSpec("Input", $"MouseSensitivity{view}Person.{axis}", $"{view} person · {axis} sensitivity",
                "Vector2", .001m, 100, 1, .05m))),
        new("Input", "CameraYInverted", "Invert camera Y axis"),
        new("Input", "HapticStrength", "Haptic strength", "float", 0, 1, 1, .05m),
        new("Accessibility", "PreferredTransparency", "Transparency", "float", 0, 1, 1, .05m),
        new("Accessibility", "ReducedMotion", "Reduce motion in Roblox"),
        new("Accessibility", "PreferredTextSize", "Text size", "token", 1, 4),
        new("Interface", "PeoplePageLayout", "Player list layout", "token"),
        new("Interface", "PerformanceStatsVisible", "Performance statistics"),
        new("Interface", "ChatTranslationEnabled", "Chat translation"),
        new("Interface", "ChatTranslationFTUXShown", "Skip translation introduction"),
        new("Interface", "VREnabled", "Virtual reality")
    ]);

    public static Dictionary<string, string> Validate(IReadOnlyList<OptionSpec> schema,
        IEnumerable<KeyValuePair<string, string>> input)
    {
        Dictionary<string, string> result = [];
        foreach (var (key, value) in input)
        {
            var spec = schema.FirstOrDefault(s => s.Name == key)
                ?? throw new InvalidDataException($"Unsupported setting {key}. Nothing was imported.");
            if (!result.TryAdd(key, spec.Normalize(value))) throw new InvalidDataException($"Duplicate setting {key}.");
        }
        return result;
    }

    public static Dictionary<string, string> Import(IReadOnlyList<OptionSpec> schema, string path)
    {
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Settings file exceeds 1 MB.");
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a settings object.");
        return Validate(schema, doc.RootElement.EnumerateObject().Select(x => KeyValuePair.Create(x.Name, x.Value.ToString())));
    }

    // An explicit migration operation. The source file is never modified.
    public static (Dictionary<string, string> Values, int Skipped) CleanFlags(string path)
    {
        if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Settings file exceeds 1 MB.");
        using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { AllowDuplicateProperties = false });
        if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a flag object.");
        Dictionary<string, string> clean = [];
        var skipped = 0;
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            var spec = Flags.FirstOrDefault(s => s.Name == property.Name);
            if (spec == null) { skipped++; continue; }
            try { clean.Add(spec.Name, spec.Normalize(property.Value.ToString())); }
            catch (InvalidDataException) { skipped++; }
        }
        if (clean.Count == 0) throw new InvalidDataException("No compatible flags found. Your profile is unchanged.");
        return (clean, skipped);
    }

    public static bool Valid(IReadOnlyList<OptionSpec> schema, Dictionary<string, string>? values)
    {
        try { Validate(schema, values ?? []); return true; }
        catch (InvalidDataException) { return false; }
    }
}

/// <summary>Change only opted-in scalar values. Never replace the user's file with a stock template.</summary>
public sealed class GlobalSettings(string dataDirectory)
{
    public const string Filename = "GlobalBasicSettings_13.xml";
    private sealed record Entry(string Original, string Written, string? Prior = null);

    private static XElement? Field(XDocument doc, OptionSpec spec)
    {
        var props = doc.Descendants("Item").FirstOrDefault(i => (string?)i.Attribute("class") == "UserGameSettings")
            ?.Element("Properties") ?? throw new InvalidDataException("UserGameSettings is missing in the Roblox XML.");
        var node = props.Elements(spec.Type).FirstOrDefault(e => (string?)e.Attribute("name") == spec.Key);
        return spec.Type == "Vector2" ? node?.Element(spec.Name.Split('.')[1]) : node;
    }

    private static XDocument Parse(string source)
    {
        using var reader = XmlReader.Create(new StringReader(source), new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    public static Dictionary<string, string> Read(string path)
    {
        if (new FileInfo(path).Length > 8_000_000) throw new InvalidDataException("Roblox XML exceeds 8 MB.");
        var doc = Parse(File.ReadAllText(path));
        Dictionary<string, string> result = [];
        foreach (var spec in PlayerOptions.Globals)
            if (Field(doc, spec) is { } node)
                try { result.Add(spec.Name, spec.Normalize(node.Value)); }
                catch (InvalidDataException) { /* Unknown client values remain unmanaged. */ }
        if (result.Count == 0) throw new InvalidDataException("No supported Roblox settings found.");
        return result;
    }

    public void Apply(string roblox, Dictionary<string, string> input, bool? maxQuality = null) => Process(roblox, input, false, maxQuality);

    internal void Validate(string roblox, Dictionary<string, string> input, bool? maxQuality = null) => Process(roblox, input, true, maxQuality);

    private void Process(string roblox, Dictionary<string, string> input, bool validateOnly, bool? maxQuality)
    {
        var journal = Path.Combine(dataDirectory, "overrides", "global.json");
        var values = PlayerOptions.Validate(PlayerOptions.Globals, input);
        var target = Path.Combine(roblox, Filename);
        // Some builds omit the field or have not yet created their XML on first launch.
        if (values.Count == 0 && !File.Exists(journal) && (maxQuality == null || !File.Exists(target))) return;
        if (!File.Exists(target)) throw new InvalidDataException("Run Roblox once to create its global settings file.");
        var source = File.ReadAllText(target);
        var document = Parse(source);
        var prior = File.Exists(journal)
            ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(journal), JsonFile.Options)
                ?? throw new InvalidDataException("Invalid global recovery data.") : [];
        Dictionary<string, Entry> next = [];
        var pending = new Dictionary<string, Entry>(prior);
        bool changed = false;
        foreach (var spec in PlayerOptions.Globals)
        {
            var requested = values.GetValueOrDefault(spec.Name);
            var old = prior.GetValueOrDefault(spec.Name);
            bool profileQuality = spec.Name == "MaxQualityEnabled" && maxQuality.HasValue;
            if (requested == null && old == null && !profileQuality) continue;
            var field = Field(document, spec);
            if (profileQuality && field is { HasElements: false }) requested = maxQuality.ToString();
            if (field == null || field.HasElements)
            {
                if (requested == null) continue;
                throw new InvalidDataException($"This Roblox build has no {spec.Label} field. Turn off that override.");
            }
            var before = field.Value;
            var original = old != null && (before == old.Written || before == old.Prior) ? old.Original : before;
            if (requested != null)
            {
                if (spec.Boolean) requested = requested.ToLowerInvariant();
                next[spec.Name] = new(original, requested);
                pending[spec.Name] = new(original, requested, before);
            }
            if (before == (requested ?? original)) continue;
            field.Value = requested ?? original;
            changed = true;
        }
        if (validateOnly) return;
        if (changed)
        {
            JsonFile.Write(journal, pending);
            var temp = target + $".{Guid.NewGuid():N}.tmp";
            try
            {
                document.Save(temp, SaveOptions.DisableFormatting);
                if (File.ReadAllText(target) != source) throw new IOException("Roblox settings changed. Try again.");
                File.Move(temp, target, true);
            }
            finally { File.Delete(temp); }
        }
        if (next.Count > 0) JsonFile.Write(journal, next);
        else if (File.Exists(journal)) File.Delete(journal);
    }
}
