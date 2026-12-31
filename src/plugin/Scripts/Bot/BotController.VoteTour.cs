// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections;
using System.Linq;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups.Pickups;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Configuration;
using TeamBonk.Helpers;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_VOTETOUR=1: the host is asked again and again and uses the right mouse button, which both answers and aims.</summary>
    public partial class BotController
    {
        internal static readonly bool IsVoteTour = System.Environment.GetEnvironmentVariable("TB_VOTETOUR") == "1";
        private static readonly bool isCardTour = System.Environment.GetEnvironmentVariable("TB_VOTETOUR") == "2";
        private static readonly bool isCampTour = System.Environment.GetEnvironmentVariable("TB_VOTETOUR") == "3";
        private bool voteTourStarted;

        /// <summary>TB_VOTETOUR=3: everybody stands still at half health next to the host, who has a campfire.</summary>
        private IEnumerator CampTour(MyPlayer me)
        {
            var host = playerManagerService.GetAllPlayers().First(p => p.IsHost).ConnectionId;
            if (!IsAutoHost && playerManagerService.GetNetPlayerByNetplayId(host)?.Model is { } model)
            {
                me.transform.position = me.playerMovement.rb.position = (model.transform.position + (Vector3.right * (playerManagerService.GetLocalPlayer().ConnectionId == 2 ? 3f : 12f)) + (Vector3.up * 2f));
            }

            yield return new WaitForSecondsRealtime(2f);
            var health = me.inventory.playerHealth;
            health.hp = health.maxHp / 2;
            for (var i = 0; i < 8; i++)
            {
                Plugin.Log.LogInfo($"[camp] {i * 5} s: {health.hp} of {health.maxHp}, on {CampfireHeal.IsOn}.");
                if (i is 3 or 5)
                {
                    OwnShot.Take($"camp-{playerManagerService.GetLocalPlayer().ConnectionId}-{i}");
                }

                yield return new WaitForSecondsRealtime(5f);
            }
        }

        private bool TickVoteTour(MyPlayer me)
        {
            if (isCampTour && !voteTourStarted && MyTime.runTimer > 3f)
            {
                voteTourStarted = true;
                CoroutineRunner.Instance.Run(CampTour(me));
            }

            if (isCampTour && MyTime.runTimer < 60f)
            {
                return true;
            }

            if (!(IsVoteTour || isCardTour) || !IsAutoHost)
            {
                return false;
            }

            if (!voteTourStarted && MyTime.runTimer > 3f && TeamVote.IsPlaying())
            {
                voteTourStarted = true;
                var tour = isCardTour ? (System.Func<MyPlayer, uint, IEnumerator>)CardTour : VoteTour;
                CoroutineRunner.Instance.Run(tour(me, playerManagerService.GetAllPlayersAlive().Select(p => p.ConnectionId).First(id => id != playerManagerService.GetLocalPlayer().ConnectionId)));
            }

            return true;
        }

        /// <summary>What the game itself says and shows about everything on the stage that is voted on.</summary>
        private static void LogThings()
        {
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                try
                {
                    var (picture, colour) = TeamVote.IconOf(thing);
                    var greed = thing.GetComponent<InteractableShrineGreed>();
                    var stat = greed == null || greed.statEffect == null ? "" : $"effect '{greed.statEffect.GetDescription()}', short '{greed.statEffect.GetShortDescription()}'";
                    if (!thing.gameObject.name.StartsWith("Chest") && !thing.gameObject.name.StartsWith("Pot"))
                    {
                        Plugin.Log.LogInfo($"[thing] '{thing.gameObject.name}' says '{thing.GetInteractString()}'; icon {(picture == null ? "none" : $"{picture.name} {picture.width}x{picture.height} {colour}")}, bosses {1 + GameManager.Instance.bossCurses} {stat}");
                    }
                }
                catch (System.Exception ex)
                {
                    Plugin.Log.LogInfo($"[thing] {thing.gameObject.name}: {ex.Message}");
                }
            }
        }

        /// <summary>TB_VOTETOUR=2: a picture of the card for one thing of each kind on this stage, of a full team's, and power-ups for everyone.</summary>
        private static IEnumerator CardTour(MyPlayer me, uint teammate)
        {
            LogThings();
            for (byte topic = 1; topic < 10; topic++)
            {
                var thing = Il2CppFindHelper.FindAll<BaseInteractable>().FirstOrDefault(t => t.gameObject.activeInHierarchy && TeamVote.Is(t, topic));
                if (thing == null)
                {
                    continue;
                }

                while (TeamVote.IsOpen || !TeamVote.IsPlaying())
                {
                    yield return null;
                }

                yield return new WaitForSecondsRealtime(2.5f);
                var at = thing.transform.position;
                TeamVote.OnCast(new VoteCast { OwnerId = teammate, Topic = topic, X = at.x, Z = at.z, Yes = true });
                yield return new WaitForSecondsRealtime(2f);
                OwnShot.Take($"card{topic}");
                yield return new WaitForSecondsRealtime(1.3f);
                OwnShot.Take($"card{topic}-hold");
                while (TeamVote.IsOpen)
                {
                    yield return null;
                }

                yield return new WaitForSecondsRealtime(0.6f);
                OwnShot.Take($"card{topic}-result");
            }

            while (TeamVote.IsOpen || !TeamVote.IsPlaying())
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(2f);
            var mine = Plugin.Services.GetRequiredService<IPlayerManagerService>().GetLocalPlayer().ConnectionId;
            var six = new VoteState { VoteId = 200, Topic = 5, AskedBy = teammate, Voters = [teammate, 91, mine, 92, 93, 94], Yes = [teammate, 91], No = [92], Waiting = 2, NextTopic = 6, NextBy = mine };
            var panel = new Modal.VotePanel(six);
            for (var t = 0f; t < 3f; t += Time.unscaledDeltaTime)
            {
                panel.Refresh(six, t < 1.5f, t < 1.5f, 0.7f, t < 1f ? 0f : 0.6f, true, true);
                if (t > 1.5f)
                {
                    six.Yes = [teammate, 91, mine];
                }

                if (t is > 1.2f and < 1.4f || t > 2.6f)
                {
                    OwnShot.Take(t < 2f ? "six" : "six-waiting");
                    t += 0.3f;
                }

                yield return null;
            }

            panel.Close();
            foreach (var topic in new byte[] { 1, 2, 3, 7, 8 })
            {
                var state = new VoteState { VoteId = 201, Topic = topic, AskedBy = teammate, Voters = [teammate, mine, 92], Yes = [teammate], No = [] };
                ModConfig.VoteWithMouse.Value = topic != 8;
                var card = new Modal.VotePanel(state);
                ModConfig.VoteWithMouse.Value = true;
                for (var t = 0f; t < 1.2f; t += Time.unscaledDeltaTime)
                {
                    card.Refresh(state, true, true, 0.8f, 0f, false, true);
                    yield return null;
                }

                OwnShot.Take($"kind{topic}");
                yield return null;
                if (topic == 8)
                {
                    state.No = [mine, 92];
                    card.Finish(state, false);
                    yield return new WaitForSecondsRealtime(0.8f);
                    OwnShot.Take("kind9-no");
                    yield return new WaitForSecondsRealtime(1.5f);
                }
                else
                {
                    card.Close();
                }
            }

            foreach (var kind in new[] { EPickup.Stonks, EPickup.Rage, EPickup.Haste, EPickup.Shield })
            {
                PickupManager.Instance.SpawnPickup(kind, me.transform.position, 1, false);
                yield return new WaitForSecondsRealtime(3f);
                OwnShot.Take($"power-{kind}");
            }

            Plugin.Log.LogInfo("[votetour] done.");
        }

        private static IEnumerator VoteTour(MyPlayer me, uint teammate)
        {
            var input = me.playerInput;
            // Before the question: seconds held. While it is open: seconds held. Then what must come out.
            (string Name, float Before, bool HoldsInto, float Press, bool Answers, bool AimsAfter)[] cases =
            [
                ("a hold is a no and does not aim", 0f, false, 1.2f, true, false),
                ("a click turns aiming on and is no answer", 0f, false, 0.12f, false, true),
                ("a hold while aiming is a no, aiming stays", 0.12f, false, 1.2f, true, true),
                ("a hold from before the question ends with the button", 0f, true, 0f, false, false),
            ];

            for (var i = 0; i < cases.Length; i++)
            {
                var c = cases[i];
                while (TeamVote.IsOpen || !TeamVote.IsPlaying())
                {
                    yield return null;
                }

                yield return new WaitForSecondsRealtime(1.5f);
                if (input.aiming)
                {
                    yield return Press(0.12f);
                }

                if (c.Before > 0f)
                {
                    yield return Press(c.Before);
                }

                if (c.HoldsInto)
                {
                    BotInput.Hold(MyInputManager.Aim, 3f);
                    BotInput.Hold("Mouse1", 3f);
                    yield return new WaitForSecondsRealtime(0.6f);
                }

                TeamVote.OnCast(new VoteCast { OwnerId = teammate, Topic = 4, X = 1000f + (i * 50f), Z = 0f, Yes = true });
                var until = Time.unscaledTime + 8f;
                while (!TeamVote.TakesRightClick && Time.unscaledTime < until)
                {
                    yield return null;
                }

                var wasOpen = TeamVote.TakesRightClick;
                yield return new WaitForSecondsRealtime(0.3f);
                var during = input.aiming;
                if (c.Press > 0f)
                {
                    BotInput.Hold(MyInputManager.Aim, c.Press);
                    BotInput.Hold("Mouse1", c.Press);
                    yield return new WaitForSecondsRealtime(c.Press * 0.75f);
                    during = input.aiming;
                }

                yield return new WaitForSecondsRealtime(c.HoldsInto ? 2.5f : 0.7f);
                var answered = !TeamVote.TakesRightClick;
                var isRight = wasOpen && answered == c.Answers && input.aiming == c.AimsAfter && (c.HoldsInto || c.Before > 0f ? during : !during);
                Plugin.Log.LogInfo($"[votetour] {(isRight ? "RIGHT" : "WRONG")} {c.Name}: open {wasOpen}, aiming during {during}, after {input.aiming}, answered {answered}, paused {MyTime.paused}.");
            }

            Plugin.Log.LogInfo("[votetour] done.");

            static IEnumerator Press(float seconds)
            {
                BotInput.Hold(MyInputManager.Aim, seconds);
                BotInput.Hold("Mouse1", seconds);
                yield return new WaitForSecondsRealtime(seconds + 0.4f);
            }
        }
    }
}
#endif
