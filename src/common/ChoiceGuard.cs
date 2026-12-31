namespace TeamBonk.Common
{
    /// <summary>When a reward window that has just opened takes its first choice.</summary>
    public static class ChoiceGuard
    {
        /// <summary>Without a press for this long, the player has noticed.</summary>
        public const float QuietSeconds = 0.35f;

        /// <summary>Digging is clicking, and slow clickers leave longer gaps.</summary>
        public const float DigQuietSeconds = 0.6f;

        /// <summary>A stuck button must not lock the player out. Shorter than the shortest time limit on a choice.</summary>
        public const float CapSeconds = 5f;

        /// <param name="elapsed">Since the window opened.</param>
        /// <param name="quiet">Since the last press of jump or confirm, and of the mouse for somebody who was digging.</param>
        /// <param name="wasQuiet">There was a long enough break since it opened.</param>
        /// <param name="clicked">A click that began after the window came.</param>
        /// <param name="wasDigging">Their clicks were meant for the grave.</param>
        public static bool Opens(float elapsed, float minimum, float quiet, bool wasQuiet, bool clicked, bool wasDigging) =>
            elapsed >= CapSeconds
            || (wasDigging ? elapsed >= minimum && quiet >= DigQuietSeconds : clicked || (elapsed >= minimum && wasQuiet));
    }
}
