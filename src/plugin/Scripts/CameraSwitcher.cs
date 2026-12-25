using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using UnityEngine;

namespace TeamBonk.Scripts
{
    public class CameraState
    {
        public Vector3 position;
        public Quaternion rotation;
    }

    public class CameraSwitcher : MonoBehaviour
    {
        private CameraState? originalCameraState;

        private float cameraDistance = 10f;
        private float cameraRadius = 0.3f;
        private float currentZ = 10f;
        private float smoothSpeed = 30f;
        private float positionSmoothSpeed = 0.03f;

        private Transform targetTransform = null;
        private uint targetPlayer;
        private bool isFollowingTarget = false;

        private float yaw = 0f;
        private float pitch = 10f;

        private Vector3? lastPlayerRotation;

        private Vector3 smoothedTargetPosition = Vector3.zero;

        private DownedPanel downed;

        public bool IsFollowingTarget => isFollowingTarget;

        private IPlayerManagerService playerManager;
        private const float GraveDistance = 7f; // from the edge of its ring
        private const float FarAway = 30f; // not flown to, but cut
        private const float PunchMetres = 0.6f;
        private const float LastStandCloser = 3.5f; // by the end of it
        private const float LowestStart = 20f; // degrees; over the heads of the enemies around the watched player

        private void Awake()
        {
            playerManager = Plugin.Services.GetService<IPlayerManagerService>();
        }

        private void UpdateUI()
        {
            // A window (a reward to choose, the pause menu) has the screen to itself.
            var show = isFollowingTarget && !UiManager.Instance.pause.IsPaused() && !UiManager.Instance.encounterWindows.encounterInProgress;
            downed = downed == null || downed.IsGone ? null : downed;
            if (downed == null && !show)
            {
                return;
            }

            downed ??= new DownedPanel(UiManager.Instance.encounterWindows.transform);
            downed.SetShown(show);
            if (show)
            {
                downed.Refresh(targetPlayer, Watchable());
            }
        }

        private void AddRotation(float deltaYaw, float deltaPitch)
        {
            yaw += deltaYaw;
            pitch += deltaPitch;
            pitch = Mathf.Clamp(pitch, -80f, 80f);
        }

        public void UpdateFromPlayerRotation(Vector3 playerRotation)
        {
            // The first one is where they looked, not a movement: added up, it threw the view up and around.
            var last = lastPlayerRotation ?? playerRotation;
            float deltaYaw = playerRotation.y - last.y;
            float deltaPitch = playerRotation.x - last.x;

            if (deltaYaw > 180f) deltaYaw -= 360f;
            if (deltaYaw < -180f) deltaYaw += 360f;
            if (deltaPitch > 180f) deltaPitch -= 360f;
            if (deltaPitch < -180f) deltaPitch += 360f;

            AddRotation(deltaYaw, deltaPitch);

            lastPlayerRotation = playerRotation;
        }

        /// <summary>Everyone else who is alive. A dead player's model is switched off.</summary>
        private System.Collections.Generic.List<NetPlayer.NetPlayer> Watchable() =>
            playerManager.GetAllSpawnedNetPlayers().Where(p => p != null && p.Model != null && p.Model.activeSelf).ToList();

        /// <summary>This player fell. With nobody alive it stays with a fallen teammate: a last stand needs the screen for its circle.</summary>
        public void StartWatching()
        {
            var anyone = Step(1) ? null : playerManager.GetAllSpawnedNetPlayers().FirstOrDefault(p => p != null && p.Model != null);
            if (anyone != null)
            {
                SwitchToTarget(anyone.ConnectionId);
            }
        }

        /// <summary>Goes to the next (1) or previous (-1) living teammate; false when there is none.</summary>
        public bool Step(int direction)
        {
            var watchable = Watchable();
            if (watchable.Count == 0)
            {
                return false;
            }

            // A local: a lambda over a field becomes a method of this class, which Il2CppInterop then cannot register.
            var watched = targetTransform;
            var current = watchable.FindIndex(p => p.Model.transform == watched);
            var next = current < 0 ? 0 : (current + direction + watchable.Count) % watchable.Count;
            if (next != current)
            {
                SwitchToTarget(watchable[next].ConnectionId);
            }

            return true;
        }

        public void SwitchToTarget(uint targetId)
        {
            var allNetPlayers = playerManager.GetAllSpawnedNetPlayers().ToList();
            var target = allNetPlayers.FirstOrDefault(p => p.ConnectionId == targetId);

            // FIX P2-1: resolve the target before disabling the camera; it may already be gone.
            if (target == null || target.Model == null) // Unity's overloaded == also catches a destroyed object
            {
                Plugin.Log.LogWarning($"Cannot spectate player {targetId}: their NetPlayer is missing or already destroyed.");
                return;
            }

            SaveOriginalCamera();

            var playerCam = GameManager.Instance?.playerCamera;
            if (playerCam != null && playerCam.enabled)
            {
                playerCam.enabled = false;
            }

            targetTransform = target.Model.transform;
            targetPlayer = targetId;
            isFollowingTarget = true;

            if (GameManager.Instance?.playerCamera?.camera != null)
            {
                var cameraEuler = GameManager.Instance.playerCamera.camera.transform.eulerAngles;
                yaw = cameraEuler.y;
                pitch = cameraEuler.x;
                if (pitch > 180f) pitch -= 360f;
                pitch = Mathf.Max(pitch, LowestStart);
            }
            else
            {
                yaw = 0f;
                pitch = 10f;
            }

            currentZ = cameraDistance;
            smoothedTargetPosition = Vector3.zero;

            UpdateUI();
        }

        public void ResetToLocalPlayer()
        {
            RestoreOriginalCamera();

            var playerCam = GameManager.Instance?.playerCamera;
            if (playerCam != null)
            {
                playerCam.enabled = true;
            }

            isFollowingTarget = false;
            targetTransform = null;

            lastPlayerRotation = null;

            Reset();
        }

        public Transform GetCurrentTarget()
        {
            return targetTransform;
        }

        private void Reset()
        {
            isFollowingTarget = false;
            targetTransform = null;
            lastPlayerRotation = null;
            watchedGrave = 0;
            smoothedTargetPosition = Vector3.zero;
            currentZ = cameraDistance;
            downed?.Remove();
            downed = null;
            InteractableReviver.HideAround(Vector3.one * 100000f); // shows them all again
        }

        private int watchedGrave;

        /// <summary>With a tree or a wall right behind it, the camera ended up in the gravestone: the nearest side with room, once per grave.</summary>
        private float ClearYaw(Vector3 middle, float distance)
        {
            var (best, room) = (yaw, 0f);
            for (var i = 0; i < 12; i++)
            {
                var tried = yaw + ((i + 1) / 2 * (i % 2 == 0 ? 30f : -30f));
                var free = GetSafeDistance(middle, Quaternion.Euler(pitch, tried, 0f) * Vector3.back, distance);
                if (free > room + 0.5f)
                {
                    (best, room) = (tried, free);
                }

                if (room > distance * 0.9f)
                {
                    break;
                }
            }

            return best;
        }

        /// <summary>Camera collision distance, approximating the game's own function.</summary>
        private float GetSafeDistance(Vector3 targetPosition, Vector3 cameraDirection, float desiredDistance)
        {
            Ray ray = new(targetPosition, cameraDirection);
            int layerMask = ~GameManager.Instance.whatIsPlayer;

            RaycastHit[] hits = Il2CppFindHelper.RuntimeSphereCastAll(
                ray,
                cameraRadius,
                desiredDistance,
                layerMask
            );

            float closestDistance = desiredDistance;

            foreach (var hit in hits)
            {
                // First: only a few of the many things in the way are nearer than the nearest so far.
                if (hit.distance >= closestDistance || hit.collider == null) continue;
                if (hit.collider.isTrigger) continue; // most of them: XP, zones, things to pick up

                GameObject obj = hit.collider.gameObject;

                if (obj.CompareTag("MainCamera")) continue;
                if (obj.CompareTag("Player")) continue;
                if (obj.CompareTag("CameraFade")) continue;
                if (obj.CompareTag("CameraIgnore")) continue;
                if (obj.CompareTag("Ignore")) continue;
                if (obj.CompareTag("Interactable")) continue;
                if (obj.GetComponentInChildren<Enemy>() != null) continue;
                if (obj.GetComponent<HealingZone>() != null) continue; // a Beacon's ring, a solid ball for the game
                // A big banana counted as a wall, and the view jumped right up to the player.
                if (hit.collider.GetComponentInParent<ProjectileBase>() != null) continue;

                // e.g. the shield pickup.
                if (targetTransform != null && obj.transform.IsChildOf(targetTransform))
                {
                    continue;
                }

                closestDistance = hit.distance;
            }

            return closestDistance;
        }

        /// <summary>Long enough to see how the watched player went down.</summary>
        private const float DeadTargetSeconds = 1.5f;

        private float targetLostAt = -1f;
        private float nextUiUpdate;
        private int heldDirection;

        public void Update()
        {
            if (!isFollowingTarget)
            {
                return;
            }

            // Unity's overloaded == also catches a teammate who has left and was destroyed.
            var gone = targetTransform == null;
            if (gone || !targetTransform.gameObject.activeSelf)
            {
                if (targetLostAt < 0f)
                {
                    targetLostAt = Time.time;
                }

                if ((gone || Time.time - targetLostAt > DeadTargetSeconds) && !Step(1) && gone)
                {
                    Plugin.Log.LogWarning("Nobody is left to watch; returning the camera to the local player.");
                    ResetToLocalPlayer();
                    return;
                }
            }
            else
            {
                targetLostAt = -1f;
            }

            if (!UiManager.Instance.pause.IsPaused() && !UiManager.Instance.encounterWindows.encounterInProgress)
            {
                ReadSwitching();
            }

            if (Time.unscaledTime >= nextUiUpdate)
            {
                nextUiUpdate = Time.unscaledTime + 0.25f;
                UpdateUI();
            }

            if (downed != null && downed.IsShown)
            {
                downed.Animate();
            }
        }

        /// <summary>The game's own movement axis, so it follows rebinding and works on a controller; and the mouse buttons.</summary>
        private void ReadSwitching()
        {
            var axis = MyInputManager.GetAxis(MyInputManager.MoveHorizontal);
            var direction = axis > 0.5f || Input.GetKey(KeyCode.Mouse1) ? 1 : axis < -0.5f || Input.GetKey(KeyCode.Mouse0) ? -1 : 0;
            if (direction != 0 && heldDirection == 0)
            {
                Step(direction);
            }

            heldDirection = direction;
        }

        private Quaternion fallen;
        private float fallenBy; // degrees

        /// <summary>
        /// At the end of a run the game tips the player over, and when that is done the body's own rotation takes over again: it stood
        /// upright on the death screen. It stays as far down as it came.
        /// </summary>
        private void KeepLying()
        {
            var manager = GameManager.Instance;
            if (manager == null || !manager.isGameOver || manager.player == null)
            {
                fallenBy = 0f;
                return;
            }

            var body = manager.player.transform;
            var tilt = Vector3.Angle(body.up, Vector3.up);
            if (tilt >= fallenBy)
            {
                fallenBy = tilt;
                fallen = body.rotation;
            }
            else
            {
                body.rotation = fallen;
            }
        }

        public void LateUpdate()
        {
            KeepLying();
            if (!isFollowingTarget || targetTransform == null)
            {
                if (minimap != null && GameManager.Instance?.player != null)
                {
                    CentreMinimap(GameManager.Instance.player.transform.position);
                }

                return;
            }

            if (GameManager.Instance?.playerCamera?.camera == null)
            {
                return;
            }

            var cameraTransform = GameManager.Instance.playerCamera.camera.transform;

            // A fallen player's body slides away under the map, seconds before it is switched off, and took the view with it: all
            // black. Their grave stays. In a last stand it is this player's own: that is where their digging shows.
            var grave = InteractableReviver.LastStandLeft > 0f && !targetTransform.gameObject.activeSelf ? InteractableReviver.Of(playerManager.GetLocalPlayer()?.ConnectionId ?? uint.MaxValue) : null;
            grave ??= InteractableReviver.Of(targetPlayer);
            var target = grave != null ? grave.transform.position : targetTransform.position;
            Vector3 rawTargetPosition = target;
            rawTargetPosition.y += Plugin.PLAYER_FEET_OFFSET_Y + (grave != null ? 4f : 2.5f);

            if (smoothedTargetPosition == Vector3.zero || (rawTargetPosition - smoothedTargetPosition).sqrMagnitude > FarAway * FarAway)
            {
                smoothedTargetPosition = rawTargetPosition;
            }
            else
            {
                float t = Mathf.Clamp01(Time.deltaTime / positionSmoothSpeed);
                smoothedTargetPosition = Vector3.Lerp(smoothedTargetPosition, rawTargetPosition, t);
            }

            var wanted = grave != null ? grave.RingRadius + GraveDistance - LastStandCloseness() : cameraDistance;
            var graveId = grave != null ? grave.GetInstanceID() : 0;
            if (graveId != watchedGrave)
            {
                watchedGrave = graveId;
                yaw = grave != null ? ClearYaw(rawTargetPosition, wanted) : yaw;
            }

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 cameraDirection = rotation * Vector3.back;

            float safeDistance = GetSafeDistance(smoothedTargetPosition, cameraDirection, wanted);

            float speed = Mathf.Clamp01(Time.deltaTime * smoothSpeed);
            currentZ = Mathf.Lerp(currentZ, safeDistance, speed);

            Vector3 finalPosition = smoothedTargetPosition + cameraDirection * Mathf.Max(0f, currentZ - (PunchMetres * LastStandClock.Punch));

            // Not worked out from the two positions: against a wall they are the same, and the view snapped north.
            // The rig too: damage numbers and health bars turn towards it.
            var look = rotation;
            GameManager.Instance.playerCamera.transform.SetPositionAndRotation(finalPosition, look);
            cameraTransform.SetPositionAndRotation(finalPosition, look);
            CentreMinimap(target);
            InteractableReviver.HideAround(finalPosition);

            // Trees in between turn see-through, as they do for a player's own camera.
            GameManager.Instance.playerCamera.CheckFadeObjects(new Ray(smoothedTargetPosition, cameraDirection), currentZ, cameraRadius);
        }

        private static float LastStandCloseness()
        {
            var left = InteractableReviver.LastStandLeft;
            return left <= 0f ? 0f : LastStandCloser * (1f - Mathf.Clamp01(left / Mathf.Max(1f, InteractableReviver.LastStandTotal)));
        }

        private Camera minimap;
        private float minimapHeight;

        /// <summary>
        /// Otherwise it keeps showing the place where this player went down. Once taken over it stays ours: after a death the game no
        /// longer moves it along with the player.
        /// </summary>
        private void CentreMinimap(Vector3 position)
        {
            var current = GameManager.Instance.player.minimapCamera;
            if (current == null)
            {
                return;
            }

            if (minimap != current)
            {
                minimap = current;
                minimapHeight = current.transform.position.y - GameManager.Instance.player.transform.position.y;
            }

            minimap.transform.position = position + new Vector3(0f, minimapHeight, 0f);
        }

        private void SaveOriginalCamera()
        {
            if (originalCameraState != null) return;

            var cam = GameManager.Instance?.playerCamera;
            if (cam == null || cam.camera == null) return;

            originalCameraState = new CameraState
            {
                position = cam.camera.transform.localPosition,
                rotation = cam.camera.transform.localRotation,
            };
        }

        private void RestoreOriginalCamera()
        {
            if (originalCameraState == null) return;

            var cam = GameManager.Instance?.playerCamera;
            if (cam == null || cam.camera == null) return;

            var state = originalCameraState;

            cam.camera.transform.localPosition = state.position;
            cam.camera.transform.localRotation = state.rotation;

            cam.UpdateZoom();

            originalCameraState = null;
        }
    }
}
