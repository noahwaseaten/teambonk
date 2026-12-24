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
        /// <summary>Host, now and then: whoever has knocked may talk to us, unless <paramref name="mayTalk"/> says no. Joining takes more than that.</summary>
        void LetIn(Func<ulong, bool> mayTalk);
        bool IsBroken(ulong friend);
        /// <summary>No more messages from them until they knock again.</summary>
        void Close(ulong friend);
        bool IsFriend(ulong who);
        /// <summary>What the service calls them, which they cannot make up here. Empty: not known.</summary>
        string NameOf(ulong who);
    }
}
