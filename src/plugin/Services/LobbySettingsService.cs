using BepInEx.Logging;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Configuration;
using TeamBonk.Patches;

namespace TeamBonk.Services
{
    /// <summary>The host's <c>[Lobby]</c> config; clients never read their own, all off until the host's arrives.</summary>
    public interface ILobbySettingsService
    {
        bool NoProjectileCap { get; }

        /// <summary>As the host has set them.</summary>
        LobbySettings Current { get; }

        /// <summary>None of the mod's own ideas in this run.</summary>
        bool OriginalGame { get; }

        bool NoEnemyCap { get; }

        bool EndlessEnabled { get; }

        bool ShrineDuoBoost { get; }

        int ChoiceSeconds { get; }

        bool SameStart { get; }
        bool SkipChests { get; }
        bool ItemTrading { get; }

        /// <summary>The hammer. Off with the original game, like the next two.</summary>
        bool TeamBonk { get; }
        bool LastStands { get; }

        /// <summary>Enemies get stronger the longer the final swarm lasts.</summary>
        bool HarderSwarm { get; }

        /// <summary>Goes out right behind <see cref="Current"/>.</summary>
        TeamExtras Extras { get; }

        /// <summary>Always so when everyone levels up on their own.</summary>
        bool NeverPause { get; }

        /// <summary>What any player can be offered this run; empty when unlocks are not shared.</summary>
        UnlockSet TeamUnlocks { get; }

        /// <summary>OB-65: under Shared XP only the lobby setting decides, so no peer waits at the barrier.</summary>
        bool SkipsChestAnimation();

        /// <summary>Host only, just before <c>RunStarted</c>.</summary>
        void BroadcastToClients();

        void Reset();
    }

    internal class LobbySettingsService : ILobbySettingsService
    {
        private readonly INetTransport transport;
        private readonly IPlayerManagerService playerManagerService;
        private readonly ManualLogSource logger;

        public LobbySettings Current => current;

        private LobbySettings current = new();

        public LobbySettingsService(INetTransport transport, IPlayerManagerService playerManagerService, ManualLogSource logger)
        {
            this.transport = transport;
            this.playerManagerService = playerManagerService;
            this.logger = logger;
            EventManager.SubscribeLobbySettingsEvents(OnReceivedLobbySettings);
            EventManager.SubscribeTeamExtrasEvents(OnReceivedExtras);
        }

        public bool NoProjectileCap => current.NoProjectileCap;

        public bool OriginalGame => current.OriginalGame;

        public bool NoEnemyCap => current.NoEnemyCap;

        public bool EndlessEnabled => current.EndlessEnabled;

        public bool ShrineDuoBoost => current.ShrineDuoBoost;

        public int ChoiceSeconds => current.ChoiceSeconds;

        public bool SameStart => current.SameStart;

        public bool SkipChests => current.SkipChestAnimation;

        public bool ItemTrading => current.ItemTrading;

        public TeamExtras Extras { get; private set; } = new();

        public bool TeamBonk => Extras.TeamBonk && !OriginalGame;

        public bool LastStands => Extras.LastStands && !OriginalGame;

        public bool HarderSwarm => Extras.HarderSwarm && !OriginalGame;

        public bool NeverPause => current.NeverPause || !current.SharedExperience;

        public UnlockSet TeamUnlocks => current.TeamUnlocks;

        public bool SkipsChestAnimation()
        {
            if (current.SkipChestAnimation)
            {
                return true;
            }

            if (current.SharedExperience)
            {
                return false;
            }

            return SaveManager.Instance?.config?.cfGameSettings?.skip_chest_animation == 1;
        }

        public void BroadcastToClients()
        {
            current = new LobbySettings
            {
                EndlessEnabled = ModConfig.EndlessRun.Value,
                SharedExperience = ModConfig.EnabledSharedExperience.Value,
                #if DEBUG
                NoEnemyCap = ModConfig.TestSpawnEnemies.Value > 600, // to measure a crowd
#endif
                SkipChestAnimation = ModConfig.SkipChestAnimation.Value,
                ShrineDuoBoost = ModConfig.ShrineDuoBoost.Value,
                ChoiceSeconds = ModConfig.ChoiceSeconds.Value,
                SameStart = ModConfig.SameStart.Value,
                ItemTrading = ModConfig.ItemTrading.Value,
                NeverPause = ModConfig.NeverPause.Value,
            };

            if (ModConfig.ShareUnlocks.Value)
            {
                current.TeamUnlocks.Add(Helpers.TeamUnlocks.Mine());
                foreach (var player in playerManagerService.GetAllPlayers())
                {
                    current.TeamUnlocks.Add(player.Unlocks);
                }
            }

            if (ModConfig.OriginalGame.Value)
            {
                current.MakeOriginal();
            }

            SameStartPatches.Reset();
            // At run start: the toggle lives in the open lobby.
            Plugin.Instance.Mode.EnabledSharedExperience = current.SharedExperience;
            Patches.Enemies.EnemyPoolSize.Apply(current.NoEnemyCap);

            Extras = new TeamExtras { TeamBonk = ModConfig.TeamBonk.Value, LastStands = ModConfig.LastStands.Value, HarderSwarm = ModConfig.HarderSwarm.Value };
            transport.SendToAllClients(current, NetDelivery.ReliableOrdered);
            transport.SendToAllClients(Extras, NetDelivery.ReliableOrdered);
            logger.LogInfo($"[lobby-settings] Host settings for this session: {Describe(current)}, {DescribeExtras()}.");
        }

        private void OnReceivedExtras(TeamExtras extras)
        {
            Extras = extras ?? new TeamExtras();
            logger.LogInfo($"[lobby-settings] And from the host: {DescribeExtras()}.");
        }

        private string DescribeExtras() => $"team bonk {(TeamBonk ? "ON" : "off")}, last stands {(LastStands ? "ON" : "off")}, harder swarm {(HarderSwarm ? "ON" : "off")}";

        private void OnReceivedLobbySettings(LobbySettings settings)
        {
            current = settings ?? new LobbySettings();
            Extras = new TeamExtras();
            SameStartPatches.Reset();
            Plugin.Instance.Mode.EnabledSharedExperience = current.SharedExperience;
            Patches.Enemies.EnemyPoolSize.Apply(current.NoEnemyCap);
            logger.LogInfo($"[lobby-settings] Applying the host's settings: {Describe(current)}.");
        }

        public void Reset()
        {
            current = new LobbySettings();
            Extras = new TeamExtras();
            NoProjectileCapPatches.RestoreAll();
            Patches.Enemies.EnemyPoolSize.Restore();
        }

        private static string Describe(LobbySettings settings)
            => $"original game {(settings.OriginalGame ? "ON" : "off")}, endless {(settings.EndlessEnabled ? "ON" : "off")}, "
               + $"shared experience {(settings.SharedExperience ? "ON" : "off")}, no enemy cap {(settings.NoEnemyCap ? "ON" : "off")}, "
               + $"skip chest animation {(settings.SkipChestAnimation ? "ON" : "off")}, duo shrines {(settings.ShrineDuoBoost ? "ON" : "off")}, same start {(settings.SameStart ? "ON" : "off")}, item trading {(settings.ItemTrading ? "ON" : "off")}, never pause {(settings.NeverPause ? "ON" : "off")}, "
               + $"{settings.ChoiceSeconds}s to choose, shared unlocks: {settings.TeamUnlocks.Weapons.Count} weapons, "
               + $"{settings.TeamUnlocks.Tomes.Count} tomes, {settings.TeamUnlocks.Items.Count} items";
    }
}
