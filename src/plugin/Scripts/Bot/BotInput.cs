// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>The test bot's input this frame, fed to the game by <c>BotInputPatches</c>. Main thread only.</summary>
    internal static class BotInput
    {
        /// <summary>Movement stick, x = right, y = forward, length at most 1.</summary>
        internal static Vector2 Move;

        internal static bool Jump;

        private static readonly System.Collections.Generic.Dictionary<string, (int Frame, float Until)> held = [];

        /// <summary>Presses any button of the game from the next frame on, for so many seconds; 0 lets go.</summary>
        internal static void Hold(string action, float seconds, int framesLater = 1) => held[action] = (Time.frameCount + framesLater, Time.unscaledTime + seconds);

        internal static bool IsHeld(string action, bool down) => action != null && held.TryGetValue(action, out var press)
            && (down ? Time.frameCount == press.Frame : Time.frameCount >= press.Frame && Time.unscaledTime < press.Until);

        private static bool interactLatched;
        private static int interactTargetId;

        /// <summary>Latches one press, landing only while <paramref name="targetId"/> is still the current interactable.</summary>
        internal static void PressInteract(int targetId)
        {
            interactLatched = true;
            interactTargetId = targetId;
        }

        /// <summary>True exactly once after a press, and only while its target is <paramref name="currentId"/>.</summary>
        internal static bool ConsumeInteract(int? currentId)
        {
            if (!interactLatched || currentId != interactTargetId)
            {
                return false;
            }

            interactLatched = false;
            return true;
        }

        private static int votedOn;
        private static float voteFrom;
        private static float voteHold;
        private static float nextPing = 60f;
        private static int pressFrame = -1;
        private static bool votePressed;
        private static bool refusedOnce;

        /// <summary>Answers a team vote with the real button: a no to the first question about leaving, a yes to all others.</summary>
        internal static bool HoldsForVote(bool down)
        {
            var vote = Helpers.TeamVote.Current;
            if (vote == null)
            {
                // In the open field the same button is a ping.
                if (down && Time.unscaledTime >= nextPing)
                {
                    nextPing = Time.unscaledTime + 7f;
                    pressFrame = Time.frameCount;
                }

                return down && pressFrame == Time.frameCount;
            }

            if (BotController.IsVoteTour)
            {
                return false; // answers with the mouse
            }

            if (votedOn != vote.VoteId)
            {
                var refuses = vote.Topic == 1 && !refusedOnce && System.Environment.GetEnvironmentVariable("TB_QUESTS") != "scene";
                refusedOnce |= refuses;
                votedOn = vote.VoteId;
                votePressed = false;
                voteFrom = Time.unscaledTime + 3f;
                voteHold = refuses ? 0.2f : 1.2f;
            }

            // Again and again: next to a chest the button means the chest.
            var isHeld = Time.unscaledTime >= voteFrom && (Time.unscaledTime - voteFrom) % 2f < voteHold;
            votePressed &= isHeld;
            if (!down)
            {
                return isHeld;
            }

            // As with a real key, everyone who asks in this frame hears of it.
            if (isHeld && !votePressed)
            {
                votePressed = true;
                pressFrame = Time.frameCount;
            }

            return isHeld && pressFrame == Time.frameCount;
        }

        /// <summary>Drops a press that has not landed yet.</summary>
        internal static void CancelInteract() => interactLatched = false;

        internal static void Clear()
        {
            Move = Vector2.zero;
            interactLatched = false;
        }
    }
}
#endif
