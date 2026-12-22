using Assets.Scripts.Actors.Enemies;
using Assets.Scripts.Inventory__Items__Pickups.Weapons.Projectiles;
using TeamBonk.Helpers;
using TeamBonk.Scripts.Interactables;
using TeamBonk.Services;
using Microsoft.Extensions.DependencyInjection;
using System.Linq;
using TMPro;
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
        private string targetPlayerName = "";
        private bool isFollowingTarget = false;

        private float yaw = 0f;
        private float pitch = 10f;

        private Vector3? lastPlayerRotation;

        private Vector3 smoothedTargetPosition = Vector3.zero;

        private GameObject deathMessageUI;
        private GameObject spectatorInfoUI;
        private TextMeshProUGUI deathMessageText;
        private TextMeshProUGUI deathDetailText;
        private TextMeshProUGUI spectatorNameText;
        private TextMeshProUGUI spectatorHintText;

        public bool IsFollowingTarget => isFollowingTarget;

        private IPlayerManagerService playerManager;
        private bool isUIInitialized = false;

        private const float CircleSize = 120f;
        private const float GraveDistance = 17f; // the stone fills the screen from close by
        private const float LowestStart = 20f; // degrees; over the heads of the enemies around the watched player
        private RectTransform circlePlace;
        private UnityEngine.UI.Image circleFill;
        private TextMeshProUGUI circleText;

        private void Awake()
        {
            playerManager = Plugin.Services.GetService<IPlayerManagerService>();
        }

        private void CreateUI()
        {
            var parent = UiManager.Instance.encounterWindows.transform;

            deathMessageUI = new GameObject("DeathMessage");
            AddRect(deathMessageUI, parent, new Vector2(0.5f, 1f), new Vector2(0, -230), new Vector2(1000, 130));
            deathMessageText = AddLabel(deathMessageUI.transform, 0f, 60f, 46f, new Color(1f, 0.3f, 0.25f));
            deathMessageText.text = "You are down!";
            circlePlace = AddRect(new GameObject("Circle"), deathMessageUI.transform, new Vector2(0.5f, 1f), new Vector2(0f, -70f), Vector2.one * CircleSize);
            circleText = AddLabel(circlePlace, -(CircleSize - 40f) / 2f, 40f, 26f, Color.white);
            deathDetailText = AddLabel(deathMessageUI.transform, -204f, 40f, 30f, Color.white);
            deathDetailText.richText = false; // names
            deathDetailText.alignment = TextAlignmentOptions.Top; // up to three lines, downwards

            spectatorInfoUI = new GameObject("SpectatorInfo");
            AddRect(spectatorInfoUI, parent, new Vector2(0.5f, 0f), new Vector2(0, 110), new Vector2(1000, 90));
            spectatorNameText = AddLabel(spectatorInfoUI.transform, 0f, 45f, 32f, Color.white);
            spectatorHintText = AddLabel(spectatorInfoUI.transform, -45f, 30f, 20f, new Color(1f, 1f, 1f, 0.75f));
            spectatorHintText.text = "Move left or right to watch someone else";
        }

        private static RectTransform AddRect(GameObject go, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>() ?? go.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static TextMeshProUGUI AddLabel(Transform parent, float y, float height, float fontSize, Color color)
        {
            var go = new GameObject("Label");
            var label = go.AddComponent<TextMeshProUGUI>();
            AddRect(go, parent, new Vector2(0.5f, 1f), new Vector2(0, y), new Vector2(1000, height));
            label.fontSize = fontSize;
            label.color = color;
            label.alignment = TextAlignmentOptions.Center;
            label.enableWordWrapping = false;
            label.outlineColor = Color.black;
            label.outlineWidth = 0.2f;
            return label;
        }

        private void UpdateUI()
        {
            if (!isUIInitialized)
            {
                CreateUI();
                isUIInitialized = true;
            }

            // A window (the last seconds of a shop, the pause menu) has the screen to itself.
            var show = isFollowingTarget && !UiManager.Instance.pause.IsPaused();
            deathMessageUI.SetActive(show);
            spectatorInfoUI.SetActive(show);
            if (!show)
            {
                return;
            }

            spectatorNameText.text = $"Watching {targetPlayerName}";
            spectatorHintText.text = (Watchable().Count > 1 ? "Move left or right to watch someone else.   " : "")
                + (MyInputManager.IsUsingController() ? "" : $"{PingKeyName()}: point at something for your team");
            deathDetailText.text = DeathDetail();
        }

        private static string PingKeyName() =>
            Configuration.ModConfig.PingKey.Value == KeyCode.Mouse2 ? "Middle mouse button" : Configuration.ModConfig.PingKey.Value.ToString();

        /// <summary>Every frame, so that the circle runs smoothly.</summary>
        private void UpdateCircle()
        {
            if (deathMessageUI == null || !deathMessageUI.activeSelf)
            {
                return;
            }

            var me = playerManager.GetLocalPlayer();
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            SetText(deathMessageText, InteractableReviver.LastStandLeft > 0f ? $"LAST STAND  {Mathf.CeilToInt(InteractableReviver.LastStandLeft)}" : "You are down!");
            SetText(circleText, grave == null ? "" : $"{grave.Percent}%");
            if (circleFill == null && grave != null)
            {
                // Not before: on a guest the first shrine of the run may have come only just now.
                circleFill = ShrineParts.AddCircle(circlePlace, CircleSize);
                circleText.transform.SetAsLastSibling();
            }

            if (circleFill != null)
            {
                circleFill.fillAmount = grave == null ? 0f : grave.Shown;
            }
        }

        private static void SetText(TextMeshProUGUI label, string text)
        {
            if (label.text != text)
            {
                label.text = text;
            }
        }

        /// <summary>What has to happen before this player is back.</summary>
        private string DeathDetail()
        {
            var me = playerManager.GetLocalPlayer();
            var grave = me == null ? null : InteractableReviver.Of(me.ConnectionId);
            var how = grave == null ? "Your team can bring you back"
                : InteractableReviver.LastStandLeft > 0f ? $"Everybody is down! Tap JUMP: one of you has to get out\n{InteractableReviver.LastStandCount}"
                : grave.Helpers > 0 ? "A teammate is pulling you out!"
                : $"Tap JUMP to dig yourself out{NearestTeammate(grave.transform.position)}";

            var waiting = UiManager.Instance.encounterWindows.rewardQueue?.Count ?? 0;
            return waiting == 0 ? how : $"{how}\n{waiting} {(waiting == 1 ? "reward waits" : "rewards wait")} for you";
        }

        /// <summary>Whether help is on its way.</summary>
        private string NearestTeammate(Vector3 grave)
        {
            var name = "";
            var nearest = float.MaxValue;
            foreach (var teammate in Watchable())
            {
                var metres = Vector3.Distance(teammate.Model.transform.position, grave);
                if (metres < nearest)
                {
                    nearest = metres;
                    name = playerManager.GetPlayer(teammate.ConnectionId)?.Name ?? "";
                }
            }

            return name.Length == 0 ? "" : $"\n{name} is {nearest:F0} m away";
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

            var playerModel = playerManager.GetAllPlayersExceptLocal().FirstOrDefault(p => p.ConnectionId == target.ConnectionId);
            if (playerModel != null)
            {
                targetPlayerName = playerModel.Name;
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
            targetPlayerName = "";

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
            targetPlayerName = "";
            lastPlayerRotation = null;
            smoothedTargetPosition = Vector3.zero;
            currentZ = cameraDistance;
            deathMessageText = null;
            deathDetailText = null;
            circleFill = null;
            circleText = null;
            spectatorNameText = null;
            spectatorHintText = null;
            isUIInitialized = false;
            Destroy(deathMessageUI);
            Destroy(spectatorInfoUI);
        }

        public void StopFollowing()
        {
            isFollowingTarget = false;
            targetTransform = null;
            targetPlayerName = "";
            lastPlayerRotation = null;

            UpdateUI();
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
                if (hit.collider == null) continue;

                GameObject obj = hit.collider.gameObject;

                if (obj.CompareTag("MainCamera")) continue;
                if (obj.CompareTag("Player")) continue;
                if (obj.CompareTag("CameraFade")) continue;
                if (obj.CompareTag("CameraIgnore")) continue;
                if (obj.CompareTag("Ignore")) continue;
                if (obj.CompareTag("Interactable")) continue;
                if (obj.GetComponentInChildren<Enemy>() != null) continue;
                if (hit.collider.isTrigger) continue;
                // A big banana counted as a wall, and the view jumped right up to the player.
                if (hit.collider.GetComponentInParent<ProjectileBase>() != null) continue;

                // e.g. the shield pickup.
                if (targetTransform != null && obj.transform.IsChildOf(targetTransform))
                {
                    continue;
                }

                if (hit.distance < closestDistance)
                {
                    closestDistance = hit.distance;
                }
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

            if (!UiManager.Instance.pause.IsPaused())
            {
                ReadSwitching();
            }

            if (Time.unscaledTime >= nextUiUpdate)
            {
                nextUiUpdate = Time.unscaledTime + 0.25f;
                UpdateUI();
            }

            UpdateCircle();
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

        public void LateUpdate()
        {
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

            // A fallen player's body slides away under the map; their grave stays.
            var grave = targetTransform.gameObject.activeSelf ? null : InteractableReviver.Of(targetPlayer);
            var target = grave != null ? grave.transform.position : targetTransform.position;
            Vector3 rawTargetPosition = target;
            rawTargetPosition.y += Plugin.PLAYER_FEET_OFFSET_Y + (grave != null ? 4f : 2.5f);

            if (smoothedTargetPosition == Vector3.zero)
            {
                smoothedTargetPosition = rawTargetPosition;
            }
            else
            {
                float t = Mathf.Clamp01(Time.deltaTime / positionSmoothSpeed);
                smoothedTargetPosition = Vector3.Lerp(smoothedTargetPosition, rawTargetPosition, t);
            }

            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 cameraDirection = rotation * Vector3.back;

            float safeDistance = GetSafeDistance(smoothedTargetPosition, cameraDirection, grave != null ? GraveDistance : cameraDistance);

            float speed = Mathf.Clamp01(Time.deltaTime * smoothSpeed);
            currentZ = Mathf.Lerp(currentZ, safeDistance, speed);

            Vector3 finalPosition = smoothedTargetPosition + cameraDirection * currentZ;

            // Not worked out from the two positions: against a wall they are the same, and the view snapped north.
            // The rig too: damage numbers and health bars turn towards it.
            var look = rotation;
            GameManager.Instance.playerCamera.transform.SetPositionAndRotation(finalPosition, look);
            cameraTransform.SetPositionAndRotation(finalPosition, look);
            CentreMinimap(target);

            // Trees in between turn see-through, as they do for a player's own camera.
            GameManager.Instance.playerCamera.CheckFadeObjects(new Ray(smoothedTargetPosition, cameraDirection), currentZ, cameraRadius);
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
