// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections;
using System.Linq;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_VOTETOUR=1: the host is asked again and again and uses the right mouse button, which both answers and aims.</summary>
    public partial class BotController
    {
        internal static readonly bool IsVoteTour = System.Environment.GetEnvironmentVariable("TB_VOTETOUR") == "1";
        private bool voteTourStarted;

        private bool TickVoteTour(MyPlayer me)
        {
            if (!IsVoteTour || !IsAutoHost)
            {
                return false;
            }

            if (!voteTourStarted && MyTime.runTimer > 3f && TeamVote.IsPlaying())
            {
                voteTourStarted = true;
                CoroutineRunner.Instance.Run(VoteTour(me, playerManagerService.GetAllPlayersAlive().Select(p => p.ConnectionId).First(id => id != playerManagerService.GetLocalPlayer().ConnectionId)));
            }

            return true;
        }

        private static IEnumerator VoteTour(MyPlayer me, uint teammate)
        {
            var input = me.playerInput;
            // Before the question: seconds held. While it is open: seconds held. Then what must come out.
            (string Name, float Before, bool HoldsInto, float Press, bool Answers, bool AimsAfter)[] cases =
            [
                ("a hold aims and is no answer", 0f, false, 1.2f, false, false),
                ("a click is a no", 0f, false, 0.12f, true, false),
                ("a click while aiming is a no, aiming stays", 0.12f, false, 0.12f, true, true),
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
                var isRight = wasOpen && answered == c.Answers && input.aiming == c.AimsAfter && (c.Press > 1f || c.HoldsInto || c.AimsAfter ? during : !during);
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
