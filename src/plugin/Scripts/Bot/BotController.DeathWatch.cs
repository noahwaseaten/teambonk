#if DEBUG
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    public partial class BotController
    {
        private static readonly bool deathWatch = System.Environment.GetEnvironmentVariable("TB_DEATHWATCH") == "1";
        private float deathWatchFrom = -1f, deathWatchNext;

        private static string Rb(Assets.Scripts.Actors.Player.MyPlayer player)
        {
            var rb = player.playerMovement.rb;
            return $"{rb.rotation.eulerAngles} kinematic {rb.isKinematic} {rb.interpolation} {rb.constraints}";
        }

        /// <summary>TB_DEATHWATCH: how the local body stands during the end of a run, ten times a second.</summary>
        private void TickDeathWatch()
        {
            var manager = GameManager.Instance;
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
            if (at > 9f || Time.unscaledTime < deathWatchNext)
            {
                return;
            }

            deathWatchNext += 0.1f;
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
