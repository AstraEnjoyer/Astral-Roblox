using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Astral.Core;

/// <summary>Packs live outside Roblox. No archive entries are ever extracted by file name.</summary>
public sealed class AssetLibrary(string directory)
{
    private const int MaxFile = 16 * 1024 * 1024, MaxPack = 64 * 1024 * 1024;
    private sealed record Backup(string Original, string Written, string? Previous = null);
    public const string Arrow = "content/textures/Cursors/KeyboardMouse/ArrowCursor.png";
    public const string Far = "content/textures/Cursors/KeyboardMouse/ArrowFarCursor.png";
    public const string Beam = "content/textures/Cursors/KeyboardMouse/IBeamCursor.png";
    public const string Lock = "content/textures/MouseLockedCursor.png";
    public const string Sound = "content/sounds/oof.ogg";
    public const string Font = "content/fonts/BuilderSans-Regular.ttf";
    public const string Emoji = "content/fonts/TwemojiMozilla.ttf";
    public string Folder => Path.Combine(directory, "packs");
    public string PackPath(Guid id) => Path.Combine(Folder, $"{id:N}.zip");

    private static void ValidatePath(string path)
    {
        if (path.Length > 230 || path.Split('/').Any(Reserved) || path.Split('/').Any(s => s.Length == 0 || s[0] == '.' || s.EndsWith('.') ||
            s.EndsWith(' ') || s.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not (' ' or '-' or '_' or '.' or '(' or ')'))))
            throw new InvalidDataException("Unsafe asset path in pack.");
        var lower = path.ToLowerInvariant();
        if ((lower.StartsWith("content/textures/") && (lower.EndsWith(".png") || lower.EndsWith(".dds"))) ||
            (lower.StartsWith("content/sounds/") && lower.EndsWith(".ogg")) ||
            (lower.StartsWith("content/fonts/") && lower.EndsWith(".ttf"))) return;
        throw new InvalidDataException($"Unsupported asset {path}. Use PNG, DDS, OGG or TTF in the Roblox content folder.");
    }

    private static bool Reserved(string segment)
    {
        var stem = segment.Split('.')[0].Trim().ToUpperInvariant();
        return stem is "CON" or "NUL" or "AUX" or "PRN" ||
            (stem.Length == 4 && (stem.StartsWith("LPT") || stem.StartsWith("COM")) && char.IsAsciiDigit(stem[3]));
    }

    private static void ValidateAsset(string path, byte[] bytes)
    {
        ValidatePath(path);
        bool valid = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".ogg" => bytes.AsSpan().StartsWith("OggS"u8),
            ".dds" => bytes.AsSpan().StartsWith("DDS "u8),
            ".ttf" => bytes.AsSpan().StartsWith("\0\u0001\0\0"u8),
            _ => false
        };
        if (!valid || bytes.Length > MaxFile) throw new InvalidDataException($"Invalid or oversized asset {path}.");
    }

    public static byte[] ReadAsset(string path)
    {
        using var file = File.OpenRead(path);
        if (file.Length > MaxFile) throw new InvalidDataException("Each asset must be under 16 MB.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    public static Dictionary<string, byte[]> ReadPack(Stream source)
    {
        if (source.Length > MaxPack + 1024 * 1024) throw new InvalidDataException("ZIP file exceeds 65 MB.");
        using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        if (zip.Entries.Count > 2048) throw new InvalidDataException("Too many entries in pack.");
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            if (entry.Name.Length == 0) continue;
            var path = entry.FullName.Replace('\\', '/');
            // A single wrapper directory is common in exported bootstrapper packs.
            var parts = path.Split('/', 3);
            if (parts.Length == 3 && parts[1].Equals("content", StringComparison.OrdinalIgnoreCase) &&
                parts[0].Length > 0 && parts[0].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or ' '))
                path = parts[1] + "/" + parts[2];
            ValidatePath(path);
            if (entry.Length > MaxFile || (total += entry.Length) > MaxPack || files.ContainsKey(path))
                throw new InvalidDataException("Oversized pack or duplicate asset.");
            using var stream = entry.Open();
            byte[] data = new byte[entry.Length];
            stream.ReadExactly(data);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Invalid ZIP entry size.");
            ValidateAsset(path, data);
            files.Add(path, data);
        }
        if (files.Count == 0) throw new InvalidDataException("Empty pack.");
        return files;
    }

    public AssetPack Import(string path)
    {
        if (Directory.Exists(path))
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            int size = 0;
            foreach (var file in Directory.EnumerateFiles(path, "*", new EnumerationOptions
                { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, MaxRecursionDepth = 12 }))
            {
                var key = Path.GetRelativePath(path, file).Replace('\\', '/');
                if (Path.GetFileName(path).Equals("content", StringComparison.OrdinalIgnoreCase)) key = "content/" + key;
                ValidatePath(key);
                var bytes = ReadAsset(file);
                if (files.Count >= 2048 || (size += bytes.Length) > MaxPack) throw new InvalidDataException("Pack too large.");
                files.Add(key, bytes);
            }
            return Save(Path.GetFileName(path), files);
        }
        using var stream = File.OpenRead(path);
        return Save(Path.GetFileNameWithoutExtension(path), ReadPack(stream));
    }

    public AssetPack Save(string name, Dictionary<string, byte[]> assets)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || assets.Count is 0 or > 2048 ||
            assets.Values.Sum(b => b.LongLength) > MaxPack) throw new InvalidDataException("Invalid pack name or size.");
        foreach (var (path, bytes) in assets) ValidateAsset(path, bytes);
        var pack = new AssetPack(Guid.NewGuid(), name);
        Directory.CreateDirectory(Folder);
        using var zip = ZipFile.Open(PackPath(pack.Id), ZipArchiveMode.Create);
        foreach (var (path, bytes) in assets)
        {
            using var entry = zip.CreateEntry(path).Open();
            entry.Write(bytes);
        }
        return pack;
    }

    private static string Target(string build, string path)
    {
        ValidatePath(path);
        var current = build;
        foreach (var part in path.Split('/').Prepend(""))
        {
            current = Path.Combine(current, part);
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Linked asset paths are unsupported.");
        }
        return current;
    }

    public static Dictionary<string, byte[]> WheelImages(string build)
    {
        var textures = Path.Combine(build, "content", "textures");
        var result = new Dictionary<string, byte[]>();
        var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 8,
            AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
        foreach (var file in Directory.EnumerateFiles(textures, "*.png", options))
        {
            var path = Path.GetRelativePath(build, file).Replace('\\', '/');
            if (!path.Contains("emote", StringComparison.OrdinalIgnoreCase) ||
                !path.Contains("wheel", StringComparison.OrdinalIgnoreCase)) continue;
            var data = ReadAsset(Target(build, path));
            if (data.Length > 1024 * 1024 || result.Count >= 24) throw new InvalidDataException("Wheel assets exceed the size limit.");
            result.Add(path, data);
        }
        if (result.Count == 0) throw new InvalidDataException("No editable emote wheel textures in this build.");
        return result;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    public void Apply(string build, IEnumerable<AssetPack> packs, ModTarget app)
    {
        var root = Path.Combine(directory, "asset-backups", Path.GetFileName(Path.TrimEndingDirectorySeparator(build)));
        var journal = Path.Combine(root, "changes.json");
        var desired = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        long size = 0;
        foreach (var pack in packs.Where(p => p.Enabled && (p.Target == app || p.Target == ModTarget.Both)))
        {
            using var stream = File.OpenRead(PackPath(pack.Id));
            foreach (var (key, data) in ReadPack(stream))
            {
                if ((size += data.Length) > 128 * 1024 * 1024) throw new InvalidDataException("Active packs exceed 128 MB.");
                desired[key] = data;
            }
        }
        if (desired.Count == 0 && !File.Exists(journal)) return;
        var changes = new Dictionary<string, Backup>(File.Exists(journal)
            ? JsonSerializer.Deserialize<Dictionary<string, Backup>>(File.ReadAllText(journal), JsonFile.Options)
                ?? throw new InvalidDataException("Unreadable asset recovery data.") : [], StringComparer.OrdinalIgnoreCase);
        var paths = desired.Keys.Union(changes.Keys, StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var path in paths)
        {
            try { Target(build, path); }
            catch (IOException e) when (e is FileNotFoundException or DirectoryNotFoundException)
            {
                if (desired.ContainsKey(path)) throw new InvalidDataException($"This build lacks {path}. Check active packs.");
                changes.Remove(path);
            }
        }

        Directory.CreateDirectory(root);
        // Prepare the whole pack, including all backups, before replacing the first file.
        // One pending journal also avoids rewriting a growing JSON object for each asset.
        List<(string Path, string Expected, string? RestoreFrom)> plans = [];
        Dictionary<string, Backup> next = new(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            if (!changes.ContainsKey(path) && !desired.ContainsKey(path)) continue;
            var target = Target(build, path);
            var current = ReadAsset(target);
            var hash = Hash(current);
            var old = changes.GetValueOrDefault(path);
            var owned = old != null && (hash == old.Written || hash == old.Previous);
            var original = owned ? old!.Original : hash;
            if (original == null || original.Length != 64 || !original.All(char.IsAsciiHexDigit)) throw new InvalidDataException("Invalid backup key.");
            var backup = Path.Combine(root, original + ".bak");
            if (!desired.TryGetValue(path, out var bytes))
            {
                // A newer edit by Roblox or the user wins over our old backup.
                if (owned)
                {
                    bytes = ReadAsset(backup);
                    if (Hash(bytes) != original) throw new InvalidDataException("Asset backup failed verification.");
                }
            }
            else
            {
                if (!owned && !File.Exists(backup)) File.WriteAllBytes(backup, current);
                if (Hash(ReadAsset(backup)) != original) throw new InvalidDataException("Invalid asset backup.");
                var written = Hash(bytes);
                changes[path] = new(original, written, hash);
                next[path] = new(original, written);
            }
            if (bytes != null && Hash(bytes) != hash)
                plans.Add((path, hash, desired.ContainsKey(path) ? null : backup));
        }
        if (plans.Count != 0) JsonFile.Write(journal, changes);
        foreach (var (path, expected, restoreFrom) in plans)
        {
            var target = Target(build, path);
            var bytes = restoreFrom == null ? desired[path] : ReadAsset(restoreFrom);
            if (restoreFrom != null && Hash(bytes) != changes[path].Original)
                throw new InvalidDataException("Asset backup changed. Try again.");
            var temp = target + $".{Guid.NewGuid():N}.tmp";
            try
            {
                File.WriteAllBytes(temp, bytes);
                if (Hash(ReadAsset(target)) != expected) throw new IOException("Asset changed while applying. Try again.");
                File.Move(temp, target, true);
            }
            finally { File.Delete(temp); }
        }
        if (next.Count > 0) JsonFile.Write(journal, next);
        else File.Delete(journal);
    }
}
