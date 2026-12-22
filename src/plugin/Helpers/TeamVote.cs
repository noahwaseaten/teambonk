using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Scripts;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Builds are everyone's own and are never voted on. What changes the run for the whole team and cannot be taken back is:
    /// leaving the stage, summoning the boss, and the shrines that make the run harder. The game stops for a few seconds and
    /// everyone alive answers. The host counts; whoever asked then does it on their own machine, as if nobody had been asked.
    /// </summary>
    internal static class TeamVote
    {
        private enum Topic : byte { None, Leave, FinalArena, Finish, Boss, Curse, Greed }

        private const float Seconds = 12f;

        /// <summary>For a guest whose host went silent.</summary>
        private const float GiveUpSeconds = Seconds + 5f;

        /// <summary>Whoever was running sideways when the question came has not answered it.</summary>
        private const float DeafSeconds = 0.5f;

        private const float AskAgainSeconds = 15f;

        private static VoteState current;
        private static bool? outcome;
        private static byte lastId;
        private static BaseInteractable asked;
        private static float askAgainAt;

        /// <summary>One vote for each thing: after a yes it can be used like any other.</summary>
        private static readonly HashSet<int> agreed = [];

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static ISynchronizationService Session => Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static IEncounterService Rounds => Plugin.Services.GetRequiredService<IEncounterService>();
        private static INetTransport Transport => Plugin.Services.GetRequiredService<INetTransport>();

        internal static bool IsOpen => current != null;

        /// <summary>True when the press must wait for the team.</summary>
        internal static bool Asks(BaseInteractable interactable)
        {
            var topic = TopicOf(interactable);
            if (topic == Topic.None || agreed.Contains(interactable.GetInstanceID()) || Voters().Length < 2)
            {
                return false;
            }

            var wait = askAgainAt - Time.unscaledTime;
            if (wait > 0f)
            {
                Say($"Your team said no. Ask again in {Mathf.CeilToInt(wait)}");
            }
            else if (!IsOpen)
            {
                asked = interactable;
                Send(new VoteCast { OwnerId = Players.GetLocalPlayer().ConnectionId, Topic = (byte)topic, Yes = true });
            }

            return true;
        }

        private static Topic TopicOf(BaseInteractable interactable)
        {
            if (!interactable.CanInteract())
            {
                return Topic.None;
            }

            // Not "in children" for these two: the portal is a child of the boss altar.
            if (interactable.GetComponent<InteractablePortal>() != null)
            {
                return Topic.Leave;
            }

            var altar = interactable.GetComponent<InteractableBossSpawner>();
            if (altar != null)
            {
                var isUsed = altar.portal.activeSelf || (altar.bossEnemies != null && altar.bossEnemies.Count > 0);
                return isUsed ? Topic.None : Topic.Boss;
            }

            if (interactable.GetComponentInChildren<InteractableBossSpawnerFinal>() != null)
            {
                return Topic.FinalArena;
            }

            if (interactable.GetComponentInChildren<InteractablePortalFinal>() != null)
            {
                return Topic.Finish;
            }

            var cursed = interactable.GetComponentInChildren<InteractableShrineCursed>();
            if (cursed != null)
            {
                return cursed.done ? Topic.None : Topic.Curse;
            }

            var greed = interactable.GetComponentInChildren<InteractableShrineGreed>();
            return greed != null && !greed.done ? Topic.Greed : Topic.None;
        }

        internal static string Question(byte topic) => (Topic)topic switch
        {
            Topic.Leave => "Leave this stage?",
            Topic.FinalArena => "Go to the final boss?",
            Topic.Finish => "Leave through the last portal?",
            Topic.Boss => "Summon the boss?",
            Topic.Curse => "Use the cursed shrine?",
            _ => "Use the greed shrine?",
        };

        internal static string Meaning(byte topic) => (Topic)topic switch
        {
            Topic.Leave or Topic.FinalArena => "Everyone goes. What is left here stays here",
            Topic.Finish => "Everyone goes",
            Topic.Boss => "The whole team has to fight it",
            _ => "The run gets harder for everyone",
        };

        /// <summary>Everyone alive whose link works.</summary>
        private static uint[] Voters() =>
            Players.GetAllPlayersAlive().Select(p => p.ConnectionId).Where(id => !Transport.IsSuspended(id)).ToArray();

        private static void Send(VoteCast cast)
        {
            if (Session.IsServerMode() == true)
            {
                OnCast(cast);
            }
            else
            {
                Transport.SendToHost(cast, NetDelivery.ReliableOrdered);
            }
        }

        /// <summary>Host only.</summary>
        internal static void OnCast(VoteCast cast)
        {
            if (cast.VoteId == 0)
            {
                // Everyone is choosing a reward, or on the way out already: they can ask again in a moment.
                if (IsOpen || !Session.HasNetplaySessionStarted() || Rounds.IsWaiting || IsChoosing())
                {
                    return;
                }

                lastId = (byte)(lastId == byte.MaxValue ? 1 : lastId + 1);
                Publish(new VoteState { VoteId = lastId, Topic = cast.Topic, AskedBy = cast.OwnerId, Voters = Voters(), Yes = [cast.OwnerId] }, timeUp: false);
                return;
            }

            if (current == null || current.VoteId != cast.VoteId || !current.Voters.Contains(cast.OwnerId)
                || current.Yes.Contains(cast.OwnerId) || current.No.Contains(cast.OwnerId))
            {
                return;
            }

            Publish(new VoteState
            {
                VoteId = current.VoteId,
                Topic = current.Topic,
                AskedBy = current.AskedBy,
                Voters = current.Voters,
                Yes = cast.Yes ? [.. current.Yes, cast.OwnerId] : current.Yes,
                No = cast.Yes ? current.No : [.. current.No, cast.OwnerId],
            }, timeUp: false);
        }

        private static void Publish(VoteState state, bool timeUp)
        {
            state.Passed = TeamDecision.Decide(state.Voters.Length, state.Yes.Length, state.No.Length, timeUp);
            Transport.SendToAllClients(state, NetDelivery.ReliableOrdered);
            OnState(state);
        }

        internal static void OnState(VoteState state)
        {
            var isNew = current == null || current.VoteId != state.VoteId;
            if (isNew && state.Passed != null)
            {
                return;
            }

            current = state;
            outcome = state.Passed;
            if (isNew)
            {
                Plugin.Log.LogInfo($"[vote] {state.VoteId}: {(Topic)state.Topic}, asked by {state.AskedBy}, {state.Voters.Length} voters.");
                CoroutineRunner.Instance.Run(Run(state.VoteId));
            }
        }

        private static IEnumerator Run(byte id)
        {
            var me = Players.GetLocalPlayer().ConnectionId;
            var isHost = Session.IsServerMode() == true;
            var startedAt = Time.unscaledTime;
            var hasAnswered = current.AskedBy == me || !current.Voters.Contains(me);
            var wasNeutral = false;
            var panel = new VotePanel(current);
            MyTime.Pause();

            while (current != null && current.VoteId == id && outcome == null)
            {
                var elapsed = Time.unscaledTime - startedAt;
                if (isHost && elapsed >= Seconds)
                {
                    Publish(current, timeUp: true);
                    break;
                }

                if (elapsed >= GiveUpSeconds)
                {
                    break;
                }

                // In a shop or the pause menu a click means something else.
                var direction = IsWindowOpen() || UiManager.Instance.pause.IsPaused() ? 0 : CameraSwitcher.ReadDirection();
                wasNeutral |= direction == 0;
                if (!hasAnswered && direction != 0 && wasNeutral && elapsed > DeafSeconds)
                {
                    hasAnswered = true;
                    MenuKit.PlaySelectSfx();
                    Send(new VoteCast { OwnerId = me, VoteId = id, Yes = direction < 0 });
                }

                panel.Refresh(current, me, Mathf.Clamp01(1f - (elapsed / Seconds)));
                yield return null;
            }

            panel.Close();
            if (current == null || current.VoteId != id) // the stage or the session ended, or the next vote is here already
            {
                yield break;
            }

            var state = current;
            var passed = outcome;
            current = null;
            outcome = null;

            Plugin.Log.LogInfo($"[vote] {id}: {(passed == null ? "no result" : passed.Value ? "yes" : "no")} ({state.Yes.Length} to {state.No.Length}).");
            if (!IsChoosing() && !Rounds.IsWaiting)
            {
                MyTime.Unpause();
                Protection.Start(1f);
            }

            var target = asked;
            asked = null;
            if (passed == false)
            {
                Say("The team said no");
                if (state.AskedBy == me)
                {
                    askAgainAt = Time.unscaledTime + AskAgainSeconds;
                }
            }

            if (passed != true || state.AskedBy != me || target == null)
            {
                yield break;
            }

            agreed.Add(target.GetInstanceID());
            yield return null; // the game takes input again from the next frame on
            var player = GameManager.Instance.player;
            if (target == null || player.IsDead() || !target.CanInteract() || !Session.HasNetplaySessionStarted())
            {
                yield break;
            }

            var detect = player.GetComponentInChildren<DetectInteractables>();
            if (detect != null && detect.currentInteractable == target)
            {
                detect.TryInteract(); // comes through Asks again, and passes
                yield break;
            }

            Session.OnInteractableUsed(target);
            target.Interact();
        }

        /// <summary>The next stage, or the end of the session.</summary>
        internal static void Stop()
        {
            if (IsOpen)
            {
                MyTime.Unpause();
            }

            current = null;
            outcome = null;
            asked = null;
            askAgainAt = 0f;
            agreed.Clear();
        }

        private static bool IsWindowOpen()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            return windows != null && windows.encounterInProgress;
        }

        /// <summary>In a window that stops the game for everyone.</summary>
        private static bool IsChoosing() => IsWindowOpen() && !Rounds.IsPersonal;

        private static void Say(string text) => CoroutineRunner.Instance.Run(SayFor2Seconds(text));

        private static IEnumerator SayFor2Seconds(string text)
        {
            ScreenTextHelper.Show(text, new Vector2(0f, -200f), fade: false);
            yield return new WaitForSecondsRealtime(2f);
            ScreenTextHelper.ClearIf(text);
        }
    }
}
