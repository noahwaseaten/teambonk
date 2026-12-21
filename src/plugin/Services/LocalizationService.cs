using System.Collections.Generic;
using System.Linq;

namespace TeamBonk.Services
{
    public interface ILocalizationService
    {
        public string GetCustomLocalizedString(string category, string key);
        public void EnqueueNextLocalizedDescription(IEnumerable<string> descriptionArgs);

        public string GetNextCustomLocalizedDescription(string category, string key);
    }
    public class LocalizationService : ILocalizationService
    {
        public readonly Dictionary<(string, string), string> LocalizationOverrides = new()
        {
            { ("TeamBonk", "MatchSuccess"), "Match" },
            { ("TeamBonk", "MatchSuccessDesc"), "Joined as {0} a lobby of {1} players successfully!" },
            { ("TeamBonk", "PlayerDisconnected"), "Disconnected" },
            { ("TeamBonk", "PlayerDisconnected_Description"), "Player {0} disconnected" },
            { ("TeamBonk", "AllPlayerDisconnected"), "Disconnected" },
            { ("TeamBonk", "AllPlayerDisconnected_Description"), "All players left!" },
            { ("TeamBonk", "HostDisconnected"), "Disconnected" },
            { ("TeamBonk", "HostDisconnected_Description"), "Host left!" },
            { ("TeamBonk", "ClientDisconnected"), "Disconnected" },
            { ("TeamBonk", "ClientDisconnected_Description"), "Client disconnected" },
            { ("TeamBonk", "FriendliesHostSuccess"), "Friendlies" },
            { ("TeamBonk", "FriendliesHostSuccessDesc"), "Hosting a friendly lobby" },
            { ("TeamBonk", "FriendliesClientSuccess"), "Friendlies" },
            { ("TeamBonk", "FriendliesClientSuccessDesc"), "Joined {0} lobby" },
            { ("TeamBonk", "FriendliesClientJoinSuccess"), "Friendlies" },
            { ("TeamBonk", "FriendliesClientJoinSuccessDesc"), "{0} joined " },
            { ("TeamBonk", "VersionMismatch"), "Different version" },
            { ("TeamBonk", "VersionMismatch_Description"), "{0} has a different mod version. Everyone needs the same version to start." }
        };

        private readonly Queue<IEnumerable<string>> NextLocalizedDescription = new();

        public string GetCustomLocalizedString(string category, string key)
        {
            if (LocalizationOverrides.TryGetValue((category, key), out var localizedValue))
            {
                return localizedValue;
            }
            return string.Empty;
        }

        public void EnqueueNextLocalizedDescription(IEnumerable<string> descriptionArgs)
        {
            NextLocalizedDescription.Enqueue(descriptionArgs);
        }

        public string GetNextCustomLocalizedDescription(string category, string key)
        {
            var customString = GetCustomLocalizedString(category, key);
            if (string.IsNullOrEmpty(customString))
            {
                return "";
            }

            if (NextLocalizedDescription.Count > 0)
            {
                var args = NextLocalizedDescription.Dequeue();
                try
                {
                    return string.Format(customString, args.ToArray());
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogError($"Error formatting localized string: {ex.Message}");
                    return customString;
                }
            }

            return customString;
        }
    }
}
