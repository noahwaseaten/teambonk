using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Services;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The most that each teammate's game has sent at once, in the log from 1,000 on, each time it doubles. Only to know what a real run reaches: a limit against made-up
    /// numbers that is set without that would sooner or later hit somebody who plays well.
    /// </summary>
    internal static class Peaks
    {
        private static readonly Dictionary<(uint, string), float> most = [];

        internal static void Reset() => most.Clear();

        internal static void Note(uint player, string what, float amount)
        {
            if (amount >= 1000f && amount >= 2f * most.GetValueOrDefault((player, what))
                && Plugin.Services.GetRequiredService<IPlayerManagerService>().GetPlayer(player) != null)
            {
                most[(player, what)] = amount;
                Plugin.Log.LogInfo($"[peak] {player}: {amount:0} {what} at once, stage {Assets.Scripts.Managers.MapController.index + 1}");
            }
        }
    }
}
