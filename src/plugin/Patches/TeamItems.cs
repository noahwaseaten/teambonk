using System.Linq;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using Assets.Scripts.Inventory__Items__Pickups.Stats;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Items that change the map, the enemies or the time. Those are the host's, and the game asks only its own player, so in a
    /// guest's hands they did nothing. Of several players' the best one counts. The ones that are stats are in <see cref="Services.PlayerStatsSyncService.TeamBest"/>.
    /// </summary>
    [HarmonyPatch]
    internal static class TeamItems
    {
        private const float LongestFreeze = 60f;

        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();

        /// <summary>Set while a freeze comes from somewhere that every machine gets it from by itself.</summary>
        private static bool isShared;

        /// <summary>The teammate with the most of it, the same on every machine. Null if that is this player, or nobody has one.</summary>
        internal static (uint Id, ItemInventory Items)? BestTeammate(EItem item) =>
            Best(item) is { } best && !playerManagerService.IsLocalConnectionId(best.Id) ? best : null;

        private static (uint Id, ItemInventory Items)? Best(EItem item)
        {
            var own = GameManager.Instance?.player?.inventory?.itemInventory;
            if (own == null || !synchronizationService.HasNetplaySessionInitialized())
            {
                return null;
            }

            var best = playerManagerService.GetAllPlayers().ToList()
                .Select(p => (Id: p.ConnectionId, Items: playerManagerService.IsLocalConnectionId(p.ConnectionId)
                    ? own
                    : playerManagerService.FindPlayerInventory(p.ConnectionId)?.itemInventory))
                .Where(p => p.Items != null && p.Items.GetAmount(item) > 0)
                .OrderByDescending(p => p.Items.GetAmount(item)).ThenBy(p => p.Id).FirstOrDefault();
            return best.Items == null ? null : best;
        }

        /// <summary>What the item's description says about the team. Two players' Keys do not add up, so it says whose counts.</summary>
        internal static string Note(EItem item)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || playerManagerService.IsAlone)
            {
                return null;
            }

            return item switch
            {
                EItem.Beacon => "More shrines for the whole team, from whoever has the most Beacons",
                EItem.Pumpkin or EItem.OldMask => "Works for the whole team, from whoever has the most",
                EItem.Key when synchronizationService.IsSharedExperienceEnabled() => "Works for the whole team, from whoever has the most",
                EItem.Wrench => "Shrines charge faster for the whole team, from whoever has the most",
                EItem.ZaWarudo => "Freezes time for the whole team",
                EItem.SpeedBoi => "Slows down time for the whole team",
                _ => null
            };
        }

        /// <summary>Beacon and Pumpkin: more shrines and pots on the next stage, and what is in the pots.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(ItemInventory), nameof(ItemInventory.GetItem))]
        public static void GetItem_Postfix(ItemInventory __instance, EItem eItem, ref ItemBase __result)
        {
            if (eItem is not (EItem.Beacon or EItem.Pumpkin)
                || GameManager.Instance?.player?.inventory?.itemInventory?.Pointer != __instance.Pointer)
            {
                return;
            }

            var best = BestTeammate(eItem);
#if DEBUG
            Plugin.Log.LogInfo($"[team-items] {eItem}: own {__instance.GetAmount(eItem)}, best teammate {best?.Id} with {best?.Items.GetAmount(eItem)}.");
#endif

            // Not if it was asked for already: while the ring of a Beacon asks, a teammate's items stand in for this player's, and this call
            // led back here without end. The game of a guest crashed when a shrine was done and the host had the most Beacons.
            if (best != null && best.Value.Items.Pointer != __instance.Pointer)
            {
                __result = best.Value.Items.GetItem(eItem);
            }
        }

        /// <summary>Echo Shard: the host drops the XP of everybody's kills, by the items of whoever made the kill.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PickupManager), nameof(PickupManager.OnEnemyDied))]
        public static void OnEnemyDied_Prefix(Enemy enemy, out ItemInventory __state)
        {
            __state = null;
            var killer = Items.EventListenerOwnership.KillerOf(enemy);
            if (!killer.HasValue || playerManagerService.IsLocalConnectionId(killer.Value))
            {
                return;
            }

            __state = Borrow(playerManagerService.FindPlayerInventory(killer.Value)?.itemInventory);
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(PickupManager), nameof(PickupManager.OnEnemyDied))]
        public static void OnEnemyDied_Finalizer(ItemInventory __state) => GiveBack(__state);

        /// <summary>Wrench: how long a charge shrine takes. Every machine has its own circle, and the host's is the one that counts.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.FindChargeTime))]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.OnTriggerEnter))]
        public static void ChargeTime_Prefix(out ItemInventory __state) => __state = Borrow(BestTeammate(EItem.Wrench)?.Items);

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.FindChargeTime))]
        [HarmonyPatch(typeof(ChargeShrine), nameof(ChargeShrine.OnTriggerEnter))]
        public static void ChargeTime_Finalizer(ChargeShrine __instance, ItemInventory __state)
        {
            GiveBack(__state);
#if DEBUG
            Plugin.Log.LogInfo($"[team-items] shrine takes {__instance.currentChargeTime:0.00} of {__instance.chargeTime:0.00} s, borrowed {__state != null}.");
#endif
        }

        /// <summary>
        /// Key: everybody pays for a chest that somebody opens, and every machine rolled for itself, so it was free for one and not for the
        /// others, and gold and prices drifted apart. One roll for the team, that comes out the same everywhere.
        /// </summary>
        internal static bool IsFree(InteractableChest chest)
        {
            if (!synchronizationService.HasNetplaySessionStarted() || !synchronizationService.IsSharedExperienceEnabled() || Best(EItem.Key) is not { } best)
            {
                return false;
            }

            var id = DynamicData.For(chest.gameObject).Get<uint?>("netplayId") ?? 0;
            var roll = SharedRoll.Fraction(SharedRoll.Mix(playerManagerService.GetSeed(), MapController.index), (int)id);
            var chance = KeyOf(best.Items)?.currentChance ?? 0f;
#if DEBUG
            Plugin.Log.LogInfo($"[team-items] chest {id}: roll {roll:0.000} against {chance:0.000}, {best.Items.GetAmount(EItem.Key)} Key(s) of {best.Id}.");
#endif
            return roll < chance;
        }

        private static ItemKey KeyOf(ItemInventory items) => items.GetItem(EItem.Key)?.TryCast<ItemKey>();

        private static ItemInventory lentForChest;

        [HarmonyPrefix]
        [HarmonyPatch(typeof(InteractableChest), nameof(InteractableChest.Interact))]
        public static void ChestInteract_Prefix(InteractableChest __instance, out (ItemKey Key, float Chance) __state)
        {
            __state = default;
            if (!synchronizationService.HasNetplaySessionStarted() || !synchronizationService.IsSharedExperienceEnabled() || __instance.GetPrice() <= 0
                || Best(EItem.Key) is not { } best)
            {
                return;
            }

            var isFree = IsFree(__instance);
            var key = KeyOf(GameManager.Instance.player.inventory.itemInventory);
            if (key == null)
            {
                if (!isFree)
                {
                    return;
                }

                key = KeyOf(best.Items);
                lentForChest = Borrow(best.Items);
            }

            __state = (key, key.currentChance);
            key.currentChance = isFree ? 2f : 0f;
        }

        /// <summary>With instant chests the item comes inside this call, and it belongs to this player.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(InteractableChest), nameof(InteractableChest.OpenChestImplementation))]
        public static void OpenChestImplementation_Prefix()
        {
            GiveBack(lentForChest);
            lentForChest = null;
        }

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(InteractableChest), nameof(InteractableChest.Interact))]
        public static void ChestInteract_Finalizer((ItemKey Key, float Chance) __state)
        {
            OpenChestImplementation_Prefix();
            if (__state.Key != null)
            {
                __state.Key.currentChance = __state.Chance;
            }
        }

        /// <summary>For one call the game sees a teammate's items instead of this player's. Returns this player's, for <see cref="GiveBack"/>.</summary>
        private static ItemInventory Borrow(ItemInventory theirs)
        {
            var inventory = theirs == null ? null : GameManager.Instance?.player?.inventory;
            if (inventory == null)
            {
                return null;
            }

            var own = inventory.itemInventory;
            inventory.itemInventory = theirs;
            return own;
        }

        private static void GiveBack(ItemInventory own)
        {
            if (own != null)
            {
                GameManager.Instance.player.inventory.itemInventory = own;
            }
        }

        /// <summary>The freeze that is picked up reaches everybody as a pickup.</summary>
        [HarmonyPrefix]
        [HarmonyPatch(typeof(PlayerStatusEffects), nameof(PlayerStatusEffects.OnPickupTriggered), typeof(EPickup))]
        public static void OnPickupTriggered_Prefix(out bool __state) => (__state, isShared) = (isShared, true);

        [HarmonyFinalizer]
        [HarmonyPatch(typeof(PlayerStatusEffects), nameof(PlayerStatusEffects.OnPickupTriggered), typeof(EPickup))]
        public static void OnPickupTriggered_Finalizer(bool __state) => isShared = __state;

        /// <summary>
        /// Za Warudo. The enemies move on the host's machine: a guest's froze only what that guest saw, and they were hit by enemies
        /// that stood still for them.
        /// </summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerStatusEffects), nameof(PlayerStatusEffects.AddNewEffect))]
        public static void AddNewEffect_Postfix(PlayerStatusEffects __instance, StatusEffect statusEffect, float statusLengthTime)
        {
            if (isShared || statusEffect?.eStatusEffect != EStatusEffect.TimeFreeze || !synchronizationService.HasNetplaySessionStarted()
                || GameManager.Instance?.player?.inventory?.statusEffects?.Pointer != __instance.Pointer)
            {
                return;
            }

            Tell(0f, statusLengthTime);
        }

        /// <summary>Speed Boi: the same, but slowly.</summary>
        [HarmonyPostfix]
        [HarmonyPatch(typeof(MyTime), nameof(MyTime.SetTimeScale))]
        public static void SetTimeScale_Postfix(float newTimeScale, float duration)
        {
            if (!isShared && newTimeScale < 1f && synchronizationService.HasNetplaySessionStarted())
            {
                Tell(newTimeScale, duration);
            }
        }

        private static void Tell(float speed, float seconds)
        {
            var message = new TimeSlowed { OwnerId = playerManagerService.GetLocalPlayer().ConnectionId, Seconds = seconds, Speed = speed };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (synchronizationService.IsServerMode() == true)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        internal static void OnTimeSlowed(TimeSlowed message)
        {
            var effects = GameManager.Instance?.player?.inventory?.statusEffects;
            if (effects == null || !(message.Seconds > 0f) || playerManagerService.IsLocalConnectionId(message.OwnerId))
            {
                return;
            }

            isShared = true;
            try
            {
                var seconds = Mathf.Min(message.Seconds, LongestFreeze);
                if (message.Speed > 0f)
                {
                    MyTime.SetTimeScale(Mathf.Clamp(message.Speed, 0.1f, 1f), seconds);
                }
                else
                {
                    effects.AddNewEffect(new StatusEffect(EStatusEffect.TimeFreeze, MyTime.time + seconds, new Il2CppReferenceArray<StatModifier>(0)), seconds);
                }

                Plugin.Log.LogInfo($"[team-items] Time runs at x{message.Speed:0.##} for {seconds:F0} s, by {message.OwnerId}.");
            }
            finally
            {
                isShared = false;
            }
        }
    }
}
