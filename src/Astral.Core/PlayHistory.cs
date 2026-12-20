using System.Text.RegularExpressions;

namespace Astral.Core;

/// <summary>Read recent join markers without retaining log lines, tickets or account data.</summary>
public static partial class PlayHistory
{
    [GeneratedRegex(@"Joining game '(?<server>[^']{1,64})' place (?<place>[0-9]{1,18})\b", RegexOptions.CultureInvariant)]
    private static partial Regex JoinMarker();

    // Leave room for lobby and subplace joins that resolve to the same experience.
    public static long[] Read(string directory) => Joins(directory).Select(join => join.Place).Distinct().Take(16).ToArray();

    public static (long Place, Guid Server) LastServer(string directory) => Joins(directory).FirstOrDefault();

    private static IEnumerable<(long Place, Guid Server)> Joins(string directory)
    {
        if (!Directory.Exists(directory)) yield break;
        var files = new DirectoryInfo(directory).EnumerateFiles("*Player*.log")
            .Where(f => !f.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .OrderByDescending(f => f.LastWriteTimeUtc).Take(12);
        foreach (var file in files)
        {
            MatchCollection matches;
            try
            {
                using var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                stream.Position = Math.Max(0, stream.Length - 512 * 1024);
                using var reader = new StreamReader(stream);
                matches = JoinMarker().Matches(reader.ReadToEnd());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            for (var i = matches.Count - 1; i >= 0; i--)
            {
                var id = long.Parse(matches[i].Groups["place"].Value);
                Guid.TryParseExact(matches[i].Groups["server"].Value, "D", out var server);
                if (id > 0) yield return (id, server);
            }
        }
    }
}
