using Assets.Scripts.UI.InGame.Rewards;
using TeamBonk.Configuration;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A teammate can open a reward window in the middle of your jump, and jump is also confirm. So a new window takes no choice for a
    /// moment, and not before the player has stopped pressing jump, confirm and the mouse: whoever is still bunny hopping has not read
    /// it yet. Once open for choices it stays open. Unscaled time: the game is paused.
    /// </summary>
    internal static class EncounterInputGrace
    {
        /// <summary>Without a press for this long, the player has noticed.</summary>
        private const float QuietSeconds = 0.35f;

        /// <summary>A stuck button must not lock the player out. Shorter than the shortest time limit on a choice.</summary>
        private const float CapSeconds = 5f;

        private const float SameWindowSeconds = 1.5f;

        private const string LetGo = "Let go of jump and mouse to choose";

        internal static readonly Vector2 TextPosition = new(0f, 430f);

        private static float armedAt = -999f;
        private static float lastPressAt = -999f;
        private static float minimum;
        private static bool locked;
        private static bool saidLetGo;
        private static bool canReadButtons = true;
        private static volatile bool runtimeReady;

        /// <summary>Greys out all buttons of the window at once, whatever they do when clicked.</summary>
        private static CanvasGroup group;

        /// <summary>
        /// Set once <c>Harmony.PatchAll()</c> returns. These patches can be entered during patching via
        /// BepInEx's runtime-invoke hook, where an IL2CPP call recursed into a stack overflow.
        /// </summary>
        internal static void MarkRuntimeReady() => runtimeReady = true;

        /// <param name="share">Of the configured time: less where the player already has their mind on choosing.</param>
        /// <param name="isNewWindow">False from hooks that can fire again and again for the same window.</param>
        internal static void Arm(float share, bool isNewWindow)
        {
            if (!runtimeReady || ModConfig.ChoiceGuardSeconds.Value <= 0f || (!isNewWindow && Time.unscaledTime - armedAt < SameWindowSeconds))
            {
                return;
            }

            armedAt = Time.unscaledTime;
            minimum = Mathf.Min(ModConfig.ChoiceGuardSeconds.Value, CapSeconds) * share;
            locked = true;
            Apply();
        }

        /// <summary>Asked from inside the game's own calls, so it only looks at a field.</summary>
        internal static bool IsBlocking() => locked;

        /// <summary>Every frame.</summary>
        internal static void Tick()
        {
            if (!runtimeReady)
            {
                return;
            }

            var now = Time.unscaledTime;
            if (IsPressing())
            {
                lastPressAt = now;
            }

            if (!locked)
            {
                return;
            }

            var elapsed = now - armedAt;
            if (elapsed >= CapSeconds || (elapsed >= minimum && now - lastPressAt >= QuietSeconds))
            {
                Unlock();
                return;
            }

            if (elapsed >= minimum + QuietSeconds && !saidLetGo)
            {
                saidLetGo = true;
                ScreenTextHelper.Show(LetGo, TextPosition, fade: false);
            }

            Apply();
        }

        private static void Apply()
        {
            var windows = UiManager.Instance == null ? null : UiManager.Instance.encounterWindows;
            BaseEncounterWindow window = windows == null ? null : windows.activeEncounterWindow;
            if (window == null)
            {
                return;
            }

            if (group == null || group.gameObject != window.gameObject)
            {
                Release();
                group = window.GetComponent<CanvasGroup>();
                if (group == null)
                {
                    group = window.gameObject.AddComponent<CanvasGroup>();
                }
            }

            group.interactable = false;
        }

        private static void Release()
        {
            if (group != null)
            {
                group.interactable = true;
            }

            group = null;
        }

        private static void Unlock()
        {
            locked = false;
            Release();
            if (saidLetGo)
            {
                saidLetGo = false;
                ScreenTextHelper.ClearIf(LetGo);
            }
        }

        private static bool IsPressing()
        {
            if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetKey(KeyCode.Space))
            {
                return true;
            }

            if (!canReadButtons)
            {
                return false;
            }

            try
            {
                return MyInputManager.GetButton(MyInputManager.UISubmit) || MyInputManager.GetButton(MyInputManager.Jump)
                    || MyInputManager.GetButton(MyInputManager.JumpBhop);
            }
            catch (System.Exception ex)
            {
                // Never retried; the time and the keys above still count.
                canReadButtons = false;
                Plugin.Log.LogWarning($"[input] Cannot read jump and confirm ({ex.GetType().Name}).");
                return false;
            }
        }

        internal static void Reset()
        {
            armedAt = -999f;
            Unlock();
        }
    }
}
