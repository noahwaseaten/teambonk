using System;
using System.Linq;

namespace TeamBonk.Common;

/// <summary>What can be typed after a "/" in a run.</summary>
public static class CommandList
{
    public sealed record Command(string Name, string Help, params string[] OtherNames);

    public static readonly Command[] All =
    {
        new("afk", "The team stops waiting for you", "афк"),
        new("stuck", "Puts you back where you stood before", "unstuck"),
        new("ping", "How fast your connection is", "ms"),
        new("code", "Copies the code to get back into this run", "invite"),
        new("fade", "Fades your teammates' attacks, or stops it"),
        new("cards", "Small teammate cards, or big ones"),
        new("report", "Copies your log when something broke", "bug"),
    };

    /// <summary>Those that what is typed so far can still become. By another name only once it is complete, or the list would jump around.</summary>
    public static Command[] Matching(string typed)
    {
        typed = typed.ToLowerInvariant();
        return All.Where(c => c.Name.StartsWith(typed, StringComparison.Ordinal) || c.OtherNames.Contains(typed)).ToArray();
    }

    /// <summary>The start of a name is enough if there is only one like it.</summary>
    public static Command? Find(string typed) => typed.Length > 0 && Matching(typed) is { Length: 1 } one ? one[0] : null;
}
