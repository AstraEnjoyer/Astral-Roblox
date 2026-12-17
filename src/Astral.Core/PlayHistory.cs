using System.Text.RegularExpressions;

namespace Astral.Core;

/// <summary>Read only recent join markers. Never store raw log lines or session identifiers.</summary>
public static partial class PlayHistory
{
    [GeneratedRegex(@"Joining game '[^']{1,64}' place ([0-9]{1,18})\b", RegexOptions.CultureInvariant)]
    private static partial Regex JoinMarker();

    public static long[] Read(string directory)
    {
        if (!Directory.Exists(directory)) return [];
        var recent = new List<long>();
        var files = new DirectoryInfo(directory).EnumerateFiles("*Player*.log")
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(12);
        foreach (var file in files)
        {
            try
            {
                using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Position = Math.Max(0, stream.Length - 512 * 1024);
                using var reader = new StreamReader(stream);
                var matches = JoinMarker().Matches(reader.ReadToEnd());
                for (var i = matches.Count - 1; i >= 0; i--)
                {
                    var id = long.Parse(matches[i].Groups[1].Value);
                    if (id > 0 && !recent.Contains(id)) recent.Add(id);
                    if (recent.Count >= 8) return recent.ToArray();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return recent.ToArray();
    }
}
