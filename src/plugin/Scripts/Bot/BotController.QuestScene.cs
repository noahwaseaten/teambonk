// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts.Actors.Player;
using Assets.Scripts.Inventory__Items__Pickups.Chests;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Utility;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_QUESTS=scene: both charge the same shrine, the host points at a chest and the other opens it, then the boss falls at the first scratch.</summary>
    public partial class BotController
    {
        private static readonly bool questScene = System.Environment.GetEnvironmentVariable("TB_QUESTS") == "scene";
        private ChargeShrine sceneShrine;
        private InteractableChest sceneChest;
        private InteractableBossSpawner sceneArch;
        private bool isSceneChestDone;
        private float nextScenePing;

        private bool TickQuestScene(MyPlayer me)
        {
            if (!questScene || !TeamVote.IsPlaying() || MyTime.runTimer < 3f || stagesAdvanced > 0)
            {
                return false;
            }

            if (sceneShrine == null)
            {
                sceneShrine = Il2CppFindHelper.FindAll<ChargeShrine>().OrderBy(s => s.transform.position.sqrMagnitude).First();
                sceneChest = Il2CppFindHelper.FindAll<InteractableChest>().OrderBy(c => c.transform.position.sqrMagnitude).First();
                sceneArch = Object.FindObjectOfType<InteractableBossSpawner>();
                me.inventory.ChangeGold(500);
            }

            BotInput.Move = Vector2.zero;
            if (!sceneShrine.completed)
            {
                Stand(me, sceneShrine.transform.position + (Vector3.right * (IsAutoHost ? 1f : -1f)));
                return true;
            }

            if (!isSceneChestDone && sceneChest != null && MyTime.runTimer < 40f)
            {
                var at = sceneChest.transform.position;
                Stand(me, GroundUnder(at + (Vector3.forward * (IsAutoHost ? 6f : 2f)), at, 3f));
                if (IsAutoHost)
                {
                    var look = Quaternion.LookRotation(at + (Vector3.up * 0.5f) - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
                    look.x = look.x > 180f ? look.x - 360f : look.x;
                    me.playerInput.desiredCameraRotation = me.playerInput.cameraRotation = look;
                    if (Time.time >= nextScenePing)
                    {
                        nextScenePing = Time.time + 3f;
                        Helpers.Ping.TestPress = true;
                    }
                }
                else if (nextScenePing == 0f)
                {
                    nextScenePing = Time.time + 8f; // the host points first
                }
                else if (Time.time >= nextScenePing && IsCurrentInteractable(sceneChest))
                {
                    BotInput.PressInteract(sceneChest.GetInstanceID());
                    Plugin.Log.LogInfo("[scene] opening the chest.");
                    isSceneChestDone = true;
                }

                return true;
            }

            if (IsAutoHost && sceneArch != null && sceneArch.bossEnemies != null)
            {
                foreach (var boss in sceneArch.bossEnemies)
                {
                    boss.hp = Mathf.Min(boss.hp, 1f);
                }
            }

            return false;
        }

        private static void Stand(MyPlayer me, Vector3 at)
        {
            if (Vector3.Distance(me.transform.position, at) > 3f)
            {
                me.transform.position = at + Vector3.up;
                me.playerMovement.rb.position = at + Vector3.up;
                me.playerMovement.rb.velocity = Vector3.zero;
            }
        }
    }
}
#endif
