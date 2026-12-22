// Debug-only test tooling. See docs/netplay/05-local-testing.md.
#if DEBUG
using System.Collections.Generic;
using System.Linq;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Actors.Player;
using TeamBonk.Helpers;
using UnityEngine;

namespace TeamBonk.Scripts.Bot
{
    /// <summary>TB_PINGTOUR=1, or a part of a name: the host goes to one of every kind of thing on the map, looks at it and points, through the real aiming.</summary>
    public partial class BotController
    {
        private static readonly string tourOf = System.Environment.GetEnvironmentVariable("TB_PINGTOUR");
        private static readonly bool pingTour = !string.IsNullOrEmpty(tourOf);
        private readonly HashSet<string> pointedAt = [];
        private BaseInteractable tourTarget;
        private float tourPingAt;
        private float tourNextAt;
        private bool tourPinged;

        private bool TickPingTour(MyPlayer me)
        {
            if (!pingTour || !IsAutoHost || TeamVote.IsOpen || !TeamVote.IsPlaying())
            {
                return false;
            }

            var now = Time.unscaledTime;
            if (tourTarget == null || now >= tourNextAt)
            {
                tourTarget = Il2CppFindHelper.FindAll<BaseInteractable>()
                    .FirstOrDefault(t => t.GetComponent<InteractablePot>() == null && (t.CanInteract() || t.GetComponent<ChargeShrine>() != null) && !pointedAt.Contains(Kind(t)) && (tourOf == "1" || Kind(t).Contains(tourOf)));
                if (tourTarget == null)
                {
                    return false;
                }

                pointedAt.Add(Kind(tourTarget));
                var at = tourTarget.transform.position;
                var spot = at + (Vector3.up * 3f);
                for (var i = 0; i < 16; i++)
                {
                    var side = Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (i < 8 ? 9f : 5f);
                    var ground = GroundUnder(at + side, at, 3f);
                    if (ground != at && !Physics.Raycast(ground + Vector3.up, at - ground, side.magnitude - 3f, GameManager.Instance.whatIsGround))
                    {
                        spot = ground;
                        break;
                    }
                }

                me.transform.position = spot;
                if (me.playerMovement.rb != null)
                {
                    me.playerMovement.rb.position = spot;
                    me.playerMovement.rb.velocity = Vector3.zero;
                }

                tourPingAt = now + 1.5f;
                tourNextAt = now + 5f;
                tourPinged = false;
            }

            BotInput.Move = Vector2.zero;
            var camera = GameManager.Instance.playerCamera.camera.transform.position;
            var look = Quaternion.LookRotation(tourTarget.transform.position + Vector3.up - camera).eulerAngles;
            look.x = look.x > 180f ? look.x - 360f : look.x;
            me.playerInput.desiredCameraRotation = look;
            me.playerInput.cameraRotation = look;

            if (!tourPinged && now >= tourPingAt)
            {
                tourPinged = true;
                Plugin.Log.LogInfo($"[tour] pointing at {Kind(tourTarget)} \"{tourTarget.GetDebugName()}\".");
                Helpers.Ping.TestPress = true;
            }

            return true;
        }

        private static string Kind(BaseInteractable thing) => BotTargets.KindOf(thing);
    }
}
#endif
