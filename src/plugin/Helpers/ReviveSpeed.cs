using Assets.Scripts.Inventory__Items__Pickups.Items;
using Assets.Scripts.Menu.Shop;
using TeamBonk.Common;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// How fast this player pulls others out of their graves and digs themselves out. Charge shrines offer it (Patches/ReviveUpgrade)
    /// and every Medkit gives a little. The game knows nothing of it; the team is told along with the other stats.
    /// </summary>
    internal static class ReviveSpeed
    {
        internal const float PerMedkit = 0.1f;

        private static float fromShrines;
        private static bool saidMedkit;

        internal static bool IsFull => Own >= ReviveCharge.MaxSpeed;

        /// <summary>1 is normal.</summary>
        internal static float Own
        {
            get
            {
                var items = GameManager.Instance?.player?.inventory?.itemInventory;
                return ReviveCharge.LimitSpeed(1f + fromShrines + (items == null ? 0f : PerMedkit * items.GetAmount(EItem.Medkit)));
            }
        }

        internal static float Of(uint player) => Plugin.Services.GetRequiredService<IPlayerManagerService>().IsLocalConnectionId(player)
            ? Own
            : ReviveCharge.LimitSpeed(Plugin.Services.GetRequiredService<IPlayerStatsSyncService>().GetRemoteStat(player, PlayerStatsSyncService.ReviveSpeedKey) ?? 1f);

        internal static void Add(float amount)
        {
            fromShrines += amount;
            Plugin.Log.LogInfo($"[revive] this player's revive speed is x{Own:F2} now.");
        }

        /// <summary>The item itself says nothing about it, so it is said once a run.</summary>
        internal static void NoteMedkit()
        {
            if (!saidMedkit && Banner.Shown == null && !Plugin.Services.GetRequiredService<IPlayerManagerService>().IsAlone)
            {
                saidMedkit = true;
                Banner.ShowNews(new Banner.Message
                {
                    Title = $"+{PerMedkit * 100f:F0}% Revive Speed",
                    Colour = Scripts.Modal.MenuKit.Green,
                    Detail = "Your medkit also helps your team up faster",
                    Picture = DataManager.Instance.GetItem(EItem.Medkit)?.GetIcon(),
                }, 3f);
            }
        }

        internal static void Reset()
        {
            fromShrines = 0f;
            saidMedkit = false;
        }
    }
}
