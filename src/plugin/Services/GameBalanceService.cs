using TeamBonk.Common;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Managers;
using System;
using System.Linq;

namespace TeamBonk.Services
{
    public interface IGameBalanceService
    {
        public float GetCreditsTimerMultiplier();
        public float GetEnemyHpMultiplier(EEnemyFlag enemyFlag);

        /// <summary>From 1; 0 outside Endless.</summary>
        public int EndlessStage { get; }

        /// <summary>1 outside Endless and the final swarm.</summary>
        public float GetEnemyDamageMultiplier();
        public float GetFreeChestSpawnRateMultiplier();
        public int GetPickupXpValue();
        public void Initialize();
        public int GetMaxEnemiesSpawnable();
        public float GetBossLampRequiredCharge();
    }

    public enum DifficultyLevel
    {
        None,
        Duo,
        Trio,
        Quad,
        Five,
        Six
    }

    internal class GameBalanceService(IPlayerManagerService playerManagerService, IEndlessRunService endlessRunService) : IGameBalanceService
    {
        // FIX P1-4: non-allocating count; read by six multiplier getters.
        private int PlayersCount => playerManagerService.GetAlivePlayerCount();
        private const float baseBossLampInitialChargeTimeSeconds = 3.0f;

        // Instance id, not `.Pointer`: the unity-libs UnityEngine.Object does not derive from Il2CppObjectBase.
        private static int cachedStageInstanceId;
        private static int cachedStageIndex;

        /// <summary>
        /// PERF 04 item 3: memoised on the stage's identity, so it cannot go stale. <b>UNVERIFIED:</b> that stage assets outlive
        /// every caller. <b>UNVERIFIED:</b> <c>MapController.GetStageIndex()</c>'s indexing basis; check the dump before switching.
        /// </summary>
        private static int StageIndex
        {
            get
            {
                var currentStage = MapController.currentStage;
                var stageInstanceId = currentStage?.GetInstanceID() ?? 0;

                if (stageInstanceId == cachedStageInstanceId)
                {
                    return cachedStageIndex;
                }

                cachedStageInstanceId = stageInstanceId;
                cachedStageIndex = MapController.runConfig?.mapData.stages.IndexOf(currentStage) ?? 0;

                return cachedStageIndex;
            }
        }


        /// <summary>In Endless, run progress (max of index and transitions), capped at the last stage.</summary>
        private int BalanceStageIndex => endlessRunService.Active
            ? System.Math.Min(2, System.Math.Max(StageIndex, endlessRunService.Transitions))
            : StageIndex;

        /// <summary>By the room and not by the enemy: every machine has to come to the same number. A boss room is what the game puts
        /// after three stages.</summary>
        public int EndlessStage => endlessRunService.Active ? endlessRunService.Transitions + 1 : 0;

        private int GameStage => EndlessRooms.Stage(endlessRunService.CurrentRoom);

        private float GetEndlessHealth(bool boss, EEnemyFlag flag = EEnemyFlag.StageBoss) => EndlessScaling.Health(EndlessStage, GameStage, boss, EndlessRooms.IsBoss(endlessRunService.CurrentRoom), (flag & EEnemyFlag.SummonerMiniboss) != 0, (flag & EEnemyFlag.StageBoss) != 0);

        public float GetEnemyDamageMultiplier() => EndlessScaling.Damage(EndlessStage, GameStage) * FinalSwarm.Damage;

        public int GetMaxEnemiesSpawnable()
        {
            if (GameManager.Instance.IsFinalSwarm())
            {
                return 400; // the game itself goes down to 300 after two minutes
            }

            return GetDifficultyLevelByPlayers() switch
            {
                DifficultyLevel.Quad or DifficultyLevel.Five or DifficultyLevel.Six => 600,
                _ => 550, // as many as in the game alone
            };
        }

        public float GetCreditsTimerMultiplier()
        {
            float baseMultiplier = GetDifficultyLevelByPlayers() switch
            {
                DifficultyLevel.Duo => 1.01f,
                DifficultyLevel.Trio => 1.02f,
                DifficultyLevel.Quad => 1.03f,
                DifficultyLevel.Five => 1.04f,
                DifficultyLevel.Six => 1.05f,
                _ => 1.0f,
            };

            float stageMultiplier = BalanceStageIndex switch
            {
                0 => 1.0f,
                1 => 1.05f,
                2 => 1.07f,
                _ => 1.0f
            };

            return baseMultiplier * stageMultiplier;
        }

        public float GetEnemyHpMultiplier(EEnemyFlag enemyFlag)
        {
            // The game itself already makes enemies tougher with the kind, the stage, the tier and the time.
            var isBoss = (enemyFlag & EEnemyFlag.AnyBoss) != 0;
            var perPlayer = isBoss
                ? Tunables.BOSS_HP_SCALING_PER_ADDITIONAL_PLAYER
                : Tunables.HP_SCALING_PER_ADDITIONAL_PLAYER;
            // A boss is there for the whole fight, so whoever is down when it appears counts too. The crowd is lighter while somebody is
            // missing, which leaves the others room to get them up.
            var count = isBoss ? playerManagerService.GetAllPlayers().Count() : PlayersCount;
            // Every cursed shrine adds one more of the stage's boss and of each miniboss.
            var game = GameManager.Instance;
            var together = (enemyFlag & (EEnemyFlag.StageBoss | EEnemyFlag.SummonerMiniboss)) != 0 && game != null ? 1 + game.bossCurses : 1;
            // The game gives these far more than any other boss of the stage, and they run: four players took minutes, with 2.3 times that.
            var playerScaling = Patches.Enemies.ObjectBossSpawns.IsCharacterFight ? 1f : TeamScaling.Health(count, perPlayer, together);

            // In Endless that boss is the only way out of the swarm.
            var isWayOut = endlessRunService.Active && (enemyFlag & EEnemyFlag.StageBoss) != 0;
            var pace = EndlessStage > EndlessScaling.LastOfFirstMap ? EndlessPace.Health(enemyFlag, EndlessRooms.IsBoss(endlessRunService.CurrentRoom)) : 1f;
            return playerScaling * GetEndlessHealth(isBoss, enemyFlag) * pace * (isWayOut ? 1f : FinalSwarm.Health);
        }

        public float GetFreeChestSpawnRateMultiplier()
        {
            // Every chest already rewards every player there; extra ones are for when only the opener gets the item.
            if (Plugin.Instance.Mode.EnabledSharedExperience ?? false)
            {
                return 1f;
            }

            float baseMultiplier = GetDifficultyLevelByPlayers() switch
            {
                DifficultyLevel.Duo => 1.5f,
                DifficultyLevel.Trio => 1.8f,
                DifficultyLevel.Quad => 2.0f,
                DifficultyLevel.Five => 2.2f,
                DifficultyLevel.Six => 2.4f,
                _ => 1f,
            };

            float stageMultiplier = BalanceStageIndex switch
            {
                0 => 1.0f,
                1 => 1.1f,
                2 => 1.15f,
                _ => 1.0f
            };

            return baseMultiplier * stageMultiplier;
        }

        public int GetPickupXpValue()
        {
            return PlayersCount switch
            {
                1 => 1,
                >= 2 and <= 4 => 2,
                >= 5 => 3,
                _ => 1
            };
        }

        public void Initialize()
        {
            var creditsMultiplier = GetCreditsTimerMultiplier();
            var enemyHpMultiplier = GetEnemyHpMultiplier(EEnemyFlag.None);
            var chestSpawnMultiplier = GetFreeChestSpawnRateMultiplier();
            var xpValue = GetPickupXpValue();

            Plugin.Log.LogInfo($"[GameBalance] Initialized for {PlayersCount} players, Stage {StageIndex + 1} (balanced as {BalanceStageIndex + 1}), Difficulty: {GetDifficultyLevelByPlayers()}" + (endlessRunService.Active ? $", Endless stage {EndlessStage} ({endlessRunService.CurrentRoom}), enemy health x{GetEndlessHealth(false):F2} (bosses x{GetEndlessHealth(true):F2}), damage x{GetEnemyDamageMultiplier():F2}" : ""));
            Plugin.Log.LogInfo($"[GameBalance] Credits Timer Multiplier (Disabled): {creditsMultiplier:F2}x");
            Plugin.Log.LogInfo($"[GameBalance] Basic Enemy HP Base Multiplier: {enemyHpMultiplier:F2}x");
            Plugin.Log.LogInfo($"[GameBalance] Free Chest Spawn Rate Multiplier: {chestSpawnMultiplier:F2}x");

            if (Plugin.Instance.Mode.EnabledSharedExperience.HasValue && !Plugin.Instance.Mode.EnabledSharedExperience.Value)
            {
                Plugin.Log.LogInfo($"[GameBalance] XP Value: {xpValue}");
            }
        }

        private DifficultyLevel GetDifficultyLevelByPlayers()
        {
            return PlayersCount switch
            {
                2 => DifficultyLevel.Duo,
                3 => DifficultyLevel.Trio,
                4 => DifficultyLevel.Quad,
                5 => DifficultyLevel.Five,
                6 => DifficultyLevel.Six,
                _ => DifficultyLevel.None
            };
        }

        public float GetBossLampRequiredCharge()
        {
            return GetDifficultyLevelByPlayers() switch
            {
                DifficultyLevel.Duo => baseBossLampInitialChargeTimeSeconds * 2f,
                DifficultyLevel.Trio => baseBossLampInitialChargeTimeSeconds * 2.5f,
                DifficultyLevel.Quad => baseBossLampInitialChargeTimeSeconds * 3f,
                DifficultyLevel.Five => baseBossLampInitialChargeTimeSeconds * 3.5f,
                DifficultyLevel.Six => baseBossLampInitialChargeTimeSeconds * 4f,
                _ => baseBossLampInitialChargeTimeSeconds,
            };
        }

    }
}
