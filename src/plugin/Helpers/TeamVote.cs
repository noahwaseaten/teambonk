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
    /// shows what happens either way: left click picks the left one, right click the right one. Both have to be held for a moment,
    /// because people answered without reading. On a controller the interact button does both. Who is too busy to answer does not block the others. The host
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
        private const float DeafSeconds = 1f;

        private const float HoldSeconds = 0.5f;

        /// <summary>For whoever is still reading when the others have decided.</summary>
        private const float LastCallSeconds = 4f;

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

        /// <summary>Holding the right mouse button is a no right now, and doesn't aim, see <see cref="AimLock"/>.</summary>
        internal static bool TakesRightClick { get; private set; }

        private static bool isRightForVote;

        /// <summary>From a press that began with the question open until the button is let go, also when the vote is over by then.</summary>
        internal static bool OwnsRightHold => isRightForVote &= IsRightHeld();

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

        private static bool IsEndless => Plugin.Services.GetRequiredService<IEndlessRunService>().Active;

        /// <summary>What it is about.</summary>
        internal static string Title(byte topic) => (Topic)topic switch
        {
            Topic.Leave => "Portal",
            Topic.FinalArena or Topic.Finish => IsEndless ? "Portal" : "Last portal",
            Topic.Boss => "Boss portal",
            Topic.Curse => "Cursed shrine",
            Topic.KeyDoor or Topic.WayOut => "Crypt",
            _ => "Greed shrine",
        };

        /// <summary>"Stage 3", or what is special about it.</summary>
        private static string NextInEndless()
        {
            var endless = Plugin.Services.GetRequiredService<IEndlessRunService>();
            var next = endless.NextRoom;
            return EndlessRooms.IsBoss(next) ? "Big boss"
                : EndlessRooms.Map(next) != EndlessRooms.Map(endless.CurrentRoom) ? $"To the {EndlessRooms.Map(next)}"
                : EndlessRooms.Name(endless.Transitions + 1);
        }

        /// <summary>What happens either way. Never "yes" and "no": people answered those without reading what for.</summary>
        internal static (string Yes, string No) Choices(byte topic, BaseInteractable thing)
        {
            var bosses = 1 + (GameManager.Instance == null ? 0 : GameManager.Instance.bossCurses);
            return (Topic)topic switch
            {
                Topic.Boss => (bosses == 1 ? "Boss fight" : $"{bosses} bosses", "Not yet"),
                Topic.Curse => ($"{bosses + 1} bosses", bosses == 1 ? "1 boss" : $"{bosses} bosses"),
                Topic.Greed => (Difficulty(thing), "Leave it"),
                Topic.KeyDoor => ("Go in", "Not now"),
                Topic.WayOut => ("Leave", "Stay"),
                Topic.FinalArena when !IsEndless => ("Final boss", "Stay here"),
                Topic.Finish when !IsEndless => ("End the run", "Stay here"),
                Topic.Leave or Topic.FinalArena or Topic.Finish when IsEndless => (NextInEndless(), "Stay here"),
                _ => ("Next stage", "Stay here"),
            };
        }

#if DEBUG
        internal static bool Is(BaseInteractable thing, byte topic) => TopicOf(thing) == (Topic)topic;
#endif

        /// <summary>The game's own "5% Difficulty" without the colours, and short enough for the tile.</summary>
        private static string Difficulty(BaseInteractable thing)
        {
            var greed = thing == null ? null : thing.GetComponentInChildren<InteractableShrineGreed>();
            var words = greed == null || greed.statEffect == null ? null : greed.statEffect.GetShortDescription();
            return string.IsNullOrEmpty(words) ? "Harder" : "+" + System.Text.RegularExpressions.Regex.Replace(words, "<[^>]*>", "").Trim().TrimStart('+').Replace("Difficulty", "harder");
        }

        /// <summary>The thing on this machine, or null.</summary>
        internal static BaseInteractable Find(VoteState vote) => Il2CppFindHelper.FindAll<BaseInteractable>().FirstOrDefault(thing =>
        {
            if (thing == null || !thing.gameObject.activeInHierarchy)
            {
                return false;
            }

            var at = thing.transform.position;
            return VoteLine.IsSame(vote, new VoteState { Topic = vote.Topic, X = at.x, Z = at.z }) && TopicOf(thing) == (Topic)vote.Topic;
        });

        /// <summary>What the minimap shows for it, and in which colour.</summary>
        internal static (Texture Picture, Color Colour) IconOf(BaseInteractable thing)
        {
            if (thing == null)
            {
                return (null, Color.white);
            }

            GameObject icon = null;
            if (thing.GetComponentInChildren<InteractableShrineCursed>() is { } cursed && cursed != null)
            {
                icon = cursed.minimapIcon;
            }
            else if (thing.GetComponentInChildren<InteractableShrineGreed>() is { } greed && greed != null)
            {
                icon = greed.minimapIcon;
            }
            else if (thing.GetComponentInChildren<InteractableBossSpawner>() is { } boss && boss != null)
            {
                icon = boss.minimapIcon;
            }
            else if (Il2CppFindHelper.RuntimeGetComponentsInChildren<MinimapIcon>(thing.gameObject, true).FirstOrDefault() is { } other && other != null)
            {
                icon = other.gameObject;
            }

            var drawn = icon == null ? null : Il2CppFindHelper.RuntimeGetComponentsInChildren<Renderer>(icon, true).FirstOrDefault();
#if DEBUG
            Plugin.Log.LogInfo($"[thing] {thing.gameObject.name}: icon {(icon == null ? "none" : icon.name)}, drawn by {(drawn == null ? "nothing" : drawn.name)}, {(drawn == null || drawn.sharedMaterial == null ? "" : $"{drawn.sharedMaterial.shader.name} {drawn.sharedMaterial.mainTexture?.name}")}");
#endif
            var material = drawn == null ? null : drawn.sharedMaterial;
            return material == null ? (null, Color.white) : (material.mainTexture, material.HasProperty("_Color") ? material.color : Color.white);
        }

        /// <summary>After these there is nothing left on this stage to vote about.</summary>
        private static bool EndsStage(byte topic) => (Topic)topic is Topic.Leave or Topic.FinalArena or Topic.Finish or Topic.KeyDoor or Topic.WayOut;

        private static bool CanAnswer(uint player) => outcome == null && current.Voters.Contains(player)
            && !current.Yes.Contains(player) && !current.No.Contains(player);

        /// <summary>Everyone alive and at their keyboard whose link works.</summary>
        private static uint[] Voters() =>
            Players.GetAllPlayersAlive().Select(p => p.ConnectionId).Where(id => !Transport.IsSuspended(id) && !TeamBreak.IsAway(id)).ToArray();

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
            var isTapNo = false;
            var isHeldNo = false;
            var wasFree = false;
            var playingFor = 0f;
            var hasAnswered = false;
            var lastCallAt = -1f;
            var wasNoHeld = true; // held since before the question, it is no answer
            var panel = new VotePanel(current);

            while (current != null && current.VoteId == id && outcome == null)
            {
                // Nobody loses time to a level-up in between.
                var isPaused = MyTime.paused;
                elapsed += isPaused ? 0f : Time.unscaledDeltaTime;
                var isLastCall = TeamDecision.IsLastCall(current.Voters.Length, current.Yes.Length, current.No.Length);
                lastCallAt = !isLastCall ? -1f : lastCallAt < 0f ? elapsed : lastCallAt;
                var ends = isLastCall ? Mathf.Min(Seconds, lastCallAt + LastCallSeconds) : Seconds;
                if (isHost && elapsed >= ends)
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
                var canPress = canAnswer && !isPaused && elapsed > DeafSeconds && playingFor >= DeafSeconds;
                var byMouse = ModConfig.VoteWithMouse.Value;
                TakesRightClick = canPress && byMouse;
                var isNoHeld = byMouse ? IsRightHeld() : Input.GetKey(ModConfig.VoteNoKey.Value);
                var isNoPressed = canPress && isNoHeld && !wasNoHeld;
                wasNoHeld = isNoHeld;
                isRightForVote |= isNoPressed && byMouse;

                // Both this frame and the last: a chest that was just opened is gone already, but the press was for the chest.
                var isFree = !isPaused && UsesInteract && IsButtonFree();
                var yesKey = byMouse ? KeyCode.Mouse0 : ModConfig.VoteYesKey.Value;
                if (!canPress || (isTapNo && (!isFree || !wasFree)))
                {
                    heldFor = -1f;
                    isTapNo = false;
                }
                else if (heldFor < 0f)
                {
                    isTapNo = isFree && wasFree && MyInputManager.GetButtonDown(MyInputManager.Interact);
                    isHeldNo = !isTapNo && isNoPressed;
                    heldFor = isTapNo || isHeldNo || Input.GetKeyDown(yesKey) ? 0f : -1f;
                }
                else
                {
                    heldFor += Time.unscaledDeltaTime;
                    if (heldFor >= HoldSeconds)
                    {
                        answer = !isHeldNo;
                    }
                    else if (!(isTapNo ? MyInputManager.GetButton(MyInputManager.Interact) : isHeldNo ? isNoHeld : Input.GetKey(yesKey)))
                    {
                        answer = isTapNo ? false : null;
                        if (isHeldNo && byMouse && heldFor < AimLock.HoldSeconds)
                        {
                            AimLock.Tap();
                        }

                        heldFor = -1f;
                        isTapNo = false;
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
                    panel.Refresh(current, canAnswer, canPress, (ends - elapsed) / Seconds, heldFor / HoldSeconds, isHeldNo, !isPaused);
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
            if (target == null && passed != null)
            {
                target = Find(state);
            }

            // For everyone: whoever asked may be down by now, and a no was not only meant for them.
            if (target != null && passed == false)
            {
                askAgainAt[target.GetInstanceID()] = Time.unscaledTime + AskAgainSeconds;
            }

            if (target != null && passed == true)
            {
                agreed.Add(target.GetInstanceID());
            }

            if (state.AskedBy != me || target == null || passed != true)
            {
                yield break;
            }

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
        internal static bool IsPlaying() => !MyTime.paused && !Afk.IsTyping && GameManager.Instance is { } game && game != null && game.player != null
            && game.player.playerInput.CanInput()
            && !UiManager.Instance.encounterWindows.encounterInProgress && !UiManager.Instance.pause.IsPaused();

        /// <summary>And nothing in reach that the interact button would use.</summary>
        private static DetectInteractables detect;

        internal static bool IsButtonFree()
        {
            if (!IsPlaying())
            {
                return false;
            }

            if (detect == null) // new with every stage; asked for every frame
            {
                detect = GameManager.Instance.player.GetComponentInChildren<DetectInteractables>();
            }

            return detect == null || detect.currentInteractable == null || !detect.currentInteractable.CanInteract();
        }

        private const string SaidNo = "said no";
    }
}
