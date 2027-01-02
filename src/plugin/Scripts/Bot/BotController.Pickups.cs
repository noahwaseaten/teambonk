#if DEBUG
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using Assets.Scripts.Actors.Player;
using Microsoft.Extensions.DependencyInjection;
using MonoMod.Utils;
using System.Collections.Generic;
using System.Linq;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    public partial class BotController
    {
        /// <summary>TB_PICKUPS=1: every kind of power-up in turn, next to one player and then the other, and one chest under the ground.</summary>
        private static readonly bool pickupTour = System.Environment.GetEnvironmentVariable("TB_PICKUPS") == "1";
        private float nextPickup, nextPickupReport;
        private int pickupsDropped;

        private void TickPickups(MyPlayer me)
        {
            if (!pickupTour || stageStartTime <= 0f || Time.time - stageStartTime < 10f || Time.time < nextPickup || me.IsDead())
            {
                return;
            }

            nextPickup = Time.time + 1f;
            var other = playerManagerService.GetAllPlayersExceptLocal().Select(p => playerManagerService.GetNetPlayerByNetplayId(p.ConnectionId)).FirstOrDefault(p => p != null && p.Model != null);
            var at = pickupsDropped % 2 == 0 || other == null ? me.transform.position : other.Model.transform.position;
            var kinds = System.Enum.GetValues<EPickup>().Where(k => k is not (EPickup.Xp or EPickup.Gold)).ToArray();
            PickupManager.Instance.SpawnPickup(kinds[pickupsDropped / 2 % kinds.Length], at + (Vector3.up * 0.5f), 1, false);
            if (pickupsDropped == 10)
            {
                Plugin.Log.LogInfo($"[pickup-test] a chest under the ground, player at height {me.transform.position.y:F1}.");
                EffectManager.Instance.SpawnChestForcePosition(EffectManager.Instance.openChestNormal, me.transform.position + (Vector3.right * 9f) + (Vector3.down * 8f));
            }
            else if (pickupsDropped == 12)
            {
                Plugin.Log.LogInfo($"[pickup-test] a chest on the ground, player at height {me.transform.position.y:F1}.");
                EffectManager.Instance.SpawnChest(EffectManager.Instance.openChestNormal, me.transform.position + (Vector3.left * 9f) + Vector3.up);
            }

            pickupsDropped++;
        }

        /// <summary>Both copies: what is on its way to a teammate, or arrived there and was never confirmed.</summary>
        private void ReportPickups()
        {
            if (!pickupTour || Time.time < nextPickupReport || GameManager.Instance?.player == null)
            {
                return;
            }

            nextPickupReport = Time.time + 4f;
            var theirs = Plugin.Services.GetRequiredService<IPickupManagerService>().GetAll()
                .Where(p => p.Pickup != null && DynamicData.For(p.Pickup).Get<uint?>("ownerId") is { } owner && playerManagerService.IsRemoteConnectionId(owner))
                .Select(p => p.Id).ToList();
            Plugin.Log.LogInfo($"[pickup-test] on their way to teammates: {string.Join(" ", theirs.Take(60))}.");
        }
    }
}
#endif
