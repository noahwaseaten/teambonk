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
            { ("TeamBonk", "PlayerDisconnected"), "Player left" },
            { ("TeamBonk", "PlayerDisconnected_Description"), "{0} left the game" },
            { ("TeamBonk", "PlayerDown"), "Teammate down" },
            { ("TeamBonk", "PlayerDown_Description"), "Stand in the ring at {0}'s grave to pull them out. Kills in it help too, and rescuing heals you" },
            { ("TeamBonk", "PlayerRevived"), "Teammate back" },
            { ("TeamBonk", "PlayerRevived_Description"), "{0} is back in the fight" },
            { ("TeamBonk", "PlayerLinkLost"), "Connection lost" },
            { ("TeamBonk", "PlayerLinkLost_Description"), "{0} lost connection. Holding their place..." },
            { ("TeamBonk", "PlayerLinkBack"), "Reconnected" },
            { ("TeamBonk", "PlayerLinkBack_Description"), "{0} is back" },
            { ("TeamBonk", "Reconnecting"), "Connection lost" },
            { ("TeamBonk", "Reconnecting_Description"), "Trying to get back to the host..." },
            { ("TeamBonk", "Reconnected"), "Reconnected" },
            { ("TeamBonk", "Reconnected_Description"), "You are back in the game" },
            { ("TeamBonk", "SessionEnded"), "Session ended" },
            { ("TeamBonk", "SessionEnded_Description"), "{0}" },
            { ("TeamBonk", "PlayerJoined"), "Player joined" },
            { ("TeamBonk", "PlayerJoined_Description"), "{0} joined" },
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
