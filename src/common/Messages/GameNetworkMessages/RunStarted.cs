using MemoryPack;

namespace TeamBonk.Common.Messages
{
    [MemoryPackable]
    public partial class RunStarted : IGameNetworkMessage
    {
        public int MapData { get; set; }
        public string StageData { get; set; }
        public int MapTierIndex { get; set; }
        public int MusicTrackIndex { get; set; }
        public string ChallengeName { get; set; }

        /// <summary>A lobby can play more than one run; each has a map of its own.</summary>
        public int Seed { get; set; }
    }
}
