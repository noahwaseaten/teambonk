namespace TeamBonk.Common
{
    public static class Protocol
    {
        /// <summary>Not the mod version. Bump when any <c>Messages/</c> layout or <c>Net/</c> frame changes: MemoryPack is
        /// positional, so a mismatch corrupts silently. Also when a rule changes that all machines have to follow together, such as when
        /// the game stands still: 132 is that. The host refuses a different value at the handshake.</summary>
        public const int Version = 132;
    }
}
