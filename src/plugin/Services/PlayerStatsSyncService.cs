using Assets.Scripts.Inventory__Items__Pickups.GoldAndMoney;
using Assets.Scripts.Inventory.Stats;
using Assets.Scripts.Menu.Shop;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace TeamBonk.Services
{
    public interface IPlayerStatsSyncService
    {
        void SendIfChanged();

        /// <summary>In the lobby: the rank of the character this player chose.</summary>
        void SendRank();
        int GetTeamChestPrice(int own);

        void ApplyRemote(PlayerStatsChanged message);

        /// <summary>Null means unknown: leave the visual alone, do not assume zero.</summary>
        float? GetRemoteStat(uint ownerId, int stat);

        /// <summary>OB-26: what everyone plays with.</summary>
        float GetTeamDifficulty(float localDifficulty);

        /// <summary>For the stats in <see cref="PlayerStatsSyncService.TeamBest"/>.</summary>
        float GetTeamBest(EStat stat, float own);

        /// <summary>For what the team rolls together. The mean, so that chests are as generous as before.</summary>
        float GetTeamLuck(float own);

        void Reset();
    }

    /// <summary>OB-1: <c>PlayerStats.GetStat</c> is static and reads the observer's. Polled, so no change path is missed.</summary>
    internal class PlayerStatsSyncService : IPlayerStatsSyncService
    {
        /// <summary>
        /// "Measured" = decompiled readers (VA <c>0x1804346F0</c>, <c>0x1804347A0</c>, <c>0x180435930</c>). Keyed, so adding one needs no protocol change.
        /// </summary>
        internal static readonly int[] TrackedStats =
        [
            (int)EStat.Projectiles,               // 16 — measured
            (int)EStat.SizeMultiplier,            // 9  — measured
            (int)EStat.ProjectileBounces,         // 45 — measured (OB-18)
            (int)EStat.DurationMultiplier,        // 10
            (int)EStat.ProjectileSpeedMultiplier, // 11
            (int)EStat.AttackSpeed,               // 15
            (int)EStat.Difficulty,                // 38 — OB-26, for the team's mean

            // OB-38: damage inputs, substituted by TeammateCombatStats.
            (int)EStat.DamageMultiplier,          // 12
            (int)EStat.EffectDurationMultiplier,  // 14
            (int)EStat.CritChance,                // 18
            (int)EStat.CritDamage,                // 19
            (int)EStat.FireDamage,                // 20
            (int)EStat.IceDamage,                 // 21
            (int)EStat.LightningDamage,           // 22
            (int)EStat.EliteDamageMultiplier,     // 23
            (int)EStat.KnockbackMultiplier,       // 24
            (int)EStat.BurnChance,                // 42
            (int)EStat.FreezeChance,              // 43
            (int)EStat.PoisonDamageMultiplier,    // 56
            (int)EStat.Thorns,                    // 3  -- OB-43, WeaponUtility.GetWeaponDamage
            (int)EStat.Luck,                      // 30 -- GetTeamLuck
            (int)EStat.ChestIncreaseMultiplier,   // 33 -- TeamBest, and the next three
            (int)EStat.EliteSpawnIncrease,        // 39
            (int)EStat.PowerupBoostMultiplier,    // 40
            (int)EStat.PowerupChance,             // 41
            BaseDamageKey,
            ChestPriceKey,
            ReviveSpeedKey,
            RankKey,
            ProtectedKey,
            BonkKey,
            OverhealKey,
            DamageTakenKey,
            RollsKey,
            RollsKey + 1,
        ];

        /// <summary>
        /// What the host makes for everybody out of its own player's stats: elites, power-ups, chests. A guest's Old Mask did nothing.
        /// How long a power-up lasts is here because the team shares them, and because a freeze has to end for all at once.
        /// </summary>
        internal static bool TeamBest(EStat stat) =>
            stat is EStat.EliteSpawnIncrease or EStat.PowerupBoostMultiplier or EStat.PowerupChance or EStat.ChestIncreaseMultiplier;

        /// <summary>OB-38: <c>MyPlayer.baseDamage</c>, a raw field not an EStat, under a key no EStat uses.</summary>
        internal const int BaseDamageKey = 1000;

        /// <summary>What a chest would cost this player alone.</summary>
        internal const int ChestPriceKey = 1001;

        /// <summary><see cref="Helpers.ReviveSpeed"/>.</summary>
        internal const int ReviveSpeedKey = 1002;

        /// <summary>The rank of the player's character, from their own save.</summary>
        internal const int RankKey = 1003;

        /// <summary>1 while nothing can hurt the player: see <see cref="Helpers.ShieldBubble"/>.</summary>
        internal const int ProtectedKey = 1004;

        /// <summary>From the host, how full the Team Bonk is: see <see cref="Helpers.BigBonk"/>. 0 from everybody else.</summary>
        internal const int BonkKey = 1005;

        /// <summary>Health above the maximum, as a share of it.</summary>
        internal const int OverhealKey = 1006;

        /// <summary>In this run, for the end screen.</summary>
        internal const int DamageTakenKey = 1007;

        /// <summary>How many chests and charge shrines this player has rolled, one key for each of <see cref="Patches.SameStartPatches.TeamKinds"/>.</summary>
        internal const int RollsKey = 1008;
        private const float BehindSeconds = 5f;
        private float behindSince;

        /// <summary>It changes with every hit, and every change is sent.</summary>
        private const float DamageTakenSeconds = 5f;
        private float damageTakenAt;

        /// <summary>Set while this player's own figures are read, before the team shares them.</summary>
        internal static bool ReadingOwn { get; private set; }

        private int chestPriceFrame = -1;
        private int chestPriceOwn;
        private int chestPrice;
        private int shownPrice;

        private readonly INetTransport transport;
        private readonly IPlayerManagerService playerManagerService;
        private readonly ILobbySettingsService lobbySettingsService;

        private readonly Dictionary<int, float> lastSent = [];
        private readonly ConcurrentDictionary<uint, Dictionary<int, float>> remoteStats = [];

        // OB-26: cached once per frame; readers run per enemy.
        private int teamDifficultyFrame = -1;
        private float teamDifficulty;
        private float lastLoggedTeamDifficulty = float.NaN;
        private int lastLoggedCount;

        public PlayerStatsSyncService(
            INetTransport transport,
            IPlayerManagerService playerManagerService,
            ILobbySettingsService lobbySettingsService)
        {
            this.lobbySettingsService = lobbySettingsService;
            this.transport = transport;
            this.playerManagerService = playerManagerService;
        }

        public void SendIfChanged()
        {
            var local = playerManagerService.GetLocalPlayer();
            if (local == null)
            {
                return;
            }

            Dictionary<int, float> changed;
            ReadingOwn = true;
            try
            {
                changed = ReadChanged();
            }
            finally
            {
                ReadingOwn = false;
            }

            RefreshShownPrice();
            CatchUpWithTeam();
            if (changed == null)
            {
                return;
            }

            // Whole block, not deltas, so a missed message cannot leave mixed values.
            IGameNetworkMessage message = new PlayerStatsChanged
            {
                OwnerId = local.ConnectionId,
                Stats = new Dictionary<int, float>(lastSent)
            };

            // ReliableOrdered: nothing supersedes it, and it carries a dictionary.
            if (playerManagerService.IsLocalConnectionId(local.ConnectionId)
                && (Plugin.Instance?.NetworkHandler?.IsHost ?? false))
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>The game writes the price at the top only when a chest is bought. It also changes when a stat does, or when the
        /// player with the lowest one leaves.</summary>
        private void RefreshShownPrice()
        {
            if (Assets.Scripts.Actors.Player.MyPlayer.Instance == null || shownPrice == MoneyUtility.GetChestPrice())
            {
                return;
            }

            shownPrice = MoneyUtility.GetChestPrice();
            MoneyUtility.A_ChestPriceIncreased?.Invoke();
        }

        /// <summary>Not while there is something to choose here: those chests come first, and may make up for it.</summary>
        private void CatchUpWithTeam()
        {
            var (now, isBehind) = (UnityEngine.Time.unscaledTime, false);
            for (var i = 0; i < Patches.SameStartPatches.TeamKinds.Length; i++)
            {
                var kind = Patches.SameStartPatches.TeamKinds[i];
                var most = 0f;
                foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
                {
                    most = Math.Max(most, Math.Min(GetRemoteStat(player.ConnectionId, RollsKey + i) ?? 0f, 10_000f));
                }

                if (!(most > Patches.SameStartPatches.Count(kind)))
                {
                    continue;
                }

                isBehind = true;
                if (now > behindSince + BehindSeconds && UiManager.Instance?.encounterWindows != null && Patches.EncounterWindowPatches.Pending().Count == 0)
                {
                    Patches.SameStartPatches.CatchUp(kind, (int)most);
                }
            }

            if (!isBehind)
            {
                behindSince = now;
            }
        }

        internal static int OwnRank()
        {
            var data = DataManager.Instance == null ? null : DataManager.Instance.GetCharacterData(CharacterMenu.selectedCharacter);
            return data == null ? 0 : data.GetDisplayRank();
        }

        public void SendRank()
        {
            var local = playerManagerService.GetLocalPlayer();
            if (local == null)
            {
                return;
            }

            IGameNetworkMessage message = new PlayerStatsChanged
            {
                OwnerId = local.ConnectionId,
                Stats = new Dictionary<int, float> { [RankKey] = OwnRank() }
            };

            if (Plugin.Instance?.NetworkHandler?.IsHost ?? false)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private Dictionary<int, float> ReadChanged()
        {
            Dictionary<int, float> changed = null;
            foreach (var stat in TrackedStats)
            {
                float value;
                if (stat == BaseDamageKey)
                {
                    var me = Assets.Scripts.Actors.Player.MyPlayer.Instance;
                    if (me == null)
                    {
                        continue;
                    }

                    value = me.baseDamage;
                }
                else if (stat == ChestPriceKey)
                {
                    if (Assets.Scripts.Actors.Player.MyPlayer.Instance == null)
                    {
                        continue;
                    }

                    value = MoneyUtility.GetChestPrice();
                }
                else if (stat == ReviveSpeedKey)
                {
                    value = Helpers.ReviveSpeed.Own;
                }
                else if (stat == RankKey)
                {
                    if (lastSent.ContainsKey(stat))
                    {
                        continue; // it stays the same through a run
                    }

                    value = OwnRank();
                }
                else if (stat == ProtectedKey)
                {
                    value = Helpers.Protection.IsShown ? 1f : 0f;
                }
                else if (stat == BonkKey)
                {
                    value = Helpers.BigBonk.OwnCharge;
                }
                else if (stat == OverhealKey)
                {
                    var health = Assets.Scripts.Actors.Player.MyPlayer.Instance?.inventory?.playerHealth;
                    value = health == null || health.hp <= 0 ? 0f : (float)Math.Ceiling(health.overheal / Math.Max(1, health.maxHp) * 20f) / 20f; // in steps, because it runs out by itself
                }
                else if (stat == DamageTakenKey)
                {
                    if (!Helpers.TeamStats.IsOver && UnityEngine.Time.unscaledTime < damageTakenAt + DamageTakenSeconds)
                    {
                        continue;
                    }

                    damageTakenAt = UnityEngine.Time.unscaledTime;
                    value = (float)Helpers.TeamStats.DamageTaken;
                }
                else if (stat is RollsKey or RollsKey + 1)
                {
                    value = Patches.SameStartPatches.Count(Patches.SameStartPatches.TeamKinds[stat - RollsKey]);
                }
                else
                {
                    value = PlayerStats.GetStat((EStat)stat);
                }

                if (lastSent.TryGetValue(stat, out var previous) && previous.Equals(value)) // also when it is not a number
                {
                    continue;
                }

                lastSent[stat] = value;
                changed ??= [];
                changed[stat] = value;
            }

            return changed;
        }

        public void ApplyRemote(PlayerStatsChanged message)
        {
            if (message?.Stats == null)
            {
                return;
            }

            message.Clean(Configuration.Tunables.MAX_VOLLEY, (int)EStat.Projectiles, (int)EStat.ProjectileBounces);

            // From the lobby. After a run a guest's opens later than the host's, and had missed what everyone said before.
            if (message.Stats.Count == 1 && message.Stats.ContainsKey(RankKey) && (Plugin.Instance?.NetworkHandler?.IsHost ?? false))
            {
                SendRank();
                foreach (var (id, known) in remoteStats)
                {
                    if (id != message.OwnerId && known.TryGetValue(RankKey, out var rank))
                    {
                        transport.SendToAllClients(new PlayerStatsChanged { OwnerId = id, Stats = new Dictionary<int, float> { [RankKey] = rank } }, NetDelivery.ReliableOrdered);
                    }
                }
            }

            remoteStats.TryGetValue(message.OwnerId, out var previous);
            remoteStats[message.OwnerId] = new Dictionary<int, float>(message.Stats);

            if (message.Stats.TryGetValue(ChestPriceKey, out var price)
                && (previous == null || !previous.TryGetValue(ChestPriceKey, out var oldPrice) || oldPrice != price))
            {
                chestPriceFrame = -1;
                Plugin.Log.LogInfo($"[chest-price] {message.OwnerId} alone would pay {price}, this player {lastSent.GetValueOrDefault(ChestPriceKey)}.");
                // Shown with the next SendIfChanged. Here this player may still be without stats: the first price comes while the stage loads.
            }

            // Constant attacks that cache stats (Chunkers, Aegis) refresh only in OnStatUpdate, never called on a remote avatar.
            var changed = new List<int>();
            foreach (var stat in message.Stats)
            {
                // Not an EStat; OnStatUpdate below must never see it.
                if (stat.Key >= BaseDamageKey)
                {
                    continue;
                }

                if (previous == null
                    || !previous.TryGetValue(stat.Key, out var old)
                    || old != stat.Value)
                {
                    changed.Add(stat.Key);
                }
            }

            if (changed.Count == 0)
            {
                return;
            }

            var netPlayer = playerManagerService.GetNetPlayerByNetplayId(message.OwnerId);
            netPlayer?.OnRemoteStatsChanged(changed);
        }

        public float? GetRemoteStat(uint ownerId, int stat)
        {
            if (remoteStats.TryGetValue(ownerId, out var stats)
                && stats.TryGetValue(stat, out var value))
            {
                return value;
            }

            return null;
        }

        /// <summary>
        /// The least that anyone would pay alone, so that a chest costs the same for all. Everyone's price rises with every chest of the team,
        /// but not when a Key opened it for free, and that each machine rolls for itself: with the same gold only one could afford the next.
        /// </summary>
        public int GetTeamChestPrice(int own)
        {
            var frame = UnityEngine.Time.frameCount;
            if (frame == chestPriceFrame && own == chestPriceOwn)
            {
                return chestPrice;
            }

            var least = (float)own; // as rounded as it arrives at the others
            foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
            {
                least = System.Math.Min(least, GetRemoteStat(player.ConnectionId, ChestPriceKey) ?? least);
            }

            chestPriceFrame = frame;
            chestPriceOwn = own;
            return chestPrice = (int)least;
        }

        /// <summary>Mean: HP already scales with player count. Uses the sampled local value: runs inside <c>PlayerStatsNew.GetStat</c>.</summary>
        public float GetTeamDifficulty(float localDifficulty)
        {
            var frame = UnityEngine.Time.frameCount;
            if (frame == teamDifficultyFrame)
            {
                return teamDifficulty;
            }

            teamDifficultyFrame = frame;

            var local = lastSent.TryGetValue((int)EStat.Difficulty, out var sampled) ? sampled : localDifficulty;
            var sum = local;
            var count = 1;

            foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
            {
                var remote = GetRemoteStat(player.ConnectionId, (int)EStat.Difficulty);
                if (remote.HasValue && float.IsFinite(remote.Value)) // everyone's enemies depend on it
                {
                    sum += Math.Clamp(remote.Value, -1f, 100f);
                    count++;
                }
            }

            teamDifficulty = sum / count;
            LogTeamDifficultyIfChanged(local, count);
            return teamDifficulty;
        }

        public float GetTeamBest(EStat stat, float own)
        {
            if (stat == EStat.PowerupBoostMultiplier && lobbySettingsService.OriginalGame)
            {
                return own; // everyone's power-ups are their own there
            }

            foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
            {
                own = Math.Max(own, Math.Min(GetRemoteStat(player.ConnectionId, (int)stat) ?? own, 100f));
            }

            return own;
        }

        public float GetTeamLuck(float own)
        {
            var (sum, count) = (own, 1);
            foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
            {
                var remote = GetRemoteStat(player.ConnectionId, (int)EStat.Luck);
                if (remote.HasValue && float.IsFinite(remote.Value))
                {
                    sum += Math.Clamp(remote.Value, -1f, 100f);
                    count++;
                }
            }

            return sum / count;
        }

        // On change only; compare numbers before building strings (runs per frame).
        private void LogTeamDifficultyIfChanged(float local, int count)
        {
            if (teamDifficulty == lastLoggedTeamDifficulty && count == lastLoggedCount)
            {
                return;
            }

            lastLoggedTeamDifficulty = teamDifficulty;
            lastLoggedCount = count;

            var parts = $"own {local:0.00}";
            foreach (var player in playerManagerService.GetAllPlayersExceptLocal())
            {
                var remote = GetRemoteStat(player.ConnectionId, (int)EStat.Difficulty);
                parts += remote.HasValue
                    ? $", {player.ConnectionId} {remote.Value:0.00}"
                    : $", {player.ConnectionId} unknown";
            }

            Plugin.Log.LogInfo($"OB-26: team Difficulty {teamDifficulty:0.00} ({parts}) over {count} players");
        }

        public void Reset()
        {
            lastSent.Clear();
            remoteStats.Clear();
            teamDifficultyFrame = -1;
            chestPriceFrame = -1;
            shownPrice = 0;
            lastLoggedTeamDifficulty = float.NaN;
            lastLoggedCount = 0;
        }
    }
}
