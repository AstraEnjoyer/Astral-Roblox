using System.Text;
using System.Text.RegularExpressions;

namespace Lumio.Core;

// Editorial defaults, independent of Roblox's content ratings. Match roots even after renames.
public static partial class GameFilter
{
    private static readonly HashSet<long> Roots =
    [
        109983668079237, // Steal a Brainrot
        127742093697776, // Plants vs Brainrots
        131623223084840  // Escape Tsunami For Brainrots
    ];

    // Require an imperative and a short title. Avoid matching sentences such as
    // "Work at a Pizza Place" or "Build a Boat for Treasure".
    private static readonly HashSet<string> Verbs = new(StringComparer.OrdinalIgnoreCase)
    {
        "adopt", "be", "become", "break", "breed", "bring", "build", "buy", "catch", "climb",
        "collect", "cook", "craft", "create", "destroy", "dig", "draw", "drive", "eat", "escape",
        "farm", "feed", "fight", "find", "fly", "get", "grow", "hatch", "hit", "jump", "kick",
        "launch", "lift", "make", "mine", "own", "paint", "pick", "plant", "pull", "push", "raise",
        "ride", "roll", "run", "save", "sell", "slap", "smash", "spawn", "spin", "steal", "throw",
        "train", "win"
    };

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)", RegexOptions.NonBacktracking)]
    private static partial Regex Tags();
    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Words();

    public static bool Matches(long place, string name)
    {
        if (Roots.Contains(place)) return true;
        if (string.IsNullOrWhiteSpace(name)) return false;
        var title = Tags().Replace(name.Normalize(NormalizationForm.FormKC), " ");
        var words = Words().Matches(title).Select(m => m.Value.ToLowerInvariant()).ToArray();
        return words.Any(w => w.StartsWith("brainrot", StringComparison.Ordinal)) ||
            words.Zip(words.Skip(1)).Any(pair => pair.First == "brain" && pair.Second is "rot" or "rots") ||
            words is [var verb, "a" or "an", _] && Verbs.Contains(verb);
    }
}
