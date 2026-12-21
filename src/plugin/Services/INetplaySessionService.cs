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

        /// <summary>Safe when idle.</summary>
        void Cancel();
    }
}
