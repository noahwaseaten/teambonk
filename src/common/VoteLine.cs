using System.Collections.Generic;
using System.Linq;
using TeamBonk.Common.Messages;

namespace TeamBonk.Common
{
    /// <summary>What the host still has to ask the team, in the order it came in. One vote at a time is open.</summary>
    public sealed class VoteLine
    {
        /// <summary>Shrines stand further apart than this, and a thing stands in the same place in everybody's game.</summary>
        private const float SamePlaceMetres = 3f;

        private readonly List<VoteState> waiting = new();

        public static bool IsSame(VoteState a, VoteState b)
        {
            var (x, z) = (a.X - b.X, a.Z - b.Z);
            return a.Topic == b.Topic && (x * x) + (z * z) < SamePlaceMetres * SamePlaceMetres;
        }

        /// <summary>A second player who wants the same thing says yes to it instead of asking again.</summary>
        public void Add(VoteState question)
        {
            var same = waiting.FirstOrDefault(other => IsSame(other, question));
            if (same == null)
            {
                waiting.Add(question);
            }
            else if (!same.Yes.Contains(question.AskedBy))
            {
                same.Yes = same.Yes.Append(question.AskedBy).ToArray();
            }
        }

        /// <summary>The next question for these voters. Whoever died or left meanwhile cannot do what they asked for any more.</summary>
        public VoteState? Next(uint[] voters)
        {
            while (waiting.Count > 0)
            {
                var next = waiting[0];
                waiting.RemoveAt(0);
                if (voters.Length > 1 && voters.Contains(next.AskedBy))
                {
                    next.Voters = voters;
                    next.Yes = next.Yes.Where(voters.Contains).ToArray();
                    return next;
                }
            }

            return null;
        }

        /// <summary>Tells everyone, together with the open vote, what comes after it.</summary>
        public void Describe(VoteState open)
        {
            open.Waiting = (byte)System.Math.Min(waiting.Count, byte.MaxValue);
            open.NextTopic = waiting.Count > 0 ? waiting[0].Topic : (byte)0;
            open.NextBy = waiting.Count > 0 ? waiting[0].AskedBy : 0;
        }

        public void Clear() => waiting.Clear();
    }
}
