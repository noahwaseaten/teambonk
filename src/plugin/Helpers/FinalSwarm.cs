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
        internal static float EffortFor(uint player) => IsOn ? ReviveCharge.SwarmEffort(back.GetValueOrDefault(player)) : 1f;

        internal static void OnBack(uint player)
        {
            if (IsOn)
            {
                back[player] = back.GetValueOrDefault(player) + 1;
                nextLook = 0f;
                Plugin.Log.LogInfo($"[swarm] {player} is back for the {back[player]}. time; the next one takes x{EffortFor(player):F1}. Enemies: damage x{Damage:F2}, health x{Health:F2}.");
                if (Players.IsLocalConnectionId(player))
                {
                    Protection.Restart(ReviveCharge.SwarmProtectionSeconds(back[player]));
                }
            }
        }

        /// <summary>The game's own minutes; none when the host does not want it harder, and then only the revives count.</summary>
        private static float Seconds => Plugin.Services.GetRequiredService<ILobbySettingsService>().HarderSwarm
            ? MyTime.finalSwarmTimer - (before = Mathf.Min(before, MyTime.finalSwarmTimer)) : 0f;

        /// <summary>On the clock when the stage began: in Endless every stage has a swarm of its own.</summary>
        private static float before;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();

        private static bool IsForTeam => IsOn && !Players.IsAlone;

        internal static float Damage => Current().Damage;

        internal static float Health => Current().Health;

        private static (float Damage, float Health) current;
        private static float nextLook;

        /// <summary>Asked for every enemy, and there are hundreds.</summary>
        private static (float Damage, float Health) Current()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 0.5f;
                var (seconds, revives, players) = (Seconds, back.Values.Sum(), Players.GetAllPlayers().Count());
                current = IsForTeam ? (TeamScaling.SwarmDamage(seconds, revives, players), TeamScaling.SwarmHealth(seconds, revives, players)) : (1f, 1f);
            }

            return current;
        }

        internal static float Limit(float protectedSeconds) => IsOn ? Mathf.Min(protectedSeconds, MostProtectedSeconds) : protectedSeconds;

        internal static void Reset()
        {
            back.Clear();
            before = MyTime.finalSwarmTimer;
            nextLook = 0f;
        }
    }
}
