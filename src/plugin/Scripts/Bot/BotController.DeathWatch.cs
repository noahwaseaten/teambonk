#if DEBUG
using System.Linq;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Interactables;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    public partial class BotController
    {
        private static readonly bool deathWatch = System.Environment.GetEnvironmentVariable("TB_DEATHWATCH") == "1";
        private float deathWatchFrom = -1f, deathWatchNext;

        /// <summary>TB_ENDPICK=host or guest: that one goes down and has a choice open while the other dies too, with no last stand left.</summary>
        private static readonly string endPick = System.Environment.GetEnvironmentVariable("TB_ENDPICK");
        private float endPickDownAt = -1f, endPickOverAt = -1f;
        private int endPickStep;

        private bool TickEndPick()
        {
            var me = GameManager.Instance?.player;
            if (endPick == null || me == null || me.inventory == null)
            {
                return false;
            }

            var now = Time.unscaledTime;
            var isChooser = (endPick == "host") == IsAutoHost;
            if (synchronizationService.HasRunEnded())
            {
                endPickOverAt = endPickOverAt < 0f ? now : endPickOverAt;
                var left = UiManager.Instance?.encounterWindows;
                if (endPickStep < 3 && now > endPickOverAt + 2.5f && left != null)
                {
                    endPickStep = 3;
                    Plugin.Log.LogInfo($"[endpick] picks after the end: {left.encounterInProgress}.");
                    if (left.encounterInProgress)
                    {
                        left.RewardFinished(); // what a click in it leads to, for the player who still had it on the screen
                    }
                }

                return false;
            }

            if (!synchronizationService.HasNetplaySessionStarted() || Time.timeSinceLevelLoad < 15f)
            {
                return false;
            }

            InteractableReviver.TestNoLastStand();
            if (isChooser)
            {
                if (endPickStep == 0)
                {
                    endPickStep = 1;
                    endPickDownAt = now;
                    me.inventory.playerHealth.KillPlayer();
                }
                else if (endPickStep == 1 && now > endPickDownAt + 4f)
                {
                    endPickStep = 2;
                    Plugin.Log.LogInfo("[endpick] three levels while down.");
                    me.inventory.playerXp.AddXp(60);
                }

                return endPickStep > 0; // it never picks
            }

            var isOtherDown = playerManagerService.GetAllPlayersExceptLocal().Any(p => p.Hp == 0);
            endPickDownAt = !isOtherDown ? -1f : endPickDownAt < 0f ? now : endPickDownAt;
            if (endPickStep == 0 && isOtherDown && now > endPickDownAt + 11f)
            {
                endPickStep = 1;
                Plugin.Log.LogInfo("[endpick] the last one dies.");
                me.inventory.playerHealth.KillPlayer();
            }

            return false;
        }

        private float mouseFrom = -1f;
        private int mouseStep;

        /// <summary>The mouse on one player's row of the end screen after the other. The log must name each of them.</summary>
        private void TickEndMouse()
        {
            if (FindObjectOfType<DeathStatsUi>() == null || Modal.TeamDetails.TestRows == 0)
            {
                (mouseFrom, mouseStep) = (-1f, 0);
                return;
            }

            mouseFrom = mouseFrom < 0f ? Time.unscaledTime + 1f : mouseFrom;
            if (Time.unscaledTime < mouseFrom || mouseStep > 2 * Modal.TeamDetails.TestRows)
            {
                return;
            }

            mouseFrom = Time.unscaledTime + 1f;
            var row = mouseStep / 2;
            if (row == Modal.TeamDetails.TestRows)
            {
                Modal.TeamDetails.TestMouse = null;
            }
            else if (mouseStep % 2 == 0)
            {
                Modal.TeamDetails.TestMouse = Modal.TeamDetails.TestCentre(row);
            }
            else
            {
                OwnShot.Take($"end-{(IsAutoHost ? "host" : "guest")}-{row}");
            }

            mouseStep++;
        }

        private static string Rb(Assets.Scripts.Actors.Player.MyPlayer player)
        {
            var rb = player.playerMovement.rb;
            return $"{rb.rotation.eulerAngles} kinematic {rb.isKinematic} {rb.interpolation} {rb.constraints}";
        }

        private bool wasStill;

        /// <summary>When the game stands still and when it goes on. Both copies have to say the same; artifacts/still.py compares them.</summary>
        private void TickStill()
        {
            var isStill = GameManager.Instance != null && synchronizationService.HasNetplaySessionStarted() && Assets.Scripts.Utility.MyTime.paused;
            if (deathWatch && isStill != wasStill)
            {
                wasStill = isStill;
                Plugin.Log.LogInfo($"[still] {System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()} {(isStill ? 1 : 0)}");
            }
        }

        /// <summary>TB_DEATHWATCH: how the local body stands during the end of a run, ten times a second.</summary>
        private void TickDeathWatch()
        {
            TickStill();
            var manager = GameManager.Instance;
            if (endPick != null)
            {
                TickEndMouse();
            }

            if (!deathWatch || manager == null || !manager.isGameOver || manager.player == null)
            {
                deathWatchFrom = -1f;
                return;
            }

            if (deathWatchFrom < 0f)
            {
                deathWatchFrom = deathWatchNext = Time.unscaledTime;
            }

            var at = Time.unscaledTime - deathWatchFrom;
            if (at > 15f || Time.unscaledTime < deathWatchNext)
            {
                return;
            }

            deathWatchNext += 0.2f;
            var windows = UiManager.Instance?.encounterWindows;
            Plugin.Log.LogInfo($"[endpick] {at:F1}s hp {manager.player.inventory.playerHealth.hp} dead {manager.player.IsDead()} at {manager.player.transform.position.x:F1} {manager.player.transform.position.y:F1} {manager.player.transform.position.z:F1}"
                + $" damage {TeamStats.Mine().Damage:F0} window {windows?.encounterInProgress} queue {windows?.rewardQueue?.Count} paused {Assets.Scripts.Utility.MyTime.paused} x{Time.timeScale:F2} screen {WindowManager.activeWindow?.name} stats {FindObjectOfType<DeathStatsUi>() != null}");
            var look = manager.player.playerRenderer;
            var body = look.rendererObject;
            var animator = look.animator;
            Plugin.Log.LogInfo($"[death] {at:F1}s player {manager.player.transform.eulerAngles} look {look.transform.localEulerAngles} on {look.gameObject.activeInHierarchy}"
                + $" body {(body == null ? "-" : body.transform.localEulerAngles.ToString())} wanted {look.desiredLookRotation.eulerAngles}"
                + $" rb {Rb(manager.player)}"
                + $" animator {(animator == null ? "-" : $"{animator.enabled} x{animator.speed:F2} {animator.updateMode} state {animator.GetCurrentAnimatorStateInfo(0).shortNameHash} at {animator.GetCurrentAnimatorStateInfo(0).normalizedTime:F2}")}"
                + $" time x{Time.timeScale:F2} paused {Assets.Scripts.Utility.MyTime.paused} window {WindowManager.activeWindow?.name}");
        }
    }
}
#endif
