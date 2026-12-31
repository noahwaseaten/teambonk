#if DEBUG
using System.Collections;
using System.Linq;
using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Utility;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_CROWDSCENE=1, before the crowd: both copies fill, start, join and land a Team Bonk. TB_GALLERY=solo: aiming in a run alone.</summary>
    public partial class BotController
    {
        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static WaitForSecondsRealtime Pause(float seconds) => new(seconds);

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static IEnumerator BonkScene()
        {
            var who = IsAutoHost ? "host" : "guest";
            yield return Pause(20f);
            OwnShot.Take($"bonk-{who}-0-filling");
            yield return Pause(1f);
            if (IsAutoHost)
            {
                BigBonk.TestFill();
            }

            for (var i = 0; i < 200 && !BigBonk.TestIsReady; i++)
            {
                yield return Pause(0.1f);
            }

            Plugin.Log.LogInfo($"[bonk-scene] {who}: ready {BigBonk.TestIsReady}.");
            yield return Pause(1.5f);
            OwnShot.Take($"bonk-{who}-1-ready");
            yield return Pause(IsAutoHost ? 2f : 4f);
            BigBonk.TestPress = true;
            yield return Pause(IsAutoHost ? 1f : 0.05f);
            OwnShot.Take($"bonk-{who}-2-call");
            var landed = BigBonk.Landed;
            for (var i = 0; i < 400 && BigBonk.Landed == landed; i++)
            {
                yield return null;
            }

            Plugin.Log.LogInfo($"[bonk-scene] {who}: landed {BigBonk.Landed}, everyone {BigBonk.HadEveryone}, enemies {FindCount()}.");
            for (var i = 0; i < 8; i++)
            {
                yield return Pause(0.13f);
                OwnShot.Take($"bonk-{who}-3-land-{i}");
            }

            yield return Pause(2f);
            Plugin.Log.LogInfo($"[bonk-scene] {who}: enemies after it {FindCount()}.");
            OwnShot.Take($"bonk-{who}-4-after");
            yield return Pause(0.5f);

            static int FindCount() => Il2CppFindHelper.FindAll<Enemy>().Count(e => !e.IsDead());
        }

        private static readonly float afkAt = float.TryParse(System.Environment.GetEnvironmentVariable("TB_AFK"), out var at) ? at : 0f;
        private static float nextSwarmLog;
        private static bool swarmForced;

        /// <summary>TB_AFK=70: the guest goes /afk after so many seconds of the run. Both write what they know of the final swarm.</summary>
        private void TickSwarmLog()
        {
            if (afkAt <= 0f || !synchronizationService.HasNetplaySessionStarted() || GameManager.Instance?.player == null)
            {
                return;
            }

            if (!IsAutoHost && !Afk.IsOn && MyTime.runTimer > afkAt && MyTime.runTimer < afkAt + 40f)
            {
                Afk.Leave();
            }
            else if (!IsAutoHost && Afk.IsOn && MyTime.runTimer > afkAt + 40f)
            {
                Afk.Reset();
                Plugin.Log.LogInfo("[afk] back.");
            }

            var summoners = Assets.Scripts.Managers.EnemyManager.Instance?.summonerController;
            if (!swarmForced && summoners != null && MyTime.runTimer > afkAt + 20f)
            {
                swarmForced = true;
                Plugin.Log.LogInfo(System.FormattableString.Invariant($"[swarm-log] stage time {summoners.GetStageTimeMax():F0}, now {MyTime.stageTimer:F0}"));
                MyTime.stageTimer = summoners.GetStageTimeMax() - 3f; // the rest is up to the game, on both machines
            }

            if (Time.unscaledTime > nextSwarmLog)
            {
                nextSwarmLog = Time.unscaledTime + 5f;
                Plugin.Log.LogInfo(System.FormattableString.Invariant($"[swarm-log] run {MyTime.runTimer:F0} stage {MyTime.stageTimer:F0} swarm timer {MyTime.finalSwarmTimer:F0} game {GameManager.Instance.IsFinalSwarm()} mine {FinalSwarm.IsOn} damage x{FinalSwarm.Damage:F2} afk {Afk.IsOn} paused {MyTime.paused} waiting for {string.Join(",", Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<Services.IEncounterService>(Plugin.Services).WaitingFor)} fps {1f / Time.smoothDeltaTime:F0}"));
            }
        }

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static IEnumerator SoloScene()
        {
            for (var i = 0; i < 6; i++) // away and back, three times
            {
                WindowFocus.TestFront = i % 2 == 1;
                yield return Pause(0.5f);
                var keyboard = Rewired.ReInput.controllers.Keyboard;
                Plugin.Log.LogInfo($"[focus] front {WindowFocus.TestFront}: keyboard {keyboard.enabled}, mouse {Rewired.ReInput.controllers.Mouse.enabled}.");
            }

            var menu = Plugin.Instance.GetMainMenu();
            menu.GoToCharacterSelection();
            yield return Pause(2f);
            menu.GoToMapSelection();
            yield return Pause(2f);
            TrySelectMap(menu.mapSelectionUi, true);
            yield return Pause(1f);
            menu.mapSelectionUi.btnConfirm.button.onClick.Invoke();
            for (var i = 0; i < 100 && GameManager.Instance?.player?.inventory == null; i++)
            {
                yield return Pause(0.5f);
            }

            yield return Pause(20f);
            for (var phase = 0; phase < 3; phase++) // not aiming, aiming, not aiming again
            {
                if (phase > 0)
                {
                    BotInput.Hold(MyInputManager.Aim, 0.1f);
                }

                AimLock.Answers.Clear();
                var marked = 0;
                for (var i = 0; i < 60; i++)
                {
                    LookAtSomeone();
                    marked += AimLock.Target != null ? 1 : 0;
                    yield return Pause(0.1f);
                    if (i == 30)
                    {
                        OwnShot.Take($"solo-aim-{phase}");
                    }
                }

                Plugin.Log.LogInfo($"[solo] phase {phase}: aiming {GameManager.Instance.player.playerInput.aiming}, marked {marked} of 60, session {Plugin.Instance.NetworkHandler != null}, paused {MyTime.paused}, "
                    + $"asked: {string.Join(", ", AimLock.Answers.Select(c => $"{c.Key} {c.Value}"))}.");
            }

            yield return Pause(1f);
            Plugin.Log.LogInfo("[gallery] done");
            Application.Quit();

            static void LookAtSomeone()
            {
                var me = GameManager.Instance.player;
                var eye = GameManager.Instance.playerCamera.camera.transform.position;
                var enemy = Il2CppFindHelper.FindAll<Enemy>().Where(e => !e.IsDead()).OrderBy(e => Vector3.Distance(e.transform.position, me.transform.position)).Skip(2).FirstOrDefault();
                if (enemy != null)
                {
                    var look = Quaternion.LookRotation(enemy.GetCenterPosition() - eye).eulerAngles;
                    look.x = (look.x > 180f ? look.x - 360f : look.x) + 15.4f; // the crosshair is that far above the middle
                    me.playerInput.desiredCameraRotation = me.playerInput.cameraRotation = look;
                }
            }
        }
    }
}
#endif
