using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Managers;
using Assets.Scripts.Utility;
using TeamBonk.Common;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Builds are everyone's own and are never voted on. What changes the run for the whole team and cannot be taken back is:
    /// leaving the stage, summoning the boss, and the shrines that make the run harder. The fight goes on meanwhile: a notice asks, and
    /// two keys of their own answer it (on a controller the interact button, a tap for yes and holding it for no). Who is too busy to answer does not block the others. The host
    /// counts; whoever asked then does it on their own machine, as if nobody had been asked.
    /// </summary>
    internal static class TeamVote
    {
        private enum Topic : byte { None, Leave, FinalArena, Finish, Boss, Curse, Greed }

        private const float Seconds = 10f;

        /// <summary>For a guest whose host went silent.</summary>
        private const float GiveUpSeconds = Seconds + 5f;

        /// <summary>A press that was meant for something else when the question came is not an answer.</summary>
        private const float DeafSeconds = 0.4f;

        private const float HoldSeconds = 0.6f;

        private const float AskAgainSeconds = 15f;

        private static VoteState current;
        private static bool? outcome;
        private static byte lastId;
        private static BaseInteractable asked;
        private static float askAgainAt;

        /// <summary>One vote for each thing: after a yes it can be used like any other.</summary>
        private static readonly HashSet<int> agreed = [];

        /// <summary>A stage has many shrines, and who takes one mostly takes them all: one yes is enough until the next stage.</summary>
        private static readonly HashSet<Topic> agreedForStage = [];

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static ISynchronizationService Session => Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static INetTransport Transport => Plugin.Services.GetRequiredService<INetTransport>();

        internal static bool IsOpen => current != null;

        internal static VoteState Current => current;

        /// <summary>A controller has no buttons to spare, so there the interact button does it all. The test bot has only that one too.</summary>
        internal static bool UsesInteract => MyInputManager.IsUsingController()
#if DEBUG
            || Configuration.ModConfig.BotMode.Value
#endif
            ;

        /// <summary>True when the press must wait for the team.</summary>
        internal static bool Asks(BaseInteractable interactable)
        {
            var topic = TopicOf(interactable);
            if (topic == Topic.None || agreedForStage.Contains(topic) || agreed.Contains(interactable.GetInstanceID()) || Voters().Length < 2)
            {
                return false;
            }

            var me = Players.GetLocalPlayer().ConnectionId;
            var wait = askAgainAt - Time.unscaledTime;
            if (IsOpen)
            {
                // Using the same thing as the one who asks is a yes too.
                if (current.Topic == (byte)topic && CanAnswer(me))
                {
                    Send(new VoteCast { OwnerId = me, VoteId = current.VoteId, Yes = true });
                }
                else if (current.Topic != (byte)topic)
                {
                    Say("Your team is still voting");
                }
            }
            else if (wait > 0f)
            {
                Say($"Your team said no. Ask again in {Mathf.CeilToInt(wait)}");
            }
            else
            {
                asked = interactable;
                Send(new VoteCast { OwnerId = me, Topic = (byte)topic, Yes = true });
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

        internal static bool IsForStage(byte topic) => (Topic)topic is Topic.Curse or Topic.Greed;

        internal static string Question(byte topic) => (Topic)topic switch
        {
            Topic.Leave => "Leave this stage?",
            Topic.FinalArena => "Go to the final boss?",
            Topic.Finish => "Take the last portal?",
            Topic.Boss => "Summon the boss?",
            Topic.Curse => "Use cursed shrines?",
            _ => "Use greed shrines?",
        };

        private static bool CanAnswer(uint player) => outcome == null && current.Voters.Contains(player)
            && !current.Yes.Contains(player) && !current.No.Contains(player);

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
                if (IsOpen || !Session.HasNetplaySessionStarted())
                {
                    return;
                }

                lastId = (byte)(lastId == byte.MaxValue ? 1 : lastId + 1);
                Publish(new VoteState { VoteId = lastId, Topic = cast.Topic, AskedBy = cast.OwnerId, Voters = Voters(), Yes = [cast.OwnerId] }, timeUp: false);
                return;
            }

            if (current == null || current.VoteId != cast.VoteId || !CanAnswer(cast.OwnerId))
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
            var elapsed = 0f;
            var heldFor = -1f;
            var wasFree = false;
            var hasAnswered = false;
            var panel = new VotePanel(current);

            while (current != null && current.VoteId == id && outcome == null)
            {
                // Nobody loses time to a level-up in between.
                var isPaused = MyTime.paused;
                elapsed += isPaused ? 0f : Time.unscaledDeltaTime;
                if (isHost && elapsed >= Seconds)
                {
                    Publish(current, timeUp: true);
                    break;
                }

                if (elapsed >= GiveUpSeconds)
                {
                    break;
                }

                var canAnswer = !hasAnswered && CanAnswer(me);
                bool? answer = null;
                if (canAnswer && !isPaused && elapsed > DeafSeconds)
                {
                    answer = Input.GetKeyDown(ModConfig.VoteYesKey.Value) ? true : Input.GetKeyDown(ModConfig.VoteNoKey.Value) ? false : null;
                }

                // Both this frame and the last: a chest that was just opened is gone already, but the press was for the chest.
                var isFree = !isPaused && UsesInteract && IsButtonFree();
                if (!canAnswer || !isFree || !wasFree)
                {
                    heldFor = -1f;
                }
                else if (heldFor < 0f)
                {
                    heldFor = elapsed > DeafSeconds && MyInputManager.GetButtonDown(MyInputManager.Interact) ? 0f : -1f;
                }
                else
                {
                    heldFor += Time.unscaledDeltaTime;
                    var isHeld = MyInputManager.GetButton(MyInputManager.Interact);
                    if (!isHeld || heldFor >= HoldSeconds)
                    {
                        answer = !isHeld;
                    }
                }

                if (answer != null)
                {
                    hasAnswered = true;
                    canAnswer = false;
                    heldFor = -1f;
                    MenuKit.PlaySelectSfx();
                    Send(new VoteCast { OwnerId = me, VoteId = id, Yes = answer.Value });
                }

                wasFree = isFree;
                if (current != null && outcome == null)
                {
                    // The first moments of a press may still become a tap.
                    panel.Refresh(current, canAnswer, 1f - (elapsed / Seconds), (heldFor - 0.15f) / (HoldSeconds - 0.15f), !isPaused);
                }

                yield return null;
            }

            if (current == null || current.VoteId != id) // the stage or the session ended, or the next vote is here already
            {
                panel.Close();
                yield break;
            }

            var state = current;
            var passed = outcome;
            current = null;
            outcome = null;
            panel.Finish(state, passed);
            Plugin.Log.LogInfo($"[vote] {id}: {(passed == null ? "no result" : passed.Value ? "yes" : "no")} ({state.Yes.Length} to {state.No.Length}).");

            if (passed == true && IsForStage(state.Topic))
            {
                agreedForStage.Add((Topic)state.Topic);
            }

            var target = asked;
            asked = null;
            if (passed == false && state.AskedBy == me)
            {
                askAgainAt = Time.unscaledTime + AskAgainSeconds;
            }

            if (passed != true || state.AskedBy != me || target == null)
            {
                yield break;
            }

            agreed.Add(target.GetInstanceID());
            yield return null;
            while (MyTime.paused) // someone levelled up at the last moment
            {
                yield return null;
            }

            if (GameManager.Instance == null || GameManager.Instance.player == null)
            {
                yield break;
            }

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

            // From afar: the shrine counter goes up in TryInteract only.
            var thing = target.gameObject;
            var counted = InteractableCounterHelper.Take(thing);
            Session.OnInteractableUsed(target);
            target.Interact();
            InteractableCounterHelper.CountIfDispatchDidNot(thing, counted);
        }

        /// <summary>The next stage, or the end of the session.</summary>
        internal static void Stop()
        {
            current = null;
            outcome = null;
            asked = null;
            askAgainAt = 0f;
            agreed.Clear();
            agreedForStage.Clear();
        }

        /// <summary>Not in a menu or a window.</summary>
        internal static bool IsPlaying() => !MyTime.paused && GameManager.Instance.player.playerInput.CanInput()
            && !UiManager.Instance.encounterWindows.encounterInProgress && !UiManager.Instance.pause.IsPaused();

        /// <summary>And nothing in reach that the interact button would use.</summary>
        internal static bool IsButtonFree()
        {
            if (!IsPlaying())
            {
                return false;
            }

            var detect = GameManager.Instance.player.GetComponentInChildren<DetectInteractables>();
            return detect == null || detect.currentInteractable == null || !detect.currentInteractable.CanInteract();
        }

        private static void Say(string text) => CoroutineRunner.Instance.Run(SayFor2Seconds(text));

        private static IEnumerator SayFor2Seconds(string text)
        {
            ScreenTextHelper.Show(text, new Vector2(0f, -200f), fade: false);
            yield return new WaitForSecondsRealtime(2f);
            ScreenTextHelper.ClearIf(text);
        }
    }
}
