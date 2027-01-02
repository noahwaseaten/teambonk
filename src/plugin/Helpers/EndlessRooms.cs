using Assets.Scripts._Data.MapsAndStages;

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
        /// <summary>A run goes through these from wherever it starts and then around again: every map in the game's own order, up to its big boss.</summary>
        private static readonly EndlessRoom[] Route =
        [
            EndlessRoom.Forest1, EndlessRoom.Forest2, EndlessRoom.Forest3, EndlessRoom.Ent,
            EndlessRoom.Desert1, EndlessRoom.Desert2, EndlessRoom.Desert3, EndlessRoom.Pharaoh,
            EndlessRoom.Crypt1, EndlessRoom.Graveyard, EndlessRoom.Crypt2, EndlessRoom.GhostKing,
        ];

        internal static EndlessRoom After(EndlessRoom room) => Route[(System.Array.IndexOf(Route, room) + 1) % Route.Length];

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

        /// <summary>The maps from this one on.</summary>
        internal static string Way(EMap start)
        {
            if (FromStage(start, 0, false) is not { } room)
            {
                return "Not on this map";
            }

            var maps = new System.Collections.Generic.List<EMap>();
            for (; !maps.Contains(Map(room)) || Map(room) == maps[^1]; room = After(room))
            {
                if (!maps.Contains(Map(room)))
                {
                    maps.Add(Map(room));
                }
            }

            return $"{string.Join(", ", maps)}, then around again";
        }

        internal static string Name(int roomsBefore) => $"Stage {roomsBefore + 1}";

        internal static string Goal(EndlessRoom room) => room switch
        {
            EndlessRoom.Crypt1 or EndlessRoom.Crypt2 => "Find the way out",
            EndlessRoom.Graveyard => "Find the keys and open the crypt",
            EndlessRoom.Forest3 or EndlessRoom.Desert3 => "Find the portal to the big boss",
            _ when IsBoss(room) => $"Beat the big boss to reach the {Map(After(room))}",
            _ => "Beat the boss at the portal",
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
    }
}
