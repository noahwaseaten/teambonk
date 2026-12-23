using Assets.Scripts.UI.InGame.Rewards;
using TeamBonk.Configuration;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// A teammate can open a reward window in the middle of your jump, and jump is also confirm. So a new window takes no choice for a
    /// moment, and not before the player has once stopped pressing jump and confirm: whoever is still bunny hopping has not read it yet.
    /// A click is different: nothing in a fight needs one, so a click made after the window came is a choice and opens it at once.
    /// Once open for choices it stays open. Unscaled time: the game is paused.
    /// </summary>
    internal static class EncounterInputGrace
    {
        /// <summary>Without a press for this long, the player has noticed.</summary>
        private const float QuietSeconds = 0.35f;

        /// <summary>A stuck button must not lock the player out. Shorter than the shortest time limit on a choice.</summary>
        private const float CapSeconds = 5f;

        private const float SameWindowSeconds = 1.5f;

        /// <summary>Whoever is down switches between teammates with the mouse, and can be in the middle of that.</summary>
        private const float ClickSeconds = 0.25f;

        private const string LetGo = "let go";

        private static float armedAt = -999f;
        private static float lastPressAt = -999f;
        private static float minimum;
        private static float clicksFrom;
        private static bool wasQuiet;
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
        /// <param name="isOwnClick">The player's own click led here, as with the item out of a chest: the next one counts right away.</param>
        internal static void Arm(float share, bool isNewWindow, bool isOwnClick = false)
        {
            if (!runtimeReady || ModConfig.ChoiceGuardSeconds.Value <= 0f || (!isNewWindow && Time.unscaledTime - armedAt < SameWindowSeconds))
            {
                return;
            }

            armedAt = Time.unscaledTime;
            minimum = Mathf.Min(ModConfig.ChoiceGuardSeconds.Value, CapSeconds) * share;
            clicksFrom = armedAt + (isOwnClick ? 0f : ClickSeconds);
            wasQuiet = false;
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
            wasQuiet |= now - lastPressAt >= QuietSeconds;

            // On the way down: the button itself reacts to letting go, a moment later.
            var clicked = now >= clicksFrom && Input.GetMouseButtonDown(0);
            if (clicked || elapsed >= CapSeconds || (elapsed >= minimum && wasQuiet))
            {
                Unlock();
                return;
            }

            if (elapsed >= minimum + QuietSeconds && !saidLetGo)
            {
                saidLetGo = true;
                Banner.Show(LetGo, new Banner.Message
                {
                    Title = "Ready to choose?",
                    Key = Scripts.Modal.MenuKit.ButtonName(MyInputManager.Jump, "Jump"),
                    Detail = "Let go of it, or just click",
                });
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
                Banner.Clear(LetGo);
            }
        }

        private static bool IsPressing()
        {
            if (Input.GetKey(KeyCode.Space))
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
