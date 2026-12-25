using System;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Net;
using TeamBonk.Configuration;

namespace TeamBonk.Services
{
    /// <summary>Why there is no lobby (any more), for the window that says so.</summary>
    public sealed class SessionProblem
    {
        public string Title { get; private init; }
        public string Text { get; private init; }

        /// <summary>What to install, remove or update. Empty unless that is the problem.</summary>
        public IReadOnlyList<ModDifference> Mods { get; private init; } = [];
        public bool CanTryAgain { get; private init; }
        public bool CanJoinAnyway { get; private init; }
        public bool NeedsUpdate { get; private init; }

        private string key = "";

        /// <summary>The player has already said that these differences are fine.</summary>
        public bool WasAccepted => CanJoinAnyway && ModConfig.AcceptedMods.Value == key;

        public void Accept() => ModConfig.AcceptedMods.Value = key;

        internal static SessionProblem Of(SessionTransport session, bool wasPlaying, bool isHost, bool mayHelpAgain)
        {
            var reason = session.Error;
            if (session.HostMods is { } theirs)
            {
                var different = ModList.Compare(session.Mods, theirs);
                var isContent = different.Count == 0 || different.Any(d => d.IsContent);
                return new SessionProblem
                {
                    Title = "Different Mods",
                    Text = isContent
                        ? "You need the same characters, weapons and items as the host. Ask them for a profile code from their mod manager."
                        : "Your mods are different from the host's. You can still join, but some things may not work the same for everyone.",
                    Mods = different,
                    CanJoinAnyway = !isContent,
                    key = $"{ModList.Fingerprint(session.Mods, content: false):x}-{ModList.Fingerprint(theirs, content: false):x}",
                };
            }

            // Hosts up to 2.5.0 answer with protocol numbers.
            var isOldHost = reason.StartsWith("Different TeamBonk versions", StringComparison.Ordinal);
            var needsUpdate = reason.StartsWith("Your TeamBonk is older", StringComparison.Ordinal);
            if (isOldHost || needsUpdate || reason.StartsWith("The host still has TeamBonk", StringComparison.Ordinal))
            {
                return new SessionProblem
                {
                    Title = "Different Version",
                    Text = isOldHost ? "The host has an older TeamBonk. Ask them to update it, then join again." : reason,
                    NeedsUpdate = needsUpdate,
                };
            }

            var isRemoved = reason.StartsWith("The host removed you", StringComparison.Ordinal);
            return new SessionProblem
            {
                Title = isRemoved ? "Removed" : wasPlaying ? "Lobby Closed" : isHost ? "Couldn't Host" : "Couldn't Join",
                Text = reason,
                CanTryAgain = mayHelpAgain && !wasPlaying && !isRemoved,
            };
        }
    }
}
