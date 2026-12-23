using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Utility;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// One player's pause menu cannot stop everyone's game, but when the whole team has it open, the game stops until the first one
    /// closes it. The same while somebody chooses what came while they were down: they would be attacked over it. Everyone tells the others what they are busy with, which their panels show too, and works this out alone.
    /// </summary>
    internal static class TeamBreak
    {
        private static readonly Vector2 textPosition = new(0f, -430f);

        private static readonly Dictionary<uint, Busy> busy = [];
        private static Busy mine;
        private static string shownText;

        /// <summary>For the log: how many are choosing, 0 for the menu, -1 for no break.</summary>
        private static int reason = -1;

        /// <summary>The game stands still because of this, and not because of a reward.</summary>
        internal static bool IsOn { get; private set; }

        internal static bool IsSomebodyChoosing => IsOn && reason > 0;

        internal static Busy Of(uint player) => busy.GetValueOrDefault(player);

        internal static void OnBusy(PlayerBusy message) => busy[message.OwnerId] = message.With;

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            var players = Plugin.Services.GetRequiredService<IPlayerManagerService>();
            var ui = UiManager.Instance;
            var me = players.GetLocalPlayer();
            if (me == null || ui == null || ui.pause == null || ui.encounterWindows == null)
            {
                return;
            }

            // Alone, the menu pauses by itself, as in the game.
            if (players.IsAlone)
            {
                if (IsOn && !ui.encounterWindows.encounterInProgress && !ui.pause.IsPaused())
                {
                    MyTime.Unpause(); // whoever the game waited for has left
                }

                IsOn = false;
                reason = -1;
                Say(null);
                return;
            }

            var inWindow = ui.encounterWindows.encounterInProgress;
            var now = Patches.EncounterWindowPatches.IsCatchingUp ? Busy.Choosing
                : ui.pause.IsPaused() ? Busy.Menu
                : inWindow && Plugin.Services.GetRequiredService<IEncounterService>().IsPersonal ? Busy.Shop
                : Patches.EncounterWindowPatches.IsAway ? Busy.Away
                : Busy.No;
            if (now != mine)
            {
                mine = now;
                Send(new PlayerBusy { OwnerId = me.ConnectionId, With = now });
            }

            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            var isHost = Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == true;
            var team = players.GetAllPlayers().Select(p => p.ConnectionId).Where(id => id == me.ConnectionId || !transport.IsSuspended(id)).ToList();
            var inMenu = team.Count(id => Of(id) == Busy.Menu);
            var choosing = team.Where(id => Of(id) == Busy.Choosing).ToList();
            if (inMenu == team.Count || choosing.Count > 0)
            {
                IsOn = true; // first: without shared XP only this lets a pause through
                if (!MyTime.paused)
                {
                    MyTime.Pause();
                }

                if (reason != choosing.Count)
                {
                    reason = choosing.Count;
                    Plugin.Log.LogInfo(reason == 0 ? "[break] The whole team is in the menu: the game stands still."
                        : $"[break] {string.Join(", ", choosing)} chooses what came while they were down: the game stands still.");
                }
            }
            else if (IsOn)
            {
                IsOn = false;
                reason = -1;
                Plugin.Log.LogInfo("[break] Over.");
                Patches.PauseUiPatches.WaitingOver();
                // A reward that everyone chooses ends its own pause; the fight goes on around a shop.
                if (!inWindow || Plugin.Services.GetRequiredService<IEncounterService>().IsPersonal)
                {
                    MyTime.Unpause();
                }
            }

            var others = string.Join(", ", choosing.Where(id => id != me.ConnectionId).Select(id => players.GetPlayer(id)?.Name));
            Say(others.Length > 0 && Plugin.Instance.CameraSwitcher.IsFollowingTarget ? null // DownedPanel
                : others.Length > 0 && now != Busy.Choosing ? $"The game waits: {others} is choosing what they missed\n<size=60%>You can look around and open the map"
                : now != Busy.Menu || Plugin.Services.GetRequiredService<IEncounterService>().IsWaiting ? null
                : IsOn ? "Team break: the game is paused"
                : $"The game goes on! It pauses when everyone opens this menu ({inMenu}/{team.Count})"
                    + (isHost ? "\nYou are the host: if you exit, the run ends for everyone" : ""));
        }

        private static void Send(PlayerBusy message)
        {
            OnBusy(message);
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == true)
            {
                transport.SendToAllClients(message, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(message, NetDelivery.ReliableOrdered);
            }
        }

        private static void Say(string text)
        {
            if (text == shownText)
            {
                return;
            }

            if (text != null)
            {
                ScreenTextHelper.Show(text, textPosition, fade: false);
            }
            else
            {
                ScreenTextHelper.ClearIf(shownText);
            }

            shownText = text;
        }

        internal static void Reset()
        {
            Patches.LookAround.Reset();
            busy.Clear();
            mine = Busy.No;
            IsOn = false;
            reason = -1;
            Say(null);
        }
    }
}
