namespace TeamBonk.Common.Net
{
    /// <summary>
    /// A service that carries messages between friends by who they are instead of by address, such as Steam. It finds its own way
    /// around routers. Reliable messages arrive in order, once, for as long as <see cref="IsBroken"/> stays false.
    /// </summary>
    public interface IFriendNetwork
    {
        /// <summary>Safe from any thread.</summary>
        void Send(ulong friend, ReadOnlySpan<byte> message, bool reliable);
        bool TryReceive(out ulong friend, out byte[] message);
        /// <summary>Host, now and then: whoever has knocked may talk to us, if they are a friend.</summary>
        void LetFriendsIn();
        bool IsBroken(ulong friend);
    }
}
