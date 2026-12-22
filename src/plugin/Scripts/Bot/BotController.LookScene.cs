// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Linq;
using Assets.Scripts.Actors.Player;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_LOOKSCENE: both players stand still and face each other, to compare how the same attacks look on both screens.</summary>
    public partial class BotController
    {
        private static readonly bool lookScene = System.Environment.GetEnvironmentVariable("TB_LOOKSCENE") == "1";
        private bool lookPlaced;

        private bool TickLookScene(MyPlayer me)
        {
            var other = lookScene ? playerManagerService.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null) : null;
            if (other == null || Time.timeSinceLevelLoad < 6f)
            {
                return false;
            }

            var at = other.Model.transform.position;
            if (IsAutoHost && !lookPlaced)
            {
                lookPlaced = true;
                for (var i = 0; i < 16; i++)
                {
                    var side = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * 7f;
                    var ground = GroundUnder(at + side, at, 3f);
                    if (ground != at && !Physics.Raycast(ground + Vector3.up, side, 8f, GameManager.Instance.whatIsGround)
                        && !Physics.Raycast(ground + Vector3.up, -side, 16f, GameManager.Instance.whatIsGround))
                    {
                        me.transform.position = ground;
                        me.playerMovement.rb.position = ground;
                        me.playerMovement.rb.velocity = Vector3.zero;
                        break;
                    }
                }
            }

            BotInput.Move = Vector2.zero;
            var look = Quaternion.LookRotation(at + (Vector3.up * 2f) - GameManager.Instance.playerCamera.camera.transform.position).eulerAngles;
            look.x = look.x > 180f ? look.x - 360f : look.x;
            me.playerInput.desiredCameraRotation = look;
            me.playerInput.cameraRotation = look;
            return true;
        }
    }
}
#endif
