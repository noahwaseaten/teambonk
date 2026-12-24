using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using TeamBonk.Common;
using TeamBonk.Common.Net;
using TeamBonk.Configuration;
using TeamBonk.Scripts.Modal;

namespace TeamBonk.Services
{
    /// <summary>
    /// Friends on Steam: who has a lobby open, inviting them, and playing with them without codes or router settings. Uses the Steam
    /// library the game has already started, as the player who is signed in. Without Steam everything here says no, and only codes with an address work.
    /// </summary>
    internal sealed class SteamFriends : IFriendNetwork
    {
        internal sealed record Lobby(ulong Friend, string Name, int Players, int MaxPlayers, bool Joinable, bool SameVersion);

        /// <summary>Only ours: other mods may use the same way of sending.</summary>
        private const int Channel = 0x7B0;
        private const int Everyone = 0x04; // k_EFriendFlagImmediate: accepted friends
        private const int DirectRoutes = 104; // k_ESteamNetworkingConfig_P2P_Transport_ICE_Enable
        private const string LobbyKey = "teambonk", ConnectKey = "connect", ConnectWord = "+teambonk_join";

        internal static SteamFriends Instance { get; } = new();

        private ulong[] friends = [];
        private readonly IntPtr[] inbox = new IntPtr[32];
        private int inboxCount, inboxNext;
        private string shownLobby = "";
        private bool failed;

        /// <summary>People who sent us something without being a friend, and since when. An invite code lets them in, see <see cref="SessionTransport"/>.</summary>
        private readonly Dictionary<ulong, long> strangers = [];
        private const int MaxStrangers = 64;
        private const int WaitForNameMs = 3_000;

        /// <summary>The player's own name on Steam, or without Steam the one they typed in.</summary>
        internal string OwnName => (IsAvailable ? KnownName(Read(GetPersonaName(Friends()))) : "") is { Length: > 0 } name ? name : SessionTransport.CleanName(ModConfig.PlayerName.Value);

        internal ulong OwnAccount => IsAvailable ? GetSteamID(User()) : 0;

        internal bool IsAvailable
        {
            get
            {
                try
                {
                    return !failed && SteamManager.initialized && Friends() != IntPtr.Zero && Messages() != IntPtr.Zero;
                }
                catch (Exception ex)
                {
                    failed = true;
                    Plugin.Log.LogWarning($"[steam] not usable, invite codes still work: {ex.GetType().Name}: {ex.Message}");
                    return false;
                }
            }
        }

        /// <summary>When the multiplayer screen opens. Steam needs a few seconds to find its nearest relays, so it starts here.</summary>
        /// <summary>On from the first start with Steam. Without Steam it's off, and the next start looks again: Steam sometimes just isn't up yet.</summary>
        internal void ChooseMode()
        {
            if (!ModConfig.SteamOnlyChosen.Value)
            {
                ModConfig.SteamOnly.Value = ModConfig.SteamOnlyChosen.Value = IsAvailable;
                ModConfig.Save();
                Plugin.Log.LogInfo($"[steam] Steam only is {(ModConfig.SteamOnly.Value ? "on" : "off, the game runs without Steam")}.");
            }
        }

        internal void Prepare()
        {
            if (IsAvailable)
            {
                InitRelayNetworkAccess(Utils());
                // Never, or as set in Steam. A direct route would show both sides the other's address.
                SetGlobalConfigValueInt32(Utils(), DirectRoutes, ModConfig.SteamOnly.Value || ModConfig.RelayOnly.Value ? 0 : -1);
                friends = Enumerable.Range(0, Math.Max(0, GetFriendCount(Friends(), Everyone))).Select(i => GetFriendByIndex(Friends(), i, Everyone)).ToArray();
            }
        }

        // ---------------------------------------------------------------- lobbies

        /// <summary>Host: what friends see of the lobby; null when there is none. Contains nothing but the Steam account they know anyway.</summary>
        internal void ShowLobby(int players, int maxPlayers, bool joinable)
        {
            var text = maxPlayers == 0 ? "" : FormattableString.Invariant($"{Protocol.Version}|{players}|{maxPlayers}|{(joinable ? 1 : 0)}");
            if (text == shownLobby || !IsAvailable)
            {
                return;
            }

            shownLobby = text;
            SetRichPresence(Friends(), LobbyKey, text);
            SetRichPresence(Friends(), ConnectKey, joinable && maxPlayers > 0 ? $"{ConnectWord} {GetSteamID(User())}" : "");
        }

        /// <summary>Steam puts friends who play together under one another in its friends list. 0: with nobody.</summary>
        internal void ShowGroup(ulong host, int size)
        {
            if ((host, size) != shownGroup && IsAvailable)
            {
                shownGroup = (host, size);
                SetRichPresence(Friends(), "steam_player_group", host == 0 ? "" : FormattableString.Invariant($"{host}"));
                SetRichPresence(Friends(), "steam_player_group_size", host == 0 ? "" : FormattableString.Invariant($"{size}"));
            }
        }

        private (ulong, int) shownGroup;

        /// <summary>Then they are in Steam's list of recent players, where anyone can be looked up, blocked or reported.</summary>
        internal void PlayedWith(ulong who)
        {
            if (who != 0 && IsAvailable)
            {
                SetPlayedWith(Friends(), who);
            }
        }

        /// <summary>Steam only has the names and pictures of friends at hand; others it has to fetch.</summary>
        internal void AskAbout(ulong who)
        {
            if (who != 0 && IsAvailable)
            {
                RequestUserInformation(Friends(), who, false);
            }
        }

        internal void HideLobby() => ShowLobby(0, 0, false);

        internal List<Lobby> Lobbies()
        {
            var found = new List<Lobby>();
            if (!IsAvailable)
            {
                return found;
            }

            foreach (var friend in friends)
            {
                var parts = Read(GetFriendRichPresence(Friends(), friend, LobbyKey)).Split('|');
                if (parts.Length == 4 && int.TryParse(parts[0], out var version) && int.TryParse(parts[1], out var players) && int.TryParse(parts[2], out var max))
                {
                    found.Add(new Lobby(friend, NameOf(friend), players, max, parts[3] == "1" && players < max, version == Protocol.Version));
                }
            }

            return found;
        }

        public string NameOf(ulong friend) => IsAvailable ? KnownName(Read(GetFriendPersonaName(Friends(), friend))) : "";

        private static string KnownName(string name) => name is "" or "[unknown]" ? "" : SessionTransport.CleanName(name);

        /// <summary>An invite is text that anything can start the game with, so it only counts from an accepted friend.</summary>
        public bool IsFriend(ulong who) => IsAvailable && GetFriendRelationship(Friends(), who) == 3; // k_EFriendRelationshipFriend

        internal bool CanInvite =>
#if DEBUG
            LobbyPanel.TestScreens ||
#endif
            (IsAvailable && IsOverlayEnabled(SteamUtils()));

        /// <summary>Steam's own window with the friends to invite.</summary>
        internal void Invite() => ActivateGameOverlayInviteDialogConnectString(Friends(), $"{ConnectWord} {GetSteamID(User())}");

        /// <summary>The friend in an invite that was accepted, or 0.</summary>
        internal static ulong ReadInvite(string text)
        {
            var words = (text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.IndexOf(words, ConnectWord);
            return at >= 0 && at + 1 < words.Length && ulong.TryParse(words[at + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var friend) ? friend : 0;
        }

        private static string Read(IntPtr text) => Marshal.PtrToStringUTF8(text) ?? "";

        // ---------------------------------------------------------------- messages

        public unsafe void Send(ulong friend, ReadOnlySpan<byte> message, bool reliable)
        {
            var to = new Identity(friend);
            fixed (byte* data = message)
            {
                // Reliable (8), or unreliable (0); without waiting for more to send (1), and over a new line should the old one be broken (32).
                var result = SendMessageToUser(Messages(), ref to, data, (uint)message.Length, (reliable ? 8 : 0) | 1 | 32, Channel);
                if (result != 1 && reliable)
                {
                    Plugin.Log.LogWarning($"[steam] a message was not accepted: {result}");
                }
            }
        }

        public bool TryReceive(out ulong friend, out byte[] message)
        {
            if (inboxNext >= inboxCount)
            {
                inboxNext = 0;
                inboxCount = IsAvailable ? ReceiveMessagesOnChannel(Messages(), Channel, inbox, inbox.Length) : 0;
            }

            if (inboxNext >= inboxCount)
            {
                (friend, message) = (0, []);
                return false;
            }

            // SteamNetworkingMessage_t: data, size, connection, then who sent it.
            var letter = inbox[inboxNext++];
            message = new byte[Marshal.ReadInt32(letter, IntPtr.Size)];
            Marshal.Copy(Marshal.ReadIntPtr(letter), message, 0, message.Length);
            friend = Marshal.PtrToStructure<Identity>(letter + IntPtr.Size + 8).SteamId;
            Release(letter);
            return true;
        }

        public void LetIn(Func<ulong, bool> mayTalk)
        {
            if (!IsAvailable)
            {
                return;
            }

            foreach (var friend in friends.Where(mayTalk))
            {
                Accept(friend);
            }

            foreach (var (stranger, since) in strangers.ToArray())
            {
                // Blocked by the player, in one of the three ways Steam has for it.
                if (!mayTalk(stranger) || GetFriendRelationship(Friends(), stranger) is 1 or 5 or 6)
                {
                    strangers.Remove(stranger);
                    Close(stranger);
                }
                else if (NameOf(stranger).Length > 0 || Environment.TickCount64 - since > WaitForNameMs)
                {
                    strangers.Remove(stranger);
                    Accept(stranger);
                }
            }
        }

        /// <summary>Does nothing when they have not knocked.</summary>
        private static void Accept(ulong friend)
        {
            var who = new Identity(friend);
            AcceptSessionWithUser(Messages(), ref who);
        }

        /// <summary>Somebody wants to talk to us. Only a host lets them, see <see cref="LetIn"/>; otherwise Steam forgets it by itself.</summary>
        internal void Knocked(IntPtr request)
        {
            var who = Marshal.PtrToStructure<Identity>(request);
            if (who.IsAccount && !IsFriend(who.SteamId) && strangers.Count < MaxStrangers && strangers.TryAdd(who.SteamId, Environment.TickCount64))
            {
                AskAbout(who.SteamId);
            }
        }

        public void Close(ulong friend)
        {
            if (IsAvailable)
            {
                var who = new Identity(friend);
                CloseSessionWithUser(Messages(), ref who);
            }
        }

        /// <summary>Before hosting: whoever knocked earlier meant another lobby.</summary>
        internal void ForgetStrangers() => strangers.Clear();

        /// <summary>Connecting, finding a route and connected are fine; nothing at all, closed and failed are not.</summary>
        public bool IsBroken(ulong friend)
        {
            var who = new Identity(friend);
            return !IsAvailable || GetSessionConnectionInfo(Messages(), ref who, IntPtr.Zero, IntPtr.Zero) is not (1 or 2 or 3);
        }

        // ---------------------------------------------------------------- the Steam library, as it lies beside the game

        [StructLayout(LayoutKind.Explicit, Size = 136, Pack = 1)]
        private readonly struct Identity(ulong steamId)
        {
            [FieldOffset(0)] private readonly int kind = 16; // k_ESteamNetworkingIdentityType_SteamID
            [FieldOffset(4)] private readonly int size = 8;
            [FieldOffset(8)] public readonly ulong SteamId = steamId;
            public bool IsAccount => kind == 16;
        }

        private const string Library = "steam_api64";

        [DllImport(Library, EntryPoint = "SteamAPI_SteamFriends_v017")] private static extern IntPtr Friends();
        [DllImport(Library, EntryPoint = "SteamAPI_SteamUser_v023")] private static extern IntPtr User();
        [DllImport(Library, EntryPoint = "SteamAPI_SteamUtils_v010")] private static extern IntPtr SteamUtils();
        [DllImport(Library, EntryPoint = "SteamAPI_SteamNetworkingUtils_SteamAPI_v004")] private static extern IntPtr Utils();
        [DllImport(Library, EntryPoint = "SteamAPI_SteamNetworkingMessages_SteamAPI_v002")] private static extern IntPtr Messages();

        [DllImport(Library, EntryPoint = "SteamAPI_ISteamUser_GetSteamID")] private static extern ulong GetSteamID(IntPtr self);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamUtils_IsOverlayEnabled")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool IsOverlayEnabled(IntPtr self);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingUtils_InitRelayNetworkAccess")] private static extern void InitRelayNetworkAccess(IntPtr self);

        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingUtils_SetGlobalConfigValueInt32")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool SetGlobalConfigValueInt32(IntPtr self, int setting, int value);

        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetPersonaName")] private static extern IntPtr GetPersonaName(IntPtr self);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_RequestUserInformation")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool RequestUserInformation(IntPtr self, ulong who, [MarshalAs(UnmanagedType.I1)] bool nameOnly);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_SetPlayedWith")] private static extern void SetPlayedWith(IntPtr self, ulong who);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetFriendRelationship")] private static extern int GetFriendRelationship(IntPtr self, ulong who);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetFriendCount")] private static extern int GetFriendCount(IntPtr self, int flags);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetFriendByIndex")] private static extern ulong GetFriendByIndex(IntPtr self, int index, int flags);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetFriendPersonaName")] private static extern IntPtr GetFriendPersonaName(IntPtr self, ulong friend);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_GetFriendRichPresence")] private static extern IntPtr GetFriendRichPresence(IntPtr self, ulong friend, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_SetRichPresence")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool SetRichPresence(IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamFriends_ActivateGameOverlayInviteDialogConnectString")] private static extern void ActivateGameOverlayInviteDialogConnectString(IntPtr self, [MarshalAs(UnmanagedType.LPUTF8Str)] string connect);

        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingMessages_SendMessageToUser")] private static extern unsafe int SendMessageToUser(IntPtr self, ref Identity to, byte* data, uint size, int flags, int channel);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingMessages_ReceiveMessagesOnChannel")] private static extern int ReceiveMessagesOnChannel(IntPtr self, int channel, [Out] IntPtr[] messages, int max);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingMessages_AcceptSessionWithUser")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool AcceptSessionWithUser(IntPtr self, ref Identity who);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingMessages_CloseSessionWithUser")] [return: MarshalAs(UnmanagedType.I1)] private static extern bool CloseSessionWithUser(IntPtr self, ref Identity who);
        [DllImport(Library, EntryPoint = "SteamAPI_ISteamNetworkingMessages_GetSessionConnectionInfo")] private static extern int GetSessionConnectionInfo(IntPtr self, ref Identity who, IntPtr info, IntPtr status);
        [DllImport(Library, EntryPoint = "SteamAPI_SteamNetworkingMessage_t_Release")] private static extern void Release(IntPtr message);
    }
}
