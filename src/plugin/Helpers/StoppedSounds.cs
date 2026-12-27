using System.Collections.Generic;
using Assets.Scripts.Utility;
using UnityEngine;

namespace TeamBonk.Helpers
{
    /// <summary>
    /// The game lets the sounds of the world run on while it stands still: a banana hangs in the air and hums. Alone that is over after a
    /// click, but here it can last as long as a teammate chooses.
    /// </summary>
    internal static class StoppedSounds
    {
        private static readonly List<AudioSource> stopped = [];
        private static bool wasPaused;
        private static float lookAgainAt;

        /// <summary>Every frame of a run.</summary>
        internal static void Tick()
        {
            var isPaused = MyTime.paused;
            if (isPaused && (!wasPaused || Time.unscaledTime > lookAgainAt))
            {
                lookAgainAt = wasPaused ? float.MaxValue : Time.unscaledTime + 1f; // once more, for what was just starting
                foreach (var sound in Il2CppFindHelper.FindAll<AudioSource>())
                {
                    if (sound.isPlaying && sound.spatialBlend > 0f) // the music comes from nowhere in the world
                    {
                        sound.Pause();
                        stopped.Add(sound);
                    }
                }
            }
            else if (!isPaused && wasPaused)
            {
                foreach (var sound in stopped)
                {
                    if (sound != null)
                    {
                        sound.UnPause();
                    }
                }

                stopped.Clear();
            }

            wasPaused = isPaused;
        }
    }
}
