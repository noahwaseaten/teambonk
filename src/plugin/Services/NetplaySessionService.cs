using TeamBonk.Common.Models;
using TeamBonk.Common.Net;

namespace TeamBonk.Services
{
    /// <summary>Starts and ends sessions for the menu. What happens inside one is <see cref="NetTransportService"/>'s business.</summary>
    internal class NetplaySessionService : INetplaySessionService
    {
        private readonly NetTransportService transport;

        public NetplaySessionService(NetTransportService transport)
        {
            this.transport = transport;
            transport.Session.StateChanged += OnSessionChanged;
        }

        public NetplayConnectState State { get; private set; } = NetplayConnectState.Idle;

        public string StatusMessage { get; private set; } = "";

        public bool IsBusy => State == NetplayConnectState.Connecting;

        public void Host()
        {
            Begin(Role.Host, "Creating the lobby...");
            if (transport.Host())
            {
                Plugin.Instance.NetworkHandler.BeginSession(isHost: true);
                Set(NetplayConnectState.Ready, "");
            }
        }

        public void Join(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                Set(NetplayConnectState.Failed, "Enter a room code or an IP address.");
                return;
            }

            Begin(Role.Client, "Joining...");
            transport.Join(target.Trim());
        }

        public void JoinFriend(ulong friend)
        {
            Begin(Role.Client, $"Joining {SteamFriends.Instance.NameOf(friend)}...".Replace(" ...", "..."));
            transport.JoinFriend(friend);
        }

        public void Cancel()
        {
            if (State == NetplayConnectState.Idle)
            {
                return;
            }

            Set(NetplayConnectState.Idle, "");
            Plugin.Instance.NetworkHandler.ResetNetworking();
        }

        private void Begin(Role role, string message)
        {
            Cancel();
            Plugin.Instance.Mode = new NetworkMode { Mode = NetworkModeType.Friendlies, Role = role };
            Set(NetplayConnectState.Connecting, message);
        }

        private void OnSessionChanged()
        {
            switch (transport.Session.State)
            {
                case SessionState.Connected when State == NetplayConnectState.Connecting && !transport.Session.IsHost:
                    Plugin.Instance.NetworkHandler.BeginSession(isHost: false);
                    Set(NetplayConnectState.Ready, "");
                    break;

                case SessionState.Failed when State is NetplayConnectState.Connecting or NetplayConnectState.Ready:
                    // Read first: the reset below clears it.
                    var reason = transport.Session.Error;
                    var wasPlaying = State == NetplayConnectState.Ready;
                    Set(NetplayConnectState.Failed, reason);
                    if (wasPlaying && Scripts.Modal.LobbyPanel.Current == null)
                    {
                        Plugin.StartNotification(
                            ("TeamBonk", "SessionEnded"), ("TeamBonk", "SessionEnded_Description"), [reason],
                            AudioManager.Instance?.uiAbort, item: Assets.Scripts.Inventory__Items__Pickups.Items.EItem.BobDead);

                        // Opening the menu window runs ResetNetworking.
                        Plugin.GoToMainMenu();
                    }
                    else
                    {
                        Plugin.Instance.NetworkHandler.ResetNetworking();
                    }

                    break;
            }
        }

        private void Set(NetplayConnectState state, string message)
        {
            State = state;
            StatusMessage = message;
            if (state == NetplayConnectState.Failed)
            {
                Plugin.Log.LogWarning($"[session] {NetTransportService.WithoutAddresses(message)}");
            }
        }
    }
}
