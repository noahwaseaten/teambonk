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

        public SessionProblem Problem { get; private set; }

        private System.Action attempt;
        private bool acceptsOtherMods;

        /// <summary>While it starts: what fails then, such as a wrong code, fails again.</summary>
        private bool isStarting;

        public bool IsBusy => State == NetplayConnectState.Connecting;

        public void Host()
        {
            attempt = Host;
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

            attempt = () => Join(target);
            Helpers.RunReturn.LastInvite = target.Trim();
            Begin(Role.Client, "Joining...");
            isStarting = true;
            transport.Join(target.Trim());
            isStarting = false;
        }

        public void JoinFriend(ulong friend)
        {
            attempt = () => JoinFriend(friend);
            Helpers.RunReturn.LastInvite = SteamPrefix + friend;
            Begin(Role.Client, $"Joining {SteamFriends.Instance.NameOf(friend)}...".Replace(" ...", "..."));
            transport.JoinFriend(friend);
        }

        private const string SteamPrefix = "steam:";

        /// <summary>The same way as the last time, to a run that this player dropped out of.</summary>
        public void JoinAgain(string invite)
        {
            if (invite.StartsWith(SteamPrefix) && ulong.TryParse(invite[SteamPrefix.Length..], out var friend))
            {
                JoinFriend(friend);
            }
            else
            {
                Join(invite);
            }
        }

        public void TryAgain(bool withOtherMods)
        {
            acceptsOtherMods = withOtherMods;
            attempt?.Invoke();
            acceptsOtherMods = false;
        }

        public void Cancel()
        {
            Problem = null;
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
            transport.Session.AcceptsOtherMods = acceptsOtherMods;
            var saved = role == Role.Client ? Helpers.OwnRunFile.Read() : null;
            transport.Session.ReturnTo = saved?.Invite == Helpers.RunReturn.LastInvite ? saved.Place : 0; // no other host gets to see it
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
                    var isGone = wasPlaying && Scripts.Modal.LobbyPanel.Current == null;
                    Problem = isGone ? null : SessionProblem.Of(transport.Session, wasPlaying, Plugin.Instance.Mode.Role == Role.Host, !isStarting);
                    Set(NetplayConnectState.Failed, reason);
                    if (isGone)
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
