using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Inventory__Items__Pickups.Items.ItemImplementations;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A teammate's campfire warms whoever sits at it, by the game's own numbers. The game asks only its own player, so every machine
    /// looks after its own here too. Of several fires the best one counts, and the player's own is already counted by the game.
    /// </summary>
    internal static class CampfireHeal
    {
        internal const float Radius = 6f;
        private const float Reach = 5f; // up and down
        private const float Interval = 0.5f;
        private static readonly Color RingColour = new(1f, 0.55f, 0.15f);

        private static readonly IPlayerManagerService playerManagerService = Plugin.Services.GetService<IPlayerManagerService>();
        private static readonly ISynchronizationService synchronizationService = Plugin.Services.GetService<ISynchronizationService>();
        private static readonly ILobbySettingsService lobbySettingsService = Plugin.Services.GetService<ILobbySettingsService>();

        private static readonly Dictionary<uint, (Vector3 At, GraveRing Ring)> fires = [];
        private static float next;
        private static float owed;

        internal static bool IsOn => synchronizationService.HasNetplaySessionStarted() && !playerManagerService.IsAlone && !lobbySettingsService.OriginalGame;

        internal static void Light(uint owner, Vector3 at)
        {
            PutOut(owner);
            if (IsOn && PerMinute(ItemsOf(owner)) > 0f)
            {
                ShrineParts.Find(); // the flames
                fires[owner] = (at, new GraveRing(at, Radius, RingColour, hasDome: false));
            }
        }

        internal static void PutOut(uint owner)
        {
            if (fires.Remove(owner, out var fire))
            {
                fire.Ring.Remove();
            }
        }

        internal static void Reset()
        {
            foreach (var owner in fires.Keys.ToList())
            {
                PutOut(owner);
            }

            owed = 0f;
        }

        internal static void Tick()
        {
            if (fires.Count == 0 || MyTime.paused || Time.time < next)
            {
                return;
            }

            next = Time.time + Interval;
            var player = GameManager.Instance == null ? null : GameManager.Instance.player;
            if (player == null || player.IsDead())
            {
                return;
            }

            var (own, best) = (0f, 0f);
            var alive = playerManagerService.GetAllPlayersAlive().Select(p => p.ConnectionId).ToHashSet();
            foreach (var owner in fires.Keys.ToList())
            {
                if (!alive.Contains(owner) || fires[owner].Ring.IsGone) // down, not here any more, or left behind on the last stage
                {
                    PutOut(owner);
                    continue;
                }

                if (playerManagerService.IsLocalConnectionId(owner))
                {
                    own = PerMinute(player.inventory.itemInventory);
                    continue;
                }

                var away = player.transform.position - fires[owner].At;
                if (Mathf.Abs(away.y) < Reach && new Vector2(away.x, away.z).sqrMagnitude < Radius * Radius)
                {
                    best = Mathf.Max(best, PerMinute(ItemsOf(owner)));
                }
            }

            owed += Mathf.Max(0f, best - own) * Interval / 60f;
            var whole = Mathf.Floor(owed);
            if (whole >= 1f)
            {
                owed -= whole;
                player.inventory.playerHealth.Heal(whole, false);
#if DEBUG
                Plugin.Log.LogInfo($"[camp] healed {whole}, {best}/min against own {own}; now {player.inventory.playerHealth.hp}.");
#endif
            }
        }

        private static ItemInventory ItemsOf(uint owner) => playerManagerService.IsLocalConnectionId(owner)
            ? GameManager.Instance?.player?.inventory?.itemInventory
            : playerManagerService.FindPlayerInventory(owner)?.itemInventory;

        private static float PerMinute(ItemInventory items)
        {
            var amount = items?.GetAmount(EItem.Campfire) ?? 0;
            return amount == 0 ? 0f : amount * (items.GetItem(EItem.Campfire)?.TryCast<ItemCampfire>()?.healthRegenPerMinutePerAmount ?? 0f);
        }
    }
}
