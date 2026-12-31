// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Game.Combat.EnemyDebuffs;
using Assets.Scripts.Saves___Serialization.Progression.Achievements;
using Assets.Scripts.Saves___Serialization.Progression.Challenges;
using Assets.Scripts.Saves___Serialization.Progression.Stats;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_COUNTS=1: what the game hears of a run for its quests, on this machine, and through whom.</summary>
    [HarmonyPatch]
    internal static class QuestCounts
    {
        private static readonly bool isOn = System.Environment.GetEnvironmentVariable("TB_COUNTS") == "1";
        private static readonly string[] tooOften = ["OnTick", "Tick", "OnLateFixedUpdate", "OnStatUpdate", "OnXpAdded", "OnProjectileSpawned", "OnEnemyDamaged", "OnEnemyDamage", "OnGoldChange", "OnMainMenuOpened"];
        private static readonly SortedDictionary<string, int> counts = [];
        private static float nextAt;
        private static bool hasDropped;
        private static int bossSeen;

        public static bool Prepare() => isOn;

        /// <summary>Only those whose machine code is their own: OnFinalSwarmStart, OnChestBought and OnPickupTriggered of the tracker are empty.</summary>
        public static IEnumerable<MethodBase> TargetMethods() =>
            new[] { typeof(AchievementTracker), typeof(TrackStats), typeof(ChallengesTracker) }
                .SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                .Where(m => (m.Name.StartsWith("On") || m.Name == "CompleteChallenge") && !tooOften.Contains(m.Name)
                    && (m.DeclaringType != typeof(AchievementTracker) || m.Name is not ("OnFinalSwarmStart" or "OnChestBought" or "OnPickupTriggered")));

        public static void Postfix(MethodBase __originalMethod)
        {
            var by = Plugin.Services.GetRequiredService<ITrackerService>().GetCurrentPlayerId();
            var mine = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var who = by == null ? "" : mine.IsLocalConnectionId(by.Value) ? " (me)" : " (teammate)";
            var name = $"{__originalMethod.DeclaringType.Name}.{__originalMethod.Name}{who}";
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        private static string At(Component thing) => System.FormattableString.Invariant($"({thing.transform.position.x:F0}, {thing.transform.position.y:F0}, {thing.transform.position.z:F0})");

        internal static void Tick()
        {
            if (!isOn || Time.unscaledTime < nextAt)
            {
                return;
            }

            var mine = Plugin.Services.GetRequiredService<IPlayerManagerService>();

            nextAt = Time.unscaledTime + 15f;
            var session = Plugin.Services.GetRequiredService<ISynchronizationService>();
            if (session.HasNetplaySessionStarted() && session.IsServerMode() == true) // the bots alone take far too long
            {
                foreach (var (id, enemy) in Plugin.Services.GetRequiredService<IEnemyManagerService>().GetAllRegisteredEnemies().ToArray())
                {
                    if (enemy != null && !enemy.IsDead() && enemy.IsStageBoss() && bossSeen++ < 3)
                    {
                        Plugin.Log.LogInfo($"[bonk-boss] {enemy.hp:F0} of {enemy.maxHp:F0} at {At(enemy)}, frozen {enemy.HasDebuff(EDebuff.Freeze)}.");
                        if (bossSeen == 1)
                        {
                            Helpers.BigBonk.TestFill();
                            Helpers.BigBonk.TestPress = true;
                        }
                    }
                    else if (enemy != null && !enemy.IsDead() && (enemy.enemyFlag & (EEnemyFlag.StageBoss | EEnemyFlag.Challenge)) != 0)
                    {
                        session.HitEnemy(id, mine.GetLocalPlayer().ConnectionId, "Test", enemy.maxHp + 1f, 0f);
                    }
                }
            }

            if (session.HasNetplaySessionStarted() && session.IsServerMode() == true && !hasDropped && GameManager.Instance?.player is { } me)
            {
                hasDropped = true;
                var at = me.transform.position;
                for (var kind = EPickup.Health; kind <= EPickup.Magnet; kind++)
                {
                    var place = at + (Quaternion.Euler(0f, 45f * (int)kind, 0f) * Vector3.forward * 60f);
                    PickupManager.Instance.SpawnPickup(kind, place, 1, false, 0f);
                }
            }

            foreach (var pickup in Helpers.Il2CppFindHelper.FindAll<Pickup>().Where(p => p.gameObject.activeInHierarchy && p.ePickup is not (EPickup.Xp or EPickup.Gold or EPickup.Silver)))
            {
                var icons = Helpers.Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(pickup.gameObject, true).Where(r => r.gameObject.layer == LayerMask.NameToLayer("Minimap") || r.name.Contains("inimap"));
                Plugin.Log.LogInfo($"[powerups] {pickup.ePickup} at {At(pickup)}, icons: {string.Join(" ", icons.Select(r => $"{r.name}/{LayerMask.LayerToName(r.gameObject.layer)}/{r.enabled && r.gameObject.activeInHierarchy}/{r.transform.localScale.x:F1}"))}");
            }

            foreach (var shrine in Helpers.Il2CppFindHelper.FindAll<InteractableShrineMagnet>())
            {
                Plugin.Log.LogInfo($"[powerups] magnet shrine at {At(shrine)}, used {shrine.done}, icon {shrine.minimapIcon != null && shrine.minimapIcon.activeInHierarchy}");
            }

            Plugin.Log.LogInfo("[counts] " + string.Join("; ", counts.Select(c => $"{c.Key} {c.Value}")));
            var warudos = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetRemoteInventories().Select(i => i.itemInventory.GetAmount(Assets.Scripts.Inventory__Items__Pickups.Items.EItem.ZaWarudo));
            Plugin.Log.LogInfo($"[counts] Za Warudos: own {GameManager.Instance?.player?.inventory?.itemInventory?.GetAmount(Assets.Scripts.Inventory__Items__Pickups.Items.EItem.ZaWarudo)}, teammates' {string.Join(" ", warudos)}");
            Plugin.Log.LogInfo("[counts] stats: " + string.Join(", ", System.Enum.GetValues<EMyStat>().Select(s => (s, RunStats.GetStat(s))).Where(s => s.Item2 != 0).Select(s => $"{s.s} {s.Item2}")));
        }
    }
}
#endif
