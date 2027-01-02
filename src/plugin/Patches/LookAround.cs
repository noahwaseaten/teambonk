using HarmonyLib;
using UnityEngine;

namespace TeamBonk.Patches
{
    /// <summary>
    /// Looking around while the game stands still for somebody else's choice. The game stops its own camera together with the time, so
    /// this keeps its two steps going: read the mouse or stick, with the player's own settings, and turn the camera.
    /// </summary>
    [HarmonyPatch]
    internal static class LookAround
    {
        private static bool isLooking;
        private static bool isOurs;
        private static bool isBroken;
        private static int turnedByGameAt;
        private static int movedByGameAt;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.ManualRotation))]
        public static void ManualRotation_Postfix() => turnedByGameAt = isOurs ? turnedByGameAt : Time.frameCount;

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerCamera), nameof(PlayerCamera.CameraInput))]
        public static void CameraInput_Postfix() => movedByGameAt = isOurs ? movedByGameAt : Time.frameCount;

        /// <summary>Every frame of a run. <paramref name="canLook"/>: the others are choosing, and nothing covers this player's screen.</summary>
        internal static void Tick(bool canLook)
        {
            var player = GameManager.Instance.player;
            if (!canLook || isBroken || player == null || player.playerInput == null || GameManager.Instance.playerCamera == null)
            {
                if (isLooking)
                {
                    isLooking = false;
                    WindowManager.RefreshCursor(); // back to what the game wants: there may be the next window, or the fight
                }

                return;
            }

            isLooking = true;
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            var input = player.playerInput;
            isOurs = true;
            try
            {
                // Not on top of the game's own turn, wherever it still does one: that would be twice as fast.
                if (Time.frameCount > turnedByGameAt + 1)
                {
                    var was = input.cameraRotation;
                    var wanted = input.desiredCameraRotation;
                    input.ManualRotation();
                    if (input.cameraRotation == was)
                    {
                        input.cameraRotation = was + input.desiredCameraRotation - wanted; // its smoothing may stand still with the time
                    }
                }

                if (Time.frameCount > movedByGameAt + 1)
                {
                    GameManager.Instance.playerCamera.CameraInput(input.cameraRotation);
                }
            }
            catch (System.Exception ex)
            {
                isBroken = true; // the round behind it must go on
                Plugin.Log.LogWarning($"[look] off for the rest of this session: {ex}");
            }
            finally
            {
                isOurs = false;
            }
        }

        /// <summary>The run ended meanwhile: the menu needs the cursor.</summary>
        internal static void Reset()
        {
            isBroken = false; // the next run gets another try
            if (isLooking)
            {
                isLooking = false;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }
    }
}
