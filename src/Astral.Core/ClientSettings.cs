using System.Text.Json;
using System.Text.Json.Nodes;

namespace Astral.Core;

/// <summary>Records just the keys Astral owns, independently for each Player build.</summary>
public sealed class ClientSettings(string dataDirectory)
{
    private sealed record Change(bool Existed, JsonNode? Original, string Written, string? PendingPrevious = null);

    public void Apply(string playerDirectory, Graphics graphics) => Process(playerDirectory, graphics, false);

    internal void Validate(string playerDirectory, Graphics graphics) => Process(playerDirectory, graphics, true);

    private void Process(string playerDirectory, Graphics graphics, bool validateOnly)
    {
        var version = Path.GetFileName(Path.TrimEndingDirectorySeparator(playerDirectory));
        var journal = Path.Combine(dataDirectory, "overrides", version + ".json");
        var target = Path.Combine(playerDirectory, "ClientSettings", "ClientAppSettings.json");
        var desired = graphics.Overrides();
        if (desired.Count == 0 && !File.Exists(journal)) return;

        var source = File.Exists(target) ? File.ReadAllText(target) : null;
        var settings = source is null ? new JsonObject() :
            JsonNode.Parse(source, documentOptions: new JsonDocumentOptions { AllowDuplicateProperties = false })
                as JsonObject ?? throw new InvalidDataException("Expected a Roblox settings object.");
        var previous = File.Exists(journal)
            ? JsonSerializer.Deserialize<Dictionary<string, Change>>(File.ReadAllText(journal), JsonFile.Options)
                ?? throw new InvalidDataException("Invalid recovery data.")
            : [];
        var originalSettings = settings.DeepClone();

        // An external edit wins over a stale backup. Capture it as the new baseline on reapply.
        foreach (var (key, change) in previous)
        {
            if (change == null || !PlayerOptions.Flags.Any(f => f.Name == key)) throw new InvalidDataException("Invalid recovery entry.");
            if (!JsonNode.DeepEquals(settings[key], JsonValue.Create(change.Written)) &&
                !(change.PendingPrevious != null && JsonNode.DeepEquals(settings[key], JsonValue.Create(change.PendingPrevious))))
                continue;
            if (change.Existed) settings[key] = change.Original?.DeepClone();
            else settings.Remove(key);
        }

        Dictionary<string, Change> next = [];
        foreach (var (key, value) in desired)
        {
            var existed = settings.TryGetPropertyValue(key, out var original);
            next[key] = new(existed, original?.DeepClone(), value);
            settings[key] = value;
        }

        if (validateOnly) return;

        // Keep recovery information through the settings replacement, including keys being retired.
        if (!JsonNode.DeepEquals(originalSettings, settings))
        {
            var pending = new Dictionary<string, Change>(previous);
            foreach (var (key, change) in next)
            {
                // A crash before the replacement leaves the last written value on disk.
                var prior = previous.ContainsKey(key) && originalSettings[key] is JsonValue oldValue &&
                    oldValue.TryGetValue<string>(out var value) ? value : null;
                pending[key] = change with { PendingPrevious = prior };
            }
            JsonFile.Write(journal, pending);
            if (source != (File.Exists(target) ? File.ReadAllText(target) : null))
                throw new IOException("Roblox settings changed while applying the profile. Try again.");
            JsonFile.Write(target, settings);
        }

        if (next.Count > 0) JsonFile.Write(journal, next);
        else File.Delete(journal);
    }
}
