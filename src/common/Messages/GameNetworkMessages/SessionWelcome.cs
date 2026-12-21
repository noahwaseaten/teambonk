using MemoryPack;

namespace TeamBonk.Common.Messages.GameNetworkMessages
{
    /// <summary>What a joining player must know before the lobby. Carried inside the transport handshake, not the message union.</summary>
    [MemoryPackable]
    public partial class SessionWelcome
    {
        public int Seed { get; set; }
        public bool SharedExperience { get; set; }
    }
}
