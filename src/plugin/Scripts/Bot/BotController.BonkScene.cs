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

        [Il2CppInterop.Runtime.Attributes.HideFromIl2Cpp]
        private static IEnumerator SoloScene()
        {
            yield return Pause(3f);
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
