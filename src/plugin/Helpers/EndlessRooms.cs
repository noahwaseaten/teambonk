using Assets.Scripts._Data.MapsAndStages;
using System.Collections.Generic;

namespace TeamBonk.Helpers
{
    /// <summary>Sent in <c>EndlessNextRoom.Room</c>, so wire format: append only, never renumber.</summary>
    public enum EndlessRoom
    {
        Forest1 = 0,
        Forest2 = 1,
        Forest3 = 2,
        Desert1 = 3,
        Desert2 = 4,
        Desert3 = 5,
        Crypt1 = 6,
        Graveyard = 7,
        Crypt2 = 8,
        Ent = 9,
        Pharaoh = 10,
        GhostKing = 11,
    }

    internal static class EndlessRooms
    {
        internal static readonly EndlessRoom[] Regular =
        [
            EndlessRoom.Forest1, EndlessRoom.Forest2, EndlessRoom.Forest3,
            EndlessRoom.Desert1, EndlessRoom.Desert2, EndlessRoom.Desert3,
            EndlessRoom.Crypt1, EndlessRoom.Graveyard, EndlessRoom.Crypt2,
        ];

        /// <summary>
        /// For after the first big boss. Without the first stages of the forest and the desert: the game's enemies there are fifty times weaker
        /// than on a second stage, and a run went back to them from one stage to the next.
        /// </summary>
        internal static readonly EndlessRoom[] Later =
        [
            EndlessRoom.Forest2, EndlessRoom.Forest3, EndlessRoom.Desert2, EndlessRoom.Desert3,
            EndlessRoom.Crypt1, EndlessRoom.Graveyard, EndlessRoom.Crypt2,
        ];

        internal static readonly EndlessRoom[] Bosses = [EndlessRoom.Ent, EndlessRoom.Pharaoh, EndlessRoom.GhostKing];

        internal const int RegularRoomsPerBoss = 3;

        internal static bool IsBoss(EndlessRoom room) => room is EndlessRoom.Ent or EndlessRoom.Pharaoh or EndlessRoom.GhostKing;

        /// <summary>The Ghost King is a boss room but loads like a regular one.</summary>
        internal static bool LoadsFinalStage(EndlessRoom room) => room is EndlessRoom.Ent or EndlessRoom.Pharaoh;

        internal static bool IsGraveyard(EndlessRoom room) => Map(room) == EMap.Graveyard;

        internal static bool IsKnown(int value) => System.Enum.IsDefined(typeof(EndlessRoom), value);

        internal static EMap Map(EndlessRoom room) => room switch
        {
            EndlessRoom.Desert1 or EndlessRoom.Desert2 or EndlessRoom.Desert3 or EndlessRoom.Pharaoh => EMap.Desert,
            EndlessRoom.Crypt1 or EndlessRoom.Graveyard or EndlessRoom.Crypt2 or EndlessRoom.GhostKing => EMap.Graveyard,
            _ => EMap.Forest,
        };

        internal static int Stage(EndlessRoom room) => room switch
        {
            EndlessRoom.Forest2 or EndlessRoom.Desert2 => 1,
            EndlessRoom.Forest3 or EndlessRoom.Desert3 or EndlessRoom.Ent or EndlessRoom.Pharaoh => 2,
            _ => 0,
        };

        /// <summary>"Endless - Stage 5: Forest", and when the next big boss is.</summary>
        internal static string Describe(EndlessRoom room, int roomsBefore)
        {
            var place = room switch
            {
                EndlessRoom.Crypt1 or EndlessRoom.Crypt2 => "Crypt",
                _ when IsBoss(room) => "Big boss",
                _ => Map(room).ToString(),
            };
            var untilBoss = RegularRoomsPerBoss - (roomsBefore % (RegularRoomsPerBoss + 1));
            return $"Endless - Stage {roomsBefore + 1}: {place}"
                + (untilBoss == 0 ? "" : untilBoss == 1 ? ", big boss next" : $", big boss in {untilBoss} stages");
        }

        internal static string Goal(EndlessRoom room) => room switch
        {
            EndlessRoom.Crypt1 or EndlessRoom.Crypt2 => "Find the way out to go on",
            EndlessRoom.Graveyard => "Find the keys and open the crypt to go on",
            EndlessRoom.Forest3 or EndlessRoom.Desert3 => "Find the portal to go on",
            _ when IsBoss(room) => "Beat it to go on",
            _ => "Beat the boss at the portal to go on",
        };

        internal static EndlessRoom? FromStage(EMap map, int index, bool finalBoss)
        {
            if (map == EMap.Forest)
            {
                return finalBoss ? EndlessRoom.Ent : index switch { 0 => EndlessRoom.Forest1, 1 => EndlessRoom.Forest2, 2 => EndlessRoom.Forest3, _ => null };
            }

            if (map == EMap.Desert)
            {
                return finalBoss ? EndlessRoom.Pharaoh : index switch { 0 => EndlessRoom.Desert1, 1 => EndlessRoom.Desert2, 2 => EndlessRoom.Desert3, _ => null };
            }

            if (map == EMap.Graveyard && !finalBoss && index == 0)
            {
                return EndlessRoom.Crypt1;
            }

            return null;
        }

        /// <summary>Never puts <paramref name="avoidFirst"/> at the front, so a room does not follow itself.</summary>
        internal static void Refill(List<EndlessRoom> queue, EndlessRoom[] pool, System.Random random, EndlessRoom? avoidFirst)
        {
            queue.AddRange(pool);
            for (var i = queue.Count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (queue[i], queue[j]) = (queue[j], queue[i]);
            }

            if (queue.Count > 1 && avoidFirst.HasValue && queue[0] == avoidFirst.Value)
            {
                (queue[0], queue[1]) = (queue[1], queue[0]);
            }
        }
    }
}
