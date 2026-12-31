using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Utility;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The final swarm is there to end the run. What keeps a team alive over choices and revives would let it go on forever there, so
    /// everything that protects is short, a revive freezes nobody, and each one of the same player takes longer than the last.
    /// </summary>
    internal static class FinalSwarm
    {
        private const float MostProtectedSeconds = 3f;

        /// <summary>By player, on every machine: how often they were brought back in this swarm.</summary>
        private static readonly Dictionary<uint, int> back = [];

        internal static bool IsOn => GameManager.Instance != null && GameManager.Instance.IsFinalSwarm();

        /// <summary>How many times longer than usual this player's grave takes.</summary>
        internal static int EffortFor(uint player) => IsOn ? ReviveCharge.SwarmEffort(back.GetValueOrDefault(player)) : 1;

        internal static void OnBack(uint player)
        {
            if (IsOn)
            {
                back[player] = back.GetValueOrDefault(player) + 1;
                Plugin.Log.LogInfo($"[swarm] {player} is back for the {back[player]}. time; the next one takes x{EffortFor(player)}. Enemies: damage x{Damage:F2}, health x{Health:F2}.");
            }
        }

        /// <summary>The game's own minutes; none with Original game on, where only the revives count.</summary>
        private static float Seconds => Plugin.Services.GetRequiredService<ILobbySettingsService>().OriginalGame ? 0f : MyTime.finalSwarmTimer;

        private static bool IsForTeam => IsOn && !Plugin.Services.GetRequiredService<IPlayerManagerService>().IsAlone;

        internal static float Damage => IsForTeam ? TeamScaling.SwarmDamage(Seconds, back.Values.Sum()) : 1f;

        internal static float Health => IsForTeam ? TeamScaling.SwarmHealth(Seconds, back.Values.Sum()) : 1f;

        internal static float Limit(float protectedSeconds) => IsOn ? Mathf.Min(protectedSeconds, MostProtectedSeconds) : protectedSeconds;

        internal static void Reset() => back.Clear();
    }
}
