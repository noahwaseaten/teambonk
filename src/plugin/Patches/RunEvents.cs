using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Managers;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Challenges;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Helpers;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Quests, unlocks and challenges hang on events that the game raises where a boss dies or a challenge shrine is cleared, and with a
    /// team that is the host's game alone. Every machine counts what its own trackers heard. A guest's game that heard less than the
    /// host's raises what is missing, so nothing counts twice.
    /// </summary>
    [HarmonyPatch]
    internal static class RunEvents
    {
        private enum Kind : byte
        {
            ChallengeShrine,
            BossDefeated,
            BossDefeatedInTime,
            BossesDefeated,
            GhostBoss,
            Crypt,
        }

        /// <summary>The guest's own game may still notice by itself.</summary>
        private const float WaitSeconds = 3f;

        private static readonly Dictionary<Kind, int> heard = [];
        private static readonly ISynchronizationService session = Plugin.Services.GetRequiredService<ISynchronizationService>();

        [HarmonyPostfix, HarmonyPatch(typeof(TrackStats), nameof(TrackStats.OnChallengeShrineCompleted))]
        public static void ChallengeShrine_Postfix() => OnHeard(Kind.ChallengeShrine);

        [HarmonyPostfix, HarmonyPatch(typeof(ChallengesTracker), nameof(ChallengesTracker.OnStagebossDefeated))]
        public static void BossDefeated_Postfix() => OnHeard(Kind.BossDefeated);

        [HarmonyPostfix, HarmonyPatch(typeof(AchievementTracker), nameof(AchievementTracker.OnStageBossDefeatedInTime))]
        public static void BossDefeatedInTime_Postfix(float time) => OnHeard(Kind.BossDefeatedInTime, time);

        [HarmonyPostfix, HarmonyPatch(typeof(AchievementTracker), nameof(AchievementTracker.OnStageBossDefeatedNum))]
        public static void BossesDefeated_Postfix(int numBosses) => OnHeard(Kind.BossesDefeated, numBosses);

        [HarmonyPostfix, HarmonyPatch(typeof(AchievementTracker), nameof(AchievementTracker.OnGhostBossDied))]
        public static void GhostBoss_Postfix() => OnHeard(Kind.GhostBoss);

        [HarmonyPostfix, HarmonyPatch(typeof(AchievementTracker), nameof(AchievementTracker.OnCryptSpeedrun))]
        public static void Crypt_Postfix(float cryptTime) => OnHeard(Kind.Crypt, cryptTime);

        internal static void Reset() => heard.Clear();

        private static void OnHeard(Kind what, float value = 0f)
        {
            if (!session.HasNetplaySessionInitialized())
            {
                return;
            }

            heard[what] = heard.GetValueOrDefault(what) + 1;
            Plugin.Log.LogInfo($"[run-event] {what} {value:F0}, {heard[what]} so far.");
            if (session.IsServerMode() == true)
            {
                Plugin.Services.GetRequiredService<INetTransport>().SendToAllClients(new RunEvent { What = (byte)what, Value = value, Count = heard[what] }, NetDelivery.ReliableOrdered);
            }
        }

        internal static void OnReceived(RunEvent message) => CoroutineRunner.Instance.Run(CatchUp(message));

        private static IEnumerator CatchUp(RunEvent message)
        {
            yield return new WaitForSecondsRealtime(WaitSeconds);
            var what = (Kind)message.What;
            if (!session.HasNetplaySessionInitialized() || heard.GetValueOrDefault(what) >= message.Count)
            {
                yield break;
            }

            Plugin.Log.LogInfo($"[run-event] {what} from the host: {message.Count}, here {heard.GetValueOrDefault(what)}.");
            heard[what] = message.Count - 1; // whoever joined later was not there for the others; this one is raised now and counts itself
            switch (what)
            {
                case Kind.ChallengeShrine:
                    InteractableShrineChallenge.A_Completed?.Invoke();
                    break;
                case Kind.BossDefeated:
                    EnemyManager.A_StageBossDied?.Invoke();
                    break;
                case Kind.BossDefeatedInTime:
                    FinalFightController.A_BossDefeatedTime?.Invoke(message.Value);
                    break;
                case Kind.BossesDefeated:
                    InteractableBossSpawner.A_NumBossesDefeated?.Invoke((int)message.Value);
                    break;
                case Kind.GhostBoss:
                    GraveyardBossRoom.A_BossDied?.Invoke();
                    break;
                case Kind.Crypt:
                    InteractableCryptLeave.A_FirstDungeonCompleted?.Invoke(message.Value);
                    break;
            }
        }
    }
}
