using System;
using System.Linq;
using HarmonyLib;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// What lies around for a quest or an unlock: the banana, the cage and its key, a character to free. The game counts it for its own
    /// player only, so everybody else's game takes its own copy too.
    /// </summary>
    internal static class SharedFinds
    {
        private const float SamePlace = 3f;

        private static readonly ISynchronizationService session = Plugin.Services.GetRequiredService<ISynchronizationService>();

        /// <returns>False when it is none of these.</returns>
        internal static bool Share(BaseInteractable used)
        {
            Find what;
            if (used.GetComponent<InteractableCage>() is { } cage && cage != null)
            {
                if (!cage.HasKey())
                {
                    return true; // it only says that a key is missing
                }

                what = Find.Cage;
            }
            else if (used.GetComponent<InteractableCageKey>() != null && !used.name.Contains("CryptKeyPickup"))
            {
                what = Find.CageKey;
            }
            else if (used.GetComponent<InteractableBananarang>() != null)
            {
                what = Find.Banana;
            }
            else if (used.GetComponent<InteractableUnlock>() != null)
            {
                what = Find.Unlock;
            }
            else
            {
                return false;
            }

            Tell(what, used.transform.position);
            return true;
        }

        private static void Tell(Find what, Vector3 at)
        {
            var message = new FoundForTeam
            {
                OwnerId = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetLocalPlayer().ConnectionId,
                What = what,
                Position = Quantizer.Quantize(at),
            };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (session.IsServerMode() == true)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }

            Plugin.Log.LogInfo($"[find] {what} for the team.");
        }

        [HarmonyPatch(typeof(DungeonPressurePlate), nameof(DungeonPressurePlate.OnTriggerEnter))]
        private static class PlatePatch
        {
            public static void Prefix(DungeonPressurePlate __instance, out bool __state) => __state = __instance.opened;

            public static void Postfix(DungeonPressurePlate __instance, bool __state)
            {
                if (!__state && __instance.opened && Plugin.CAN_SEND_MESSAGES && session.HasNetplaySessionStarted())
                {
                    Tell(Find.Plate, __instance.transform.position);
                }
            }
        }

        internal static void OnFound(FoundForTeam message)
        {
            if (!session.HasNetplaySessionStarted())
            {
                return;
            }

            var at = Quantizer.Dequantize(message.Position);
            using (Plugin.SuppressOutbound())
            {
                var isTaken = message.What switch
                {
                    Find.Cage => Take<InteractableCage>(at, cage =>
                    {
                        if (!cage.HasKey())
                        {
                            Take<InteractableCageKey>(at, key => key.Interact(), anywhere: true, IsCageKey);
                        }

                        cage.Interact();
                    }),
                    Find.CageKey => Take<InteractableCageKey>(at, key => key.Interact(), anywhere: false, IsCageKey),
                    Find.Banana => Take<InteractableBananarang>(at, banana => banana.Interact()),
                    Find.Unlock => Take<InteractableUnlock>(at, unlock => unlock.Interact()),
                    Find.Plate => Take<DungeonPressurePlate>(at, plate => plate.OnTriggerEnter(GameManager.Instance.player.playerMovement.playerCollider), anywhere: false, plate => !plate.opened),
                    _ => false,
                };
                Plugin.Log.LogInfo($"[find] {message.What} from {message.OwnerId}: {(isTaken ? "counts here too" : "not here")}.");
            }
        }

        private static bool IsCageKey(InteractableCageKey key) => !key.name.Contains("CryptKeyPickup");

        private static bool Take<T>(Vector3 at, Action<T> take, bool anywhere = false, Func<T, bool> isOne = null) where T : Component
        {
            var nearest = Il2CppFindHelper.FindAll<T>()
                .Where(t => t != null && (isOne == null || isOne(t)))
                .Select(t => (Thing: t, Distance: Vector3.Distance(t.transform.position, at)))
                .Where(t => anywhere || t.Distance < SamePlace)
                .OrderBy(t => t.Distance)
                .FirstOrDefault().Thing;
            if (nearest == null)
            {
                return false;
            }

            take(nearest);
            return true;
        }
    }
}
