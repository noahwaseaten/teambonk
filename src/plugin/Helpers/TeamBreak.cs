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
        private const string Id = "break";

        private static readonly Dictionary<uint, Busy> busy = [];
        private static Busy mine;

        /// <summary>For the log: how many are choosing, 0 for the menu, -1 for no break.</summary>
        private static int reason = -1;
        private static float since;

        /// <summary>The game stands still because of this, and not because of a reward.</summary>
        internal static bool IsOn { get; private set; }

        internal static bool IsSomebodyChoosing => IsOn && reason > 0;

        internal static Busy Of(uint player) => busy.GetValueOrDefault(player);

        /// <summary>At no key, or gone /afk: nobody waits for them and nobody asks them.</summary>
        internal static bool IsAway(uint player) => Of(player) == Busy.Away;

        /// <summary>When somebody was last in a shop. Who chooses right after it was in there when everybody else did.</summary>
        private static readonly Dictionary<uint, float> shoppedAt = [];

        private static bool CameFromShop(uint player) => shoppedAt.TryGetValue(player, out var at) && busySince.GetValueOrDefault(player) < at + 2f;

        internal static void OnBusy(PlayerBusy message)
        {
            if (Of(message.OwnerId) == Busy.Shop)
            {
                shoppedAt[message.OwnerId] = Time.unscaledTime;
            }

            busy[message.OwnerId] = message.With;
            busySince[message.OwnerId] = Time.unscaledTime;
        }

        internal static void Forget(uint player)
        {
            busy.Remove(player);
            busySince.Remove(player);
            shoppedAt.Remove(player);
        }

        /// <summary>Somebody came back and knows nothing of what the others are doing: they would wait for a player who is AFK.</summary>
        internal static void TellAgain() => mine = Busy.No;

        /// <summary>For how long a teammate has been choosing something that stops everyone. Negative while nobody is.</summary>
        internal static float RoundSeconds
        {
            get
            {
                var longest = -1f;
                foreach (var (player, with) in busy)
                {
                    if (with == Busy.Round && !Plugin.Services.GetRequiredService<IPlayerManagerService>().IsLocalConnectionId(player)
                        && !Plugin.Services.GetRequiredService<INetTransport>().IsSuspended(player) && !IsStuck(player))
                    {
                        longest = Mathf.Max(longest, Time.unscaledTime - busySince.GetValueOrDefault(player));
                    }
                }

                return longest;
            }
        }

        /// <summary>It ends for all at once, and word of the next one comes after it.</summary>
        internal static void RoundOver()
        {
            foreach (var player in busy.Where(b => b.Value == Busy.Round).Select(b => b.Key).ToList())
            {
                busy[player] = Busy.No;
            }

            mine = mine == Busy.Round ? Busy.No : mine;
        }

        private static readonly Dictionary<uint, float> busySince = [];

        /// <summary>Their own game gives up well before that. This is for one that no longer says anything.</summary>
        private static bool IsStuck(uint player) => Time.unscaledTime > busySince.GetValueOrDefault(player)
            + Plugin.Services.GetRequiredService<ILobbySettingsService>().ChoiceSeconds + 30f;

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
            var encounters = Plugin.Services.GetRequiredService<IEncounterService>();
            var now = Afk.IsOn ? Busy.Away
                : Patches.EncounterWindowPatches.IsCatchingUp ? Busy.Choosing
                : ui.pause.IsPaused() && ui.pause.current != ui.pause.map ? Busy.Menu // two looks at the map are no break
                : inWindow && encounters.IsPersonal ? Patches.EncounterWindowPatches.IsPicking ? Busy.Picking : Busy.Shop
                : inWindow && encounters.IsSharedRound && !encounters.IsWaiting ? Busy.Round
                : Patches.EncounterWindowPatches.IsAway ? Busy.Away
                : Busy.No;
            if (now != mine)
            {
                mine = now;
                Send(new PlayerBusy { OwnerId = me.ConnectionId, With = now });
            }
            else if (now == Busy.No && !IsOn && Time.frameCount % 6 != 0)
            {
                return; // in the fight, a look at the others a few times per second is enough
            }

            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            var isHost = Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == true;
            var team = players.GetAllPlayers().Select(p => p.ConnectionId).Where(id => id == me.ConnectionId || !transport.IsSuspended(id)).ToList();
            var isNobodyThere = team.All(id => Of(id) is Busy.Menu or Busy.Away);
            var choosing = team.Where(id => Of(id) == Busy.Choosing && !IsStuck(id)).ToList();
            if (isNobodyThere || choosing.Count > 0)
            {
                IsOn = true; // first: without shared XP only this lets a pause through
                if (!MyTime.paused)
                {
                    MyTime.Pause();
                }

                if (reason != choosing.Count)
                {
                    reason = choosing.Count;
                    since = Time.unscaledTime;
                    Plugin.Log.LogInfo($"[break] {System.DateTime.Now:HH:mm:ss} " + (reason == 0 ? "The whole team is in the menu or away: the game stands still."
                        : $"{string.Join(", ", choosing)} chooses what they missed in a shop or while down: the game stands still."));
                }
            }
            else if (IsOn)
            {
                IsOn = false;
                reason = -1;
                Plugin.Log.LogInfo($"[break] Over after {Time.unscaledTime - since:F0} s.");
                Patches.PauseUiPatches.WaitingOver();
                // A reward that everyone chooses ends its own pause; the fight goes on around a shop.
                if (!inWindow || encounters.IsPersonal)
                {
                    MyTime.Unpause();
                }
            }

            var others = choosing.Where(id => id != me.ConnectionId).ToArray();
            Say(others.Length > 0 && now != Busy.Choosing ? inWindow ? null : Banner.Choosing(others, Time.unscaledTime - since, missed: others.All(CameFromShop) ? "They were in the shop while you chose" : null)
                : now != Busy.Menu || encounters.IsWaiting ? null
                : ui.pause.current != ui.pause.main ? null // it would lie across the settings and the map
                : new Banner.Message
                {
                    Title = IsOn ? "Paused for everyone" : "Your team is still fighting!",
                    Colour = IsOn ? Scripts.Modal.MenuKit.Green : Scripts.Modal.MenuKit.Orange,
                    Detail = IsOn ? "The game goes on when somebody resumes" : "Pauses once everyone is in the menu",
                    Players = [.. team],
                    Dimmed = team.Where(id => Of(id) is not (Busy.Menu or Busy.Away)).ToArray(),
                    At = Banner.Place.Bottom,
                });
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

        private static void Say(Banner.Message message)
        {
            if (message != null)
            {
                Banner.Show(Id, message);
            }
            else
            {
                Banner.Clear(Id);
            }
        }

        internal static void Reset()
        {
            Patches.LookAround.Reset();
            Afk.Reset();
            busy.Clear();
            shoppedAt.Clear();
            mine = Busy.No;
            IsOn = false;
            reason = -1;
            Say(null);
        }
    }
}
