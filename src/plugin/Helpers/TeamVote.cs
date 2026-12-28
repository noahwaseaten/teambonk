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
    /// counts; whoever asked then does it on their own machine, as if nobody had been asked. Every shrine is a vote of its own. What is
    /// asked while a vote is open waits in line (<see cref="VoteLine"/>), and the notice says what comes next.
    /// </summary>
    internal static class TeamVote
    {
        private enum Topic : byte { None, Leave, FinalArena, Finish, Boss, Curse, Greed, KeyDoor, WayOut }

        private const float Seconds = 10f;

        /// <summary>For a guest whose host went silent.</summary>
        private const float GiveUpSeconds = Seconds + 5f;

        /// <summary>A press that was meant for something else when the question came is not an answer.</summary>
        private const float DeafSeconds = 0.6f;

        private const float HoldSeconds = 0.6f;

        private const float AskAgainSeconds = 15f;

        /// <summary>Between two votes, so that everyone sees how the last one ended before the next one asks.</summary>
        private const float RestSeconds = VotePanel.ResultSeconds + VotePanel.SlideSeconds;

        private static VoteState current;
        private static bool? outcome;
        private static byte lastId;
        private static byte finishedId;

        /// <summary>What this player asked for and has no answer to yet.</summary>
        private static readonly List<BaseInteractable> asked = [];

        /// <summary>After a no, for that one thing only.</summary>
        private static readonly Dictionary<int, float> askAgainAt = [];

        /// <summary>One vote for each thing: after a yes it can be used like any other.</summary>
        private static readonly HashSet<int> agreed = [];

        /// <summary>Host only.</summary>
        private static readonly VoteLine line = new();
        private static bool isResting;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();
        private static ISynchronizationService Session => Plugin.Services.GetRequiredService<ISynchronizationService>();
        private static INetTransport Transport => Plugin.Services.GetRequiredService<INetTransport>();

        internal static bool IsOpen => current != null;

        internal static VoteState Current => current;

        /// <summary>A click of the right mouse button is a no right now. Holding it still aims, see <see cref="AimLock"/>.</summary>
        internal static bool TakesRightClick { get; private set; }

        internal static bool IsRightHeld() => Input.GetKey(KeyCode.Mouse1) || Input.GetKeyDown(KeyCode.Mouse1) // a click can be over within one frame
#if DEBUG
            || Scripts.Bot.BotInput.IsHeld("Mouse1", down: false)
#endif
            ;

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
            if (topic == Topic.None || agreed.Contains(interactable.GetInstanceID()) || Voters().Length < 2)
            {
                return false;
            }

            var me = Players.GetLocalPlayer().ConnectionId;
            var place = interactable.transform.position;
            if (IsOpen && VoteLine.IsSame(current, new VoteState { Topic = (byte)topic, X = place.x, Z = place.z }))
            {
                // Using the same thing as the one who asks is a yes too.
                if (CanAnswer(me))
                {
                    Send(new VoteCast { OwnerId = me, VoteId = current.VoteId, Yes = true });
                }

                return true;
            }

            askAgainAt.TryGetValue(interactable.GetInstanceID(), out var allowedAt);
            var wait = allowedAt - Time.unscaledTime;
            if (wait > 0f)
            {
                Banner.Show(SaidNo, new Banner.Message
                {
                    Title = "Your team said no",
                    Colour = Scripts.Modal.MenuKit.Red,
                    Detail = $"Ask again in {Mathf.CeilToInt(wait)}",
                    At = Banner.Place.Low,
                }, 2f);
                return true;
            }

            if (!asked.Contains(interactable))
            {
                asked.Add(interactable);
            }

            if (IsOpen)
            {
                MenuKit.PlaySelectSfx(); // it goes in line, which the notice shows
            }

            Send(new VoteCast { OwnerId = me, Topic = (byte)topic, X = place.x, Z = place.z, Yes = true });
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

            // These take everyone along. Without all keys the door only says so.
            var door = interactable.GetComponent<InteractableCrypt>();
            if (door != null)
            {
                return door.IsOpen() ? Topic.KeyDoor : Topic.None;
            }

            if (interactable.GetComponent<InteractableCryptLeave>() != null || interactable.GetComponent<InteractableGhostBossLeave>() != null)
            {
                return Topic.WayOut;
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
            Topic.FinalArena => Plugin.Services.GetRequiredService<IEndlessRunService>().Active ? "Go on to the next stage?" : "Go to the final boss?",
            Topic.Finish => Plugin.Services.GetRequiredService<IEndlessRunService>().Active ? "Go on to the next stage?" : "Take the last portal?",
            Topic.Boss => "Summon the boss?",
            Topic.Curse => "Use a cursed shrine?",
            Topic.KeyDoor => "Open the crypt?",
            Topic.WayOut => "Take the way out?",
            _ => "Use a greed shrine?",
        };

        /// <summary>For the line under the notice.</summary>
        internal static string Short(byte topic) => (Topic)topic switch
        {
            Topic.Leave => "Leave stage",
            Topic.FinalArena => Plugin.Services.GetRequiredService<IEndlessRunService>().Active ? "Next stage" : "Final boss",
            Topic.Finish => Plugin.Services.GetRequiredService<IEndlessRunService>().Active ? "Next stage" : "Last portal",
            Topic.Boss => "Boss",
            Topic.Curse => "Cursed shrine",
            Topic.KeyDoor => "Open crypt",
            Topic.WayOut => "Way out",
            _ => "Greed shrine",
        };

        /// <summary>After these there is nothing left on this stage to vote about.</summary>
        private static bool EndsStage(byte topic) => (Topic)topic is Topic.Leave or Topic.FinalArena or Topic.Finish or Topic.KeyDoor or Topic.WayOut;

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
                if (!Session.HasNetplaySessionStarted() || cast.Topic == (byte)Topic.None || !Enum.IsDefined((Topic)cast.Topic))
                {
                    return;
                }

                var question = new VoteState { Topic = cast.Topic, AskedBy = cast.OwnerId, X = cast.X, Z = cast.Z, Yes = [cast.OwnerId] };
                if (!IsOpen || !VoteLine.IsSame(current, question))
                {
                    var isNews = line.Add(question);
                    if (isNews && IsOpen && outcome == null)
                    {
                        Publish(current, timeUp: false); // shows what comes next
                    }

                    AskNext();
                }
                else if (CanAnswer(cast.OwnerId))
                {
                    // Asked a moment before the open vote had reached them.
                    current.Yes = [.. current.Yes, cast.OwnerId];
                    Publish(current, timeUp: false);
                }

                return;
            }

            if (current == null || current.VoteId != cast.VoteId || !CanAnswer(cast.OwnerId))
            {
                return;
            }

            if (cast.Yes)
            {
                current.Yes = [.. current.Yes, cast.OwnerId];
            }
            else
            {
                current.No = [.. current.No, cast.OwnerId];
            }

            Publish(current, timeUp: false);
        }

        /// <summary>Host only.</summary>
        private static void AskNext()
        {
            if (IsOpen || isResting || !Session.HasNetplaySessionStarted())
            {
                return;
            }

            var next = line.Next(Voters());
            if (next != null)
            {
                lastId = (byte)(lastId == byte.MaxValue ? 1 : lastId + 1);
                next.VoteId = lastId;
                Publish(next, timeUp: false);
            }
        }

        private static IEnumerator RestThenAskNext()
        {
            isResting = true;
            for (var left = RestSeconds; left > 0f; left -= MyTime.paused || Voters().Length == 0 ? 0f : Time.unscaledDeltaTime)
            {
                yield return null;
            }

            isResting = false;
            AskNext();
        }

        private static void Publish(VoteState state, bool timeUp)
        {
            state.Passed = TeamDecision.Decide(state.Voters.Length, state.Yes.Length, state.No.Length, timeUp);
            line.Describe(state);
            Transport.SendToAllClients(state, NetDelivery.ReliableOrdered);
            OnState(state);
        }

        internal static void OnState(VoteState state)
        {
            var isNew = current == null || current.VoteId != state.VoteId;
            if (state.VoteId == finishedId)
            {
                return; // given up already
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
            var playingFor = 0f;
            var hasAnswered = false;
            var (wasRight, rightSince) = (IsRightHeld(), -1f);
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

                // Who died or lost the connection meanwhile will not answer; the others need not wait for them.
                if (isHost && !isPaused && Time.frameCount % 15 == 0)
                {
                    var here = Voters();
                    var left = current.Voters.Where(v => here.Contains(v) || current.Yes.Contains(v) || current.No.Contains(v)).ToArray();
                    if (left.Length < current.Voters.Length)
                    {
                        current.Voters = left;
                        Publish(current, timeUp: false);
                    }
                }

                var canAnswer = !hasAnswered && CanAnswer(me);
                bool? answer = null;
                playingFor = IsPlaying() ? playingFor + Time.unscaledDeltaTime : 0f;

                // The second click of a double click on a window that is gone is no answer.
                TakesRightClick = canAnswer && !isPaused && elapsed > DeafSeconds && playingFor >= DeafSeconds && ModConfig.VoteWithMouse.Value;
                if (canAnswer && !isPaused && elapsed > DeafSeconds)
                {
                    answer = ModConfig.VoteWithMouse.Value
                        ? TakesRightClick && Input.GetKeyDown(KeyCode.Mouse0) ? true : null
                        : Input.GetKeyDown(ModConfig.VoteYesKey.Value) ? true : Input.GetKeyDown(ModConfig.VoteNoKey.Value) ? false : null;
                }

                // The right button also aims. Only a click that began and ended with the question open is a no.
                var isRight = IsRightHeld();
                if (!TakesRightClick)
                {
                    rightSince = -1f;
                }
                else if (isRight && !wasRight)
                {
                    rightSince = Time.unscaledTime;
                }
                else if (!isRight && rightSince >= 0f)
                {
                    answer ??= Time.unscaledTime - rightSince < AimLock.HoldSeconds ? false : null;
                    rightSince = -1f;
                }

                wasRight = isRight;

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

            TakesRightClick = false;
            if (current == null || current.VoteId != id) // the stage or the session ended, or the next vote is here already
            {
                panel.Close();
                yield break;
            }

            var state = current;
            var passed = outcome;
            current = null;
            outcome = null;
            finishedId = id;
            panel.Finish(state, passed);
            Plugin.Log.LogInfo($"[vote] {id}: {(passed == null ? "no result" : passed.Value ? "yes" : "no")} ({state.Yes.Length} to {state.No.Length}).");

            if (isHost)
            {
                if (passed == true && EndsStage(state.Topic))
                {
                    line.Clear();
                }

                CoroutineRunner.Instance.Run(RestThenAskNext());
            }

            asked.RemoveAll(thing => thing == null);
            var target = asked.Find(thing => VoteLine.IsSame(state, new VoteState { Topic = state.Topic, X = thing.transform.position.x, Z = thing.transform.position.z }));
            asked.Remove(target);
            if (state.AskedBy != me || target == null)
            {
                yield break;
            }

            if (passed == false)
            {
                askAgainAt[target.GetInstanceID()] = Time.unscaledTime + AskAgainSeconds;
            }

            if (passed != true)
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
            isResting = false;
            finishedId = 0;
            line.Clear();
            asked.Clear();
            askAgainAt.Clear();
            agreed.Clear();
        }

        /// <summary>Not in a menu or a window.</summary>
        internal static bool IsPlaying() => !MyTime.paused && GameManager.Instance is { } game && game != null && game.player != null
            && game.player.playerInput.CanInput()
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

        private const string SaidNo = "said no";
    }
}
