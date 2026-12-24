using System.Collections.Generic;

namespace TeamBonk.Services
{
    /// <summary>
    /// Which chests of a stage there are and which are open. The host hands out the numbers, so on its side a number that was never given out,
    /// or that is used up, is made up.
    /// </summary>
    public sealed class ChestNumbers
    {
        /// <summary>How long a chest of the stage before still counts, in milliseconds: the message can be on its way while the team leaves.</summary>
        private const long Late = 30_000;

        private readonly HashSet<uint> opened = [];
        private readonly HashSet<uint> left = []; // still closed when the last stage ended
        private long leftUntil;
        private uint next;

        public uint Next() => next++;

        /// <summary>Another player says they opened it. False if it is used up, and on the host also if it never was there.</summary>
        public bool TryOpen(uint id, bool isHost, long now)
        {
            if (opened.Contains(id) || (isHost && id >= next && !(now < leftUntil && left.Contains(id))))
            {
                return false;
            }

            Open(id);
            return true;
        }

        public void Open(uint id)
        {
            // This stage's chest with the same number comes later and is still closed.
            if (!left.Remove(id) || id < next)
            {
                opened.Add(id);
            }
        }

        public void NextStage(long now)
        {
            if (next > 0) // a second call for the same change of stage has nothing to add
            {
                left.Clear();
                for (var id = 0u; id < next; id++)
                {
                    if (!opened.Contains(id))
                    {
                        left.Add(id);
                    }
                }

                leftUntil = now + Late;
            }

            next = 0;
            opened.Clear();
        }
    }
}
