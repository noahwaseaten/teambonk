using System;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Game.Other;
using Assets.Scripts.Managers;
using Microsoft.Extensions.DependencyInjection;
using TeamBonk.Common.Messages;
using TeamBonk.Common.Messages.GameNetworkMessages;
using TeamBonk.Extensions;
using TeamBonk.Scripts.Button;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The same map again, straight from the end screen. When everybody has pressed the button, all go through the lobby by themselves:
    /// that is the way every other run starts too.
    /// </summary>
    internal static class Rematch
    {
        /// <summary>For the slowest computer in the team to load the menu.</summary>
        private const float PatienceSeconds = 60f;

        private static readonly Lazy<INetTransport> transport = new(Plugin.Services.GetRequiredService<INetTransport>);
        private static readonly Lazy<IPlayerManagerService> players = new(Plugin.Services.GetRequiredService<IPlayerManagerService>);
        private static readonly Lazy<ISynchronizationService> session = new(Plugin.Services.GetRequiredService<ISynchronizationService>);

        private static HashSet<uint> yes = [];
        private static RunConfig last;
        private static float until, nextReady;
        private static CustomButton button;
        private static GameObject restart;
        private static float labelHeight;

        /// <summary>Everybody wants to, and the lobby is only on the way.</summary>
        internal static bool IsOn => Time.unscaledTime < until;

        /// <summary>Host. A copy, because Endless changes the game's own from room to room.</summary>
        internal static void Remember(RunConfig config)
        {
            Stop();
            last = new RunConfig
            {
                mapData = config.mapData, stageData = config.stageData, mapTierIndex = config.mapTierIndex,
                musicTrackIndex = config.musicTrackIndex, challenge = config.challenge,
            };
        }

        internal static void Stop()
        {
            yes.Clear();
            until = 0f;
        }

        /// <param name="summary">The middle window of the end screen, with the game's CONFIRM.</param>
        internal static void AddButton(Transform summary)
        {
            var confirm = summary.gameObject.RuntimeGetComponentsInChildren<ButtonTextWrapper>(true).FirstOrDefault();
            if (confirm == null || players.Value.GetAllPlayers().Count() < 2)
            {
                return;
            }

            labelHeight = confirm.t_text.rectTransform.sizeDelta.y;
            button = MenuKit.CopyWithLabel(confirm.gameObject, "PlayAgainButton", Press);
            ShowVotes();
            var left = confirm.GetComponent<RectTransform>();
            var right = button.GetComponent<RectTransform>();
            const float gap = 30f;
            var (confirmWidth, width) = (left.rect.width, right.rect.width);
            var middle = left.anchoredPosition;
            var screen = UnityEngine.Object.FindObjectOfType<DeathScreen>(true);
            restart = screen == null ? null : screen.restartBtn;
            if (restart != null && restart.activeSelf && restart.transform.parent == left.parent)
            {
                middle = (middle + restart.GetComponent<RectTransform>().anchoredPosition) / 2f;
            }

            HideRestart();
            left.anchoredPosition = middle - new Vector2((width + gap) / 2f, 0f);
            right.anchoredPosition = middle + new Vector2((confirmWidth + gap) / 2f, 0f);

            var window = summary.GetComponentInParent<Window>();
            if (window != null)
            {
                window.FindAllButtonsInWindow(); // or a controller cannot get to it
            }
        }

#if DEBUG
        internal static Action TestPress => button == null ? null : Press;
#endif

        private static void Press()
        {
            var me = players.Value.GetLocalPlayer().ConnectionId;
            var vote = new PlayAgain { PlayerId = me, Yes = !yes.Contains(me) };
            if (transport.Value.IsHost() == true)
            {
                OnReceived(vote);
            }
            else
            {
                transport.Value.SendToHost(vote, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Host.</summary>
        internal static void OnReceived(PlayAgain vote)
        {
            if (!session.Value.HasRunEnded())
            {
                // The host is in the lobby already. Come along, ready.
                if (vote.Yes)
                {
                    transport.Value.SendToClient(vote.PlayerId, new PlayAgainVotes { Players = [vote.PlayerId], IsOn = true });
                }

                return;
            }

            if (vote.Yes ? yes.Add(vote.PlayerId) : yes.Remove(vote.PlayerId))
            {
                Count();
            }
        }

        /// <summary>Nobody has to wait for their answer any more.</summary>
        internal static void OnLeft(uint id)
        {
            yes.Remove(id);
            ShowVotes();
            if (transport.Value.IsHost() == true && yes.Count > 0)
            {
                Count();
            }
        }

        private static void Count()
        {
            if (IsOn)
            {
                return;
            }

            var votes = new PlayAgainVotes { Players = yes.ToArray(), IsOn = players.Value.GetAllPlayers().All(p => yes.Contains(p.ConnectionId)) };
            transport.Value.SendToAllClients(votes, NetDelivery.ReliableOrdered);
            OnReceived(votes);
        }

        internal static void OnReceived(PlayAgainVotes votes)
        {
            yes = [.. votes.Players];
            ShowVotes();
            if (votes.IsOn && yes.Contains(players.Value.GetLocalPlayer().ConnectionId))
            {
                Plugin.Log.LogInfo("[rematch] Everybody wants the same map again.");
                until = Time.unscaledTime + PatienceSeconds;
                Plugin.GoToMainMenu();
            }
        }

        /// <summary>The game's Restart does nothing with a team, and as a third button it makes the window wider than its frame.</summary>
        internal static void HideRestart()
        {
            if (restart != null && restart.activeSelf)
            {
                restart.SetActive(false);
            }
        }

        private static void ShowVotes()
        {
            if (button != null)
            {
                MenuKit.SetLabel(button, $"Play Again {yes.Count}/{players.Value.GetAllPlayers().Count()}", labelHeight);
            }
        }

        /// <summary>In the lobby, a few times a second.</summary>
        /// <returns>True when the run starts.</returns>
        internal static bool Tick(ILobbyViewService lobby)
        {
            if (!IsOn || Time.unscaledTime < nextReady)
            {
                return false;
            }

            nextReady = Time.unscaledTime + 1f;
            if (!lobby.IsLocalPlayerHost)
            {
                if (!lobby.IsLocalPlayerReady)
                {
                    lobby.ToggleLocalReady(); // again if the host came back after us, and forgot it
                }
            }
            else if (last != null && lobby.AreGuestsReady && transport.Value.AreAllPeersReady() && lobby.GetMembers().All(m => !m.IsStillInRun))
            {
                Plugin.Log.LogInfo("[rematch] Everybody is here.");
                until = 0f;
                MapController.StartNewMap(last);
                return true;
            }

            return false;
        }
    }
}
