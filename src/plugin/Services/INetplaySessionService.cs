using System;

namespace TeamBonk.Services
{
    public enum NetplayConnectState
    {
        Idle,
        Connecting,
        Ready,
        Failed,
    }

    public interface INetplaySessionService
    {
        NetplayConnectState State { get; }

        /// <summary>For the player: what is happening, or why it failed.</summary>
        string StatusMessage { get; }

        bool IsBusy { get; }

        void Host();

        /// <summary>A room code, a copied invite (<c>CODE@server:port</c>), or an address with an optional port.</summary>
        void Join(string target);

        /// <summary>A friend on Steam who has a lobby open.</summary>
        void JoinFriend(ulong friend);

        void JoinAgain(string invite);

        /// <summary>Set until the player closes the window about it, or tries something else.</summary>
        SessionProblem Problem { get; }

        /// <summary>The last attempt once more. <paramref name="withOtherMods"/>: although the mods differ.</summary>
        void TryAgain(bool withOtherMods);

        /// <summary>Safe when idle.</summary>
        void Cancel();
    }
}
