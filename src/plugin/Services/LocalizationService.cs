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
        internal const string Table = "TeamBonk";

        public readonly Dictionary<(string, string), string> LocalizationOverrides = new()
        {
            { ("TeamBonk", "PlayerDisconnected"), "Player left" },
            { ("TeamBonk", "PlayerDisconnected_Description"), "{0} left the game" },
            { ("TeamBonk", "PlayerLinkLost"), "Connection lost" },
            { ("TeamBonk", "PlayerLinkLost_Description"), "{0} lost connection. Holding their place..." },
            { ("TeamBonk", "PlayerLinkBack"), "Reconnected" },
            { ("TeamBonk", "PlayerLinkBack_Description"), "{0} is back" },
            { ("TeamBonk", "BackInRun"), "Back in the run" },
            { ("TeamBonk", "BackInRun_Description"), "You have your build again" },
            { ("TeamBonk", "Reconnecting"), "Connection lost" },
            { ("TeamBonk", "Reconnecting_Description"), "Trying to get back to the host..." },
            { ("TeamBonk", "Reconnected"), "Reconnected" },
            { ("TeamBonk", "Reconnected_Description"), "You're back in the game" },
            { ("TeamBonk", "SessionEnded"), "Session ended" },
            { ("TeamBonk", "SessionEnded_Description"), "{0}" },
            { ("TeamBonk", "InviteWaiting"), "Invite accepted" },
            { ("TeamBonk", "InviteWaiting_Description"), "Go back to the main menu to join {0}" },
            { ("TeamBonk", "TeamQuest"), "Quest complete!" },
            { ("TeamBonk", "TeamQuest_Description"), "{0}" },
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
