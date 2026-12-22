using System.Collections;
using System.Linq;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A portal takes the whole team, wherever they are and whatever they are doing. So unless everyone alive already stands
    /// by it, using it starts a short countdown that all can see. It ends early when the last one arrives.
    /// </summary>
    internal static class Departure
    {
        private const float Seconds = 10f;
        private const float TogetherDistance = 15f;

        private static Coroutine routine;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static ISynchronizationService Session => Plugin.Services.GetRequiredService<ISynchronizationService>();

        private static bool IsDeparture(BaseInteractable interactable) =>
            interactable.GetComponent<InteractablePortal>() != null
            || interactable.GetComponentInChildren<InteractablePortalFinal>() != null
            || interactable.GetComponentInChildren<InteractableBossSpawnerFinal>() != null;

        /// <summary>True when the press must wait; the countdown will use the portal itself.</summary>
        public static bool Delays(BaseInteractable interactable)
        {
            if (!interactable.CanInteract() || !IsDeparture(interactable) || IsTeamTogether(interactable.transform.position))
            {
                return false;
            }

            if (routine != null)
            {
                return true;
            }

            var me = Players.GetLocalPlayer().ConnectionId;
            var message = new DepartureStarted { OwnerId = me };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (Session.IsServerMode() == true)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }

            Plugin.Log.LogInfo("[departure] waiting for the others.");
            routine = CoroutineRunner.Instance.Run(Countdown(me, interactable));
            return true;
        }

        public static void OnStarted(DepartureStarted started)
        {
            if (Session.IsServerMode() == true)
            {
                Plugin.Services.GetRequiredService<INetTransport>().SendToAllClientsExcept(started.OwnerId, started);
            }

            if (routine == null)
            {
                routine = CoroutineRunner.Instance.Run(Countdown(started.OwnerId, null));
            }
        }

        public static void Stop()
        {
            CoroutineRunner.Instance.Stop(routine);
            routine = null;
            ScreenTextHelper.Clear();
        }

        private static bool IsTeamTogether(Vector3 at) => Players.GetAllPlayersExceptLocal().Where(p => p.Hp > 0).All(p =>
        {
            var model = Players.GetNetPlayerByNetplayId(p.ConnectionId)?.Model;
            return model == null || Vector3.Distance(model.transform.position, at) <= TogetherDistance;
        });

        /// <param name="portal">Only on the machine of the player who used it.</param>
        private static IEnumerator Countdown(uint owner, BaseInteractable portal)
        {
            var who = portal != null ? "You use the portal" : $"{Players.GetPlayer(owner)?.Name} uses the portal";
            var shown = -1;
            for (var left = Seconds; left > 0f; left -= MyTime.paused ? 0f : Time.deltaTime)
            {
                // Whoever used it fell, left, or somebody else was faster.
                if (Players.GetPlayer(owner) is not { Hp: > 0 } || Session.IsLoadingNextLevel())
                {
                    break;
                }

                if (portal != null && IsTeamTogether(portal.transform.position))
                {
                    left = 0f;
                }

                // Not over the reward windows; there the game stands still anyway.
                if (!MyTime.paused && Mathf.CeilToInt(left) != shown)
                {
                    shown = Mathf.CeilToInt(left);
                    ScreenTextHelper.Show($"{who}. Everyone leaves in {shown}", new Vector2(0f, -200f), fade: false);
                }

                yield return null;
            }

            routine = null;
            ScreenTextHelper.Clear();
            if (portal != null && portal.CanInteract() && !GameManager.Instance.player.IsDead() && !Session.IsLoadingNextLevel())
            {
                Plugin.Log.LogInfo("[departure] leaving.");
                Session.OnInteractableUsed(portal);
                portal.Interact();
            }
        }
    }
}
