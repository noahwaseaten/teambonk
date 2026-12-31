using System;
using System.Runtime.InteropServices;
using Rewired;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// Keys count only while the game's window is in front. The game has a setting for that and it is on, but it goes by what Unity believes, and
    /// Unity believes to be in front until it is told otherwise. Windows itself is asked instead: what somebody typed to a friend moved the
    /// player and picked upgrades.
    /// </summary>
    internal static class WindowFocus
    {
        private static readonly uint ownProcess = (uint)Environment.ProcessId;
        private static bool wasInFront = true, wasOn = true;

        internal static bool IsInFront => wasInFront;
#if DEBUG
        internal static bool? TestFront;
#endif

        internal static void Tick()
        {
            var window = GetForegroundWindow();
            GetWindowThreadProcessId(window, out var process);
            var isInFront = window == IntPtr.Zero || process == ownProcess; // none for a moment while windows change, and on Linux in front of other programs
#if DEBUG
            isInFront = TestFront ?? isInFront;
#endif
            if (!isInFront)
            {
                Input.ResetInputAxes(); // what is read without Rewired, for this frame
            }

            var isKeyboardOn = isInFront && !Afk.IsTyping; // the letters of a command are no buttons either
            if ((isInFront == wasInFront && isKeyboardOn == wasOn) || !ReInput.isReady)
            {
                return;
            }

            (wasInFront, wasOn) = (isInFront, isKeyboardOn);
            ReInput.controllers.Keyboard.enabled = isKeyboardOn;
            ReInput.controllers.Mouse.enabled = isInFront;
            Plugin.Log.LogInfo($"[input] in front: {isInFront}. Unity says {Application.isFocused}. Keyboard {ReInput.controllers.Keyboard.enabled}, mouse {ReInput.controllers.Mouse.enabled}.");
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    }
}
