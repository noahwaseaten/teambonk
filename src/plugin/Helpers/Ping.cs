using System.Collections;
using System.Collections.Generic;
using Assets.Scripts.Camera;
using Assets.Scripts.Inventory__Items__Pickups.Interactables;
using Assets.Scripts.Utility;
using TeamBonk.Common.Messages;
using TeamBonk.Scripts.Modal;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using TMPro;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The interact button does nothing in the open field; in co-op it shows the team what you are looking at. No extra key to learn,
    /// and it works on a controller. A chest, shrine or altar near the crosshair is what was meant; otherwise the spot on the ground.
    /// </summary>
    internal static class Ping
    {
        private const float ShowSeconds = 6f;
        private const float CooldownSeconds = 1.5f;
        private const float Range = 120f;
        private const float AimDegrees = 5f;
        private const float SnapMetres = 2f;
        private const float EdgeMargin = 90f;

        private static readonly Dictionary<uint, GameObject> shown = [];
        private static float nextAt;
        private static bool wasFree;

        private static IPlayerManagerService Players => Plugin.Services.GetRequiredService<IPlayerManagerService>();

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            // Both this frame and the last, as in TeamVote: the press that opened a chest is not a ping.
            var isFree = !MyTime.paused && !TeamVote.IsOpen && TeamVote.IsButtonFree();
            var isPressed = isFree && wasFree && MyInputManager.GetButtonDown(MyInputManager.Interact);
            wasFree = isFree;
            if (!isPressed || Time.unscaledTime < nextAt || Players.IsAlone || Target() is not { } target)
            {
                return;
            }

            nextAt = Time.unscaledTime + CooldownSeconds;
            var ping = new PlayerPinged { OwnerId = Players.GetLocalPlayer().ConnectionId, Position = Quantizer.Quantize(target) };
            var transport = Plugin.Services.GetRequiredService<INetTransport>();
            if (Plugin.Services.GetRequiredService<ISynchronizationService>().IsServerMode() == true)
            {
                transport.SendToAllClients(ping, NetDelivery.ReliableOrdered);
            }
            else
            {
                transport.SendToHost(ping, NetDelivery.ReliableOrdered);
            }

            Show(ping);
        }

        private static Vector3? Target()
        {
            var camera = GameManager.Instance.playerCamera.camera.transform;
            var best = AimDegrees;
            Vector3? target = null;
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var to = thing.transform.position + Vector3.up - camera.position;
                var angle = Vector3.Angle(camera.forward, to);
                if (angle < best && to.magnitude < Range && IsWorthShowing(thing) && thing.CanInteract())
                {
                    best = angle;
                    target = thing.transform.position;
                }
            }

            if (target != null)
            {
                return target;
            }

            var nearest = Range;
            foreach (var hit in Il2CppFindHelper.RuntimeSphereCastAll(new Ray(camera.position, camera.forward), 0.1f, Range, ~GameManager.Instance.whatIsPlayer))
            {
                if (hit.collider != null && !hit.collider.isTrigger && hit.distance > 0f && hit.distance < nearest && !hit.collider.CompareTag("Player"))
                {
                    nearest = hit.distance;
                    target = hit.point;
                }
            }

            return target;
        }

        /// <summary>Pots stand everywhere.</summary>
        private static bool IsWorthShowing(BaseInteractable thing) => thing.GetComponent<InteractablePot>() == null;

        internal static void Show(PlayerPinged ping)
        {
            if (GameManager.Instance == null || GameManager.Instance.player == null || UiManager.Instance == null)
            {
                return;
            }

            if (shown.TryGetValue(ping.OwnerId, out var old) && old != null)
            {
                Object.Destroy(old);
            }

            var spot = new GameObject("TeamBonkPing");
            spot.transform.position = Quantizer.Dequantize(ping.Position);
            shown[ping.OwnerId] = spot;
            var text = $"{Players.GetPlayer(ping.OwnerId)?.Name}: {NameOf(spot.transform.position)}";
            Plugin.Log.LogDebug($"[ping] {text}");
            CoroutineRunner.Instance.Run(Run(spot, text));
        }

        private static string NameOf(Vector3 position)
        {
            var best = SnapMetres;
            var name = "Look here";
            foreach (var thing in Il2CppFindHelper.FindAll<BaseInteractable>())
            {
                var distance = Vector3.Distance(thing.transform.position, position);
                if (distance < best && IsWorthShowing(thing) && !string.IsNullOrEmpty(thing.GetDebugName()))
                {
                    best = distance;
                    name = thing.GetDebugName();
                }
            }

            // The game's names are those of its statistics: "Chests".
            return name.EndsWith('s') && !name.EndsWith("ss") ? name[..^1] : name;
        }

        private static IEnumerator Run(GameObject spot, string text)
        {
            var label = new GameObject("TeamBonkPingLabel").AddComponent<TextMeshProUGUI>();
            label.transform.SetParent(UiManager.Instance.encounterWindows.transform.parent, false);
            label.transform.SetAsFirstSibling(); // under windows
            label.rectTransform.sizeDelta = new Vector2(500f, 80f);
            label.richText = false; // players choose their names
            label.raycastTarget = false;
            label.fontSize = 32f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = MenuKit.Yellow;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.25f;

            // A diamond that stands on the spot, under the words.
            var pointer = MenuKit.Box(label.transform, "Pointer", 238f, 86f, 24f, 24f, MenuKit.Yellow);
            pointer.pivot = new Vector2(0.5f, 0.5f);
            pointer.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var pointerImage = pointer.GetComponent<UnityEngine.UI.RawImage>();

            var minimap = GameManager.Instance.player.minimapCamera == null ? null : GameManager.Instance.player.minimapCamera.GetComponent<MinimapCamera>();
            if (minimap != null)
            {
                minimap.AddArrow(spot.transform, MenuKit.Yellow);
            }

            MenuKit.PlaySelectSfx();

            var metres = -1;
            for (var t = 0f; t < ShowSeconds; t += Time.unscaledDeltaTime)
            {
                // The stage ended, or the same player pointed at something else.
                if (spot == null || label == null || GameManager.Instance == null || GameManager.Instance.player == null)
                {
                    break;
                }

                var now = Mathf.RoundToInt(Vector3.Distance(GameManager.Instance.player.transform.position, spot.transform.position));
                if (now != metres)
                {
                    metres = now;
                    label.text = $"{text}\n{metres} m";
                }

                Place(label.rectTransform, spot.transform.position + (Vector3.up * 2.5f));
                label.transform.localScale = Vector3.one * (1f + (0.6f * Mathf.Clamp01(1f - (t / 0.2f))));
                label.alpha = Mathf.Clamp01(ShowSeconds - t);
                pointerImage.color = new Color(MenuKit.Yellow.r, MenuKit.Yellow.g, MenuKit.Yellow.b, label.alpha);
                yield return null;
            }

            if (label != null)
            {
                Object.Destroy(label.gameObject);
            }

            if (spot != null)
            {
                if (minimap != null)
                {
                    minimap.RemoveArrow(spot.transform);
                }

                Object.Destroy(spot);
            }
        }

        /// <summary>Over the spot, or at the edge of the screen that is nearest to it.</summary>
        private static void Place(RectTransform label, Vector3 world)
        {
            var at = GameManager.Instance.playerCamera.camera.WorldToScreenPoint(world);
            if (at.z < 0f)
            {
                // Behind the camera everything is mirrored; to the left or right is enough to turn around by.
                at.x = at.x < Screen.width / 2f ? Screen.width : 0f;
                at.y = Screen.height / 2f;
            }

            label.position = new Vector3(
                Mathf.Clamp(at.x, EdgeMargin * 1.5f, Screen.width - (EdgeMargin * 1.5f)),
                Mathf.Clamp(at.y, EdgeMargin, Screen.height - EdgeMargin), 0f);
        }
    }
}
