using System;
using System.Linq;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// One colour per player, the same on every screen and everywhere: panel, name, minimap, pings, votes, lobby and end screen.
    /// Red is left to enemies and yellow to chests and shrines.
    /// </summary>
    internal static class PlayerColours
    {
        private static readonly Color[] palette =
        [
            new(0.35f, 0.72f, 1f),    // blue
            new(1f, 0.6f, 0.2f),      // orange
            new(0.45f, 0.95f, 0.45f), // green
            new(1f, 0.5f, 0.85f),     // pink
            new(0.72f, 0.52f, 1f),    // purple
            new(0.4f, 0.95f, 0.9f),   // turquoise
        ];

        /// <summary>The team of this run, so that nobody changes colour when somebody leaves.</summary>
        private static uint[] team = [];

        internal static void StartRun() => team = Now();

        internal static void EndRun() => team = [];

        /// <summary>Of a team that is long gone, by place.</summary>
        internal static Color At(int place) => palette[place % palette.Length];

        internal static Color Of(uint player) =>
            palette[(Array.IndexOf(team.Length > 0 ? team : Now(), player) is var place and >= 0 ? (uint)place : player) % palette.Length];

        private static uint[] Now() =>
            Plugin.Services.GetRequiredService<IPlayerManagerService>().GetAllPlayers().Select(p => p.ConnectionId).OrderBy(id => id).ToArray();
    }
}
